# The outbox

::: tip In short
Several programs here do two things in a row: they save something in MongoDB, then they tell RabbitMQ about it. A crash
between the two leaves a saved change that nobody hears about. An outbox closes that gap by saving the message together
with the change and sending it afterwards. This project has no separate outbox, but the Promotion worker already treats
the promotions collection as one.
:::

## Two things that should happen together

When a sale begins, Mia writes "announced" in the shop's calendar and then calls the stockroom. If the phone dies
between the two, the calendar says "announced" and the stockroom knows nothing. Calling first does not help. If Mia is
interrupted after the call, the calendar still says "not announced", and somebody calls a second time.

No order is safe, because the calendar and the phone are two separate things. This is called the
[dual write problem](https://www.confluent.io/blog/dual-write-problem/). MongoDB and RabbitMQ can't share one "both or
nothing" step either.

## The gap in the Promotion worker

When a promotion's start time has come, `PromotionScheduler` does this:

```csharp
await publisher.Publish(new ProductPromotionMessage(
    promotion.PromotionId!,
    promotion.Stockcode,
    product.Price,
    promotion.PromotionalPrice,
    promotion.EndDateUtc));
await promotionRepository.SetPublishedDateAsync(promotion.PromotionId!, cancellationToken);
```

Source: [`PromotionScheduler.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Promotions/PromotionScheduler.cs)

It publishes first and marks second. The gap between the two lines is still there, but with this order nothing falls
through it for good:

| What fails | What is left behind |
|---|---|
| Publishing | Nothing was sent and nothing was marked. The next pass tries again. |
| Marking a start | The message is out. The next pass publishes it again, or only sets the mark if the sale is already on the product. |
| Marking an expiry | The message is out. The next pass publishes it again, and the handlers find nothing left to undo. |

An error in either step ends the pass, not the program. The [worker's loop](/services/promotion-worker) logs it and
starts the next pass a few seconds later.

So a message is sent once or more than once. Marking first would mean once or never, and "never" is hard to repair from
the Admin area:

- **A lost start.** Mia creates the promotion again and gets an error, because the lost one still covers those days.
  **Stop** doesn't help either: the product is not on sale.
- **A lost expiry.** The product stays at $9.00. **Stop** answers OK but changes nothing, because the end is already in
  the past. Every later promotion for the strings waits, because the scheduler never starts a sale on a product that is
  still on sale.

Both can still happen when a worker is away while its message passes by. The order in the scheduler only makes sure that
the sender adds no losses of its own.

## The gap in the two workers

The Product worker and the Tagging worker save their part and then publish `ProductChangedMessage`, which makes the
storefront refresh. If that publish fails, the new price is stored and correct, but open browsers don't show it until
something else triggers a refresh or the visitor reloads. Turning the two steps around is no way out here. The browsers
would then be told to refresh before the new price is stored.

A lost message costs a whole sale in one place and a refresh in the other. That difference decides how much effort each
deserves.

## The usual answer

The [transactional outbox](https://microservices.io/patterns/data/transactional-outbox.html) pattern replaces "save,
then send" with "save the change and the message in one step". A second piece of code, the **relay**, reads the saved
messages, sends them and marks each one as sent.

```mermaid
flowchart TB
  A["Handler"] -- "one write" --> B[("Change + message, not sent")]
  C["Relay"] -- "first: reads what<br/>is not sent" --> B
  C -- "second: publishes, waits for the receipt" --> D["RabbitMQ"]
  C -- "third: marks<br/>it as sent" --> B
```

If the relay crashes after publishing, it sends the same message again later. So an outbox turns "once or never" into "at
least once". That is a better deal only when every consumer accepts a repeat, as
[Duplicates and conflicts](/beyond/duplicates-and-conflicts) explains.

## The promotions collection works like an outbox

Look at the Promotion worker again. The Promotion API saves a promotion with an empty `PublishedDateUtc`. A background
program finds the ones that are due, publishes a message, and fills in the date. That is a relay reading an outbox. The
promotion itself is the message that waits, and its date is the "sent" mark.

Two details make it work. The first is the receipt. The publisher asks RabbitMQ for
[confirms](/beyond/durable-messaging#knowing-that-it-arrived), so `Publish` returns only when RabbitMQ has the message.
Without them, the mark would promise something that nobody knows.

The second is a check for the promotion's own sale. After a crash between publishing and marking, the sale is already
running, and the rule "wait while the product is on sale" would make the promotion wait for itself. So the scheduler
looks for its own sale first:

```csharp
// An earlier pass published it and failed to mark it. Without the mark, the sale would never expire.
if (product.PromotionId == promotion.PromotionId)
{
    await promotionRepository.SetPublishedDateAsync(promotion.PromotionId!, cancellationToken);
    continue;
}
```

This check comes before the one for the end of the period. Suppose the worker crashes between the two steps and comes
back only after the promotion's end. The first pass finds the sale on the product and sets the mark. The next pass sees
a marked promotion whose time is over, and ends the sale.

What an outbox can't do is look past RabbitMQ. The mark says that RabbitMQ has the message, not that a worker got it.
The queues here vanish when their worker stops, so that last stretch needs
[messages that survive](/beyond/durable-messaging).

::: details Another way: compare instead of announce
The scheduler already reads both collections. It could ask a different question on each pass: "which products should be on
sale right now, and which are?" For every difference it would publish a message again, however many passes that takes. A
lost message would then heal itself within seconds, and no mark would be needed at all.

This is called [reconciliation](https://en.wikipedia.org/wiki/Reconciliation_(accounting)) when accountants do it, and it
suits rules that depend only on the current state. It costs a comparison of all current promotions on every pass, and it
needs handlers that accept many repeats.
:::

## An outbox for other changes

For a change to a product, there is no waiting record like the promotion. There are three common ways to add one in
MongoDB:

| Where the message waits | What it needs | The catch |
|---|---|---|
| In the product's own document | Nothing new: MongoDB writes one document [all or nothing](https://www.mongodb.com/docs/manual/core/write-operations-atomicity/) | `UpdateAsync` writes the whole product back, so it could erase a waiting message |
| In an `Outbox` collection | A [transaction](https://www.mongodb.com/docs/manual/core/transactions/) over two collections | Transactions need a replica set |
| Nowhere: a relay listens to MongoDB's [change streams](https://www.mongodb.com/docs/manual/changeStreams/) | A place to remember how far it read | Change streams need a replica set too |

A [replica set](https://www.mongodb.com/docs/manual/replication/) is a group of MongoDB servers that hold the same data.
The AppHost starts a single standalone server, where a transaction fails. Aspire can start a
[one-member replica set](https://aspire.dev/integrations/databases/mongodb/mongodb-host/) for development with
`WithReplicaSet()`, which it still calls experimental.

NCafe avoids the question. It stores every change as an event in an event store, and the
[event store is the outbox](https://fredimachado.github.io/NCafe/concepts/outbox). Its relay
[publishes, then acknowledges](https://fredimachado.github.io/NCafe/concepts/outbox#publish-then-acknowledge), and tries
again when RabbitMQ is away.

## What this project would add first

1. **Queues that outlive their worker,** for the two promotion messages. The scheduler already repeats what RabbitMQ did
   not get. What a stopped worker misses is the loss that remains, and
   [Messages that survive](/beyond/durable-messaging) goes through that change.
2. **A comparison like the one above,** if a lost message should heal without a person.

`ProductChangedMessage` does not need an outbox. Losing one costs a refresh, and the next change or page load brings the
right price. An outbox would earn its place with the first message that has no record waiting behind it and whose loss
costs something, such as an order.

<div class="deeper">

**Go deeper:** [Duplicates and conflicts](/beyond/duplicates-and-conflicts) shows what each handler does with a repeat.
[Promotion worker](/services/promotion-worker) walks through the whole scheduler.

</div>
