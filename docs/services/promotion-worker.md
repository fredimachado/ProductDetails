# Promotion worker

::: tip In short
The Promotion worker is the shop's clock. Every ten seconds it reads the stored promotions, announces the ones that have
ended, and then the ones that have begun. It changes no price and no tag itself. This page walks through one pass, and
looks closely at one decision in it: the worker marks a promotion as announced before it sends the announcement.
:::

## The person who checks the calendar

Someone in the music shop walks past the sale calendar every ten seconds with a pencil. Two questions, always in the
same order. Did a sale end? Then tick it off and call out "the sale on the cable is over". Did a sale begin? Then tick
it as started and call out "the cable is on sale".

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
    await scheduler.RunAsync(timeProvider.GetUtcNow(), stoppingToken);

    await Task.Delay(fetchFrequencyInSeconds * 1000, stoppingToken);
}
```

One pass, a pause, the next pass. The pause starts when the pass is finished, so two passes can never run at the same
time in one worker.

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
  S["A pass begins"] --> E["Load promotions that were announced and not yet ended"]
  E --> E1{"End time has passed?"}
  E1 -- "yes" --> E2["Mark as ended, then publish ProductPromotionExpiredMessage"]
  E1 -- "no" --> U
  E2 --> U["Load promotions not announced yet"]
  U --> U1{"Now is between start and end?"}
  U1 -- "no" --> P["Pause"]
  U1 -- "yes" --> U2{"Product exists and is not on sale?"}
  U2 -- "no" --> P
  U2 -- "yes" --> U3["Mark as announced, then publish ProductPromotionMessage"]
  U3 --> P
```

### First, what has ended

```csharp
foreach (var promotion in applied.Where(p => p.HasEndedAt(nowUtc)))
{
    // ...
    await promotionRepository.SetPublishedExpiryAsync(promotion.PromotionId!, cancellationToken);
    await publisher.Publish(new ProductPromotionExpiredMessage(promotion.PromotionId!, promotion.Stockcode));
}
```

A sale that ran out and a sale that an admin stopped look the same here. In both, the end time has passed.

### Then, what has begun

A promotion is due when the current time is inside its period: `StartDateUtc <= nowUtc && nowUtc < EndDateUtc`. For each
one, the worker loads the product and checks two things.

**Is the product there?** If not, it writes a warning to the log and moves on. It asks again on every pass, so the
warning repeats until the promotion's period is over.

**Is the product already on sale?** Then the promotion waits:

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

If the product is free, the worker marks the promotion and publishes `ProductPromotionMessage`. The message carries the
regular price that the worker has just read, the sale price and the end time, so the Tagging worker can compute the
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

## Mark first, then publish

Look at the order of the two lines again: `SetPublishedDateAsync`, then `Publish`. The mark goes into MongoDB and the
message goes to RabbitMQ. These are two systems, and nothing makes both steps succeed or fail together. If the program
stops between them, or RabbitMQ is away, the promotion is marked and nobody was told. No later pass repairs that,
because the mark says that the work is done.

Turning the lines around would not remove the gap. It would change what falls into it:

| Order | If it breaks in between | What the shop shows |
|---|---|---|
| Mark, then publish (this project) | The message is never sent | The sale does not start, or does not end |
| Publish, then mark | The message is out, the mark is missing | The next pass repeats an end, which is harmless. For a start it finds the product already on sale and waits. Without its mark, that sale never ends |

The first is called **at most once** delivery: a message is sent once or not at all. Real systems nearly always choose
the other way, **at least once**, and make every part able to handle a repeat. In this project that includes the check
for "already on sale", which would have to recognize the promotion's own sale.
[The outbox](/beyond/outbox) shows how, and [Lost messages](/operations/lost-messages) how to repair a promotion that
fell into the gap.

## When a pass fails

The loop has no `try`. If MongoDB does not answer or RabbitMQ is away at the moment of a publish, the error leaves the
loop. In .NET, an error that escapes a background service
[stops the whole program](https://learn.microsoft.com/dotnet/core/compatibility/core-libraries/6.0/hosting-exception-handling)
by default, and that is what happens here. The worker ends, and somebody has to start it again on the Aspire dashboard.

There is a good side: a stopped program is easier to notice than one that quietly does nothing. The bad side is that a
RabbitMQ restart of a few seconds is enough to stop all sales from starting and ending, if a promotion is due in those
seconds. [What happens when a part fails](/operations/failures) goes through each case.

::: details Deeper: run only one
Two copies of this worker would both read the same promotion as "not announced" and both announce it. Marking is a plain
update that does not check whether the mark is already there. RabbitMQ would not stop them either, because this worker
only sends and owns no queue. [More than one instance](/beyond/scaling) shows how to let exactly one copy win.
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
