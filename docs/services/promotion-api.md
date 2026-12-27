# Promotion API

::: tip In short
The Promotion API has two endpoints: create a promotion and stop one. It checks the request, writes a record in MongoDB
and is done. It never changes a price and never sends a message. That is why a sale appears a few seconds after you
click, and why "stop" does something smaller than its name suggests.
:::

## The sale calendar

In the back office of the music shop hangs a calendar. Whoever plans a sale writes on it: "`MG-002`, 9 dollars, from now
until Friday." Writing on the calendar changes nothing on the shelves. A colleague walks past every few seconds, looks
at what is due, and passes the word to the people with the label printer and the stickers.

The Promotion API is the pen and the rules for writing. It refuses a line that makes no sense, such as two sales on the
same strings for the same days. The colleague is the [Promotion worker](/services/promotion-worker).

A **promotion** is a line on that calendar, the stored record. A **sale** is what the visitor sees.

## What it is made of

It is the smallest of the services.
[`Program.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Promotion.Api/Program.cs) sets
up MongoDB, the same admin tokens as the [Product API](/services/api/), and the two endpoints. It listens on port 5110.

| Endpoint | Body | What it writes |
|---|---|---|
| `POST /promotions` | `stockcode`, `promotionalPrice`, `startDateUtc`, `endDateUtc` | A new record in `Promotions` |
| `POST /promotions/stop` | `stockcode` | An earlier end on one record |

Both need an admin token, which you get from the Product API's [login](/services/api/login). Both answer 200 with an
empty body. There is no endpoint that lists promotions. The Admin area works out what is on sale from the products
themselves.

The code has nothing to do with RabbitMQ, although the AppHost makes this API wait for it at the start. A promotion can
be created while RabbitMQ is stopped.

## Creating a promotion

First the **validator** checks the fields on their own, without the database:

| Field | Rule |
|---|---|
| `stockcode` | 2 to 10 characters |
| `promotionalPrice` | More than 0 |
| `endDateUtc` | In the future, and after `startDateUtc` |

The start may be in the past. The Admin form sends the browser's current time, which is a moment ago when it arrives,
and the sample data script uses "one minute ago" on purpose. Both mean "start at the next chance".

Then the **handler** checks the shop's rules, which need the database:

```mermaid
flowchart TB
  A["Create a promotion"] --> B{"Another promotion for this product in the same period?"}
  B -- "yes" --> E1["400: overlaps"]
  B -- "no" --> C{"Does the product exist?"}
  C -- "no" --> E2["400: not found"]
  C -- "yes" --> D{"On sale now, and the new one starts now?"}
  D -- "yes" --> E3["400: already on sale"]
  D -- "no" --> P{"Is the sale price below the regular price?"}
  P -- "no" --> E4["400: price too high"]
  P -- "yes" --> F["Save the promotion"]
```

### Rule 1: no overlap

Two periods overlap when each one begins before the other ends. The query says exactly that:

```csharp
.Match(p => p.Stockcode == stockcode && startDateUtc < p.EndDateUtc && endDateUtc > p.StartDateUtc)
```

A sale that ends at 18:00 and another that starts at 18:00 are allowed, because the comparison is "less than", not "less
than or equal".

The query looks at every promotion of the product, whatever became of it. That has a side effect: a promotion that was
stored but never reached the shelves still blocks its period. [Lost messages](/operations/lost-messages) shows when that
happens and what to do.

### Rule 2: no sale on top of a sale

```csharp
if (product.WasPrice is { } wasPrice && request.StartDateUtc <= _timeProvider.GetUtcNow())
{
    throw new ProductAlreadyOnSaleException(request.Stockcode, product.Price, wasPrice);
}
```

A product on sale has its regular price stored in `WasPrice`. A second sale on top would overwrite that with the first
sale price, and the regular price would be lost.

Most such requests already fail rule 1. This one catches the moments in between: a sale has just ended on the calendar,
and the price has not gone back yet. A promotion that starts **later** is accepted, because by then the current sale has
ended.

### Rule 3: a sale price is lower

```csharp
var regularPrice = product.WasPrice ?? product.Price;
if (request.PromotionalPrice >= regularPrice)
{
    throw new PromotionalPriceTooHighException(request.Stockcode, request.PromotionalPrice, regularPrice);
}
```

A sale that costs as much as before, or more, is a mistake in the form. The answer says so at once: "The promotional
price 21 of product MG-001 must be lower than its regular price 20.5."

The first line picks the price to compare with. For a product on sale now, the regular price is in `WasPrice`. For any
other product, it is `Price`.

::: details Deeper: what these checks do not catch
**The regular price can change before the sale starts.** Say the strings cost $12, and you plan a sale at $11 for next
week. That passes. Then an admin lowers the regular price to $10. When the sale is due, the Promotion worker publishes
the promotion, and both the Product worker and the Tagging worker refuse it with an `InvalidPromotionException` in their
logs. The shop stays correct, and the person who planned the sale never hears about it. So the check here gives a quick
answer, and the check in the workers protects the price.

**Two requests at the same instant can both pass.** The handler looks for an overlap and inserts afterwards. If two
requests both look before either inserts, both promotions are stored. MongoDB has no index that could refuse overlapping
periods. If both are due in the same pass, the Promotion worker can publish both, because the first sale is usually not
on the product yet when it looks at the second. The Product worker refuses to put a second sale on a product, so the
price stays right. The Tagging worker only looks for tags of the same promotion, so the product can show two **Save**
badges. [Duplicates and conflicts](/beyond/duplicates-and-conflicts) looks at this kind of gap.
:::

## Stopping a promotion

You send a stock code, not a promotion. The handler finds out which promotion the product is on:

```csharp
var product = await _productRepository.GetByStockcodeAsync(request.Stockcode, cancellationToken)
    ?? throw new ProductNotFoundException(request.Stockcode);

if (product.PromotionId is not { } promotionId)
{
    throw new ProductNotOnSaleException(request.Stockcode);
}

// PromotionScheduler expires promotions whose end has passed.
await _promotionRepository.EndAsync(promotionId, _timeProvider.GetUtcNow(), cancellationToken);
```

Source: [`StopPromotionCommand.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Promotions/Commands/StopPromotionCommand.cs)

