# Domain and infrastructure

::: tip In short
The shop's rules live in one project, `ProductDetails.Domain`, that has never heard of MongoDB or RabbitMQ. The code
that talks to those lives in another, `ProductDetails.Infrastructure`. The rules say what they need, and the
infrastructure provides it. This page follows one rule, "a product is on one sale at a time", through every layer.
:::

## The rule and the filing cabinet

The music shop has a rule about sale stickers: never put one on top of another. A cable costs $20.50. The first sticker
says $18.90, and the old price stays readable next to it. Stick a second one over both, and nobody knows what the cable
normally costs. When the sale ends, there is no price to go back to.

Now think about where the shop keeps its prices. It could be a filing cabinet, a spreadsheet or a database. Whichever it
is, the sticker rule stays the same. If the shop buys a new cabinet, nobody rewrites the rule.

Code can be arranged the same way. The **domain** is the part that would be true in any shop: products, promotions,
tags, and what may happen to them. The **infrastructure** is the part that depends on today's tools: how a product is
saved, how a message is sent.

## Dependencies point inwards

The solution has a project for each, and a set of programs around them:

```mermaid
flowchart TB
  Programs["The programs<br/>APIs, workers, migration job"] --> Infra["ProductDetails.Infrastructure<br/>MongoDB, RabbitMQ, login"]
  Infra --> Domain["ProductDetails.Domain<br/>products, promotions, tags, rules"]
```

An arrow means "refers to". The programs refer to Infrastructure, Infrastructure refers to Domain, and Domain refers to
no other project of the solution. The compiler enforces this. Code in Domain cannot mention a MongoDB class, because
the project that could provide it is not there.

This order has a practical effect. You can read `ProductDetails.Domain` from top to bottom and learn what the shop does
without meeting a query. And a change to the database code cannot break a rule by accident, because the rule is
compiled first and knows nothing about it.

## An interface in the middle

One question remains. To apply a sale, a rule needs the product. How can Domain load a product if it may not know about
the database?

It writes down what it needs as an
[interface](https://learn.microsoft.com/dotnet/csharp/language-reference/keywords/interface), a list of methods without
any code behind them. This one is in Domain:

```csharp
public interface IProductRepository
{
    Task<IEnumerable<Product>> GetAllAsync(CancellationToken cancellationToken);
    // ...
    Task<Product?> GetByStockcodeAsync(string stockcode, CancellationToken cancellationToken);
    Task InsertAsync(Product product, CancellationToken cancellationToken);
    Task UpdateAsync(Product product, CancellationToken cancellationToken);
}
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Products/IProductRepository.cs)

Infrastructure has a class that does the work, `ProductRepository`, with MongoDB queries inside. When a program starts,
it connects the two:

```csharp
public static IServiceCollection AddRepositories(this IServiceCollection services)
{
    services.AddSingleton<IProductRepository, ProductRepository>();
    services.AddSingleton<ITagRepository, TagRepository>();

    services.AddSingleton<IPromotionRepository, PromotionRepository>();

    return services;
}
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/ServiceCollectionExtensions.cs)

