# Work on a timer

::: tip In short
Nobody clicks a button when a sale ends on Sunday at midnight. A background program looks at the stored promotions every
few seconds and acts on the ones whose time has come. This page shows that loop, why the decisions are kept apart from
the clock, why a promotion is announced first and marked after, and why only one copy of this program should run.
:::

## The calendar on the wall

In the music shop, promotions are written on a calendar. How does the shop make sure that each one begins and ends on
time?

One way is an alarm clock for each entry. The manager sets one for Friday at 9 and one for Sunday at midnight. Each
rings at exactly the right moment. But when the manager changes an end date, somebody has to find the right clock and
set it again. And if the power fails overnight, every alarm is gone.

The other way is a person who walks past the calendar every ten seconds and asks two questions. Has anything ended? Has
anything begun? The answer may come up to ten seconds late. In return there is nothing to set and nothing to forget. If
the person was away for an hour, the next look at the calendar catches up.

Looking again and again is called [polling](https://en.wikipedia.org/wiki/Polling_(computer_science)). The Promotion
worker does exactly that, with MongoDB as the calendar.

## The loop

This is the whole timer:

```csharp
protected override async Task ExecuteAsync(CancellationToken stoppingToken)
{
    var fetchFrequencyInSeconds = configuration.GetValue("FetchFrequencyInSeconds", 10);
    // ...
    while (!stoppingToken.IsCancellationRequested)
    {
        try
        {
            await scheduler.RunAsync(timeProvider.GetUtcNow(), stoppingToken);
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            // ...
        }

        await Task.Delay(fetchFrequencyInSeconds * 1000, stoppingToken);
    }
}
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Promotion.Worker/Worker.cs)

The class inherits from
[`BackgroundService`](https://learn.microsoft.com/dotnet/core/extensions/timer-service), .NET's base class for work that
runs as long as the program does. .NET starts it with the program and signals `stoppingToken` when the program should
stop.

The pause comes after the work. So the time from one look to the next is the pause plus however long the work took. The
pause is 10 seconds in the Development environment, which is what you get with Aspire on your machine, and 5 seconds
otherwise. Both numbers are in the worker's `appsettings` files.

A sale therefore starts and ends up to about ten seconds late. For a price that is fine. Before you pick a number for
your own system, ask what being late costs, and what looking costs. Every look here is two queries, day and night, also
when nothing has happened for a week.

## The life of a promotion

Each stored promotion has two marks, `PublishedDateUtc` and `PublishedExpiry`. They say whether its start and its end
have been announced. Together with the dates, they tell the worker what is left to do:

```mermaid
stateDiagram-v2
  [*] --> Waiting: an admin saves it
  Waiting --> Announced: its time has come and the product is free
  Announced --> Ended: its end has passed
  Waiting --> Missed: its end passed first
```

Every pass goes through the ended ones first and through the starting ones second. That order helps when one sale
follows another on the same product, because the old one is told to leave before the new one is considered.

A promotion that is due can still have to wait. If its product is on sale at that moment, the worker skips it and looks
again at the next pass. That is normal when two promotions touch, since the Product worker needs a moment to put the
regular price back.

A promotion that ended before the worker ever saw it running is never applied. The worker may have been switched off
during that weekend. Starting the sale afterwards, only to end it, would help nobody.

::: details A missed promotion is read forever
The query for promotions to start asks for all that have no start mark. A missed one never gets its mark, so it comes
back in every pass and is skipped each time. The same goes for promotions planned for next year. The worker loads them
all and decides in memory. For a missed one it loads the product too, because the sale might be on it already. With a
few hundred records you would not notice. A larger system would add the dates to the query, or mark missed promotions as
closed.
:::

### Stopping early uses the same road

When an admin clicks **Stop**, nothing touches the price right away. The Promotion API sets the promotion's end to now
and is done. At the next pass the worker sees a promotion whose end has passed, and does what it always does. There is
one way for a sale to end, so there is only one to get right. The cost is that Stop also takes up to ten seconds.

## Decisions apart from the clock

The loop asks for the time and passes it on. All the decisions are in another class, `PromotionScheduler`, which receives
the time as a value:

```csharp
public async Task RunAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken)
{
    await PublishExpiredPromotions(nowUtc, cancellationToken);
    await PublishStartedPromotions(nowUtc, cancellationToken);
}
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Promotions/PromotionScheduler.cs)

The scheduler never looks at a clock and never waits. A test can therefore say "it is now noon", run it, say "it is now
five minutes later", and run it again. A test of a ten-minute sale is over in an instant.
[Testing without the outside world](/concepts/testing) shows one.

