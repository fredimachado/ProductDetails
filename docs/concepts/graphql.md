# GraphQL

::: tip In short
With GraphQL, the page that needs data writes down exactly which fields it wants, and the server returns those and
nothing else. In this project every read goes through GraphQL, at one address, and every change goes through REST. This
page explains the words schema, query and resolver, shows the C# behind them, and says when plain REST is the simpler
choice.
:::

## A shopping list at the counter

A customer walks into the music shop and asks for the catalog. The clerk hands over a printed leaflet with everything
about every product. The customer only wanted the prices.

Another customer brings a list: "For every product, the name and the price. Nothing more." The clerk fills in the list
and hands it back. A third customer has a longer list that includes the stickers. The clerk serves all of them from the
same shelf, and the shop never has to print a new leaflet.

The leaflet is a classic web address that always returns the same shape of data. The list is a
[GraphQL](https://graphql.org/learn/) **query**. The client writes the shape it wants, and the answer comes back in that
shape.

This project has both customers in one web app. The storefront asks for seven things about each product, tags included.
The Promotions screen of the Admin area needs four, so its list is shorter:

```graphql
query PromotionProducts {
  products {
    stockcode
    name
    price
    wasPrice
  }
}
```

The browser sends this text to `http://localhost:5076/graphql`, and the answer has the same nesting:

```json
{
  "data": {
    "products": [
      {
        "stockcode": "MG-002",
        "name": "Electric Guitar Strings",
        "price": 12.00,
        "wasPrice": null
      }
    ]
  }
}
```

The real answer lists every product. Neither screen needed a change on the server.

## Schema, query, resolver

Three words cover most of GraphQL.

The **schema** is the menu. It lists every type, its fields and what each field returns. A client can only ask for what
is on it, and the server checks each query against it before doing any work. A query for a field that does not exist
gets an error that names the field.

A **query** is one order from the menu. This API offers two starting points: `products` returns the whole catalog, and
`product(stockcode: "MG-001")` returns one product or `null`.

A **resolver** is the piece of code that fetches one field. The server walks through the query from the top. It runs the
resolver for `products` first. For each product in the result it then fills in the fields. Most need no code, because
the value is already in hand. The tags do need code, since they are stored in another collection.

```mermaid
flowchart TB
  Q["query: products with name, price, tags"] --> P["Resolver for products<br/>reads the Products collection"]
  P --> A["Product MG-001"]
  P --> B["Product MG-002"]
  A --> A1["name, price<br/>already loaded"]
  A --> A2["Resolver for tags"]
  B --> B1["name, price<br/>already loaded"]
  B --> B2["Resolver for tags"]
  A2 --> D["ProductTags collection"]
  B2 --> D
```

If the query leaves out `tags`, their resolver never runs, and the server does not read that collection at all. That is
what happens on the Promotions screen.

## In C#, the methods are the schema

The Product API uses [HotChocolate](https://chillicream.com/docs/hotchocolate), a GraphQL server for .NET. You write
ordinary classes, and it derives the schema from them. This method is the `products` field:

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

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/GraphQL/Products/ProductQueries.cs)

HotChocolate drops `Get` and `Async` from the name and makes the first letter small, so `GetProductsAsync` becomes
`products`. The parameters are not arguments of the query. HotChocolate recognizes the repository as a service and the
token as its own, and passes them in. In `GetProductAsync`, the plain `string stockcode` does become an argument.

`ProductModel` is a small record made for this API. The domain's `Product` also has a `PromotionId`, and `ProductModel`
leaves it out. What is not on the model is not on the menu.

The C# types carry over too. `decimal? WasPrice` may be `null` in the schema, and `decimal Price` may not. The question
mark in C# becomes a promise to every client.

### A field from somewhere else

Tags are not part of a product's own record, so a separate class adds the field:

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

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/GraphQL/ProductTags/ProductExtensions.cs)

`[ExtendObjectType<ProductModel>]` says "add these methods as fields of a product". `[Parent]` hands over the product
that the server is filling in. The class for products does not know that tags exist.

