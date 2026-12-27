# Work on a timer

::: tip In short
Nobody clicks a button when a sale ends on Sunday at midnight. A background program looks at the stored promotions every
few seconds and acts on the ones whose time has come. This page shows that loop, why the decisions are kept apart from
the clock, what happens between marking a promotion and announcing it, and why only one copy of this program may run.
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
        await scheduler.RunAsync(timeProvider.GetUtcNow(), stoppingToken);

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
The query for promotions to start asks for all that have no start mark. A missed one never gets its mark, so it comes back
in every pass and is skipped each time. The same goes for promotions planned for next year. The worker loads them all and
decides in memory. With a few hundred records you would not notice. A larger system would add the dates to the query, or
mark missed promotions as closed.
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

## Mark first, then announce

For each promotion that is due, the scheduler does two things in this order:

```csharp
await promotionRepository.SetPublishedExpiryAsync(promotion.PromotionId!, cancellationToken);
await publisher.Publish(new ProductPromotionExpiredMessage(promotion.PromotionId!, promotion.Stockcode));
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Promotions/PromotionScheduler.cs)

It puts the mark in MongoDB and then sends the message to RabbitMQ. These are two systems, and the program can stop
between them. Which order is better?

| Order | If it stops in between | Result |
|---|---|---|
| Mark, then send (this project) | Marked, never sent | The sale never starts, or never ends |
| Send, then mark | Sent, not marked | The next pass sends it again |

The second order looks safer, and it often is. Nothing is lost, but the consumers have to cope with getting the same
message twice, and the Tagging worker would then add a second Save tag. With the first order nothing is ever sent twice.
The price is that a promotion can get stuck. It counts as announced, so no later pass picks it up.

Neither order is right in every case. The usual cure is to write the message into the database together with the mark and
to send it from there, as [The outbox](/beyond/outbox) explains.

## When a pass fails

There is no `try` around the call in the loop. If MongoDB cannot be reached, the driver waits up to 30 seconds and then
throws an exception, which leaves `ExecuteAsync`. By default,
[.NET stops the whole program](https://learn.microsoft.com/dotnet/core/compatibility/core-libraries/6.0/hosting-exception-handling)
when a background service ends that way. The log gets the reason.

A stopped RabbitMQ can end the program too, but only when a promotion has to start or end. By the time sending fails,
the scheduler has already set the mark. After a restart, that start or end counts as announced, although nobody heard
about it. [Lost messages](/operations/lost-messages) shows how to find and repair it.

For a small worker, stopping loudly is not a bad answer. A program that is gone is easier to notice than one that runs
and does nothing. It does need somebody to start it again. In this project that is you, from the Aspire dashboard. When
it is back, it reads the marks and carries on, because all of its memory is in the database. In production, a tool such
as Kubernetes restarts it. You could also catch the exception, log it and try again at the next pass, so that a short
database outage does not stop the program at all.

## Only one may run

Suppose you start two Promotion workers. Both read the list, both see that the sale on `MG-001` is due, and both mark it
and send the message. The mark does not prevent that, because the second worker has read the list before the first one
wrote to it. The Product worker refuses the second message, since the product is on sale by then. The Tagging worker does
not check, and the product may end up with two Save tags.

So this program runs once. Two common ways to allow more:

- **Claim before acting.** One database command says "set the mark, if it is not set yet" and reports whether it changed
  anything. Only the worker that made the change sends the message.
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
