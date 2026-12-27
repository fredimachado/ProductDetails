# Commands and handlers

::: tip In short
A command is a small object that says what should happen. A handler is the one class that makes it happen. An HTTP
request and a message from RabbitMQ both end up as a command here, so the rule for starting a sale is in one place,
whoever asks for it. This page shows a command and its handler, what sits between them, and which code goes around
them.
:::

## A slip of paper in the tray

In the back room of the music shop there is a tray. Someone who wants a price changed writes a slip: "Start the sale on
`MG-001`, $18.90, promotion 7." They put it in the tray and go on with their day.

The slip says what to do. It does not say how, and it does not say who. The person who takes slips of that kind knows
the steps: find the label, check that no sale is running on it, write down the old price, write the new one. If those
steps change next month, the slip stays the same.

The slip is a **command**. The person is its **handler**. In code, a command is a plain object with a name and a few
values, and a handler is a class with one method that receives it.

## A command and its handler

The command that starts a sale is called `AddPromotionPriceCommand`. It is a record with four values: the promotion, the
product code, the regular price and the sale price. Its handler is in the same file, and this is all it does:

```csharp
public async Task Handle(AddPromotionPriceCommand request, CancellationToken cancellationToken)
{
    var product = await _productRepository.GetByStockcodeAsync(request.Stockcode, cancellationToken)
        ?? throw new ProductNotFoundException(request.Stockcode);

    product.SetPromotionalPrice(request.PromotionalPrice, request.PromotionId);

    await _productRepository.UpdateAsync(product, cancellationToken);
}
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Products/Commands/AddPromotionPriceCommand.cs)

Load, change, save. Most handlers in the project have those three steps. The decision itself, whether this sale is
allowed, is one level further in, in `Product.SetPromotionalPrice`. The handler fetches what the rule needs and stores
what the rule decided.

The project has eight commands, and their names read like a list of what the shop can do:

| Command | Sent by |
|---|---|
| `CreatePromotionCommand`, `StopPromotionCommand` | Promotion API |
| `AssignProductTagCommand`, `RemoveProductTagCommand` | Product API |
| `AddPromotionPriceCommand`, `ExpirePromotionPriceCommand` | Product worker |
| `AddPromotionTagsCommand`, `ExpirePromotionTagsCommand` | Tagging worker |

[Folder with the promotion commands](https://github.com/fredimachado/ProductDetails/tree/main/src/ProductDetails.Domain/Promotions/Commands)

## The post office between them

The sender never creates the handler. It gives the command to [MediatR](https://github.com/jbogard/MediatR), a library
that finds the matching handler and calls it. This is the Product worker, after a message about a new sale arrived:

```csharp
var mediator = services.GetRequiredService<IMediator>();
await mediator.Send(new AddPromotionPriceCommand(
    message.PromotionId,
    message.Stockcode,
    message.Price,
    message.PromotionalPrice));
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Worker/Program.cs)

An endpoint of the Promotion API does the same with a `CreatePromotionCommand` built from an HTTP request. The handlers
cannot tell the difference. They know nothing about HTTP or RabbitMQ, which is also why a test can call one directly.

A command and a message look alike, so here is the difference. A message such as `ProductPromotionMessage` states a
fact, "this sale has begun", and any number of programs may listen. A command is an instruction with exactly one
handler. The Product worker is the place where a fact turns into an instruction.

`Send` waits. It is an ordinary method call inside one program, with nothing queued or stored on the way. When it
returns, the handler is done. When the handler throws, the exception comes out of `Send`.

## One place to add something for all

Because every command passes through MediatR, code can be placed around all of them. MediatR calls this a
[pipeline behavior](https://github.com/jbogard/MediatR/wiki/Behaviors). The project has one, which writes to the log:

```csharp
var requestName = request.GetType().Name;

_logger.LogInformation("Started processing {RequestName} request.", requestName);
var response = await next();
_logger.LogInformation("Finished processing {RequestName} command.", requestName);

return response;
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Behaviors/RequestHandlerLoggingBehavior.cs)

`next()` runs the handler. Everything before it happens first, everything after it happens last. No handler has a line
about this, and a new handler gets it for free.

If the handler throws, the second line never appears. So "Started" without "Finished" in the log means that a command
failed. The reason follows in a separate line, written by the code that catches the exception. In a worker that is the
RabbitMQ consumer, and in an API it is the exception handler.

Other systems hang more on this hook: a time measurement, a database transaction, a second try after a failure. None
of that exists here. A command that fails is not tried again.

## Code that goes around the handlers

**Reads.** The [GraphQL](/concepts/graphql) queries go straight to the repositories. A read changes nothing and has no
rule to protect, so a command would only add a file. You will find no "Started processing" line for them either.

**Adding and editing a product.** These two change data, and still they skip MediatR. Their endpoints call the
repository themselves:

```csharp
var existing = await _productRepository.GetByStockcodeAsync(request.Stockcode, cancellationToken)
    ?? throw new ProductNotFoundException(request.Stockcode);
var revised = existing.Revise(request.Name, request.Description, request.Image, request.Price);

await _productRepository.UpdateAsync(revised, cancellationToken);
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/Products/Update/Endpoint.cs)

That is a handler in all but name: load, change, save. The rule is still safe, because it sits in `Product.Revise`. What
you lose is the log line, and the ability to run the same action from somewhere else. If a nightly import had to update
products one day, this code would have to move first. With one caller, leaving it in the endpoint is a fair choice. Mixing
both styles in one project has its own cost, since a newcomer has to look in two places.

## What the indirection costs

A direct call to a handler class would work too, and it would be shorter. With MediatR, "go to definition" on `Send`
leads to the library and not to your handler. You search for the name of the command instead. That is why this project
keeps a command and its handler in one file.

The library also has a license. Version 15 is free for development and testing, and it writes a warning to the log that
production use needs a [license key](https://mediatr.io/). The project sets no key, so expect that warning.

What do you get for it? The senders do not depend on the handlers, and there is one hook around every command. In a
project with eight commands you could have both with less, for instance with one small interface of your own. The library
is here because you will meet this pattern in many .NET codebases.

::: details Every program knows every handler
`AddMediatR<AddPromotionPriceCommand>()` looks as if it registers one command. It registers every handler in the project
that contains that class, which is the whole of Domain. So the Product worker can also handle `CreatePromotionCommand`,
although nothing in it ever sends one.

That has a side effect. In the Development environment .NET checks at startup that it could build every registered
class. `CreatePromotionCommandHandler` needs a `TimeProvider`, the clock, and the Product worker registers none. It
starts anyway, because the service discovery that every program sets up through
[the service defaults](/services/apphost) happens to register one. If you ever see a worker fail at startup because of a
handler it does not use, this is where to look.
:::

<div class="deeper">

**Go deeper:** [Domain and infrastructure](/concepts/layers) shows where the rules behind the handlers live.
[Product worker](/services/product-worker) and [Tagging worker](/services/tagging-worker) go through their commands line
by line, and [Duplicates and conflicts](/beyond/duplicates-and-conflicts) asks what happens when a command runs twice.

</div>

## Learn more

- MediatR, [Wiki](https://github.com/jbogard/MediatR/wiki)
- Refactoring Guru, [Command](https://refactoring.guru/design-patterns/command) and
  [Mediator](https://refactoring.guru/design-patterns/mediator), the two patterns by themselves
- Martin Fowler, [CQRS](https://martinfowler.com/bliki/CQRS.html), the idea of treating reads and changes differently
