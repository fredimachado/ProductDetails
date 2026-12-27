# Add a message and a consumer

::: tip In short
Mia would like to know what the strings cost last month. This page adds a price history: the Product worker publishes a
message each time a sale changes a price, and a new, third worker writes it down. You will add a message, a publisher, a
consumer, a collection and a program, starting with the tests. It is an exercise: this code is **not in the repository**.
:::

## A third person who listens

When Mia calls "strings, nine dollars!", one helper changes the label and another adds the sticker. Now a third person
sits in the corner with a notebook and writes down every price change. Neither of the other two has to do anything
differently. They don't even need to know about the notebook.

That is the promise of publishing a message instead of calling a program. This exercise tests how far the promise holds.

## What to build

Why not let the new worker listen to the messages that exist? Because none of them says what the notebook needs:

| Message | What is missing |
|---|---|
| `ProductPromotionMessage` | It says that a sale **should** begin. The Product worker may still refuse it. |
| `ProductPromotionExpiredMessage` | It has no prices at all. |
| `ProductChangedMessage` | It says only which product changed. |

A record of facts should come from the program that made them true. So the Product worker will publish a new message
after it has stored a price:

```mermaid
flowchart TB
  P["Product worker"] -- "ProductPriceChangedMessage" --> X["Exchange product"]
  P -- "ProductChangedMessage" --> X
  X --> Q1["Queue of the Product API"]
  X --> Q2["Queue of the new worker"]
  Q2 --> H["Price history worker"]
  H --> M[("PriceHistory")]
```

The work has three parts: the Product worker learns what it changed (steps 1 to 3), it says so (step 4), and somebody
listens (steps 5 to 7).

## Step 1: write the test

The two handlers that change a price return nothing today. They should return what they changed. Create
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

The second test is the case to remember. When the expiry of an old promotion arrives while another sale is running, the
handler leaves the price alone. Then there is nothing to write down.

The fakes for the products and the clock exist already, in `Promotions/Fakes.cs`. The handlers are `internal`, and the
Domain project lets its test project see them.

## Step 2: a price change

Three new files in a new folder, `src/ProductDetails.Domain/PriceHistory`. `PriceChange.cs` is the fact itself:

```csharp
namespace ProductDetails.Domain.PriceHistory;

public sealed record PriceChange(
    string Stockcode,
    string PromotionId,
    decimal OldPrice,
    decimal NewPrice,
    DateTimeOffset ChangedAtUtc);
```

`IPriceHistoryRepository.cs` says that it can be kept, not where:

```csharp
namespace ProductDetails.Domain.PriceHistory;

public interface IPriceHistoryRepository
{
    Task AddAsync(PriceChange change, CancellationToken cancellationToken);
}
```

`Commands/RecordPriceChangeCommand.cs` is what the new worker will send:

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

## Step 3: the handlers return it

In `src/ProductDetails.Domain/Products/Commands`, change both commands. This is all of `AddPromotionPriceCommand.cs`:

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

`ExpirePromotionPriceCommand.cs` changes in the same way. Its result has a question mark, because there may be none:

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

Now `dotnet test tests/ProductDetails.Domain.Tests` should pass.

::: details Why does the handler not publish the message itself?
It would be natural to give the handler an `IBusPublisher`. Here that breaks both APIs.

