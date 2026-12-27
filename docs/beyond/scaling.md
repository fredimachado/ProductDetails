# More than one instance

::: tip In short
Start a second copy of a program and you expect it to share the work. In this project, only the Promotion API and the
web app would do that today. A second worker or a second Product API can't use the first one's queue and stops at
startup. A second Promotion worker runs, but only repeats what the first one does. This page goes through each program,
says what gets in the way and what it would need.
:::

## A second helper in the shop

When the shop gets busy, Mia hires a second helper. That works if the two share one list of jobs and each takes the next
one. It fails if the list is in the first helper's pocket. And nothing is gained if both get their own copy of the list,
because then the second helper finds every job already done.

A running copy of a program is called an **instance** or a **replica**. There are two reasons to want a second one. The
first is speed. The second, more common for a shop this size, is that one can stop, for an update or a crash, while the
other carries on.

## What a second copy does today

| Program | A second copy today | What it needs |
|---|---|---|
| Product worker, Tagging worker | Stops at startup | A queue that several copies may share |
| Promotion worker | Publishes promotions twice, which does no harm | A way to claim a promotion |
| Product API | Stops at startup | A queue for each copy, and a signal that reaches every browser |
| Promotion API | Works | Nothing new |
| Web app | Works, it is static files once built | Nothing new |

The migration job is different. It should run once for each new version, not once for each copy.

## A second worker stops at startup

The queues are [exclusive](/beyond/durable-messaging), which means only the connection that created them may use them.
RabbitMQ refuses the second worker with the error `RESOURCE_LOCKED`. Nothing catches that error, so the program ends:

```csharp
foreach (var handler in _messageSubscriber.Handlers)
{
    // A failure stops the host: a service that runs without its messages looks healthy and does nothing.
    await SubscribeAsync(handler.Key, handler.Value, cancellationToken);
}
```

Source: [`RabbitMqConsumerService.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqConsumerService.cs)

A program that is gone is easy to notice, and a tool such as Kubernetes starts it again. But the second worker can't
stand by. It only gets the queue if it starts after the first one has left.

With a queue that is not exclusive, both copies read from the same one, and RabbitMQ gives each message to one of them.
These are [competing consumers](https://www.enterpriseintegrationpatterns.com/patterns/messaging/CompetingConsumers.html).
They bring a risk: two messages about the same product can be handled at the same moment, and
[the second write erases the first](/beyond/duplicates-and-conflicts#the-lost-update).

RabbitMQ has a setting for that, the [single active consumer](https://www.rabbitmq.com/docs/consumers#single-active-consumer).
All copies connect, one gets the messages, and another takes over when it leaves:

```csharp
// Not in the repository: one more argument when the queue is declared.
["x-single-active-consumer"] = true,
```

For this project that is the better choice. The work is tiny, so sharing it gains nothing, and a standby copy is
what keeps sales running during an update.

::: details The setting works for each queue on its own
Each worker has two queues, one for starts and one for expiries. RabbitMQ picks the active consumer separately for each,
so one copy could handle the starts while the other handles the expiries. Even a single worker listens to its two queues
side by side today. That does little harm while the two messages of a sale are published hours apart. To have everything
about a product handled strictly in order, a worker needs one queue for both kinds, as
[Messages that survive](/beyond/durable-messaging#what-gets-harder) suggests.
:::

## A second Promotion worker repeats everything

Both copies wake up every few seconds and ask MongoDB for promotions that are due. Say both read the strings'
promotion before either has marked it. Then both publish it and both mark it. The Product worker refuses the second
message with an error in its log, and the Tagging worker [skips it](/beyond/duplicates-and-conflicts). The shop looks
right, and the second copy has done nothing useful. A receiver that can't take back what it did, such as one that sends
an email, would be a different story.

Nothing stops the second copy, because the mark has no condition:

```csharp
await Db.Update<PromotionEntity>()
    .MatchID(promotionId)
    .Modify(p => p.PublishedDateUtc, DateTimeOffset.UtcNow)
    .ExecuteAsync(cancellationToken);
```

Source: [`PromotionRepository.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Promotions/PromotionRepository.cs)

