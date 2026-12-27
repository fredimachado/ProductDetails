# More than one instance

::: tip In short
Start a second copy of a program and you expect it to share the work. In this project, only the Promotion API and the web
app would do that today. A second worker or a second Product API can't use the first one's queue and stays idle. A second
Promotion worker does all the work twice. This page goes through each program, says what breaks and what it would need.
:::

## A second helper in the shop

When the shop gets busy, Mia hires a second helper. That works if the two share one list of jobs and each takes the next
one. It fails if the list is in the first helper's pocket. And it goes badly if both get their own copy of the list,
because then every sticker is put on twice.

A running copy of a program is called an **instance** or a **replica**. There are two reasons to want a second one. The
first is speed. The second, more common for a shop this size, is that one can stop, for an update or a crash, while the
other carries on.

## What a second copy does today

| Program | A second copy today | What it needs |
|---|---|---|
| Product worker, Tagging worker | Stays idle | A queue that several copies may share |
| Promotion worker | Publishes promotions twice | A way to claim a promotion |
| Product API | Answers requests, but misses the workers' changes | One signal that reaches every browser |
| Promotion API | Works | Nothing new |
| Web app | Works, it is static files once built | Nothing new |

The migration job is different. It should run once for each new version, not once for each copy.

## A second worker stays idle

The queues are [exclusive](/beyond/durable-messaging), which means only the connection that created them may use them.
RabbitMQ refuses the second worker with the error `RESOURCE_LOCKED`. The program catches it and goes on:

```csharp
foreach (var handler in _messageSubscriber.Handlers)
{
    try
    {
        await SubscribeAsync(handler.Key, handler.Value, cancellationToken);
    }
    catch (Exception ex)
    {
        _logger.LogError(ex, "There was an error while subscribing to RabbitMQ.");
    }
}
```

Source: [`RabbitMqConsumerService.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqConsumerService.cs)

The second worker logs two errors, one for each kind of message, and keeps running with nothing to do. It never asks
again. If the first worker stops an hour later, the second one does not take over.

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

## A second Promotion worker does everything twice

Both copies wake up every few seconds and ask MongoDB for promotions that are due. Say both read the strings'
promotion before either has marked it. Then both mark it, both publish it, and the Tagging worker puts on
[two Save tags](/beyond/duplicates-and-conflicts). Nothing stops the second one, because the mark has no condition:

```csharp
await Db.Update<PromotionEntity>()
    .MatchID(promotionId)
    .Modify(p => p.PublishedDateUtc, DateTimeOffset.UtcNow)
    .ExecuteAsync(cancellationToken);
```

Source: [`PromotionRepository.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Promotions/PromotionRepository.cs)

The smallest fix is to make the mark a **claim**. Add "and it is not marked yet" to the match, and publish only if the
update changed something. MongoDB lets exactly one of the two win. The exercise in
[Add an endpoint](/contributing/add-an-endpoint) writes that change for another reason, and it helps here too.

A claim has a price. If the winner crashes before it publishes, the loser will not repair it. That is the gap on
[The outbox](/beyond/outbox), and the swap described there removes the claim again. Then both copies may publish, and the
handlers have to accept a repeat.

::: details Or let only one copy work: a lease
A **lease** is a record that says "copy A does this work until 10:05". Copy A renews it while it is alive. If it
stops, copy B takes over when the time has passed. In MongoDB it can be one document, changed with the same kind of
conditional update.

A lease saves work, but it is not a guarantee. A copy can pause for longer than its lease, wake up and carry on before it
notices. The handlers still have to accept a repeat now and then.
:::

## A second Product API misses changes

The API answers GraphQL and REST requests from MongoDB, so any copy can do it. Tokens work on every copy as well, because
all of them check the signature with the same key. Three other things live inside one process:

**The connection to each browser.** The storefront keeps a [SignalR](/concepts/real-time) connection open to one copy.
"Tell everyone" means everyone connected to that copy. When Mia edits a product, the request reaches copy A, and visitors
connected to copy B see nothing.

**The queue.** Copy B can't subscribe either, for the same reason as the workers. So its visitors also miss every sale
that begins or ends. They see the right prices after a reload.

**The login limit.** It counts five attempts a minute for each address, in memory. Two copies allow up to ten.

```mermaid
flowchart TB
  W["Product worker"] --> Q["One exclusive queue"]
  Q --> A["Product API, copy A"]
  Q -. "refused" .-> B["Product API, copy B"]
  A --> V1["Leo sees the sale at once"]
  B --> V2["Another visitor sees it after a reload"]
```

There are two ways to reach every browser:

1. **A backplane.** The copies pass signals to each other through a shared service, usually Redis. ASP.NET Core has
   [`AddStackExchangeRedis`](https://learn.microsoft.com/aspnet/core/signalr/redis-backplane) for this. One copy
   receives the message, and all of them tell their browsers. It is little code and one more server to run. NCafe does
   this for its [two copies of the Barista](https://fredimachado.github.io/NCafe/services/barista/replicas).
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

1. **Log and stop when a subscription fails,** instead of running idle. Something can then restart the program, and a
   person can see that it is not working.
2. **A conditional mark in the Promotion worker.** It is a small change and makes a second copy harmless on ordinary
   days.
3. **Shared queues with a single active consumer** for the two workers, together with
   [durable queues](/beyond/durable-messaging).
4. **A queue for each copy of the Product API,** and sticky sessions. That needs no new server.

Until then, the rule is simple: run one of each.

<div class="deeper">

**Go deeper:** [Deploying it](/beyond/deploying) shows why even a single copy becomes two for a moment during an update.
[Work on a timer](/concepts/scheduled-work) explains the Promotion worker's loop.

</div>
