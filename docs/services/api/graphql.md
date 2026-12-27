# The GraphQL side

::: tip In short
Everything the storefront shows comes from one GraphQL query to the Product API. This page follows that query through
the code: the two questions the API understands, how the tags get onto each product with a single database query, who
writes the text on a badge, and who decides which badges you see.
:::

## A customer with a list

A customer walks up to the counter and says: "For every product, give me the name, the price and the stickers." They get
those three things and nothing else. Another customer says: "Only the price of `MG-001`." Same counter, a shorter
answer.

That is [GraphQL](https://graphql.org/learn/). The page sends the list of fields it wants, and the answer has exactly
that shape. [GraphQL](/concepts/graphql) explains the idea. Here is the storefront's list:

```graphql
{
  products {
    description
    image
    name
    price
    wasPrice
    stockcode
    tags { category kind text value }
  }
}
```

## Two questions

The **schema** is the list of what can be asked. [HotChocolate](https://chillicream.com/docs/hotchocolate), the library
behind this, builds it from C# classes. The method `GetProductsAsync` becomes the field `products`, and
`GetProductAsync` becomes `product`. There is nothing else to keep in step.

| Query | Answer |
|---|---|
| `products` | Every product |
| `product(stockcode: "MG-001")` | One product, or `null` if there is none with that code |

Both live in
[`ProductQueries.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/GraphQL/Products/ProductQueries.cs):

```csharp
public async Task<IEnumerable<ProductModel>> GetProductsAsync(
    [Service] IProductRepository productRepository,
    CancellationToken cancellationToken)
{
    var products = await productRepository.GetAllAsync(cancellationToken);

    return products.Select(product => new ProductModel(
            product.Stockcode,
            product.Name,
            product.Description,
            product.Image,
            product.Price,
            product.WasPrice))
        .ToList();
}
```

A method that fills a field is called a **resolver**. This one copies each `Product`, the class with the shop's rules,
into a `ProductModel`, a plain record made for the outside world. The copy leaves out `PromotionId`, so callers can see
that a product is on sale but not which promotion caused it.

`products` returns the whole catalog, with no pages and no filter. The code asks for no order either, so the products
come in whatever order MongoDB returns them. With twelve products that is fine. With thousands, the first thing to add
would be paging.

`product` is stricter than it looks. The code must match exactly: `mg-001` finds nothing. A blank code gives `null`
without asking the database.

## Where the tags come from

`ProductModel` has no tags. They live in another collection, `ProductTags`, and another class adds them:

```csharp
[ExtendObjectType<ProductModel>]
public class ProductTagsExtensions
{
    public async Task<IEnumerable<TagModel>> GetTagsAsync(
        [Parent] ProductModel product,
        ProductTagDataLoader productTagDataLoader,
        CancellationToken cancellationToken)
    {
        var productTags = await productTagDataLoader.LoadAsync(product.Stockcode, cancellationToken);

        return TagText.WithCurrentSaving(product, productTags ?? []);
    }
}
```

`[ExtendObjectType<ProductModel>]` tells HotChocolate to add this method to the product as a field named `tags`.
`[Parent]` hands it the product that the field belongs to. The method runs only if the query asks for `tags`. The Admin
area's **Promotions** tab does not, so its query never touches `ProductTags`.

### One query for all the tags

The storefront's query runs that method once per product. Twelve products would mean twelve trips to the database, plus
the one that loaded the products. The **DataLoader** prevents that. `LoadAsync` does not go to the database at once. It
notes the code, waits until the other products have asked too, and then makes one call with the whole list:

```csharp
protected override async Task<IReadOnlyDictionary<string, TagModel[]>> LoadBatchAsync(
    IReadOnlyList<string> keys,
    CancellationToken cancellationToken)
{
    var productTags = await _tagRepository.GetByStockcodeAsync([.. keys], cancellationToken);

    return productTags.ToDictionary(p => p.Stockcode, p =>
        p.Tags.Select(t => new TagModel(/* ... */))
              .ToArray());
}
```

```mermaid
sequenceDiagram
  participant W as Web app
  participant A as Product API
  participant D as DataLoader
  participant M as MongoDB
  W->>A: products with tags
  A->>M: all products
  M-->>A: 12 products
  A->>D: tags of MG-001, MG-002, ...
  D->>M: tags of these 12 codes
  M-->>D: tag records
  D-->>A: tags per product
  A-->>W: one answer
```

So the whole storefront costs two database queries. A product without a tag record is missing from the dictionary. The
DataLoader then returns `null` for it, and `?? []` turns that into an empty list.

::: details Why the single product has a DataLoader too
`product` loads through `ProductDataLoader`. For one product that saves nothing. It helps when one query asks for
several, each under its own name:

```graphql
{
  first: product(stockcode: "MG-001") { name price }
  second: product(stockcode: "MG-002") { name price }
}
```

Both codes go to the database in one query. `products` does not use this loader, because it already loads everything at
once. [DataLoaders and the N+1 problem](/concepts/dataloaders) explains how the waiting works.
:::

## Who writes the text on a badge

The API sends each tag with a finished text, so the web app never has to know what a `BestSeller` is called.
[`TagText`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/GraphQL/ProductTags/TagText.cs)
does the wording:

```csharp
public static string For(TagCategory category, decimal? value) => category switch
{
    TagCategory.New => "New",
    TagCategory.Save => string.Create(CultureInfo.InvariantCulture, $"Save ${value:N2}"),
    TagCategory.BestSeller => "Best Seller",
    TagCategory.FlashDeal => "Flash Deal",
    TagCategory.Clearance => "Clearance",
    _ => ""
};
```

`N2` means "write this number with two decimals and a comma between the thousands", as in `Save $1,234.50`. How a number
looks depends on the **culture**, .NET's name for the language and region settings of the machine. With the culture of
Brazil the same amount would be `1.234,50`. `CultureInfo.InvariantCulture` is a neutral culture that is the same
everywhere, so the badge looks the same on every server.

The dollar sign is plain text in the code. The web app writes its prices with the same sign, so the two match. A real
shop would store a currency and format both from it.

### The saving is computed when you ask

The Tagging worker stores the saving when a sale begins: regular price $20.50, sale price $18.90, saving $1.60. Now an
admin raises the regular price to $22.00 while the sale runs. The stored saving is out of date, and nobody rewrites it.

So the API does not trust it. While a product has a "was price", `WithCurrentSaving` replaces the stored amount with
the difference between the two prices the product has right now:

```csharp
var saving = wasPrice - product.Price;
return tags.Select(tag => tag.Category == nameof(TagCategory.Save)
    ? tag with { Value = saving, Text = For(TagCategory.Save, saving) }
    : tag).ToArray();
```

The badge now says $3.10, and always agrees with the two prices above it. If the product has no "was price" but does
have a **Save** tag, the stored amount is shown. That happens for a moment when the Tagging worker finishes before the
Product worker, and for longer when a [message was lost](/operations/lost-messages).

## Which tags are shown, and in what order

Two programs decide, each about its own part.

**The API** returns every tag that is switched on, in the order in which it is stored. When a sale ends its tags are
switched off, not deleted, and the repository leaves those out. See [Tagging worker](/services/tagging-worker).

**The web app** picks from that list, in
[`productTags.js`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/components/productTags.js):

| Place on the tile | Which tags | How many |
|---|---|---|
| The flag, top right on the image | The first the product has of Flash Deal, Clearance, Best Seller, New | One |
| Under the price | Save | Up to two |

So a best seller on a flash deal shows only "Flash Deal" as its flag. When the sale ends, "Best Seller" comes back by
itself, because it was in the list all the time. The Admin area shows every tag the API returns.

A category that the web app does not know renders nothing. You can add one to the API first and teach the web app
later.

## When something goes wrong

GraphQL has its own way to report errors. The answer has an `errors` list next to, or in place of, `data`. If MongoDB
does not answer, the storefront shows the text of that error instead of the products.

There is no login here. The catalog is public, and no resolver changes anything. GraphQL calls a change a **mutation**,
and this schema has none. Every change goes through [REST endpoints](/services/api/products-and-tags).

::: details Limits that HotChocolate sets by itself
The project sets no limits of its own, so the library's defaults apply. In version 16 these are:

- A query may run for 30 seconds. With a debugger attached, 30 minutes.
- Every query gets an estimated cost before it runs, and a too expensive one is refused.
- Outside development, queries about the schema itself (**introspection**) are refused. The address `/graphql?sdl` still
  gives the whole schema to anyone, in every environment.
- An error includes the details of the exception only while a debugger is attached.

The [HotChocolate documentation](https://chillicream.com/docs/hotchocolate) describes how to change each one.
:::

<div class="deeper">

**Go deeper:** [GraphQL schema](/reference/graphql-schema) lists every type and field.
[The storefront](/services/web/storefront) shows the other end of the query, and
[Products and tags](/services/api/products-and-tags) shows how the data gets in.

</div>