Read literally, this method loads the tags of one product, so a list of twelve products would mean twelve reads. The
`ProductTagDataLoader` prevents that. [DataLoaders and the N+1 problem](/concepts/dataloaders) explains how.

## What this API leaves out

GraphQL has more parts than this project uses:

- **Mutations** are GraphQL's way to change data. Here every change is a [REST endpoint](/concepts/rest-apis).
- **Subscriptions** push data to the client. The storefront gets a signal from [SignalR](/concepts/real-time) instead,
  and then sends its query again.
- **Paging** splits a long list. `products` always returns the whole catalog, which is fine for twelve products and
  would not be for a hundred thousand.
- **Authorization** is switched on in the setup, but no field asks for it. Anyone can read everything the schema
  offers, and in a shop window that is the point.

## What an open query can cost

A REST address does a known amount of work. With GraphQL the client decides, so a stranger can write a query that is
expensive on purpose. HotChocolate sets some limits by default, and this project adds none of its own:

- It gives every query a **cost** before running it and refuses one that is too expensive. By default the sum over the
  fields may reach 1,000, and a field that needs an asynchronous resolver counts 10. The calculation cannot know how
  long `products` is, because nothing in the schema says so, and it counts the list as one item.
- It stops a query that runs for more than 30 seconds.
- Outside the Development environment it turns off [introspection](https://graphql.org/learn/introspection/), the
  feature that lets a query ask for the schema itself. That does not make the schema a secret. The address
  `/graphql?sdl` gives it to anyone, in every environment.

The schema here is small and has no loops. A tag does not lead back to its product, so nobody can nest a query a
hundred levels deep. One trick stays open. A query may ask for the same field many times under different names, and
the cost limit is what caps it.

### When something breaks

GraphQL answers with an `errors` list next to `data`, so one failed field does not have to spoil the rest. That only
works for a field that may be `null`. Here `products` and `tags` may not. If the tags of one product cannot be read, the
whole `products` list is lost with them.

Suppose somebody edits a product in the database by hand and stores a word as its price. The database driver cannot
turn it into a number and throws an exception. An exception can hold details about the server, and HotChocolate does not
send them. The client sees "Unexpected Execution Error", unless a debugger is attached to the API. The reason stays on
the server. There, the [trace](/concepts/observability) of the request marks the field that failed and names the type of
the exception.

When MongoDB is down, the client sees something else. The driver keeps looking for its server, and after 30 seconds the
time limit ends the query. The answer has status 500, the code `HC0045` and the message "The request exceeded the
configured timeout of `00:00:30`."

## When REST is simpler

GraphQL has a price: a library on both sides, a schema to look after, and the DataLoader pattern to learn. REST is the
better start when:

- **There is one client with one shape.** If the storefront were the only reader, a single address that returns the
  products with their tags would do the same job with less code.
- **You want ordinary HTTP caching.** A browser or a [CDN](https://en.wikipedia.org/wiki/Content_delivery_network) can
  keep the answer of a `GET` address for a minute without any help. The storefront sends its queries as `POST` requests
  to a single address, which those caches skip.
- **You are changing data.** "Create this promotion" has one shape and needs a clear success or failure. That is why
  this project writes with REST.

GraphQL starts to pay when several screens or apps read the same data in different shapes, or when one screen would
otherwise need three requests. Here it has two kinds of screen to serve, which is enough to show the idea. A shop this
small could live without it.

<div class="deeper">

**Go deeper:** [The GraphQL side](/services/api/graphql) goes through every class of this API, and
[GraphQL schema](/reference/graphql-schema) lists every field. To type your own query into a browser, see
[Try it out](/run/try-it).

</div>

## Learn more

- GraphQL Foundation, [Introduction to GraphQL](https://graphql.org/learn/)
- ChilliCream, [HotChocolate documentation](https://chillicream.com/docs/hotchocolate)
- OWASP, [GraphQL cheat sheet](https://cheatsheetseries.owasp.org/cheatsheets/GraphQL_Cheat_Sheet.html)
