# Promotion worker

::: tip In short
The Promotion worker is the shop's clock. Every ten seconds it reads the stored promotions, announces the ones that have
ended, and then the ones that have begun. It changes no price and no tag itself. This page walks through one pass, and
looks closely at one decision in it: the worker sends the announcement first, and marks the promotion as announced
after.
:::

## The person who checks the calendar

Someone in the music shop walks past the sale calendar every ten seconds with a pencil. Two questions, always in the
same order. Did a sale end? Then call out "the sale on the cable is over" and tick it off. Did a sale begin? Then call
out "the cable is on sale" and tick it as started.

This person never touches a shelf. The colleagues with the label printer and the stickers hear the call and do their
part. They are the [Product worker](/services/product-worker) and the [Tagging worker](/services/tagging-worker).

Nobody clicks a button when a sale ends at midnight, so some part of the system has to look at the time.
[Work on a timer](/concepts/scheduled-work) explains the idea and its alternatives.

## The loop

The worker is a small program without web addresses. Its whole life is this loop, from
[`Worker.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Promotion.Worker/Worker.cs):

```csharp
while (!stoppingToken.IsCancellationRequested)
{
    try
    {
        await scheduler.RunAsync(timeProvider.GetUtcNow(), stoppingToken);
    }
    catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
    {
        logger.LogError(exception, "Promotion pass failed. The next one starts in {Frequency}s.",
            fetchFrequencyInSeconds);
    }

    await Task.Delay(fetchFrequencyInSeconds * 1000, stoppingToken);
}
```

One pass, a pause, the next pass. The pause starts when the pass is finished, so two passes can never run at the same
time in one worker. A pass that fails is written to the log, and the loop goes on.

The length of the pause is the setting `FetchFrequencyInSeconds`:

| Where | Value |
|---|---|
| `appsettings.Development.json`, used when you start the project with Aspire | 10 |
| `appsettings.json`, used everywhere else | 5 |
| The code, if the setting is missing | 10 |

A promotion therefore waits up to about ten seconds after its start or end. A shorter pause means less waiting and more
database queries, and there are at least two in every pass, day and night.

## One pass

The decisions are in a separate class,
[`PromotionScheduler`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Promotions/PromotionScheduler.cs).
It receives the current time as an argument and never looks at a clock itself, so a test can run a pass for any moment.

```mermaid
flowchart TB
  S["A pass begins"] --> E{"Has an announced promotion ended?"}
  E -- "yes" --> E2["Publish ProductPromotionExpiredMessage, then mark as ended"]
  E -- "no" --> U["Go on with the promotions that are not announced yet"]
  E2 --> U
```

### First, what has ended

```csharp
foreach (var promotion in applied.Where(p => p.HasEndedAt(nowUtc)))
{
    // ...
    await publisher.Publish(new ProductPromotionExpiredMessage(promotion.PromotionId!, promotion.Stockcode));
    await promotionRepository.SetPublishedExpiryAsync(promotion.PromotionId!, cancellationToken);
}
```

A sale that ran out and a sale that an admin stopped look the same here. In both, the end time has passed.

### Then, what has begun

A promotion is due when its start time has come: `StartDateUtc <= nowUtc`. For each one, the worker loads the product
and asks four questions, in this order.

```mermaid
flowchart TB
  A{"Is the product there?"} -- "yes" --> B{"Is its own sale on the product?"}
  A -- "no" --> W["Warn and skip it"]
  B -- "yes" --> M["Only mark as announced"]
  B -- "no" --> C{"Is its period over, or another sale on?"}
  C -- "yes" --> N["Skip it in this pass"]
  C -- "no" --> P["Publish ProductPromotionMessage, then mark as announced"]
```

**Is the product there?** If not, it writes a warning to the log and moves on. It asks again on every pass, so the
warning repeats for as long as the product is missing.

**Is this promotion's own sale already on the product?** Then an earlier pass announced it and could not set the mark.
The worker sets the mark now and sends nothing:

```csharp
// An earlier pass published it and failed to mark it. Without the mark, the sale would never expire.
if (product.PromotionId == promotion.PromotionId)
{
    await promotionRepository.SetPublishedDateAsync(promotion.PromotionId!, cancellationToken);
    continue;
}
```

**Is the promotion's period already over?** Then it was missed, and the worker skips it. This question comes after the
previous one on purpose. A sale that is on the product needs its mark even when its time is over, because the first half
of a pass looks only at marked promotions.

**Is another sale on the product?** Then the promotion waits:

```csharp
if (product.WasPrice is not null)
{
    logger.LogInformation("Promotion {PromotionId} waits: product {Stockcode} is still on sale (promotion {AppliedPromotionId})",
        promotion.PromotionId, promotion.Stockcode, product.PromotionId);
    continue;
}
```

This matters when one sale follows another. Sale A on the strings ends at 18:00 and sale B starts at 18:00. The first
pass after 18:00 announces the end of A. When it gets to B a moment later, the strings usually still have A's price,
because the Product worker has not finished yet. So B waits, and the next pass announces it. Visitors see the regular
price for about ten seconds in between.

Without the wait, both announcements would be on their way at once. The Product worker would refuse B, because it does
not stack sales, while the Tagging worker would add B's badge.

If the product is free, the worker publishes `ProductPromotionMessage` and then marks the promotion. The message carries
the regular price that the worker has just read, the sale price and the end time, so the Tagging worker can compute the
saving without reading the product.

## Two fields that remember

The worker keeps nothing in memory between passes. Everything it knows is in two fields of the stored promotion:

| `PublishedDateUtc` | `PublishedExpiry` | Meaning |
|---|---|---|
| empty | empty | Not announced. It starts later, waits, or was missed |
| a time | empty | The start was announced. The sale should be on |
| a time | `true` | The end was announced. Finished |

That is why stopping the worker loses nothing. When it starts again it reads the same records, first announces the ends
that are overdue, and then the starts that are still inside their period.

One case is left alone on purpose. If a sale was planned from 14:00 to 15:00 and the worker was stopped from 13:00 to
16:00, the sale never happens. Announcing it at 16:00 would put a price on the shelf that should already be gone.

## Publish first, then mark

Look at the order of the two lines again: `Publish`, then `SetPublishedDateAsync`. The message goes to RabbitMQ and the
mark goes into MongoDB. These are two systems, and nothing makes both steps succeed or fail together. So the order
decides what happens when only the first one works:

| Order | If it breaks in between | What happens next |
|---|---|---|
| Publish, then mark (this project) | The message is out, the mark is missing | The next pass publishes again, or finds the sale on the product and only sets the mark |
| Mark, then publish | The mark is set, nobody was told | Nothing. The mark says that the work is done, so the sale does not start, or does not end |

If publishing itself fails, because RabbitMQ is away, no mark is set. The next pass finds the promotion as it was and
tries again.

This is called **at least once** delivery: a message is sent once, or more than once, until the sender knows that it is
out. The worker knows because [`Publish`](/services/messaging-library#publishing-a-message) returns only when RabbitMQ
has confirmed the message. The price of this choice is that a message can come twice, so the handlers have to cope with
that. A repeated end finds nothing left to undo. A repeated start is refused by the Product worker, and the Tagging
worker sees that the product already has the promotion's tags.

There is a limit. The confirmation comes from RabbitMQ, not from the workers. If the Product worker is stopped at that
moment, it has no queue, and RabbitMQ drops its copy of a message that it has just confirmed. The promotion is marked,
and no later pass sends the message again. [Lost messages](/operations/lost-messages) shows how to notice and repair
that.

## When a pass fails

Two things can make a pass fail: MongoDB does not answer, or RabbitMQ is away at the moment of a publish. The error ends
that pass. The `catch` in the loop writes it to the log, together with this line:

```text
Promotion pass failed. The next one starts in 10s.
```

Everything that the pass had finished is marked. Everything else is still unmarked, so the next pass takes it up.
Nobody has to restart the worker, and a sale that was due starts or ends a little later.

The `catch` matters. In .NET, an error that escapes a background service
[stops the whole program](https://learn.microsoft.com/dotnet/core/compatibility/core-libraries/6.0/hosting-exception-handling)
by default. Then a RabbitMQ restart of a few seconds would be enough to stop all sales from starting and ending.

It has a price too. A worker whose every pass fails still runs, and on the dashboard it looks like one that works. So
watch the log for that line. [What happens when a part fails](/operations/failures) goes through each case.

::: details Deeper: run only one
Two copies of this worker would both read the same promotion as "not announced" and both announce it. Marking is a plain
update that does not check whether the mark is already there. RabbitMQ would not stop them either, because this worker
only sends and owns no queue. The receivers cope with the repeat, so the second copy does no visible harm and no useful
work. [More than one instance](/beyond/scaling) shows how to let exactly one copy win.
:::

::: details Deeper: starting it without Aspire
The Product worker and the Tagging worker have addresses for a local MongoDB and RabbitMQ in their settings files. This
worker has none. Started on its own, it stops at once with an `ArgumentNullException` that names `connectionString`,
because it does not know where MongoDB is. To run it by itself, give it `ConnectionStrings__MongoDb` and
`ConnectionStrings__RabbitMq` as environment variables.
:::

<div class="deeper">

**Go deeper:** [Product worker](/services/product-worker) receives the announcement and changes the price.
[Testing without the outside world](/concepts/testing) shows how the scheduler is tested without waiting for
real time to pass.

</div>
