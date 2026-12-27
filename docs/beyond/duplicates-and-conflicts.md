# Duplicates and conflicts

::: tip In short
Two different problems end with the same symptom, a product in the wrong state. A duplicate is one message handled twice.
A conflict is two programs changing the same product at the same moment, where the last one to write wins and the other
change disappears. The first needs handlers that notice a repeat. The second needs a version number or an update with a
condition.
:::

## One shelf label, two people

Mia takes the label for the strings to the desk to fix a typo in the name. Meanwhile a helper puts a new label on the
shelf: $9.00, was $12.00. Then Mia comes back and puts the corrected label in its place. The typo is gone, and so is the
sale. Neither of them did anything wrong. Mia worked from a label that was a minute old.

The other problem is a helper who finds the same note twice, "put a Save sticker on the strings", and sticks on two.

## The same message twice

This is what each handler does today if its message arrives a second time:

| Message | Handler | The second time |
|---|---|---|
| Start | Product worker | Throws `ProductAlreadyOnSaleException`. The price is right. |
| Start | Tagging worker | Adds a second **Save** tag, and a second **Flash Deal** tag if there was one. |
| Expired | Product worker | Throws `InvalidWasPriceException`. The price is right. |
| Expired | Tagging worker | Finds nothing to disable and saves the same tags. |

The second row is the visible one. `AddSaveTag` always adds, without looking at what is there:

```csharp
internal void AddSaveTag(string promotionId, decimal price, decimal promotionalPrice)
{
    var saveAmount = price - promotionalPrice;

    Tags = [.. Tags, new Tag(TagKind.Promotion, TagCategory.Save, promotionId, saveAmount)];
}
```

Source: [`ProductTag.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Tags/ProductTag.cs)

The storefront shows up to two **Save** tags under a price, so a visitor would see "Save $3.00" twice. Both disappear when the
sale ends, because the tags are switched off by promotion ID.

Late is worse than twice. A copy of the start message that arrives **after** the sale has ended finds a product at its
regular price. It starts the sale again, and nothing will end it.

### Why it hardly happens today

RabbitMQ delivers a message again when a consumer leaves without answering. Here the queue is deleted in that same
moment, so there is no second delivery. And the Promotion worker marks a promotion before it publishes, so it never
publishes one twice.

In other words, the project avoids duplicates by accepting lost messages. The fixes in
[Messages that survive](/beyond/durable-messaging) and [The outbox](/beyond/outbox) turn that around, and
[a second Promotion worker](/beyond/scaling) does it by accident. This page's changes have to come first.

### Handlers that accept a repeat

A handler is **idempotent** when running it twice leaves the same result as running it once
([Wikipedia](https://en.wikipedia.org/wiki/Idempotence)). The simplest way is to look at the stored state before changing
it. For the price:

```csharp
// Not in the repository.
if (product.PromotionId == request.PromotionId)
{
    return; // This promotion is already applied.
}

if (request.EndDate <= timeProvider.GetUtcNow())
{
    return; // Too late: the sale is over.
}

product.SetPromotionalPrice(request.PromotionalPrice, request.PromotionId);
```

`EndDate` is in the message already. The command would have to carry it, and the handler would need the clock. The
Tagging worker can make the same two checks, with `Tags.Any(t => t.PromotionId == request.PromotionId)`.

::: details The case these two checks miss
Mia stops a sale early, on Tuesday instead of Sunday. The end moves in the database, but the start message still says
Sunday. A copy that arrives on Wednesday passes both checks and starts the sale again.

To catch it, the product has to remember which promotions it has finished with, for example in a list of IDs that the
expiry adds to. The check becomes "is this promotion applied or finished?" and no longer depends on the clock.
:::

## The lost update

Now the label on the desk. The Product API and the Product worker both read a product, change it in memory and write it
back. When the two overlap, this can happen:

```mermaid
sequenceDiagram
  participant A as Product API
  participant M as MongoDB
  participant W as Product worker
  A->>M: read MG-002
  M-->>A: 12.00, not on sale
  W->>M: read MG-002
  M-->>W: 12.00, not on sale
  W->>M: write 9.00, was 12.00, promotion ID
  A->>M: write new name, 12.00, no was price, no promotion ID
```

The write at the end contains everything the API knew, not only the name:

```csharp
await Db.Update<ProductEntity>()
    .Match(p => p.Stockcode == product.Stockcode)
    .ModifyWith(entity)
    .ExecuteAsync(cancellationToken);
```

Source: [`ProductRepository.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Products/ProductRepository.cs)