`EndAsync` moves the promotion's end to this moment, and nothing else happens here. No price changes and no tag goes
away. On its next pass the Promotion worker finds a promotion whose end has passed, just as if Friday had come, and the
normal ending begins. That takes up to about ten seconds.

This keeps a single path for ending a sale. Whatever is right or wrong about an ending is the same for a stopped sale
and one that ran out.

Three details follow from the code:

- **Stopping only shortens.** The update applies only to a promotion whose end is still ahead. Clicking **Stop** twice
  keeps the first time, and stopping can never make a sale longer.
- **It works on sales that are on the product.** A promotion that starts tomorrow is not on the product yet, so the
  answer is 400: "Product MG-002 is not on sale, so there is no promotion to stop." The project has no way to cancel a
  scheduled promotion. [Add an endpoint](/contributing/add-an-endpoint) builds one as an exercise.
- **200 does not always mean that something will happen.** If the promotion's end has already passed, `EndAsync` finds
  nothing to change, and the answer is still 200. Normally that is right, because the ending is on its way. If the
  message about the ending was lost, **Stop** says OK every time and the sale stays.
  [Lost messages](/operations/lost-messages#a-lost-end-the-sale-stays) has the repair.

## What the errors look like

A field that fails the validator gives 400 with an `errors` object, one entry per field. A broken shop rule gives 400
with a `reason`, sent as `application/problem+json`:

```json
{
  "status": "Bad Request",
  "code": 400,
  "reason": "Product MG-002 is not on sale, so there is no promotion to stop.",
  "note": "See application log for stack trace."
}
```

::: details Swagger describes another shape
Both endpoints declare their result as `Results<Ok, ProblemDetails>`, so the Swagger page lists `ProblemDetails`, a
standard error format, for failures. Neither endpoint returns it. The two shapes above come from the validation library
and from the shared exception handler. [REST endpoints](/reference/rest-endpoints) lists the real answers.
:::

<div class="deeper">

**Go deeper:** [Promotion worker](/services/promotion-worker) picks up what this API wrote.
[Work on a timer](/concepts/scheduled-work) compares this design with the alternatives.

</div>
