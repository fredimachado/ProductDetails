# Acrescente uma mensagem e um consumidor

::: tip Em resumo
Mia gostaria de saber quanto custavam as cordas no mês passado. Esta página acrescenta um histórico de preços: o Product
worker publica uma mensagem cada vez que uma oferta muda um preço, e um terceiro worker, novo, anota. Você vai acrescentar
uma mensagem, quem a publica, quem a consome, uma coleção e um programa, começando pelos testes. É um exercício: este
código **não está no repositório**.
:::

## Uma terceira pessoa que escuta {#a-third-person-who-listens}

Quando Mia grita "cordas, nove dólares!", um ajudante troca a etiqueta e outro cola o adesivo. Agora uma terceira pessoa
fica num canto com um caderno e anota toda mudança de preço. Nenhum dos outros dois precisa fazer nada diferente. Eles nem
precisam saber do caderno.

Essa é a promessa de publicar uma mensagem em vez de chamar um programa. Este exercício testa até onde a promessa vale.

## O que construir {#what-to-build}

Por que não deixar o worker novo escutar as mensagens que já existem? Porque nenhuma delas diz o que o caderno precisa:

| Mensagem | O que falta |
|---|---|
| `ProductPromotionMessage` | Ela diz que uma oferta **deve** começar. O Product worker ainda pode recusá-la. |
| `ProductPromotionExpiredMessage` | Ela não tem preço nenhum. |
| `ProductChangedMessage` | Ela só diz qual produto mudou. |

Um registro de fatos deve vir do programa que os tornou verdade. Então o Product worker vai publicar uma mensagem nova
depois de salvar um preço:

```mermaid
flowchart TB
  P["Product worker"] -- "ProductPriceChangedMessage" --> X["Exchange product"]
  P -- "ProductChangedMessage" --> X
  X --> Q1["Fila da Product API"]
  X --> Q2["Fila do worker novo"]
  Q2 --> H["Worker do histórico de preços"]
  H --> M[("PriceHistory")]
```

O trabalho tem três partes: o Product worker fica sabendo o que mudou (passos 1 a 3), ele conta (passo 4), e alguém escuta
(passos 5 a 7).

## Passo 1: escreva o teste {#step-1-write-the-test}

Hoje os dois handlers que mudam um preço não devolvem nada. Eles devem devolver o que mudaram. Crie
`tests/ProductDetails.Domain.Tests/Products/PromotionPriceCommandHandlerTests.cs`:

```csharp
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using ProductDetails.Domain.PriceHistory;
using ProductDetails.Domain.Products;
using ProductDetails.Domain.Products.Commands;
using ProductDetails.Domain.Tests.Promotions;

namespace ProductDetails.Domain.Tests.Products;

public class PromotionPriceCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeProductRepository _products = new();
    private readonly AddPromotionPriceCommandHandler _add;
    private readonly ExpirePromotionPriceCommandHandler _expire;

    public PromotionPriceCommandHandlerTests()
    {
        var clock = new FakeTimeProvider(Now);
        _products.Add(new Product("MG-001", "name", "description", "image", price: 100m));
        _add = new AddPromotionPriceCommandHandler(_products, clock);
        _expire = new ExpirePromotionPriceCommandHandler(
            _products, clock, NullLogger<ExpirePromotionPriceCommandHandler>.Instance);
    }

    [Fact]
    public async Task SaleStartsAndEnds_EachReturnsThePriceChange()
    {
        var start = await _add.Handle(
            new AddPromotionPriceCommand("promo-1", "MG-001", 100m, 80m), CancellationToken.None);
        var end = await _expire.Handle(
            new ExpirePromotionPriceCommand("promo-1", "MG-001"), CancellationToken.None);

        start.Should().Be(new PriceChange("MG-001", "promo-1", 100m, 80m, Now));
        end.Should().Be(new PriceChange("MG-001", "promo-1", 80m, 100m, Now));
    }

    [Fact]
    public async Task ExpiryOfAnotherPromotion_ReturnsNoPriceChange()
    {
        await _add.Handle(
            new AddPromotionPriceCommand("promo-2", "MG-001", 100m, 80m), CancellationToken.None);

        var change = await _expire.Handle(
            new ExpirePromotionPriceCommand("promo-1", "MG-001"), CancellationToken.None);

        change.Should().BeNull();
    }
}
```

