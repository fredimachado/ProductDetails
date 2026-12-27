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
reading the note and reaching for the stickers. Then Mia must not quietly remove it. So the shop makes a rule. A note
can be taken down until one minute before its time. After that the sale begins, and it has to be stopped the normal way.

## What to build

- **The request** is `POST /promotions/cancel` with the promotion's ID, for admins only.
- **It works** as long as the promotion's start is more than a minute away.
- **It answers 400** if the promotion has begun, is about to begin or doesn't exist.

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
| Tests | `Fakes.cs` | edit |
| Domain | `PromotionNotScheduledException.cs`, `CancelPromotionCommand.cs` | new |
| Domain | `IPromotionRepository.cs` | edit |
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

It does not compile yet. That is the point: the compiler now lists what is missing.

## Step 2: the rule in the domain

Two new files in `src/ProductDetails.Domain`. First the error, `Exceptions/PromotionNotScheduledException.cs`:

```csharp
namespace ProductDetails.Domain.Exceptions;

public sealed class PromotionNotScheduledException(string promotionId)
    : DomainException($"Promotion {promotionId} has begun, is about to or does not exist, "
        + "so it can't be cancelled.")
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

The handler does not read the promotion first. "Look, then delete" would leave a moment between the two in which
something could change. Instead the condition travels with the delete, and the database checks both in one step.

## Step 3: the repository's promise

The interface is in `src/ProductDetails.Domain/Promotions/IPromotionRepository.cs`. Add one method to it:

```csharp
/// <summary>Deletes a promotion that starts after the given time and was never published.</summary>
/// <returns>False when there is no such promotion.</returns>
Task<bool> DeleteScheduledAsync(
    string promotionId, DateTimeOffset startsAfterUtc, CancellationToken cancellationToken);
```

"Never published" sounds like enough. Why the start time as well? Think of Friday at nine:

```mermaid
sequenceDiagram
  participant W as Promotion worker
  participant M as MongoDB
  participant A as Promotion API
  W->>M: which promotions are due?
  M-->>W: the strings
  A->>M: delete it, if not published
  M-->>A: deleted
  Note over W: publishes the strings
  W->>M: mark it
  M-->>W: nothing changed
```

The worker publishes a promotion first and marks it afterwards. While it publishes the strings, the record does not show
that yet. So the delete succeeds, and the sale begins all the same. No promotion is stored for it any more, and nothing
will ever end it.

## Step 4: the scheduler stays as it is

The delete needs a line that the worker never crosses, and there is one already. `PromotionScheduler` publishes only
promotions whose start has come. If cancelling stays on the other side of that line, the two never work on the same
promotion:

| Time until the start | Cancelling | Promotion worker |
|---|---|---|
| More than a minute | Deletes the promotion | Leaves it alone |
| A minute or less | Answers 400 | Leaves it alone |
| None, the start has come | Answers 400 | Publishes it |

The minute in the middle is there because the API and the worker are two programs. A request takes a moment to reach the
database, and two computers never show exactly the same time. If the worker's clock were ahead by more than a minute, it
could publish a promotion that the API still counts as planned. Once that promotion is marked, the condition "never
published" keeps it.

The rule has a small cost. In the last minute, and until the new price is on the product, Mia can neither cancel nor
stop the sale. A little later, **Stop** works.

::: details Why not let the worker look again before it publishes?
That would make the dangerous moment shorter and not remove it. Mia could still cancel between the second look and the
message.

Marking first and publishing afterwards would remove it, if the mark also checked that the promotion still exists. But
it would bring a worse problem back. When RabbitMQ is down, the promotion would be marked and never announced, and no
later pass would try again. The [Promotion worker](/services/promotion-worker) publishes first for that reason. A new
feature should not give up what an old one protects.
:::

## Step 5: teach the fake

The tests use `FakePromotionRepository` in `Fakes.cs`, which has to keep the same promise as the real one:

```csharp
public Task<bool> DeleteScheduledAsync(
    string promotionId, DateTimeOffset startsAfterUtc, CancellationToken cancellationToken)
    => Task.FromResult(_rows.RemoveAll(r => r.Promotion.PromotionId == promotionId
        && !r.Published
        && r.Promotion.StartDateUtc > startsAfterUtc) == 1);
```

A race can't be tested by hoping for bad timing. Here it does not have to be. The rule is about a time, and the test
sets the clock: one promotion that is due, one that starts in exactly a minute, one that was published early.

The domain tests can now run:

```sh
dotnet test tests/ProductDetails.Domain.Tests
```

## Step 6: the real repository

In `src/ProductDetails.Infrastructure/Data/Promotions/PromotionRepository.cs`, add `using MongoDB.Driver;` at the top
and this method:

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

::: details Why not DB.DeleteAsync from MongoDB.Entities?
The project uses [MongoDB.Entities](https://mongodb-entities.com/) for everything else, and it has a `DeleteAsync` that
takes a condition. But that method works in two steps. It first looks up the IDs that match and then deletes those IDs.
In between, the promotion could change, and it would be deleted all the same.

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
        Description = "Deletes a promotion whose start is more than a minute away.";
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

**Go deeper:** two copies of the Promotion worker would need a conditional change much like the one in step 6, as
[More than one instance](/beyond/scaling) explains. [Commands and handlers](/concepts/commands) covers the pattern of
step 2.

</div>
