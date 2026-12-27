# Products and tags

::: tip In short
Four REST endpoints change the catalog: add a product, update one, put a tag on it and take a tag off. All four need an
admin token, follow the same steps and end with a signal to the open storefronts. The interesting part is what they
refuse, most of all when a product is on sale.
:::

## The price gun and the stickers

An employee walks through the shop with a price gun and a roll of stickers. Most of the work is simple: a new shelf
label here, a **New** sticker there. Two things need care.

A guitar cable is on sale. Its label shows $18.90 in big figures and $20.50 crossed out. The supplier raised the price,
so the regular price must become $22.00. The employee has to change the small crossed-out number and leave the big one
alone.

And the yellow **Save** sticker is not on the roll. It belongs to the sale, and whoever runs the sales puts it on and
takes it off.

Both rules are in this part of the Product API.

## The four endpoints

| Endpoint | Body | What it does |
|---|---|---|
| `POST /products/insert` | `stockcode`, `name`, `description`, `image`, `price` | Adds a product |
| `POST /products/update` | The same five fields | Changes everything except the stock code |
| `POST /products/tags/assign` | `stockcode`, `category` | Puts a tag on |
| `POST /products/tags/remove` | `stockcode`, `category` | Takes a tag off |

A **stock code**, such as `MG-001`, is the product's name in the system. It never changes after the product exists.

Every request goes through the same steps:

```mermaid
flowchart TB
  R[Request] --> T{"Valid admin token?"}
  T -- "no" --> E1["401 or 403"]
  T -- "yes" --> V{"Fields make sense?"}
  V -- "no" --> E2["400 with a message per field"]
  V -- "yes" --> D{"Shop rules allow it?"}
  D -- "no" --> E3["400 with a reason"]
  D -- "yes" --> S["Save in MongoDB"]
  S --> N["Signal the storefronts"]
  N --> O["200, empty body"]
```

The success answer has no body, so the caller asks GraphQL for the new state. There is no endpoint that deletes a
product.

## Do the fields make sense?