O segundo teste é o caso para guardar na memória. Quando o fim de uma promoção antiga chega enquanto outra oferta está
valendo, o handler não mexe no preço. Aí não há nada para anotar.

Os fakes dos produtos e do relógio já existem, em `Promotions/Fakes.cs`. Os handlers são `internal`, e o projeto Domain
deixa o seu projeto de teste vê-los.

## Passo 2: uma mudança de preço {#step-2-a-price-change}

Três arquivos novos numa pasta nova, `src/ProductDetails.Domain/PriceHistory`. `PriceChange.cs` é o fato em si:

```csharp
namespace ProductDetails.Domain.PriceHistory;

public sealed record PriceChange(
    string Stockcode,
    string PromotionId,
    decimal OldPrice,
    decimal NewPrice,
    DateTimeOffset ChangedAtUtc);
```

`IPriceHistoryRepository.cs` diz que ele pode ser guardado, e não onde:

```csharp
namespace ProductDetails.Domain.PriceHistory;

public interface IPriceHistoryRepository
{
    Task AddAsync(PriceChange change, CancellationToken cancellationToken);
}
```

`Commands/RecordPriceChangeCommand.cs` é o que o worker novo vai enviar:

```csharp
using MediatR;

namespace ProductDetails.Domain.PriceHistory.Commands;

public sealed record RecordPriceChangeCommand(PriceChange Change) : IRequest;

internal sealed class RecordPriceChangeCommandHandler(IPriceHistoryRepository priceHistory)
    : IRequestHandler<RecordPriceChangeCommand>
{
    private readonly IPriceHistoryRepository _priceHistory = priceHistory;

    public Task Handle(RecordPriceChangeCommand request, CancellationToken cancellationToken)
        => _priceHistory.AddAsync(request.Change, cancellationToken);
}
```

## Passo 3: os handlers o devolvem {#step-3-the-handlers-return-it}

Em `src/ProductDetails.Domain/Products/Commands`, mude os dois comandos. Este é o `AddPromotionPriceCommand.cs` inteiro:

```csharp
using MediatR;
using ProductDetails.Domain.Exceptions;
using ProductDetails.Domain.PriceHistory;

namespace ProductDetails.Domain.Products.Commands;

public sealed record AddPromotionPriceCommand(
    string PromotionId, string Stockcode, decimal Price, decimal PromotionalPrice)
    : IRequest<PriceChange>;

internal sealed class AddPromotionPriceCommandHandler(
    IProductRepository productRepository, TimeProvider timeProvider)
    : IRequestHandler<AddPromotionPriceCommand, PriceChange>
{
    private readonly IProductRepository _productRepository = productRepository;

    public async Task<PriceChange> Handle(
        AddPromotionPriceCommand request, CancellationToken cancellationToken)
    {
        var product = await _productRepository.GetByStockcodeAsync(request.Stockcode, cancellationToken)
            ?? throw new ProductNotFoundException(request.Stockcode);

        var oldPrice = product.Price;
        product.SetPromotionalPrice(request.PromotionalPrice, request.PromotionId);

        await _productRepository.UpdateAsync(product, cancellationToken);

        return new PriceChange(
            product.Stockcode,
            request.PromotionId,
            oldPrice,
            product.Price,
            timeProvider.GetUtcNow());
    }
}
```

`ExpirePromotionPriceCommand.cs` muda do mesmo jeito. O resultado dele tem um ponto de interrogação, porque pode não haver
nenhum:

```csharp
using MediatR;
using Microsoft.Extensions.Logging;
using ProductDetails.Domain.Exceptions;
using ProductDetails.Domain.PriceHistory;

namespace ProductDetails.Domain.Products.Commands;

public sealed record ExpirePromotionPriceCommand(string PromotionId, string Stockcode)
    : IRequest<PriceChange?>;

internal sealed class ExpirePromotionPriceCommandHandler(
    IProductRepository productRepository,
    TimeProvider timeProvider,
    ILogger<ExpirePromotionPriceCommandHandler> logger)
    : IRequestHandler<ExpirePromotionPriceCommand, PriceChange?>
{
    private readonly IProductRepository _productRepository = productRepository;

    public async Task<PriceChange?> Handle(
        ExpirePromotionPriceCommand request, CancellationToken cancellationToken)
    {
        var product = await _productRepository.GetByStockcodeAsync(request.Stockcode, cancellationToken)
            ?? throw new ProductNotFoundException(request.Stockcode);

        var oldPrice = product.Price;
        if (!product.DisablePromotionalPrice(request.PromotionId))
        {
            // ... the same log message as before ...
            return null;
        }

        await _productRepository.UpdateAsync(product, cancellationToken);

        return new PriceChange(
            product.Stockcode,
            request.PromotionId,
            oldPrice,
            product.Price,
            timeProvider.GetUtcNow());
    }
}
```

