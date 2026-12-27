# Acrescente um endpoint

::: tip Em resumo
Hoje dá para encerrar uma promoção que está valendo, mas não para desistir de uma que ainda não começou. Esta página
acrescenta isso, do primeiro teste ao endpoint pronto, `POST /promotions/cancel`. Você vai mexer uma vez em cada camada do
projeto e encontrar uma disputa entre o clique de Mia e o Promotion worker. É um exercício: este código **não está no
repositório**.
:::

## Mia muda os planos {#mia-changes-the-plan}

Mia planejou uma oferta para sexta-feira e depois fica sabendo que as cordas só chegam na segunda. O bilhete de sexta
precisa sair do calendário.

Se hoje é quinta, é só tirar o bilhete. Fica interessante na sexta às nove, quando um ajudante já está lendo o bilhete e
pegando os adesivos. Aí Mia não pode tirá-lo sem dizer nada. Então a loja cria uma regra. Um bilhete pode ser retirado
até um minuto antes da sua hora. Depois disso a oferta começa, e precisa ser encerrada do jeito normal.

## O que construir {#what-to-build}

- **A requisição** é `POST /promotions/cancel` com o ID da promoção, só para admins.
- **Funciona** enquanto falta mais de um minuto para o começo da promoção.
- **Responde 400** se a promoção já começou, está prestes a começar ou não existe.

Duas decisões vêm antes.

**Por que o ID, e não o código do produto?** `POST /promotions/stop` recebe um código do produto, porque um produto tem no
máximo uma oferta valendo. Ele pode ter várias planejadas, então o código sozinho não diria qual.

**Apagar, ou marcar como cancelada?** Apagar dá menos trabalho. As outras consultas não precisam mudar, e os dias ficam
livres de novo para outra promoção. O preço é que ninguém consegue ver depois que houve um plano. Uma loja de verdade
talvez prefira um campo `CancelledAtUtc`, e aí teria de ensinar todas as consultas a pular essas promoções.

Estes são os arquivos, na ordem desta página:

| Camada | Arquivo | Mudança |
|---|---|---|
| Testes | `CancelPromotionCommandHandlerTests.cs` | novo |
| Testes | `Fakes.cs` | editar |
| Domain | `PromotionNotScheduledException.cs`, `CancelPromotionCommand.cs` | novos |
| Domain | `IPromotionRepository.cs` | editar |
| Infrastructure | `PromotionRepository.cs` | editar |
| Promotion API | `Promotions/Cancel/`, quatro arquivos | novos |

## Passo 1: escreva o teste {#step-1-write-the-test}

Crie `tests/ProductDetails.Domain.Tests/Promotions/CancelPromotionCommandHandlerTests.cs`. Ele diz o que a funcionalidade
faz antes que qualquer parte dela exista:

```csharp
using FluentAssertions;
using ProductDetails.Domain.Exceptions;
using ProductDetails.Domain.Promotions;
using ProductDetails.Domain.Promotions.Commands;

namespace ProductDetails.Domain.Tests.Promotions;

public class CancelPromotionCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly FakePromotionRepository _promotions = new();
    private readonly CancelPromotionCommandHandler _handler;

    public CancelPromotionCommandHandlerTests()
    {
        _handler = new CancelPromotionCommandHandler(
            _promotions, new FakeTimeProvider(Now));
    }

    [Fact]
    public async Task Handle_ScheduledPromotion_RemovesOnlyThatOne()
    {
        var cancelled = _promotions.Add(
            new Promotion("MG-001", 80m, Now.AddDays(1), Now.AddDays(3)));
        var kept = _promotions.Add(
            new Promotion("MG-001", 70m, Now.AddDays(5), Now.AddDays(6)));

        await _handler.Handle(
            new CancelPromotionCommand(cancelled.PromotionId!), CancellationToken.None);

        _promotions.Inserted.Should().ContainSingle().Which.Should().Be(kept);
    }

    [Theory]
    [InlineData(-1, false)] // due, so the scheduler may be publishing it right now
    [InlineData(1, false)] // starts in exactly one minute
    [InlineData(2, true)] // published early by a worker whose clock is ahead
    public async Task Handle_PromotionBegunOrAboutTo_ThrowsAndKeepsIt(
        int startsInMinutes, bool published)
    {
        var promotion = _promotions.Add(
            new Promotion("MG-001", 80m, Now.AddMinutes(startsInMinutes), Now.AddDays(1)),
            published);

        var act = () => _handler.Handle(
            new CancelPromotionCommand(promotion.PromotionId!), CancellationToken.None);

        await act.Should().ThrowAsync<PromotionNotScheduledException>();
        _promotions.Inserted.Should().ContainSingle();
    }

    [Fact]
    public async Task Handle_UnknownPromotion_Throws()
    {
        var act = () => _handler.Handle(
            new CancelPromotionCommand("promo-404"), CancellationToken.None);

        await act.Should().ThrowAsync<PromotionNotScheduledException>();
    }
}
```

