# Messages

::: tip In short
Three messages travel between the programs. Two say that a promotion has begun or ended, and one says that a product
changed. This page lists their fields, the exact names in RabbitMQ, who sends and who receives each one, and the
settings of the queues.
:::

A **message** is a small note that one program leaves for others at [RabbitMQ](https://www.rabbitmq.com/), without
waiting for an answer. [Messaging with RabbitMQ](/concepts/messaging) explains the terms, and
[The messaging code](/services/messaging-library) shows how the names below are made.

## All three at a glance

| Message | Exchange | Sent by | Received by |
|---|---|---|---|
| `ProductPromotionMessage` | `promotion` | Promotion worker | Product worker, Tagging worker |
| `ProductPromotionExpiredMessage` | `promotion` | Promotion worker | Product worker, Tagging worker |
| `ProductChangedMessage` | `product` | Product worker, Tagging worker | Product API |

```mermaid
flowchart TB
  PW["Promotion worker"] --> X1(["exchange promotion"])
  X1 --> W["Product worker"]
  X1 --> T["Tagging worker"]
  W --> X2(["exchange product"])
  T --> X2
  X2 --> A["Product API"]
```

## ProductPromotionMessage

A promotion has begun. The Product worker lowers the price, and the Tagging worker adds the tags.

| Field | Type | What it is |
|---|---|---|
| `PromotionId` | text | The id of the promotion's record |
| `Stockcode` | text | The product |
| `Price` | number | The product's regular price, read just before sending |
| `PromotionalPrice` | number | The sale price |
| `EndDate` | date and time | When the promotion ends, in UTC |

```json
{
  "PromotionId": "6750a1f2c3d4e5f60718293a",
  "Stockcode": "MG-001",
  "Price": 20.5,
  "PromotionalPrice": 18.9,
  "EndDate": "2026-12-29T14:00:00+00:00"
}
```

- Routing key: `product_promotion_message`
- Source: [`ProductPromotionMessage.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Messages/ProductPromotionMessage.cs)

`EndDate` is there for one reason: the Tagging worker needs it to decide whether the sale is a flash deal. Nobody uses
the message to end the sale. That is what the next one is for.

## ProductPromotionExpiredMessage

A promotion that had begun is now over, because its time ran out or because somebody stopped it. The Product worker
restores the regular price, and the Tagging worker switches the promotion's tags off.

| Field | Type | What it is |
|---|---|---|
| `PromotionId` | text | The id of the promotion's record |
| `Stockcode` | text | The product |

```json
{
  "PromotionId": "6750a1f2c3d4e5f60718293a",
  "Stockcode": "MG-001"
}
```

- Routing key: `product_promotion_expired_message`
- Source: [`ProductPromotionExpiredMessage.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Messages/ProductPromotionExpiredMessage.cs)

The id matters here. The Product worker restores the price only if this promotion is the one that lowered it.

## ProductChangedMessage

A worker has finished with a product. The Product API passes the news on to every open storefront page.

| Field | Type | What it is |
|---|---|---|
| `Stockcode` | text | The product |

```json
{ "Stockcode": "MG-001" }
```

- Routing key: `product_changed_message`
- Source: [`ProductChangedMessage.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Messages/ProductChangedMessage.cs)

Each worker sends one after every promotion message that it handled without an error, so a sale that begins causes two.
It is also sent when the worker decided to leave the product alone. The Product API ignores the stock code, because its
signal to the pages carries no data. Changes made through the Product API itself do not use this message. The API tells
the pages directly.

## Exchanges

| Exchange | Type | Survives a RabbitMQ restart | Declared by |
|---|---|---|---|
| `promotion` | topic | Yes | Promotion worker, Product worker, Tagging worker |
| `product` | topic | Yes | Product worker, Tagging worker, Product API |

Senders and receivers both declare the exchange with the same settings, so it does not matter which one starts first.

## Queues

Each receiver has a queue of its own for each message. The name is the program's `queuePrefix`, a slash, the exchange, a
dot and the routing key.

| Queue | Read by |
|---|---|
| `productdetails-worker/promotion.product_promotion_message` | Product worker |
| `productdetails-worker/promotion.product_promotion_expired_message` | Product worker |
| `tagging-worker/promotion.product_promotion_message` | Tagging worker |
| `tagging-worker/promotion.product_promotion_expired_message` | Tagging worker |
| `productdetails-api/product.product_changed_message` | Product API |

The code gives only the name, so the settings are the defaults of RabbitMQ.Client 7.2.2:

| Setting | Value | Effect |
|---|---|---|
| `durable` | `false` | The queue is gone after a RabbitMQ restart |
| `exclusive` | `true` | It belongs to one connection and disappears with it |
| `autoDelete` | `true` | It is deleted when its last reader leaves |
| `arguments` | none | No dead-letter exchange, no expiry, no length limit |

A queue exists only while its program is running and connected. A message sent while the program is away is not kept.
See [Lost messages](/operations/lost-messages).

The receivers take one message at a time from each queue (a prefetch of 1) and confirm it after the handler has
finished. If the handler fails, the message is refused without being put back, and it is gone.

## What to expect as a receiver

- **RabbitMQ has every message that was sent.** The sender waits until RabbitMQ confirms it, and gets an exception if
  that does not happen. RabbitMQ also confirms a message that no queue takes.
- **The two promotion messages can come twice.** The Promotion worker marks a promotion after sending. If the mark
  fails, the next pass can send the message again. Both receivers leave the product as it is when that happens. See
  [Duplicates and conflicts](/beyond/duplicates-and-conflicts).

## What else travels with a message

RabbitMQ carries a few **properties** next to the body:

| Property | Value |
|---|---|
| `message_id` | A new random id, 32 hex digits. The receivers do not check it. |
| `correlation_id` | Another new random id. It does not connect related messages. |
| `timestamp` | When it was sent, in whole seconds |
| `traceparent`, a header | The id of the current trace, added by the RabbitMQ library for [Observability](/concepts/observability) |

The code does not set a delivery mode, so RabbitMQ keeps messages in memory and does not promise to write them to disk.
No content type is set either. The body is JSON in UTF-8, with property names written as in C#.

::: details Changing a message
Both sides use the same C# record, so a change reaches them together when everything is rebuilt. During a rolling
update, old and new programs run side by side. A new field is then harmless: the old side ignores it, and the new side
sees a default value in old messages. Renaming a field is not harmless, because the other side finds nothing under the
name it knows. Renaming the class changes the routing key as well.
:::

<div class="deeper">

**Go deeper:** [Add a message and a consumer](/contributing/add-a-message) walks through adding a fourth message, and
[Messages that survive](/beyond/durable-messaging) shows what to change so that none is lost.

</div>