A **claim** lets exactly one copy win. It is an update with a condition, such as "and nobody has claimed it yet", made
before publishing. MongoDB changes the record for one of the two, and only that one publishes. The exercise in
[Add an endpoint](/contributing/add-an-endpoint) uses a conditional change of the same kind.

A claim has a price. If the winner crashes before it publishes, the loser will not repair it. Publishing first and
marking second, as [The outbox](/beyond/outbox) explains, exists to avoid that gap. So a claim needs a time limit, after
which the other copy may take over. While a repeat costs only a line in the log, the claim is hardly worth it.

::: details Or let only one copy work: a lease
A **lease** is a record that says "copy A does this work until 10:05". Copy A renews it while it is alive. If it
stops, copy B takes over when the time has passed. In MongoDB it can be one document, changed with the same kind of
conditional update.

A lease saves work, but it is not a guarantee. A copy can pause for longer than its lease, wake up and carry on before it
notices. The handlers still have to accept a repeat now and then.
:::

## A second Product API can't start

The API answers GraphQL and REST requests from MongoDB, so any copy could do it. Tokens would work on every copy as
well, because all of them check the signature with the same key. Three other things live inside one process:

**The queue.** Copy B can't subscribe, for the same reason as the workers, so it stops at startup. With a queue of its
own it would start, and then the next point matters.

**The connection to each browser.** The storefront keeps a [SignalR](/concepts/real-time) connection open to one copy.
"Tell everyone" means everyone connected to that copy. If Mia edits a product and the request reaches copy A, visitors
connected to copy B see nothing until they reload.

**The login limit.** It counts five attempts a minute for each address, in memory. Two copies would allow up to ten.

```mermaid
flowchart TB
  W["Product worker"] --> Q["One exclusive queue"]
  Q --> A["Product API, copy A"]
  Q -. "refused" .-> B["Copy B stops at startup"]
  A --> V["Every visitor is connected to copy A"]
```

There are two ways to run several copies and still reach every browser:

1. **A backplane.** The copies pass signals to each other through a shared service, usually Redis. ASP.NET Core has
   [`AddStackExchangeRedis`](https://learn.microsoft.com/aspnet/core/signalr/redis-backplane) for this. The copies share
   one queue that is not exclusive. One copy receives the message, and all of them tell their browsers. It is little
   code and one more server to run. NCafe does this for its
   [two copies of the Barista](https://fredimachado.github.io/NCafe/services/barista/replicas).
2. **A queue for each copy.** If every copy adds something unique to its queue's name, each one gets its own copy of
   every message. Then the temporary, exclusive queue is exactly right. The API would also have to publish
   `ProductChangedMessage` after Mia's edits, instead of telling only its own browsers.

Both need **sticky sessions**: the load balancer must send all requests of one browser to the same copy, because
SignalR's first request and the connection after it belong together
([Microsoft Learn](https://learn.microsoft.com/aspnet/core/signalr/scale)).

For the login limit, the place to count is in front of all copies, at the gateway or load balancer.

## The Promotion API is ready

It keeps nothing in memory between requests and has no queue, so a second copy works today. One weak spot becomes a
little more likely: two requests that check for an overlap at the same moment can both be accepted. One copy has that
problem too, as [Duplicates and conflicts](/beyond/duplicates-and-conflicts) explains.

## MongoDB and RabbitMQ

Two copies of every program still depend on one MongoDB and one RabbitMQ. If staying available is the goal, those come
first. MongoDB uses a [replica set](https://www.mongodb.com/docs/manual/replication/), RabbitMQ a
[cluster](https://www.rabbitmq.com/docs/clustering) with quorum queues, each usually with three servers. Many teams rent
both as a service instead.

## What this project would add first

1. **Shared queues with a single active consumer** for the two workers, together with
   [durable queues](/beyond/durable-messaging). Then a second copy can stand by instead of stopping.
2. **A queue for each copy of the Product API,** and sticky sessions. That needs no new server.
3. **A claim with a time limit, or a lease, in the Promotion worker,** as soon as a repeated message costs something.

Until then, the rule is simple: run one of each.

<div class="deeper">

**Go deeper:** [Deploying it](/beyond/deploying) shows why even a single copy becomes two for a moment during an update.
[Work on a timer](/concepts/scheduled-work) explains the Promotion worker's loop.

</div>