Ainda não compila. É essa a ideia: agora o compilador lista o que falta.

## Passo 2: a regra no domínio {#step-2-the-rule-in-the-domain}

Dois arquivos novos em `src/ProductDetails.Domain`. Primeiro o erro, `Exceptions/PromotionNotScheduledException.cs`:

```csharp
namespace ProductDetails.Domain.Exceptions;

public sealed class PromotionNotScheduledException(string promotionId)
    : DomainException($"Promotion {promotionId} has begun, is about to or does not exist, "
        + "so it can't be cancelled.")
{
    public string PromotionId { get; } = promotionId;
}
```

As duas APIs transformam toda `DomainException` numa resposta 400 com a mensagem dela, então não há mais nada a fazer pelo
erro. [Endpoints REST e validação](/pt-BR/concepts/rest-apis) mostra onde isso acontece.

Depois o comando e o seu handler, `Promotions/Commands/CancelPromotionCommand.cs`:

```csharp
using MediatR;
using ProductDetails.Domain.Exceptions;

namespace ProductDetails.Domain.Promotions.Commands;

public sealed record CancelPromotionCommand(string PromotionId) : IRequest;

public sealed class CancelPromotionCommandHandler(
    IPromotionRepository promotionRepository,
    TimeProvider timeProvider) : IRequestHandler<CancelPromotionCommand>
{
    // The scheduler works on promotions whose start has come. Stay well away from that moment.
    private static readonly TimeSpan SafetyMargin = TimeSpan.FromMinutes(1);

    private readonly IPromotionRepository _promotionRepository = promotionRepository;
    private readonly TimeProvider _timeProvider = timeProvider;

    public async Task Handle(
        CancelPromotionCommand request, CancellationToken cancellationToken)
    {
        // One conditional delete, so nothing can change between a look and the delete.
        var deleted = await _promotionRepository.DeleteScheduledAsync(
            request.PromotionId, _timeProvider.GetUtcNow() + SafetyMargin, cancellationToken);
        if (!deleted)
        {
            throw new PromotionNotScheduledException(request.PromotionId);
        }
    }
}
```

O handler não lê a promoção antes. "Olhar, depois apagar" deixaria um momento entre as duas coisas em que algo poderia
mudar. Em vez disso, a condição viaja junto com a operação de apagar, e o banco de dados confere as duas coisas num
passo só.

## Passo 3: a promessa do repositório {#step-3-the-repository-s-promise}

A interface fica em `src/ProductDetails.Domain/Promotions/IPromotionRepository.cs`. Acrescente um método a ela:

```csharp
/// <summary>Deletes a promotion that starts after the given time and was never published.</summary>
/// <returns>False when there is no such promotion.</returns>
Task<bool> DeleteScheduledAsync(
    string promotionId, DateTimeOffset startsAfterUtc, CancellationToken cancellationToken);
```

"Nunca publicada" parece bastar. Por que também a hora do começo? Pense na sexta às nove:

```mermaid
sequenceDiagram
  participant W as Promotion worker
  participant M as MongoDB
  participant A as Promotion API
  W->>M: quais promoções estão na hora?
  M-->>W: as cordas
  A->>M: apague, se não foi publicada
  M-->>A: apagada
  Note over W: publica as cordas
  W->>M: marque
  M-->>W: nada mudou
```

O worker publica uma promoção primeiro e a marca depois. Enquanto ele publica as cordas, o registro ainda não mostra
isso. Então a operação de apagar dá certo, e a oferta começa do mesmo jeito. Nenhuma promoção está mais guardada para
ela, e nada nunca vai encerrá-la.

## Passo 4: o scheduler fica como está {#step-4-the-scheduler-stays-as-it-is}

Para apagar com segurança, é preciso uma linha que o worker nunca cruze, e ela já existe. O `PromotionScheduler` só
publica promoções cujo começo já chegou. Se o cancelamento fica do outro lado dessa linha, os dois nunca mexem na mesma
promoção:

| Tempo até o começo | Cancelar | Promotion worker |
|---|---|---|
| Mais de um minuto | Apaga a promoção | Não mexe nela |
| Um minuto ou menos | Responde 400 | Não mexe nela |
| Nenhum, o começo chegou | Responde 400 | Publica a promoção |

O minuto do meio existe porque a API e o worker são dois programas. Uma requisição leva um instante para chegar ao banco
de dados, e dois computadores nunca mostram exatamente a mesma hora. Se o relógio do worker estivesse mais de um minuto
adiantado, ele poderia publicar uma promoção que a API ainda considera planejada. Depois que essa promoção é marcada, a
condição "nunca publicada" a protege.

A regra tem um pequeno custo. No último minuto, e até o preço novo estar no produto, Mia não consegue nem cancelar nem
encerrar a oferta. Pouco depois, o **Stop** funciona.

::: details Por que não deixar o worker olhar de novo antes de publicar?
Isso deixaria o momento perigoso mais curto, sem eliminá-lo. Mia ainda poderia cancelar entre a segunda olhada e a
mensagem.

Marcar primeiro e publicar depois eliminaria esse momento, se a marca também conferisse que a promoção ainda existe. Mas
traria de volta um problema pior. Com o RabbitMQ fora do ar, a promoção ficaria marcada e nunca seria anunciada, e
nenhuma passada seguinte tentaria de novo. É por isso que o [Promotion worker](/pt-BR/services/promotion-worker) publica
primeiro. Uma funcionalidade nova não deve abrir mão do que uma antiga protege.
:::

## Passo 5: ensine o fake {#step-5-teach-the-fake}

Os testes usam `FakePromotionRepository`, em `Fakes.cs`, que precisa cumprir a mesma promessa que o repositório de
verdade:

```csharp
public Task<bool> DeleteScheduledAsync(
    string promotionId, DateTimeOffset startsAfterUtc, CancellationToken cancellationToken)
    => Task.FromResult(_rows.RemoveAll(r => r.Promotion.PromotionId == promotionId
        && !r.Published
        && r.Promotion.StartDateUtc > startsAfterUtc) == 1);
```

Não dá para testar uma disputa torcendo por um momento ruim. Aqui nem é preciso. A regra é sobre uma hora, e o teste
acerta o relógio: uma promoção que está na hora, uma que começa em exatamente um minuto e uma que foi publicada cedo
demais.

Os testes do domínio já podem rodar:

```sh
dotnet test tests/ProductDetails.Domain.Tests
```

## Passo 6: o repositório de verdade {#step-6-the-real-repository}

Em `src/ProductDetails.Infrastructure/Data/Promotions/PromotionRepository.cs`, acrescente `using MongoDB.Driver;` no
começo e este método:

```csharp
public async Task<bool> DeleteScheduledAsync(
    string promotionId, DateTimeOffset startsAfterUtc, CancellationToken cancellationToken)
{
    var result = await Db.Collection<PromotionEntity>().DeleteOneAsync(
        p => p.ID == promotionId
            && p.PublishedDateUtc == null
            && p.StartDateUtc > startsAfterUtc,
        cancellationToken);

    return result.DeletedCount == 1;
}
```