Agora `dotnet test tests/ProductDetails.Domain.Tests` deve passar.

::: details Por que o próprio handler não publica a mensagem?
Seria natural dar um `IBusPublisher` ao handler. Aqui isso quebra as duas APIs.

`AddMediatR` registra todos os handlers do projeto Domain, seja qual for o programa que o chama. As duas APIs também
registram os handlers de preço, embora nunca os usem, e elas não têm `IBusPublisher`. No ambiente Development, o .NET
[confere ao iniciar](https://learn.microsoft.com/dotnet/core/extensions/generic-host#host-builder-settings) se toda classe
registrada pode ser construída, então as APIs parariam com um erro antes da primeira requisição.

`TimeProvider` é seguro, porque todos esses programas já o têm. Lembre dessa armadilha também no passo 5.
:::

## Passo 4: publique a mensagem {#step-4-publish-the-message}

A mensagem fica ao lado das outras três, em `src/ProductDetails.Domain/Messages/ProductPriceChangedMessage.cs`:

```csharp
using ProductDetails.Domain.Messaging;

namespace ProductDetails.Domain.Messages;

[Message("product")]
public sealed record ProductPriceChangedMessage(
    string Stockcode,
    string PromotionId,
    decimal OldPrice,
    decimal NewPrice,
    DateTimeOffset ChangedAtUtc) : IBusMessage;
```

Ela é igualzinha a `PriceChange`. São dois tipos de propósito. Um pertence ao domínio e pode mudar com ele. O outro é uma
promessa a todo programa que escuta.

Em `src/ProductDetails.Worker/Program.cs`, acrescente `using ProductDetails.Domain.PriceHistory;` e mude as duas
inscrições:

```csharp
host.UseMessageSubscriber()
   .Subscribe<ProductPromotionMessage>(async (services, message) =>
   {
       var mediator = services.GetRequiredService<IMediator>();
       var change = await mediator.Send(new AddPromotionPriceCommand(
           message.PromotionId,
           message.Stockcode,
           message.Price,
           message.PromotionalPrice));
       var publisher = services.GetRequiredService<IBusPublisher>();
       await publisher.Publish(new ProductChangedMessage(message.Stockcode));
       await publisher.Publish(PriceChanged(change));
   })
   .Subscribe<ProductPromotionExpiredMessage>(async (services, message) =>
   {
       var mediator = services.GetRequiredService<IMediator>();
       var change = await mediator.Send(
           new ExpirePromotionPriceCommand(message.PromotionId, message.Stockcode));
       var publisher = services.GetRequiredService<IBusPublisher>();
       await publisher.Publish(new ProductChangedMessage(message.Stockcode));
       if (change is not null)
       {
           await publisher.Publish(PriceChanged(change));
       }
   });

host.Run();

static ProductPriceChangedMessage PriceChanged(PriceChange change) => new(
    change.Stockcode,
    change.PromotionId,
    change.OldPrice,
    change.NewPrice,
    change.ChangedAtUtc);
```

`ProductChangedMessage` continua indo primeiro. Se a segunda publicação falha, a vitrine já foi avisada, e só o caderno
perde uma linha.

::: warning A exchange é definida em dois lugares
Um consumidor pega a exchange do atributo `[Message]`. Quem publica, não. Ele sempre usa `RabbitMq:ExchangeName` das
configurações do seu próprio programa. No Product worker esse valor é `product`, igual ao do atributo, então funciona. Se
fosse publicada pelo Promotion worker, cuja configuração é `promotion`, a mensagem iria para a exchange errada, e ninguém
notaria até ver que o caderno continua vazio.
:::

## Passo 5: um lugar para guardar {#step-5-a-place-to-keep-it}

Dois arquivos numa pasta nova, `src/ProductDetails.Infrastructure/Data/PriceHistory`. Primeiro `PriceHistoryEntity.cs`, o
formato de um registro guardado:

```csharp
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Entities;

namespace ProductDetails.Infrastructure.Data.PriceHistory;

[Collection("PriceHistory")]
internal class PriceHistoryEntity(
    string stockcode,
    string promotionId,
    decimal oldPrice,
    decimal newPrice,
    DateTimeOffset changedAtUtc) : Entity
{
    public string Stockcode { get; init; } = stockcode;
    public string PromotionId { get; init; } = promotionId;
    public decimal OldPrice { get; init; } = oldPrice;
    public decimal NewPrice { get; init; } = newPrice;
    [BsonRepresentation(MongoDB.Bson.BsonType.DateTime)]
    public DateTimeOffset ChangedAtUtc { get; init; } = changedAtUtc;
}
```

Depois `PriceHistoryRepository.cs`:

```csharp
using MongoDB.Entities;
using ProductDetails.Domain.PriceHistory;

namespace ProductDetails.Infrastructure.Data.PriceHistory;

internal class PriceHistoryRepository : IPriceHistoryRepository
{
    // Resolved per call, like the other repositories: DB.Default is set when the host starts.
    private static DB Db => DB.Default;

    public async Task AddAsync(PriceChange change, CancellationToken cancellationToken)
    {
        var entity = new PriceHistoryEntity(
            change.Stockcode,
            change.PromotionId,
            change.OldPrice,
            change.NewPrice,
            change.ChangedAtUtc);

        await Db.InsertAsync(entity, cancellation: cancellationToken);
    }
}
```

Registre-o em `AddRepositories`, em `src/ProductDetails.Infrastructure/ServiceCollectionExtensions.cs`:

```csharp
services.AddSingleton<IPriceHistoryRepository, PriceHistoryRepository>();
```

O arquivo também precisa de `using ProductDetails.Domain.PriceHistory;` e de
`using ProductDetails.Infrastructure.Data.PriceHistory;`. A linha tem de estar em `AddRepositories`, que todo programa com
`AddMediatR` chama, e não só no worker novo. É a armadilha do passo 3 de novo: o handler novo agora é registrado em todos
os lugares.

Por último uma migração, `src/ProductDetails.DbMigration/Migrations/_005_initialize_pricehistory.cs`. Desta vez o índice
**não** é único, porque um produto vai ter muitos registros:

```csharp
using ProductDetails.Infrastructure.Data.PriceHistory;

namespace ProductDetails.DbMigration.Migrations;

public class _005_initialize_pricehistory : IMigration
{
    public async Task UpgradeAsync()
    {
        await DB.Default.CreateCollectionAsync<PriceHistoryEntity>(options => { });

        await DB.Default.Index<PriceHistoryEntity>()
            .Key(p => p.Stockcode, KeyType.Ascending)
            .CreateAsync();
    }
}
```

## Passo 6: o terceiro worker {#step-6-the-third-worker}

Copie a pasta `src/ProductDetails.Tagging.Worker` para `src/ProductDetails.PriceHistory.Worker`, sem as pastas `bin` e
`obj` dela. Depois:

1. Renomeie o arquivo do projeto para `ProductDetails.PriceHistory.Worker.csproj` e dê a ele um `UserSecretsId` novo.
2. Em `Properties/launchSettings.json`, mude o nome do perfil para `ProductDetails.PriceHistory.Worker`.
3. Troque `appsettings.json` e `Program.cs` pelos dois arquivos abaixo.

`appsettings.json` precisa de um prefixo de fila próprio. Com o prefixo do Tagging worker, os dois montariam os nomes das
filas a partir da mesma palavra, e seria difícil dizer qual é de quem:

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.Hosting.Lifetime": "Information"
    }
  },
  "RabbitMq": {
    "queuePrefix": "pricehistory-worker"
  }
}
```

Este worker não publica nada, então não tem `ExchangeName`. As strings de conexão vêm do AppHost. `Program.cs`:

```csharp
using ProductDetails.Domain.Messages;
using ProductDetails.Domain.PriceHistory;
using ProductDetails.Domain.PriceHistory.Commands;
using ProductDetails.Infrastructure;