The loop itself has no decision in it, so little can go wrong there. Its clock comes from
[`TimeProvider`](https://learn.microsoft.com/dotnet/standard/datetime/timeprovider-overview), .NET's replaceable clock.
All times are in [UTC](https://en.wikipedia.org/wiki/Coordinated_Universal_Time), the time without zones or summer time,
so a sale does not end an hour early when the clocks change. The Admin form converts from the admin's local time.

## Announce first, then mark

For each promotion that is due, the scheduler does two things in this order:

```csharp
await publisher.Publish(new ProductPromotionExpiredMessage(promotion.PromotionId!, promotion.Stockcode));
await promotionRepository.SetPublishedExpiryAsync(promotion.PromotionId!, cancellationToken);
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Promotions/PromotionScheduler.cs)

It sends the message to RabbitMQ and then puts the mark in MongoDB. These are two systems, and the program can stop
between them. Which order is better?

| Order | If it stops in between | Result |
|---|---|---|
| Send, then mark (this project) | Sent, not marked | The next pass takes the promotion up again |
| Mark, then send | Marked, never sent | The sale never starts, or never ends |

With the second order a promotion can get stuck. It counts as announced, so no later pass picks it up. With the first
order nothing gets stuck. If RabbitMQ is away, sending fails, no mark is set, and the next pass tries again.

The price is that the consumers can get the same message twice, and they have to cope with that. The Product worker
refuses to start a sale on a product that is on sale. The Tagging worker adds nothing if the product already has tags of
that promotion. The scheduler helps too: when it finds the promotion's own sale on the product, it only sets the mark
that is missing.

The mark says that RabbitMQ has the message. It does not say that a worker got it. A worker that is stopped at that
moment misses the message, and [Lost messages](/operations/lost-messages) shows how to find and repair that. Another way
to write down what still has to be sent, for any kind of change, is [the outbox](/beyond/outbox).

## When a pass fails

If MongoDB cannot be reached, the driver waits up to 30 seconds and then throws an exception. If RabbitMQ is away,
sending throws one, but only when a promotion has to start or end. Either way the exception leaves the scheduler, and
the `catch` in the loop writes it to the log:

```text
Promotion pass failed. The next one starts in 10s.
```

After the pause the next pass starts from the stored marks, so it does what the failed one could not do. All of the
worker's memory is in the database. That is why a short outage makes a sale start or end late, and why nobody has to
step in.

Without the `catch`, the exception would leave `ExecuteAsync`. By default,
[.NET stops the whole program](https://learn.microsoft.com/dotnet/core/compatibility/core-libraries/6.0/hosting-exception-handling)
when a background service ends that way, and somebody would have to start it again.

Catching everything has a cost. A program that is gone is easy to notice. One that runs and fails every ten seconds is
not, unless somebody looks at its log. [What to watch in production](/beyond/monitoring) suggests which lines to look
for.

## Only one should run

Suppose you start two Promotion workers. Both read the list, both see that the sale on `MG-001` is due, and both send
the message and set the mark. The mark does not prevent that, because the second worker has read the list before the
first one wrote to it. The shop still looks right, because the consumers cope with the repeat. But every sale starts
with an error in the Product worker's log, and the second copy does no useful work.

So this program runs once. Two common ways to allow more:

- **Claim before acting.** One database command says "this one is mine, if nobody has it yet" and reports whether it
  changed anything. Only the worker that made the change sends the message. The claim needs a time limit, so that
  another copy can take over when the winner stops before it has sent anything.
- **Elect a leader.** The copies agree that one of them works and the others stand by, for example with a record in the
  database that has to be renewed every few seconds.

[More than one instance](/beyond/scaling) goes further into both.

## Polling or a scheduler

Ready-made schedulers for .NET, such as [Quartz.NET](https://www.quartz-scheduler.net/) and
[Hangfire](https://www.hangfire.io/), are the alarm clocks from the beginning, with the clocks kept in a database. They
fire close to the exact time, they can retry, and they know how to run on several machines. In return, every job is a
second copy of a date that is already on the promotion. When the date changes, the job must change too.

Polling needs one source of truth and about twenty lines. It fits when being a few seconds late does no harm and the
question "what is due?" is a cheap one. Both are true here. Choose a scheduler when the exact moment matters, when there
are many different jobs, or when most looks at the calendar would find nothing.

<div class="deeper">

**Go deeper:** [Promotion worker](/services/promotion-worker) goes through both halves of a pass.
[Eventual consistency](/concepts/consistency) looks at the seconds in between from a visitor's side, and
[What to watch in production](/beyond/monitoring) suggests how to notice that the worker has stopped.

</div>

## Learn more

- Microsoft, [Create a timer-based background service](https://learn.microsoft.com/dotnet/core/extensions/timer-service)
- Microsoft, [What is TimeProvider?](https://learn.microsoft.com/dotnet/standard/datetime/timeprovider-overview)
- Microsoft, [Scheduler Agent Supervisor pattern](https://learn.microsoft.com/azure/architecture/patterns/scheduler-agent-supervisor)