::: details Por que não DB.DeleteAsync, do MongoDB.Entities?
O projeto usa o [MongoDB.Entities](https://mongodb-entities.com/) para todo o resto, e ele tem um `DeleteAsync` que
recebe uma condição. Mas esse método trabalha em dois passos. Primeiro procura os IDs que combinam, e depois apaga esses
IDs. Entre os dois, a promoção poderia mudar, e seria apagada do mesmo jeito.

`Collection<T>()` dá a coleção do driver do próprio MongoDB. O `DeleteOneAsync` dela envia a condição junto com a
operação de apagar, e o MongoDB aplica as duas coisas ao documento
[num passo só](https://www.mongodb.com/docs/manual/core/write-operations-atomicity/). Um método que parece igual pode
se comportar de outro jeito quando dois programas disputam, então confira antes de confiar nele.
:::

## Passo 7: o endpoint {#step-7-the-endpoint}

Neste projeto cada endpoint tem a sua própria pasta. Crie `src/ProductDetails.Promotion.Api/Promotions/Cancel/` com quatro
arquivos, no modelo da pasta `Stop`, que fica ao lado.

`Request.cs`:

```csharp
namespace ProductDetails.Promotion.Api.Promotions.Cancel;

public record Request(string PromotionId);
```

`Validator.cs`:

```csharp
using FastEndpoints;
using FluentValidation;

namespace ProductDetails.Promotion.Api.Promotions.Cancel;

public class Validator : Validator<Request>
{
    public Validator()
    {
        // The ID MongoDB.Entities gives a promotion has 24 characters.
        RuleFor(x => x.PromotionId)
            .NotEmpty()
            .Length(24);
    }
}
```

`Endpoint.cs`:

```csharp
using FastEndpoints;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using ProductDetails.Domain.Promotions.Commands;
using ProductDetails.Infrastructure.Auth;

namespace ProductDetails.Promotion.Api.Promotions.Cancel;

public class Endpoint(IMediator mediator) : Endpoint<Request, Results<Ok, ProblemDetails>>
{
    private readonly IMediator _mediator = mediator;

    public override void Configure()
    {
        Post("/promotions/cancel");
        Policies(AuthConstants.AdminPolicy);
    }

    public override async Task HandleAsync(Request request, CancellationToken cancellationToken)
    {
        await _mediator.Send(new CancelPromotionCommand(request.PromotionId), cancellationToken);

        await Send.ResultAsync(TypedResults.Ok());
    }
}
```

`Summary.cs`, para a página do Swagger:

```csharp
using FastEndpoints;

namespace ProductDetails.Promotion.Api.Promotions.Cancel;

public class Summary : Summary<Endpoint>
{
    public Summary()
    {
        Summary = "Cancels a scheduled promotion";
        Description = "Deletes a promotion whose start is more than a minute away.";
        ExampleRequest = new Request("6750a1b2c3d4e5f607182930");
    }
}
```

Nada precisa ser registrado. O [FastEndpoints](https://fast-endpoints.com/) acha o endpoint e o validador quando o programa
inicia, e o MediatR acha o handler. Não esqueça a linha `Policies`. Sem ela o FastEndpoints ainda pediria um login, mas não
os direitos de admin.

## Experimente {#try-it}

Nenhum teste cobre o endpoint em si, então rode o projeto com o [Aspire](/pt-BR/run/aspire) e experimente. A área Admin
sempre começa uma oferta na hora, então planeje uma com o PowerShell:

```powershell
$body = @{ password = '<your admin password>' } | ConvertTo-Json
$login = Invoke-RestMethod -Method Post http://localhost:5076/auth/login `
    -ContentType application/json -Body $body
$auth = @{ Authorization = "Bearer $($login.token)" }

$plan = @{
    stockcode = 'MG-002'
    promotionalPrice = 9
    startDateUtc = [DateTimeOffset]::UtcNow.AddDays(1).ToString('o')
    endDateUtc = [DateTimeOffset]::UtcNow.AddDays(2).ToString('o')
} | ConvertTo-Json
Invoke-RestMethod -Method Post http://localhost:5110/promotions `
    -ContentType application/json -Headers $auth -Body $plan
```

Você precisa do ID da promoção, e a API não o devolve. Envie o último comando de novo: a resposta é um 400 cuja mensagem diz
qual promoção está no caminho. Ou procure na coleção `Promotions`, como mostra [Olhe por dentro](/pt-BR/run/look-inside).
Depois cancele:

```powershell
Invoke-RestMethod -Method Post http://localhost:5110/promotions/cancel `
    -ContentType application/json -Headers $auth -Body '{ "promotionId": "<the ID>" }'
```

Confira três coisas. A promoção sumiu da coleção. O mesmo comando pela segunda vez responde 400. E a promoção pode ser
planejada de novo.

## Vá além {#take-it-further}

- **Uma lista de promoções planejadas.** Sem ela, ninguém consegue cancelar sem saber o ID. Acrescente um
  `GET /promotions`, ou devolva o ID no endpoint que cria uma promoção.
- **Um botão Cancel.** `adminApi.js` precisa de um `cancelPromotion` ao lado de `stopPromotion`, e `PromotionsAdmin.jsx` de
  uma tabela de promoções planejadas.
- **As páginas deste site.** [Promotion API](/pt-BR/services/promotion-api),
  [Endpoints REST](/pt-BR/reference/rest-endpoints) e a lista de limitações do README não estariam mais certas.

Termine com [Rode as verificações](/pt-BR/contributing/checks).

<div class="deeper">

**Para ir mais fundo:** duas cópias do Promotion worker precisariam de uma mudança com condição parecida com a do passo
6, como explica [Mais de uma instância](/pt-BR/beyond/scaling). [Comandos e handlers](/pt-BR/concepts/commands) cobre o
padrão do passo 2.

</div>
