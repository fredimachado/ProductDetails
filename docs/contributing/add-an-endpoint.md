# Add an endpoint

::: tip In short
Today a running promotion can be stopped, but one that has not begun can't be called off. This page adds that, from the
first test to the finished endpoint, `POST /promotions/cancel`. You will touch every layer of the project once, and meet
a race between Mia's click and the Promotion worker. It is an exercise: this code is **not in the repository**.
:::

## Mia changes the plan

Mia has planned a sale for Friday, then hears that the strings won't arrive until Monday. The note for Friday has to come
off the calendar.

If it is Thursday, that is easy: take the note away. It gets interesting on Friday at nine, when a helper is already
reading the note and reaching for the stickers. Then Mia must not quietly remove it. Either the note is gone before
the helper reads it, or the sale has begun and has to be stopped the normal way. Nothing in between is allowed.

## What to build

- **The request** is `POST /promotions/cancel` with the promotion's ID, for admins only.
- **It works** as long as the Promotion worker has not published the promotion.
- **It answers 400** if the promotion has been published or doesn't exist.

Two decisions come first.

**Why the ID and not the product code?** `POST /promotions/stop` takes a product code, because a product has at most one
running sale. It can have several planned ones, so the code alone would not say which.

**Delete, or mark as cancelled?** Deleting is less work. The other queries need no change, and the days are free again for
a new promotion. The price is that nobody can see later that a plan existed. A real shop might prefer a `CancelledAtUtc`
field, and would then have to teach every query to skip those.

These are the files, in the order of this page:

| Layer | File | Change |
|---|---|---|
| Tests | `CancelPromotionCommandHandlerTests.cs` | new |
| Tests | `Fakes.cs`, `PromotionSchedulerTests.cs` | edit |
| Domain | `PromotionNotScheduledException.cs`, `CancelPromotionCommand.cs` | new |
| Domain | `IProductRepository.cs`, `PromotionScheduler.cs` | edit |
| Infrastructure | `PromotionRepository.cs` | edit |
| Promotion API | `Promotions/Cancel/`, four files | new |

## Step 1: write the test

Create `tests/ProductDetails.Domain.Tests/Promotions/CancelPromotionCommandHandlerTests.cs`. It says what the feature
does before any of it exists:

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

It does not compile yet. That is the point: the compiler now lists what is missing.

## Step 2: the rule in the domain

Two new files in `src/ProductDetails.Domain`. First the error, `Exceptions/PromotionNotScheduledException.cs`:

```csharp
namespace ProductDetails.Domain.Exceptions;

public sealed class PromotionNotScheduledException(string promotionId)
    : DomainException($"Promotion {promotionId} is not waiting to start, so it can't be cancelled.")
{
    public string PromotionId { get; } = promotionId;
}
```

Both APIs turn every `DomainException` into a 400 answer with its message, so there is nothing else to do for the error.
[REST endpoints and validation](/concepts/rest-apis) shows where that happens.

Then the command and its handler, `Promotions/Commands/CancelPromotionCommand.cs`:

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

The handler does not read the promotion first. "Look, then delete" would leave a moment between the two in which the
worker could publish it. Instead the condition travels with the delete, and the database checks both in one step.

## Step 3: the repository's promise

`IPromotionRepository` lives in `src/ProductDetails.Domain/Promotions/IProductRepository.cs`. The file name is a slip in the
repository, and the interface inside is the right one. Replace the line with `SetPublishedDateAsync` by these two
methods:

```csharp
/// <summary>Marks a promotion as published.</summary>
/// <returns>False when it was already marked or no longer exists.</returns>
Task<bool> SetPublishedDateAsync(string promotionId, CancellationToken cancellationToken);

/// <summary>Deletes a promotion that was never published.</summary>
/// <returns>False when there is no such promotion or it was published.</returns>
Task<bool> DeleteScheduledAsync(string promotionId, CancellationToken cancellationToken);
```

Why change the first one? Think of Friday at nine. The worker reads the promotions that are due, and the strings are among
them. Then Mia cancels, and the promotion is deleted. Then the worker marks it as published, which changes nothing
because it no longer exists, and **publishes it anyway**. The sale begins, no promotion is stored for it, and nothing will
ever end it.