var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddInfrastructure(builder.Configuration)
                .AddRepositories()
                .AddMediatR<RecordPriceChangeCommand>();

builder.AddRabbitMQClient("rabbitmq");

builder.Services.AddRabbitMqConsumerService(builder.Configuration);

var host = builder.Build();

host.UseMessageSubscriber()
   .SubscribeAndSend<ProductPriceChangedMessage>(message =>
       new RecordPriceChangeCommand(new PriceChange(
           message.Stockcode,
           message.PromotionId,
           message.OldPrice,
           message.NewPrice,
           message.ChangedAtUtc)));

host.Run();
```

`SubscribeAndSend` é a forma curta de "transforme a mensagem num comando e envie". Ele sempre esteve no
[código de mensageria](/pt-BR/services/messaging-library), e nenhum programa o usa ainda.

## Passo 7: inicie-o com os outros {#step-7-start-it-with-the-others}

Acrescente o projeto a `ProductDetails.slnx`, para que `dotnet build` o encontre:

```text
<Folder Name="/src/PriceHistory/">
  <Project Path="src/ProductDetails.PriceHistory.Worker/ProductDetails.PriceHistory.Worker.csproj" />
</Folder>
```

E a `src/ProductDetails.AppHost/Program.cs`, ao lado dos outros workers:

```csharp
builder.AddDotnetProject("productdetails-pricehistory-worker",
        "../ProductDetails.PriceHistory.Worker/ProductDetails.PriceHistory.Worker.csproj")
    .WithReferenceWait(mongoDb)
    .WaitForCompletion(dbMigration)
    .WithReferenceWait(rabbitMq);
