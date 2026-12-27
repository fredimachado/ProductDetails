# Product worker

::: tip In short
The Product worker is the only program that starts and ends a sale price. It waits for two messages. For "a promotion
has begun" it puts the sale price on the product and keeps the regular one next to it. For "a promotion has ended" it
puts the regular price back. Most of its code is about refusing: a sale on top of a sale, a sale that costs more, and
an ending that belongs to another sale.
:::

## The person with the label printer

A colleague in the music shop hears "the strings are on sale for 9 dollars". They print a new shelf label: $9.00 in big
figures, and $12.00 in small ones, crossed out. On the back they write a number, the line of the sale calendar this
label came from.

Later they hear "the sale from line 7 is over". They turn the label around. If it says 7, the crossed-out price becomes
the price again. If it says 8, they leave it alone, because another sale is running by now and its label must stay.

Those three pieces are three fields of a product:

| Field | Not on sale | On sale |
|---|---|---|
| `Price` | The regular price | The sale price |
| `WasPrice` | empty | The regular price |
| `PromotionId` | empty | The promotion that set this price |

`Price` is always what the customer pays. A product is on sale exactly when `WasPrice` is filled in.

## How it starts

The worker has no loop of its own and no web address. Its
[`Program.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Worker/Program.cs) connects
two message types with the code to run for each. This is the one for an ending:

```csharp
.Subscribe<ProductPromotionExpiredMessage>(async (services, message) =>
{
    var mediator = services.GetRequiredService<IMediator>();
    await mediator.Send(new ExpirePromotionPriceCommand(message.PromotionId, message.Stockcode));
    await services.GetRequiredService<IBusPublisher>().Publish(new ProductChangedMessage(message.Stockcode));
});
```

The one for a beginning looks the same and sends an `AddPromotionPriceCommand`. So each handler does two things: change
the product, then announce that it changed. The announcement travels to the
[Product API](/services/api/live-updates), which tells the open storefronts to load the products again.

Each message type gets its own queue:

| Message | Queue |
|---|---|
| `ProductPromotionMessage` | `productdetails-worker/promotion.product_promotion_message` |
| `ProductPromotionExpiredMessage` | `productdetails-worker/promotion.product_promotion_expired_message` |

The [Tagging worker](/services/tagging-worker) has two queues of its own for the same messages, so each worker gets
every message. [One event, several consumers](/concepts/fan-out) explains the idea.

## A sale begins

```mermaid
flowchart TB
  M["ProductPromotionMessage"] --> A{"Product exists?"}
  A -- "no" --> X["Error in the log, message dropped"]
  A -- "yes" --> B{"Already on sale?"}
  B -- "yes" --> X
  B -- "no" --> C{"Sale price below the current price?"}
  C -- "no" --> X
  C -- "yes" --> D["Swap the prices and save"]
  D --> E["Publish ProductChangedMessage"]
```

The handler loads the product, calls one method on it and saves it. The rules are in that method:

```csharp
internal void SetPromotionalPrice(decimal promotionalPrice, string promotionId)
{
    // Applying a second sale would overwrite WasPrice with the sale price and lose the regular price.
    if (WasPrice is { } wasPrice)
    {
        throw new ProductAlreadyOnSaleException(Stockcode, Price, wasPrice);
    }

    if (promotionalPrice >= Price)
    {
        throw new InvalidPromotionException(promotionId, Price, promotionalPrice);
    }

    WasPrice = Price;
    Price = promotionalPrice;
    PromotionId = promotionId;
}
```

Source: [`Product.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Products/Product.cs)

The first check protects the regular price. Say the strings cost $12 and are on sale for $9. A second sale at $8 would
store $9 as the "was price". When it ended, the strings would cost $9 for good, and nobody could tell what they used to
cost.

It also makes a repeated message harmless. The Promotion worker marks a promotion after RabbitMQ has the message. If
that mark fails, its next pass can publish the promotion again. The second message then finds the product on sale and is
refused.

Before a message is sent, others have already looked. The Promotion API checks that the product exists, is not on sale
and costs more than the sale price. The Promotion worker checks the first two again. This worker still checks all three,
because time passes in between. The product in the database when the message arrives is what counts, not the product as
it was when somebody filled in a form.

::: details The regular price in the message is not used
The message carries `Price`, the regular price at the time of the announcement. The command takes it over, and its
handler never reads it. It uses the price stored on the product at that moment. If an admin changes the regular price
in the second between the two, the newer one ends up in `WasPrice`, which is what you want. The Tagging worker does use
the `Price` from the message.
:::

## A sale ends

```csharp
internal bool DisablePromotionalPrice(string promotionId)
{
    // PromotionId is null for sales applied before products recorded it; those revert as before.
    if (PromotionId is not null && PromotionId != promotionId)
    {
        return false;
    }

    if (WasPrice is null || WasPrice.Value <= 0)
    {
        throw new InvalidWasPriceException(Stockcode, WasPrice);
    }

    Price = WasPrice.Value;
    WasPrice = null;
    PromotionId = null;
    return true;
}
```

The three possible results:

| The product is | Result |
|---|---|
| On this promotion | The regular price returns |
| On another promotion | Nothing changes, and a warning goes to the log |
| Not on sale | An `InvalidWasPriceException` in the log. Nothing changes |

The second row is what the number on the back of the label is for. Without it, a late "has ended" message from an old
sale would end the sale that is running now.

An admin may have changed the regular price during the sale. Then `WasPrice` holds the new one, and that is what the
product returns to. [Products and tags](/services/api/products-and-tags) shows that side.

Even when nothing changed because another sale is running, the worker still publishes `ProductChangedMessage`. The
storefronts fetch the list once more and find it the same.

## When a message is refused

Every refusal above is an exception. The messaging code catches it, writes "Error while handling message." to the log
with the reason, and tells RabbitMQ to drop the message. It is not tried again.

For a broken rule that is right. A sale price above the regular price will be just as wrong in a minute. For a passing
problem it is a loss. If MongoDB does not answer when the message arrives, the sale never gets its price, although a
second try a minute later would have worked. The code treats both the same.

The other worker does not notice. If this one fails and the Tagging worker succeeds, the product gets a **Save** badge
at its regular price. [Lost messages](/operations/lost-messages) shows how to see and repair that, and
[Messages that survive](/beyond/durable-messaging) how to tell the two kinds of failure apart.

::: details Deeper: saved, but not announced
Saving and announcing are two steps here too. If the worker saves the product and RabbitMQ fails before
`ProductChangedMessage` is out, the price is right in the database and open storefronts are not told. They show the old
price until the next signal, or until someone reloads the page. The message counts as failed and is dropped, which does
no further harm, because its work was done.
:::

::: details Deeper: two writers of one product
This worker and the Product API both change products by reading the whole record and writing all of its fields back. If
an admin saves a product in the same instant, the later write wins and the other change disappears. The worker handles
one message of each type at a time, but nothing coordinates it with the API.
[Duplicates and conflicts](/beyond/duplicates-and-conflicts) shows the fix.
:::

<div class="deeper">

**Go deeper:** [Tagging worker](/services/tagging-worker) does the other half of the same event.
[Follow one promotion](/guide/follow-a-promotion) shows how the halves come together on the screen.

</div>