`ModifyWith` sets every field of the product to the value in `entity`, including the empty ones. So the sale is erased,
and the traces of it stay around:

- The strings cost $12.00 again, but the **Save** tag is still there until the promotion's end.
- **Stop** answers that the product is not on sale.
- At the end, the Product worker finds no sale to end and throws `InvalidWasPriceException`.

In the other order, the worker's write erases Mia's new name. The gap between a read and a write lasts only as long as
two trips to the database, so this is rare. Rare problems of this kind are the hardest to explain afterwards.

::: details An old form on Mia's screen is not the problem
The Edit form may have been open for an hour, and that is mostly fine. The API reads the product again when Mia clicks
**Save product**, and `Revise` treats the price in the form as the regular price. If a sale began in the meantime, it keeps the
sale price and changes only the "was" price.

Two admins with the same form open do overwrite each other's name and description, because the form sends all fields.
Nothing tells the second one.
:::

## Two ways to prevent it

### Write only what you change, with a condition

MongoDB changes one document in one step, and an update can carry a condition. The worker could set its three fields, and
only if the product still looks the way the rule expects:

```csharp
// Not in the repository.
var result = await Db.Update<ProductEntity>()
    .Match(p => p.Stockcode == stockcode && p.WasPrice == null && p.Price == regularPrice)
    .Modify(p => p.Price, salePrice)
    .Modify(p => p.WasPrice, regularPrice)
    .Modify(p => p.PromotionId, promotionId)
    .ExecuteAsync(cancellationToken);

var applied = result.ModifiedCount == 1;
```

The project does this in one place already. `EndAsync` moves a promotion's end only if the new end is earlier, so
stopping twice keeps the first time.

This helps only if the API stops writing the whole product too. Every writer has to follow the rule, and each kind of
change needs its own update.

### A version number

The general answer is [optimistic concurrency](https://en.wikipedia.org/wiki/Optimistic_concurrency_control). Each product
gets a version. Every write says which version it read, and goes through only if that is still the current one:

```csharp
// Not in the repository. The entity carries product.Version + 1.
var result = await Db.Update<ProductEntity>()
    .Match(p => p.Stockcode == product.Stockcode && p.Version == product.Version)
    .ModifyWith(entity)
    .ExecuteAsync(cancellationToken);

if (result.MatchedCount == 0)
{
    throw new ProductConflictException(product.Stockcode);
}
```

Whoever comes second learns that something changed. The worker can read the product again and repeat its work at once. The
API can do the same, or answer [409 Conflict](https://developer.mozilla.org/docs/Web/HTTP/Reference/Status/409) and let
Mia look. If the version also travels to the Edit form and back, two admins can no longer overwrite each other unseen.

Products that are already stored have no `Version` field, and a missing field does not equal 0. A
[migration](/services/db-migration) has to add it first.

## Two more races

**Tags.** Saving tags also reads, combines and writes. If Mia adds **Best Seller** while the Tagging worker is ending a
sale, Mia's request may hold a copy of the tags where **Save** is still switched on, and write it back. The product then
keeps a **Save** tag at its regular price. A version on `ProductTags` fixes that as well.

**Overlapping promotions.** The Promotion API looks for an overlap and then inserts. Two requests at the same moment can
both find nothing. MongoDB can't help with an index, because a unique index compares values, not periods. If the
second one starts later, it waits until the first sale is over, and may then begin when Mia no longer expects it. If both
are due in the same pass, the Promotion worker can announce both. The Product worker refuses the second, but the product
shows two **Save** tags. The usual cure is to give both requests something to collide on, such as a version on one
document per product.

## What this project would add first

1. **The "already applied" and "already over" checks** in the two start handlers. They are a few lines each, easy to
   test with the existing fakes, and the other pages in this part depend on them.
2. **A `Version` on `Products`,** with a retry in the Product worker.
3. **The same on `ProductTags`.**

<div class="deeper">

**Go deeper:** NCafe has both halves running: [handlers that accept a
repeat](https://fredimachado.github.io/NCafe/concepts/idempotency#how-each-handler-does-it) and
[versions with a 409 answer](https://fredimachado.github.io/NCafe/concepts/concurrency#optimistic-concurrency),
including [conflicts inside message
handlers](https://fredimachado.github.io/NCafe/concepts/concurrency#conflicts-inside-message-handlers).

</div>
