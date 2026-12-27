# The outbox

::: tip In short
Several programs here do two things in a row: they save something in MongoDB, then they tell RabbitMQ about it. A crash
between the two leaves a saved change that nobody hears about, or an announced one that never happened. An outbox closes
that gap by saving the message together with the change and sending it afterwards. This project has no outbox, but its
promotions collection is already close to being one.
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
await promotionRepository.SetPublishedDateAsync(promotion.PromotionId!, cancellationToken);
await publisher.Publish(new ProductPromotionMessage(
    promotion.PromotionId!,
    promotion.Stockcode,
    product.Price,
    promotion.PromotionalPrice,
    promotion.EndDateUtc));
```

Source: [`PromotionScheduler.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Promotions/PromotionScheduler.cs)

It marks first and publishes second. That choice means a message is sent once or never, and never twice. Here is what
"never" looks like:

| What fails | What is left behind |
|---|---|
| The mark | Nothing was saved or sent. The next pass tries again. |
| Publishing a start | The promotion counts as published, but the price never changes. |
| Publishing an expiry | The promotion counts as expired, but the product stays on sale. |

An error in either step also ends the program, because the [worker's loop](/services/promotion-worker) catches nothing.
Something has to start it again before there is a next pass.

The two "never" cases are hard to repair from the Admin area:

- **A lost start.** Mia creates the promotion again and gets an error, because the lost one still covers those days.
  **Stop** doesn't help either: the product is not on sale.
- **A lost expiry.** The product stays at $9.00. **Stop** answers OK but changes nothing, because the end is already in
  the past. Every later promotion for the strings waits, because the scheduler never starts a sale on a product that is
  still on sale.

## The gap in the two workers

The Product worker and the Tagging worker save their part and then publish `ProductChangedMessage`, which makes the
storefront refresh. If that publish fails, the new price is stored and correct, but open browsers don't show it until
something else triggers a refresh or the visitor reloads.

The same kind of gap costs a whole sale in one place and a refresh in the other. That difference decides how much effort
each deserves.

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

## The promotions collection is almost an outbox

Look at the Promotion worker again. The Promotion API saves a promotion with an empty `PublishedDateUtc`. A background
program finds the ones that are due, fills in the date and publishes a message. That is a relay reading an outbox, with
the last two steps in the wrong order.

Swapping them needs one more change. After a crash between publishing and marking, the sale is already running, and the
scheduler's rule "wait while the product is on sale" would make the promotion wait for itself. So the rule has to
recognize its own sale first:

```csharp
// Not in the repository. Needs publisher confirms and handlers that accept a repeat.
if (product.PromotionId == promotion.PromotionId)
{
    await promotionRepository.SetPublishedDateAsync(promotion.PromotionId!, cancellationToken);
    continue;
}

// ... the waiting rule, as it is today ...

await publisher.Publish(new ProductPromotionMessage(
    promotion.PromotionId!,
    promotion.Stockcode,
    product.Price,
    promotion.PromotionalPrice,
    promotion.EndDateUtc));
await promotionRepository.SetPublishedDateAsync(promotion.PromotionId!, cancellationToken);
```

The swap works only with [publisher confirms](/beyond/durable-messaging#knowing-that-it-arrived). Without them, "publish"
returns before anyone knows whether RabbitMQ has the message, and the mark would again promise something unknown.

One case stays open. If the worker crashes between the two steps and is still down when the promotion ends, the scheduler
finds a promotion that is over and has no mark. It skips it as one that never started, and nothing ends the sale. So the
pass that ends sales must also look for products whose `PromotionId` belongs to such a promotion.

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

1. **Handlers that accept a repeat.** Without them, the next step replaces lost sales with double stickers.
2. **Confirms in the publisher, then the swap in `PromotionScheduler`,** for starts and for expiries.
3. **A `try` around each pass of the loop,** so that a failed publish is logged and tried again a few seconds later
   instead of ending the program.

That is all. `ProductChangedMessage` does not need an outbox. Losing one costs a refresh, and the next change or page
load brings the right price.

<div class="deeper">

**Go deeper:** [Duplicates and conflicts](/beyond/duplicates-and-conflicts) makes the handlers ready for this change.
[Promotion worker](/services/promotion-worker) walks through the scheduler as it is today.

</div>