```

## Experimente {#try-it}

Inicie tudo com o [Aspire](/pt-BR/run/aspire) e ponha um produto em oferta na área Admin. Depois olhe em três lugares:

- **O RabbitMQ** tem uma fila nova, `pricehistory-worker/product.product_price_changed_message`, ligada à exchange
  `product`. [Olhe por dentro](/pt-BR/run/look-inside) mostra como chegar lá.
- **O MongoDB** tem uma coleção `PriceHistory` com um registro do começo da oferta. Encerre a oferta, e depois da
  próxima passada do Promotion worker há um segundo registro, com os preços invertidos.
- **O painel do Aspire** mostra o worker novo com os seus logs.

## A promessa valeu? {#did-the-promise-hold}

Em parte. O Tagging worker, a Product API e a aplicação web não mudaram. O Product worker mudou, porque o fato de que
precisávamos nunca tinha sido publicado. Acrescentar quem escuta só sai de graça quando a mensagem já diz o bastante. Ao
desenhar uma mensagem, pense no que um ouvinte desconhecido perguntaria.

Conheça os limites do que você construiu:

- **O caderno tem buracos.** A fila nova dura tão pouco quanto as outras. Um preço que muda enquanto o worker novo está
  parado não é registrado. Para um histórico isso é pior do que para um adesivo, então
  [filas duráveis](/pt-BR/beyond/durable-messaging) importam mais aqui.
- **Uma repetição seria gravada duas vezes.** Hoje quase não há uma. Quando uma mensagem de promoção chega duas vezes, o
  Product worker recusa a segunda, então não conta uma segunda mudança de preço. Com filas duráveis, o RabbitMQ pode
  entregar a mesma mensagem de novo, e o registro precisa de uma identidade, como o ID da promoção e o preço novo num
  índice único.
- **Faltam as edições da própria Mia.** `POST /products/update` também muda preços, mas a Product API não publica nada.
  Ela precisaria de `AddRabbitMqPublisher` e de `RabbitMq:ExchangeName` com o valor `product`.

Termine com [Rode as verificações](/pt-BR/contributing/checks). [Mensagens](/pt-BR/reference/messages) e
[Modelo de dados](/pt-BR/reference/data-model) também precisariam de uma entrada nova.

<div class="deeper">

**Para ir mais fundo:** [Um evento, vários consumidores](/pt-BR/concepts/fan-out) explica a ideia por trás deste exercício,
e [Mensageria com RabbitMQ](/pt-BR/concepts/messaging) como são formados os nomes das filas e das routing keys.

</div>
