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
pegando os adesivos. Aí Mia não pode tirá-lo sem dizer nada. Ou o bilhete some antes de o ajudante ler, ou a oferta começou
e precisa ser encerrada do jeito normal. Nada entre as duas coisas é permitido.

## O que construir {#what-to-build}

- **A requisição** é `POST /promotions/cancel` com o ID da promoção, só para admins.
- **Funciona** enquanto o Promotion worker não publicou a promoção.
- **Responde 400** se a promoção já foi publicada ou não existe.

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
| Testes | `Fakes.cs`, `PromotionSchedulerTests.cs` | editar |
| Domain | `PromotionNotScheduledException.cs`, `CancelPromotionCommand.cs` | novos |
| Domain | `IProductRepository.cs`, `PromotionScheduler.cs` | editar |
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
        _handler = new CancelPromotionCommandHandler(_promotions);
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

    [Fact]
    public async Task Handle_PromotionAlreadyPublished_ThrowsAndKeepsIt()
    {
        var running = _promotions.Add(
            new Promotion("MG-001", 80m, Now.AddDays(-1), Now.AddDays(1)), published: true);

        var act = () => _handler.Handle(
            new CancelPromotionCommand(running.PromotionId!), CancellationToken.None);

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
    : DomainException($"Promotion {promotionId} is not waiting to start, so it can't be cancelled.")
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

public sealed class CancelPromotionCommandHandler(IPromotionRepository promotionRepository)
    : IRequestHandler<CancelPromotionCommand>
{
    private readonly IPromotionRepository _promotionRepository = promotionRepository;

    public async Task Handle(
        CancelPromotionCommand request, CancellationToken cancellationToken)
    {
        // One conditional delete, so a promotion the scheduler has just published stays.
        var deleted = await _promotionRepository.DeleteScheduledAsync(
            request.PromotionId, cancellationToken);
        if (!deleted)
        {
            throw new PromotionNotScheduledException(request.PromotionId);
        }
    }
}
```

O handler não lê a promoção antes. "Olhar, depois apagar" deixaria um momento entre as duas coisas em que o worker
poderia publicá-la. Em vez disso, a condição viaja junto com a operação de apagar, e o banco de dados confere as duas
coisas num passo só.

## Passo 3: a promessa do repositório {#step-3-the-repository-s-promise}

`IPromotionRepository` fica em `src/ProductDetails.Domain/Promotions/IProductRepository.cs`. O nome do arquivo é um deslize
no repositório, e a interface dentro dele é a certa. Troque a linha com `SetPublishedDateAsync` por estes dois métodos:

```csharp
/// <summary>Marks a promotion as published.</summary>
/// <returns>False when it was already marked or no longer exists.</returns>
Task<bool> SetPublishedDateAsync(string promotionId, CancellationToken cancellationToken);

/// <summary>Deletes a promotion that was never published.</summary>
/// <returns>False when there is no such promotion or it was published.</returns>
Task<bool> DeleteScheduledAsync(string promotionId, CancellationToken cancellationToken);
```

Por que mudar o primeiro? Pense na sexta às nove. O worker lê as promoções que estão na hora, e as cordas estão entre elas.
Então Mia cancela, e a promoção é apagada. Então o worker a marca como publicada, o que não muda nada, porque ela não existe
mais, e **publica mesmo assim**. A oferta começa, nenhuma promoção está guardada para ela, e nada nunca vai encerrá-la.

Então o worker precisa saber se a sua marca deu certo. Com as duas condições no lugar, apagar e marcar se excluem. O MongoDB
faz uma delas primeiro, e a outra não encontra nada.

```mermaid
sequenceDiagram
  participant W as Promotion worker
  participant M as MongoDB
  participant A as Promotion API
  W->>M: quais promoções estão na hora?
  M-->>W: as cordas
  A->>M: apague, se não foi publicada
  M-->>A: apagada
  W->>M: marque, se não foi publicada
  M-->>W: nada mudou
  Note over W: pula essa promoção
```

## Passo 4: o scheduler pergunta antes de publicar {#step-4-the-scheduler-asks-before-it-publishes}

Em `src/ProductDetails.Domain/Promotions/PromotionScheduler.cs`, troque as três instruções no fim de
`PublishStartedPromotions` por estas:

```csharp
var marked = await promotionRepository.SetPublishedDateAsync(
    promotion.PromotionId!, cancellationToken);
if (!marked)
{
    logger.LogInformation("Promotion {PromotionId} was cancelled or already published.",
        promotion.PromotionId);
    continue;
}

logger.LogInformation("Publishing promotion: {@Promotion}", promotion);

await publisher.Publish(new ProductPromotionMessage(
    promotion.PromotionId!,
    promotion.Stockcode,
    product.Price,
    promotion.PromotionalPrice,
    promotion.EndDateUtc));
```

Esta regra precisa de um teste próprio. Acrescente-o a `PromotionSchedulerTests.cs`:

```csharp
[Fact]
public async Task RunAsync_PromotionCancelledMeanwhile_IsNotPublished()
{
    var promotion = _promotions.Add(
        new Promotion("MG-001", 80m, Now.AddMinutes(-1), Now.AddDays(1)));
    _promotions.CancelledMeanwhile = promotion.PromotionId;

    await _scheduler.RunAsync(Now, CancellationToken.None);

    _publisher.Published.Should().BeEmpty();
}
```

## Passo 5: ensine o fake {#step-5-teach-the-fake}

Os testes usam `FakePromotionRepository`, em `Fakes.cs`, que precisa cumprir as mesmas promessas que o repositório de
verdade. Troque o `SetPublishedDateAsync` dele por isto:

```csharp
// A promotion ID here plays an admin who cancels it while the scheduler works.
public string? CancelledMeanwhile { get; set; }

public Task<bool> SetPublishedDateAsync(
    string promotionId, CancellationToken cancellationToken)
{
    var row = _rows.SingleOrDefault(
        r => r.Promotion.PromotionId == promotionId && !r.Published);
    if (row is null || promotionId == CancelledMeanwhile)
    {
        return Task.FromResult(false);
    }

    row.Published = true;
    return Task.FromResult(true);
}

public Task<bool> DeleteScheduledAsync(
    string promotionId, CancellationToken cancellationToken)
    => Task.FromResult(
        _rows.RemoveAll(r => r.Promotion.PromotionId == promotionId && !r.Published) == 1);
```

Não dá para testar uma disputa torcendo por um momento ruim. A propriedade `CancelledMeanwhile` faz o momento ruim acontecer
sempre.

Os testes do domínio já podem rodar:

```sh
dotnet test tests/ProductDetails.Domain.Tests
```

## Passo 6: o repositório de verdade {#step-6-the-real-repository}

Em `src/ProductDetails.Infrastructure/Data/Promotions/PromotionRepository.cs`, acrescente `using MongoDB.Driver;` no começo
e troque `SetPublishedDateAsync`:

```csharp
public async Task<bool> SetPublishedDateAsync(
    string promotionId, CancellationToken cancellationToken)
{
    var result = await Db.Update<PromotionEntity>()
        .Match(p => p.ID == promotionId && p.PublishedDateUtc == null)
        .Modify(p => p.PublishedDateUtc, DateTimeOffset.UtcNow)
        .ExecuteAsync(cancellationToken);

    return result.ModifiedCount == 1;
}

public async Task<bool> DeleteScheduledAsync(
    string promotionId, CancellationToken cancellationToken)
{
    var result = await Db.Collection<PromotionEntity>().DeleteOneAsync(
        p => p.ID == promotionId && p.PublishedDateUtc == null, cancellationToken);

    return result.DeletedCount == 1;
}
```

::: details Por que não DB.DeleteAsync, do MongoDB.Entities?
O projeto usa o [MongoDB.Entities](https://mongodb-entities.com/) para todo o resto, e ele tem um `DeleteAsync` que recebe
uma condição. Mas esse método trabalha em dois passos. Primeiro procura os IDs que combinam, e depois apaga esses IDs. Entre
os dois, o worker poderia marcar a promoção, e ela seria apagada do mesmo jeito.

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
        Description = "Deletes a promotion that has not been published yet.";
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

**Para ir mais fundo:** a marca com condição do passo 6 também ajuda quando rodam duas cópias do Promotion worker, como
explica [Mais de uma instância](/pt-BR/beyond/scaling). [Comandos e handlers](/pt-BR/concepts/commands) cobre o padrão do
passo 2.

</div>