So the worker has to know whether its mark succeeded. With both conditions in place, the delete and the mark exclude each
other. MongoDB runs one of them first, and the other one finds nothing.

```mermaid
sequenceDiagram
  participant W as Promotion worker
  participant M as MongoDB
  participant A as Promotion API
  W->>M: which promotions are due?
  M-->>W: the strings
  A->>M: delete it, if not published
  M-->>A: deleted
  W->>M: mark it, if not published
  M-->>W: nothing changed
  Note over W: skips it
```

## Step 4: the scheduler asks before it publishes

In `src/ProductDetails.Domain/Promotions/PromotionScheduler.cs`, replace the three statements at the end of
`PublishStartedPromotions` with these:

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

This rule needs a test of its own. Add it to `PromotionSchedulerTests.cs`:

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

## Step 5: teach the fake

The tests use `FakePromotionRepository` in `Fakes.cs`, which has to keep the same promises as the real one. Replace its
`SetPublishedDateAsync` with this:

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

A race can't be tested by hoping for bad timing. The property `CancelledMeanwhile` makes the bad moment happen every time.

The domain tests can now run:

```sh
dotnet test tests/ProductDetails.Domain.Tests
```

## Step 6: the real repository

In `src/ProductDetails.Infrastructure/Data/Promotions/PromotionRepository.cs`, add `using MongoDB.Driver;` at the top and
replace `SetPublishedDateAsync`:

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

::: details Why not DB.DeleteAsync from MongoDB.Entities?
The project uses [MongoDB.Entities](https://mongodb-entities.com/) for everything else, and it has a `DeleteAsync` that
takes a condition. But that method works in two steps. It first looks up the IDs that match and then deletes those IDs. In
between, the worker could mark the promotion, and it would be deleted all the same.

`Collection<T>()` gives you the collection of MongoDB's own driver. Its `DeleteOneAsync` sends the condition with the
delete, and MongoDB applies both to the document [in one step](https://www.mongodb.com/docs/manual/core/write-operations-atomicity/).
A helper that looks the same can behave differently when two programs race, so check before you rely on it.
:::

## Step 7: the endpoint

In this project every endpoint has its own folder. Create `src/ProductDetails.Promotion.Api/Promotions/Cancel/` with four
files, modelled on the `Stop` folder next to it.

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

`Summary.cs`, for the Swagger page:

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

Nothing has to be registered. [FastEndpoints](https://fast-endpoints.com/) finds the endpoint and the validator when the
program starts, and MediatR finds the handler. Don't forget the `Policies` line. FastEndpoints would still ask for a
login without it, but not for the admin rights.

## Try it

No test covers the endpoint itself, so run the project with [Aspire](/run/aspire) and try it. The Admin area always starts
a sale at once, so plan one with PowerShell:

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

You need the promotion's ID, and the API does not return it. Send the last command again: the answer is a 400 whose
message names the promotion that is in the way. Or look in the `Promotions` collection, as [Look inside](/run/look-inside)
shows. Then cancel it:

```powershell
Invoke-RestMethod -Method Post http://localhost:5110/promotions/cancel `
    -ContentType application/json -Headers $auth -Body '{ "promotionId": "<the ID>" }'
```

Check three things. The promotion is gone from the collection. The same command a second time answers 400. And the
promotion can be planned again.

## Take it further

- **A list of planned promotions.** Without one, nobody can cancel without knowing the ID. Add a `GET /promotions`, or
  return the ID from the endpoint that creates one.
- **A Cancel button.** `adminApi.js` needs a `cancelPromotion` next to `stopPromotion`, and `PromotionsAdmin.jsx` a table
  of planned promotions.
- **The pages of this site.** [Promotion API](/services/promotion-api), [REST endpoints](/reference/rest-endpoints) and the
  list of limitations in the README would no longer be right.

Finish with [Run the checks](/contributing/checks).

<div class="deeper">

**Go deeper:** the conditional mark from step 6 also helps when two copies of the Promotion worker run, as
[More than one instance](/beyond/scaling) explains. [Commands and handlers](/concepts/commands) covers the pattern of
step 2.

</div>
