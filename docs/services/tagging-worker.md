# Tagging worker

::: tip In short
The Tagging worker puts the **Save** and **Flash Deal** tags on products and switches them off when the sale ends. It
hears the same two messages as the Product worker and knows nothing about it. This page shows how it computes the
saving, how it decides that a sale is a flash deal, and why it never deletes a tag.
:::

## The person with the stickers

Another colleague in the music shop has the roll of yellow and red stickers. When the call "the strings are on sale"
comes, they write **Save $3.00** on a yellow one and stick it on. If the sale is short, a red **Flash Deal** goes on
too.

Every sticker has the number of the sale on its back. When the call "that sale is over" comes, they look for stickers
with that number and turn them over, blank side out. They leave the **Best Seller** sticker alone, because no sale put
it there.

They do not talk to the person with the label printer. On a busy day the sticker may be on a few seconds before the new
price, or after it.

## The tag record

Tags are not part of the product. Each product has at most one document in the collection `ProductTags`, and all of its
tags are in one list there:

```json
{
  "Stockcode": "MG-002",
  "Tags": [
    {
      "Kind": "Promotion",
      "Category": "Save",
      "PromotionId": "665f1c2ab7e4d90c1f3a7b21",
      "IsEnabled": true,
      "Value": 3
    }
  ]
}
```

| Tag | `Kind` | Who adds it | `Value` |
|---|---|---|---|
| `Save` | `Promotion` | This worker | The saving |
| `FlashDeal` | `Promotion` | This worker | empty |
| `New`, `BestSeller`, `Clearance` | `Information` | An admin, through the [Product API](/services/api/products-and-tags) | empty |

`PromotionId` is the number on the back of the sticker. An admin's tag has an empty text there.

## How it starts

Its [`Program.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Tagging.Worker/Program.cs)
is the [Product worker's](/services/product-worker) with other commands in it. It subscribes to the same two messages
with its own prefix, so RabbitMQ gives it its own queues:

| Message | Queue | Command |
|---|---|---|
| `ProductPromotionMessage` | `tagging-worker/promotion.product_promotion_message` | `AddPromotionTagsCommand` |
| `ProductPromotionExpiredMessage` | `tagging-worker/promotion.product_promotion_expired_message` | `ExpirePromotionTagsCommand` |

After each command it publishes `ProductChangedMessage`, so open storefronts load the products again.

## A sale begins

```csharp
if (request.PromotionalPrice >= request.Price)
{
    throw new InvalidPromotionException(request.PromotionId, request.Price, request.PromotionalPrice);
}

var productTag = await _tagRepository.GetByStockcodeAsync(request.Stockcode, cancellationToken)
    ?? new ProductTag(request.Stockcode, []);

// The scheduler can publish the same promotion twice.
if (productTag.Tags.Any(tag => tag.PromotionId == request.PromotionId))
{
    return;
}

productTag.AddSaveTag(request.PromotionId, request.Price, request.PromotionalPrice);

if (request.EndDate.Subtract(DateTimeOffset.UtcNow).Days <= FlashDealDurationInDays)
{
    productTag.AddFlashDealTag(request.PromotionId);
}

await _tagRepository.SaveAsync(productTag, cancellationToken);
```

Source: [`AddPromotionTagsCommand.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Tags/Commands/AddPromotionTagsCommand.cs)

1. **Check the prices.** A "sale" that is not cheaper is refused. The Product worker refuses the same promotion with its
   own check, so neither price nor tags change.
2. **Load the tags**, or start an empty list.
3. **Stop here if the tags are already on.** The Promotion worker can publish the same promotion again when it could not
   write down that it had. The second message must not add a second sticker.
4. **Add the saving**: regular price minus sale price, both from the message. The worker does not read the product at
   all.
5. **Add Flash Deal** if the sale is short.
6. **Save.**

### What counts as a flash deal

`FlashDealDurationInDays` is 1, and the comparison is "less than or equal". You might expect "up to one day", and that
is not what it means. `Days` on a .NET time span is the number of **whole** days, with the rest cut off
([Microsoft Learn](https://learn.microsoft.com/dotnet/api/system.timespan.days)):

| Time left when the message arrives | `Days` | Flash deal? |
|---|---|---|
| 5 hours | 0 | Yes |
| 30 hours | 1 | Yes |
| 47 hours and 59 minutes | 1 | Yes |
| 48 hours | 2 | No |

So a flash deal is a sale with **less than two days** left. The sample data uses 47 hours for its three flash deals for
this reason.

Two consequences:

- **It is about the time left, not the length of the sale.** A sale planned for a week whose start was announced late,
  because the Promotion worker was stopped for six days, becomes a flash deal.
- **It is decided once.** A one-week sale does not turn into a flash deal on its last day. Nothing looks at it again
  until it ends.

## A sale ends

The handler loads the product's tags, switches off those with the promotion's number, and saves:

```csharp
internal void DisableTags(string promotionId)
{
    foreach (var tag in Tags.Where(t => t.PromotionId == promotionId))
    {
        tag.IsEnabled = false;
    }
}
```

An ending for a promotion that left no tags changes nothing. If the product has no tag record at all, the worker writes
"Product tag not found for stockcode" as a warning. In both cases the message counts as handled.

## Switched off, not deleted

A tag with `IsEnabled: false` stays in the database and is left out of every read. The repository does that in one
place, so neither the worker nor the Product API can show such a tag by mistake.

The record does not grow for ever, though. Saving combines the old list with the new one in
[`ProductTagEntity`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Tags/ProductTagEntity.cs):
a stored tag gives way to an incoming one of the same kind and category.

```mermaid
stateDiagram-v2
  [*] --> On: a sale begins
  On --> Off: the sale ends
  Off --> On: the next sale replaces it
```

So after a sale the last **Save** tag is still there, with its promotion and its amount. That is useful when you wonder
what happened. It is not a history, because the next sale replaces it. For a real history you would store each change on
its own. [Add a message and a consumer](/contributing/add-a-message) builds a small one for prices.

::: details Deeper: when a product gets two Save badges
The worker looks for tags of the **same** promotion before it adds any. It does not look for a **Save** tag of another
one. Normally that is enough, because only one sale at a time reaches it. Two cases break that:

- Two overlapping promotions got past the check in the [Promotion API](/services/promotion-api) at the same instant.
- The message that ends a sale never reached this worker. The old **Save** tag is then still on when the next sale
  begins.

The list then holds two **Save** tags that are both on, and the storefront shows both badges. The API computes the
amount from the current prices, so they even show the same number. When the running sale ends, only the tag with its
number goes off. The other one stays on.
:::

::: details Deeper: it does not check that the product exists
The Product worker refuses a message about a product that is not there. This worker creates a tag record for it. That
does no harm, since nobody asks for the tags of a product that is not in the list. The Promotion worker also skips
promotions for unknown products, so in practice the message is never sent.
:::

## When it fails

As in every consumer here, an error means a log entry and a dropped message, without a second try. The visible result is
milder than in the Product worker: a sale with the right price and no badge, or a **Save** badge that stays after the
sale. [Lost messages](/operations/lost-messages) explains how to repair both.

<div class="deeper">

**Go deeper:** [The GraphQL side](/services/api/graphql) shows how a tag becomes the text on a badge.
[One event, several consumers](/concepts/fan-out) explains why price and tags are two programs.

</div>