From then on, any class that asks for an `IProductRepository` in its constructor receives a `ProductRepository`. That
is [dependency injection](https://learn.microsoft.com/dotnet/core/extensions/dependency-injection/overview). While
the program runs, the rule calls the database code. In the source, the database code depends on the rule's interface.
The arrow in the source points the other way from the call, which is why the idea is called
[dependency inversion](https://learn.microsoft.com/dotnet/architecture/modern-web-apps-azure/architectural-principles#dependency-inversion).

`IBusPublisher`, for sending messages, works the same way. Its interface is in Domain and its RabbitMQ code is in
Infrastructure.

`ProductRepository` is [`internal`](https://learn.microsoft.com/dotnet/csharp/language-reference/keywords/internal),
which means that only its own project can name it. A program cannot create one or call a method that is not on the
interface. The migration job is the one exception. Infrastructure opens its internals to it, because it needs the
stored classes to create indexes.

## One rule, layer by layer

Back to the sticker rule. A product may be on one sale at a time. Here is every place that has something to say about
it, from the outside in:

| Where | What it checks |
|---|---|
| Promotion API, validator | The request makes sense by itself: price above zero, end in the future |
| `CreatePromotionCommandHandler` | No other promotion of the product covers the same time, and it is not on sale now if the promotion starts now |
| `PromotionScheduler` | The product is not on sale at the moment of the announcement, or the promotion waits |
| `Product.SetPromotionalPrice` | The product is not on sale at the moment of the change |
| `ProductRepository` | Nothing. It saves what it gets |

The innermost check is the one that protects the price:

```csharp
internal void SetPromotionalPrice(decimal promotionalPrice, string promotionId)
{
    // Applying a second sale would overwrite WasPrice with the sale price and lose the regular price.
    if (WasPrice is { } wasPrice)
    {
        throw new ProductAlreadyOnSaleException(Stockcode, Price, wasPrice);
    }

    if (promotionalPrice >= Price)
    {
        throw new InvalidPromotionException(promotionId, Price, promotionalPrice);
    }

    WasPrice = Price;
    Price = promotionalPrice;
    PromotionId = promotionId;
}
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Products/Product.cs)

`WasPrice` holds the regular price while a sale runs, and nothing at other times. So "has a was price" is how the code
says "is on sale".

Three checks for one rule may look like two too many. They run at different times. The handler looks when the admin
clicks, so it can answer with a clear message right away. The scheduler looks up to several days later, when the
promotion begins. `SetPromotionalPrice` looks last, in another program, just before the change. Things can change
between those moments, and only the last check is close enough to the write to be trusted.

Even the last one leaves a small gap. The worker loads the product, checks it and saves it in three steps, and another
program can save the same product in between. [Duplicates and conflicts](/beyond/duplicates-and-conflicts) closes it.

### The compiler guards the door

`Price` has a private setter, so no code outside `Product` can assign it. `SetPromotionalPrice` and its opposite,
`DisablePromotionalPrice`, are `internal`. Only code in Domain can call them, and the tests of Domain, which it lets in
by name. In Domain each one has a single caller, a [command handler](/concepts/commands). An endpoint in the Product API
that called `SetPromotionalPrice` would not compile. One side door stays open. The constructor of `Product` accepts a
was price, because the repository needs it to rebuild a product that is on sale.

`Revise` is public. The Product API's update endpoint calls it to change the name, the picture or the regular price,
and it has its own check. While a sale runs, the new regular price must stay above the sale price.

## Where the layers leak

The layers are a guide here, and the code bends them in four places:

- **A rule that lives in the browser.** The Admin form refuses a sale price that is not below the current price. The
  Promotion API does not check that. A request sent straight to the API with a higher price is stored and answered with
  200. Later the scheduler announces it, and both workers refuse it with an `InvalidPromotionException`. The price stays
  correct, thanks to `SetPromotionalPrice`. The sender never hears that the promotion failed. A check in the outer layer
  helps honest users, and only the inner one is a rule.
- **Endpoints that skip the handlers.** Adding and editing a product call the repository straight from the endpoint.
  [Commands and handlers](/concepts/commands) says what that costs.
- **Domain uses a library.** Its commands implement interfaces from [MediatR](https://github.com/jbogard/MediatR), and
  some classes write logs. A stricter design would keep even those out. Few projects find that worth the extra code.
- **Domain refers to all of ASP.NET Core.** The project file names the whole web framework, and the code uses only its
  logging interface from it. The small package `Microsoft.Extensions.Logging.Abstractions` would do, and then the
  compiler would also stop web code from slipping into the rules.

::: details Looking for IPromotionRepository?
It is in `Promotions/IProductRepository.cs`. The file has the name of another interface, which has its own file in
`Products/`. Search for the type name and not for the file.
:::

## What it buys, and what it costs

The clearest reward is in the tests. The rules only know interfaces, so a test can hand them a repository that keeps
products in a dictionary. The tests of the scheduler and of the tag rules run without MongoDB, RabbitMQ or Docker.
[Testing without the outside world](/concepts/testing) shows them.

The cost is translation. A product exists twice, as `Product` in Domain and as `ProductEntity` in Infrastructure, and
the repository copies one into the other in both directions. Add a field to a product, and you change both classes and
every place that copies them. For a program that only stores and shows forms, that is too much ceremony. It pays when
there are rules worth protecting, and a sale that must never lose the regular price is one.

<div class="deeper">

**Go deeper:** [Storing data in MongoDB](/concepts/documents) opens the infrastructure side of a product.
[Project map](/reference/project-map) lists every project and folder, and [Add an endpoint](/contributing/add-an-endpoint)
shows which layer each piece of a new feature goes in.

</div>

## Learn more

- Microsoft, [Common web application architectures](https://learn.microsoft.com/dotnet/architecture/modern-web-apps-azure/common-web-application-architectures)
- Robert C. Martin, [The Clean Architecture](https://blog.cleancoder.com/uncle-bob/2012/08/13/the-clean-architecture.html)
- Alistair Cockburn, [Hexagonal architecture](https://alistair.cockburn.us/hexagonal-architecture/)
