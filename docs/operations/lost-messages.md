# Lost messages

::: tip In short
A sale starts or ends when two workers each receive a message. In this project a message can get lost, and nothing sends
it again. Then a sale never appears, or never goes away. This page shows the three ways it happens, how to see which
worker missed what, and how to repair it by hand.
:::

## A call into an empty room

In the music shop somebody calls out: "The sale on the strings is over!" The colleague with the label printer is in the
cellar and hears nothing. The one who called has already ticked it off on the calendar, so they will not call again. The
strings stay at $9.00, today and next month.

Nobody made a mistake that you could point at. The call was made, and the calendar says so. You only find out by looking
at the shelf.

## Three ways to lose one

| How | What is lost |
|---|---|
| **The worker was not there.** A queue lives only as long as its worker is connected. RabbitMQ drops a message that finds no queue, and does not tell the sender | Every message sent while the worker is away |
| **The queue went away with messages in it.** The worker stopped, its connection broke, or RabbitMQ restarted | What was waiting, and the message that was being handled |
| **The handler failed.** The worker tells RabbitMQ to drop the message, and there is no [dead-letter queue](https://www.rabbitmq.com/docs/dlx), a place for failed messages | That message, for that worker |

Each worker has its own queues, so one of them can miss a message that the other one got.

This is called **at most once** delivery: a message that is sent once arrives once or not at all. The library's defaults
for a queue declared with only a name lead to it, and [The messaging code](/services/messaging-library) goes through
them.

A message that was never sent is not on the list. The Promotion worker waits until RabbitMQ confirms a message, and
marks the promotion only after that. If RabbitMQ is away, the promotion stays unmarked, and the next pass
[tries again](/services/promotion-worker#publish-first-then-mark).

::: details The one message that may get lost
`ProductChangedMessage` tells the Product API to signal the storefronts. If it is lost, the data is still right, and an
open page is out of date until the next signal or a reload. It needs no repair.
:::

## What the shop looks like

| Missed by | A lost start | A lost end |
|---|---|---|
| Both | Nothing happens. Regular price, no badge | The sale stays, price and badge |
| Only the Product worker | A **Save** badge at the regular price | No badge, but **still the sale price** |
| Only the Tagging worker | The sale price without a badge | The regular price with an old badge |

A lost start is over when the planned end comes: the message about the end switches off any badge and takes back any sale
price. A lost end stays. No timer looks at it again.

## How to notice

Often a person sees it first. To know for sure, look at the three records of the product.
[Look inside](/run/look-inside) shows how to open a MongoDB shell. Then:

```js
db.Promotions.find({ Stockcode: "MG-002" }).sort({ StartDateUtc: -1 })
db.Products.findOne({ Stockcode: "MG-002" })
db.ProductTags.findOne({ Stockcode: "MG-002" })
```

Take the `_id` of the promotion you are looking into and compare. Give a sale that has just started or ended a few
seconds first.

| The promotion | The product or its tags | Verdict |
|---|---|---|
| `PublishedDateUtc` is `null` | Any | Not announced yet. Check that the Promotion worker runs, and look for "Promotion pass failed." in its log |
| `PublishedDateUtc` set, `PublishedExpiry` is `null`, end ahead | Product has another `PromotionId`, or `null` | The Product worker missed the start |
| The same | No `Save` tag with this `PromotionId` | The Tagging worker missed the start |
| `PublishedExpiry` is `true` | Product still has this `PromotionId` | The Product worker missed the end |
| `PublishedExpiry` is `true` | A tag with this `PromotionId` has `IsEnabled: true` | The Tagging worker missed the end |

The logs say why. In the worker that missed it, look for "Error while handling message." around that time. If there is
an error, the worker had the message and dropped it, and the reason is in the entry. If the reason is a broken rule,
such as a sale price that is no longer below the regular one, sending the message again gives the same error. If there
is no entry at all, the message never arrived.

[What to watch in production](/beyond/monitoring) has queries that search all products at once.

## What does not help

These are the things you would try first when a price did not follow:

| You try | The price missed the start | The price missed the end |
|---|---|---|
| Create the promotion again | Refused. The lost one still covers that time | Refused. The product is still on sale |
| Click **Stop** | Refused. The product is not on sale | "Promotion stopped", and nothing happens |
| Edit the price in the Admin area | Works, but makes no sale | Changes the regular price. The sale price stays |
| Restart the workers | Nothing changes | Nothing changes |

**Stop** is the misleading one. It moves a promotion's end to now, but only if the end is still ahead. Here it has
passed, so there is nothing to move, and the answer is still 200.

## Repair it

Which repair fits depends on what was missed:

| Missed | By whom | Repair |
|---|---|---|
| The end | Either worker, or both | [Clear the mark for the end](#a-lost-end-the-sale-stays) |
| The start | Both workers, or only the Product worker | [Clear the mark for the start](#a-lost-start-the-sale-never-appears) |
| The start | Only the Tagging worker | [Send the message to that worker](#only-the-tagging-worker-missed-the-start) |

Before you start, make sure that all three workers are running and that the five queues exist on RabbitMQ's management
page. Otherwise the repeated message is lost too.

### A lost end: the sale stays

Take away the mark that says the end was announced:

```js
db.Promotions.updateOne({ _id: "<promotion id>" }, { $set: { PublishedExpiry: null } })
```

The id is plain text, so do not wrap it in `ObjectId(...)`. On its next pass, within about ten seconds, the Promotion
worker finds a promotion that has ended and was not announced, and announces it to both workers.

This is safe whichever worker missed it. A tag that is already off stays off. If the price is back already, the Product
worker logs an `InvalidWasPriceException` and changes nothing. If another sale is running by now, it logs a warning and
leaves that sale alone.

### A lost start: the sale never appears

If both workers missed it, or only the Product worker did, clear the other mark:

```js
db.Promotions.updateOne({ _id: "<promotion id>" }, { $set: { PublishedDateUtc: null } })
```

The next pass announces the sale to both workers, as long as its end is still ahead. If the Tagging worker had the
message the first time, the product has the tags of this promotion already, and it adds nothing.

::: details Why this does not bring back a lost badge
Suppose only the Tagging worker missed the start, so the product has the sale price already. If you clear
`PublishedDateUtc` now, the next pass finds this promotion's own sale on the product. It takes that as proof that the
start was announced, sets the mark again and sends nothing. The badge stays away, and nothing is broken.
:::

### Only the Tagging worker missed the start

Send the message again, to that worker only.

1. Open RabbitMQ's management page at `http://localhost:45672` and log in as [Look inside](/run/look-inside) describes.
2. On **Queues and Streams**, open the queue `tagging-worker/promotion.product_promotion_message`.
3. Under **Publish message**, put this in **Payload**, with the values of your promotion, and publish it:

```json
{
  "PromotionId": "<promotion id>",
  "Stockcode": "MG-002",
  "Price": 12.00,
  "PromotionalPrice": 9.00,
  "EndDate": "2026-12-31T18:00:00Z"
}
```

`Price` is the **regular** price. The product is on sale, so take its `WasPrice`. The names must be written exactly like
this. Do it only while the end is ahead. The promotion still has its mark, so the end will be announced as usual.

There is also a way without any of this: click **Stop**, wait until the regular price is back, and create the promotion
again.

### Start over

On your own machine the [seed script](/run/seed-data) is the quickest repair. It deletes **all** products, promotions
and tags, your own included, and creates the sample data again. The new sales travel the same way as every other, so the
workers must be running.

## Preventing it

Repairing by hand works for one sale on one machine. A real shop would change two things: queues that stay when a worker
is away, and a second try when a handler fails. [Messages that survive](/beyond/durable-messaging) covers both. A third
thing is in place already, a mark that is set only after the message is safely at RabbitMQ.
[The outbox](/beyond/outbox) explains what it protects.

<div class="deeper">

**Go deeper:** [What happens when a part fails](/operations/failures) shows which failures lead here.
[Messages](/reference/messages) lists every field and queue name.

</div>