Each endpoint is a folder with a few small files: `Request.cs` for the fields, `Validator.cs` for the checks,
`Endpoint.cs` for the work and `Summary.cs` for the Swagger page. The validator uses
[FluentValidation](https://docs.fluentvalidation.net/), a library in which a rule reads almost like a sentence:

```csharp
RuleFor(x => x.Stockcode)
    .NotEmpty()
    .MinimumLength(2)
    .MaximumLength(10);
// ...
RuleFor(x => x.Image)
    .NotEmpty();

RuleFor(x => x.Price)
    .GreaterThan(0);
```

| Field | Rule |
|---|---|
| `stockcode` | 2 to 10 characters |
| `name` | 2 to 50 characters |
| `description` | 2 to 2000 characters |
| `image` | Not empty |
| `price` | More than 0 |

These are the rules for adding and editing a product. The two tag endpoints only want a `stockcode` that is not empty and
a `category` that an admin may set.

When a check fails, the endpoint's own code does not run, and the answer lists the messages for each field. This is the
answer to a tag that an admin may not assign:

```json
{
  "statusCode": 400,
  "message": "One or more errors occurred!",
  "errors": {
    "category": ["Category must be one of New, BestSeller, Clearance."]
  }
}
```

`image` is the first part of a file name in the web app, such as `cable` for `cable-sm.png`. It must not be empty,
because the GraphQL schema promises an image for every product. One product without it would break the whole list. The
API cannot know which files the web app has, so a wrong name is saved and gives a tile with a broken picture. The Admin
form avoids that by offering a list of the names that exist.

## Adding a product

The insert endpoint is the shortest path from request to database in the project:

```csharp
var product = new Product(request.Stockcode, request.Name, request.Description, request.Image, request.Price);

await _productRepository.InsertAsync(product, cancellationToken);
await _notifier.NotifyAsync(cancellationToken);

await Send.OkAsync(cancellationToken);
```

It does not check whether the code is taken. Looking first and inserting afterwards would leave a gap in which another
request could insert the same code. Instead, the database refuses the second one, because `Stockcode` has a **unique
index**, a list MongoDB keeps so that no two products share a code. The repository turns that refusal into a shop rule,
"Product MG-001 already exists.", with status 400.

## Changing a product

Updating is where the sale matters. The endpoint loads the product and asks it to revise itself:

```csharp
public Product Revise(string name, string description, string image, decimal regularPrice)
{
    if (WasPrice is null)
    {
        return new Product(Stockcode, name, description, image, regularPrice);
    }

    if (regularPrice <= Price)
    {
        throw new InvalidRegularPriceException(Stockcode, regularPrice, Price);
    }

    return new Product(Stockcode, name, description, image, Price, regularPrice, PromotionId);
}
```

Source: [`Product.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Products/Product.cs)

The `price` in the request always means the **regular** price. What happens to it depends on the product:

| The product is | `price` goes to | The current price |
|---|---|---|
| Not on sale | `Price` | Becomes the new one |
| On sale | `WasPrice` | Stays the sale price |

For the cable at $18.90, sending 22 changes the crossed-out number to $22.00. Sending 18 is refused: "The regular price
18 of product MG-001 must be higher than its current sale price 18.9." Otherwise the tile would show a sale that costs
more than the regular price. The product also keeps its `PromotionId`, the link to the promotion that started the sale,
so the sale can still end properly.

An admin therefore cannot end a sale by editing the product. That is the job of **Stop** in the
[Promotion API](/services/promotion-api).

::: details Deeper: an edit and a sale at the same moment
The update reads the product, changes it in memory and writes all its fields back. The Product worker does the same
when a sale starts or ends. If both read the product before either has written, the one that writes last wins, and the
other change is gone.

Suppose an admin corrects a typo at the exact moment a sale starts. The worker writes the sale price. The admin's
request, which read the product just before, writes the regular price back and clears the `WasPrice`. The promotion
counts as applied, and the product costs the regular price. The other way round, the typo returns.

The gap lasts only as long as one read and one write, so on your machine you are unlikely to see it. Nothing in the code
prevents it. [Duplicates and conflicts](/beyond/duplicates-and-conflicts) shows two ways to close it.
:::

## Putting a tag on and taking it off

Tags come in two sorts. **Manual** tags are an admin's opinion about a product: `New`, `BestSeller`, `Clearance`.
**Promotion** tags, `Save` and `FlashDeal`, come from a sale, and only the [Tagging worker](/services/tagging-worker)
adds them. The list of manual ones is in one place, next to the shop's rules:

```csharp
public static readonly IReadOnlySet<TagCategory> ManualCategories =
    new HashSet<TagCategory> { TagCategory.New, TagCategory.BestSeller, TagCategory.Clearance };
```

The validator uses it, so asking for `Save` gives 400 with "Category must be one of New, BestSeller, Clearance." The
spelling must match exactly: `bestseller` and `Best Seller` are refused too. The command handler checks the same list
again. That second check never fires through this endpoint, and protects the rule if another program sends the command
one day.

The two tag endpoints send a **command**, an object that describes the action, to a handler. Insert and update talk to
the repository directly. Both styles work. [Commands and handlers](/concepts/commands) compares them.

Assigning does this, in order:

1. It checks that the product exists. If not: "The product MG-099 was not found.", status 400.
2. It loads the product's tag record, or starts an empty one.
3. It adds the tag, unless the product already has it switched on.
4. It saves the record.

Removing is similar, but does not delete. It switches the tag off, and tags that are off are never returned. Assigning
the same tag later replaces the old entry, so the record does not grow with every change.

Both are safe to repeat. Assigning a tag twice leaves one tag, and removing a tag that is not there changes nothing. The
answer is 200 each time. An operation that you can repeat without a different result is called
[idempotent](https://developer.mozilla.org/docs/Glossary/Idempotent).

::: details Deeper: tags have the same race
Saving tags also means read, combine, write the whole list. The Tagging worker writes the same record. If a sale starts
in the same instant in which an admin adds **Clearance**, one of the two changes can be lost. The repair is simple:
assign the tag again, or see [Lost messages](/operations/lost-messages) for the sale's tags.
:::

## Telling the storefronts

Every endpoint calls `NotifyAsync` after saving, and open storefronts load the products again. The signal goes straight
from this API to the browsers. It does not travel through RabbitMQ, so an edit in the Admin area shows up even while
RabbitMQ is stopped. [The products hub](/services/api/live-updates) has the details.

The signal is sent even when nothing changed, for example after removing a tag that was not there. That costs one extra
refetch.

<div class="deeper">

**Go deeper:** [REST endpoints](/reference/rest-endpoints) lists every field, status and message.
[The Admin area](/services/web/admin) shows the forms that call these endpoints.

</div>