`AddMediatR` registers every handler in the Domain project, whichever program calls it. The two APIs register the price
handlers too, although they never use them, and they have no `IBusPublisher`. In the Development environment .NET
[checks at startup](https://learn.microsoft.com/dotnet/core/extensions/generic-host#host-builder-settings) that every
registered class can be built, so the APIs would stop with an error before the first request.

`TimeProvider` is safe, because every one of these programs already has it. Remember this trap in step 5 as well.
:::

## Step 4: publish the message

The message goes next to the other three, in `src/ProductDetails.Domain/Messages/ProductPriceChangedMessage.cs`:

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

It looks just like `PriceChange`. They are two types on purpose. One belongs to the domain and may change with it. The
other is a promise to every program that listens.

In `src/ProductDetails.Worker/Program.cs`, add `using ProductDetails.Domain.PriceHistory;` and change the two
subscriptions:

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

`ProductChangedMessage` still goes first. If the second publish fails, the storefront has been told already, and only the
notebook misses a line.

::: warning The exchange is named in two places
A consumer takes the exchange from the `[Message]` attribute. The publisher does not. It always uses
`RabbitMq:ExchangeName` from the settings of its own program. For the Product worker that is `product`, the same as the
attribute, so this works. Published from the Promotion worker, whose setting is `promotion`, the message would go to the
wrong exchange, and nobody would notice until the notebook stayed empty.
:::

## Step 5: a place to keep it

Two files in a new folder, `src/ProductDetails.Infrastructure/Data/PriceHistory`. First `PriceHistoryEntity.cs`, the
shape of a stored record:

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

Then `PriceHistoryRepository.cs`:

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

Register it in `AddRepositories`, in `src/ProductDetails.Infrastructure/ServiceCollectionExtensions.cs`:

```csharp
services.AddSingleton<IPriceHistoryRepository, PriceHistoryRepository>();
```

The file also needs `using ProductDetails.Domain.PriceHistory;` and
`using ProductDetails.Infrastructure.Data.PriceHistory;`. The line has to be in `AddRepositories`, which every program with
`AddMediatR` calls, and not only in the new worker. That is the trap from step 3 again: the new handler is now registered
everywhere.

Last, a migration, `src/ProductDetails.DbMigration/Migrations/_005_initialize_pricehistory.cs`. The index is **not** unique
this time, because a product will have many records:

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

## Step 6: the third worker

Copy the folder `src/ProductDetails.Tagging.Worker` to `src/ProductDetails.PriceHistory.Worker`, without its `bin` and
`obj` folders. Then:

1. Rename the project file to `ProductDetails.PriceHistory.Worker.csproj` and give it a new `UserSecretsId`.
2. In `Properties/launchSettings.json`, change the profile's name to `ProductDetails.PriceHistory.Worker`.
3. Replace `appsettings.json` and `Program.cs` with the two files below.

`appsettings.json` needs a queue prefix of its own. With the Tagging worker's prefix, the two would build their queue
names from the same word, and it would be hard to tell whose is whose:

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

This worker publishes nothing, so it has no `ExchangeName`. The connection strings come from the AppHost. `Program.cs`:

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

`SubscribeAndSend` is the short form for "turn the message into a command and send it". It has been in the
[messaging code](/services/messaging-library) all along, and no program uses it yet.

## Step 7: start it with the others

Add the project to `ProductDetails.slnx`, so that `dotnet build` finds it:

```text
<Folder Name="/src/PriceHistory/">
  <Project Path="src/ProductDetails.PriceHistory.Worker/ProductDetails.PriceHistory.Worker.csproj" />
</Folder>
```

And to `src/ProductDetails.AppHost/Program.cs`, next to the other workers:

```csharp
builder.AddDotnetProject("productdetails-pricehistory-worker",
        "../ProductDetails.PriceHistory.Worker/ProductDetails.PriceHistory.Worker.csproj")
    .WithReferenceWait(mongoDb)
    .WaitForCompletion(dbMigration)
    .WithReferenceWait(rabbitMq);
```

## Try it

Start everything with [Aspire](/run/aspire) and put a product on sale in the Admin area. Then look in three places:

- **RabbitMQ** has a new queue, `pricehistory-worker/product.product_price_changed_message`, bound to the `product`
  exchange. [Look inside](/run/look-inside) shows how to get there.
- **MongoDB** has a `PriceHistory` collection with one record for the start of the sale. Stop the sale, and after the next
  pass of the Promotion worker there is a second one with the prices the other way round.
- **The Aspire dashboard** shows the new worker with its logs.

## Did the promise hold?

Partly. The Tagging worker, the Product API and the web app did not change. The Product worker did, because the fact that
was needed had never been published. Adding a listener is free only when the message already says enough. When you design
a message, think of what an unknown listener would ask.

Know the limits of what you built:

- **The notebook has gaps.** The new queue is as short-lived as the others. A price that changes while the new worker is
  stopped is not recorded. For a history that is worse than for a sticker, so
  [durable queues](/beyond/durable-messaging) matter more here.
- **A repeat would be written twice.** Today there is hardly one. When a promotion message comes twice, the Product
  worker refuses the second one, so it reports no second price change. Once queues are durable, RabbitMQ can deliver the
  same message again, and the record needs an identity, such as promotion ID and new price in a unique index.
- **Mia's own edits are missing.** `POST /products/update` changes prices too, but the Product API has no publisher. It
  would need `AddRabbitMqPublisher` and `RabbitMq:ExchangeName` set to `product`.

Finish with [Run the checks](/contributing/checks). [Messages](/reference/messages) and
[Data model](/reference/data-model) would need a new entry too.

<div class="deeper">

**Go deeper:** [One event, several consumers](/concepts/fan-out) explains the idea behind this exercise, and
[Messaging with RabbitMQ](/concepts/messaging) how the names of queues and routing keys are made.

</div>
