# DataLoaders and the N+1 problem

::: tip In short
A list of twelve products, each with its tags, can cost thirteen database queries if each product fetches its own tags.
A DataLoader collects all those small requests and turns them into one. This page shows the problem in numbers, the
class that solves it here, and what the class does and does not remember.
:::

## Twelve trips to the stockroom

A customer asks for the catalog with the stickers of every product. The clerk has the product list at the counter, but
the stickers are listed in a book in the stockroom. The clerk reads the first product, walks to the stockroom, looks it
up and walks back. Then the second product, and another walk. Twelve products, twelve walks.

A better clerk reads the whole list first, writes the twelve product codes on a slip of paper, and walks once.

The first way is known as the **N+1 problem**. One query fetches the list, and then N more fetch something for each of
its N items. The looking up is quick. The walking is what adds up, because every query to a database is a trip over the
network and back.

| Products in the list | Without a DataLoader | With one |
|---|---|---|
| 12 | 13 queries | 2 queries |
| 100 | 101 queries | 2 queries |
| 1,000 | 1,001 queries | 2 queries |

The problem hides well. With two products in a test database, nobody notices three queries.

## Why GraphQL runs into it

In [GraphQL](/concepts/graphql), each field that needs work has its own small function, a resolver. The resolver of
`tags` receives one product and returns its tags. It does not know that eleven other products are being filled in at the
same time. That keeps it simple, and it is what makes N+1 the natural result.

A **DataLoader** lets the resolver stay that simple. The resolver asks it for one key and waits. The DataLoader does not
go to the database yet. It waits for the other resolvers to ask too, and then fetches all the keys together. The
pattern comes from [Facebook's DataLoader library](https://github.com/graphql/dataloader). HotChocolate, the GraphQL
server used here, brings its own version for .NET, called GreenDonut.

```mermaid
sequenceDiagram
  participant R as Resolvers for tags
  participant L as ProductTagDataLoader
  participant M as MongoDB
  R->>L: MG-001
  R->>L: MG-002
  R->>L: ... up to MG-012
  Note over L: no new key for a moment
  L->>M: tags of these 12 codes
  M-->>L: the records it found
  L-->>R: each resolver gets its own tags
```

## The class in this project

A DataLoader has one method to write. It takes a list of keys and returns what it found for them:

```csharp
protected override async Task<IReadOnlyDictionary<string, TagModel[]>> LoadBatchAsync(
    IReadOnlyList<string> keys,
    CancellationToken cancellationToken)
{
    var productTags = await _tagRepository.GetByStockcodeAsync([.. keys], cancellationToken);

    return productTags.ToDictionary(p => p.Stockcode, p =>
        // ...
}
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/GraphQL/ProductTags/ProductTagDataLoader.cs)

The class inherits from `BatchDataLoader<string, TagModel[]>`: the key is a product code, and the value is that
product's tags. The part left out turns each stored tag into the form that the API returns. The base class does the
collecting and the handing out. The repository method asks MongoDB for every record whose code is in the list, which the
unique index on `Stockcode` answers quickly.

The resolver only calls `LoadAsync` with its own product code:

```csharp
var productTags = await productTagDataLoader.LoadAsync(product.Stockcode, cancellationToken);

return TagText.WithCurrentSaving(product, productTags ?? []);
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/GraphQL/ProductTags/ProductExtensions.cs)

`LoadAsync` returns a [task](https://learn.microsoft.com/dotnet/csharp/asynchronous-programming/), a promise of a value
that comes later. Twelve resolvers hold twelve of them. When the one query returns, all twelve complete.

A product without any tags has no record in the collection, so its code is missing from the dictionary. That is allowed.
The DataLoader gives `null` for it, and `?? []` turns that into an empty list.

## When it decides to go

The DataLoader cannot know how many resolvers are still going to ask. HotChocolate watches the keys come in instead. In
version 16.7.8, the one used here, it sends a batch once no new key has arrived for 250 microseconds, a quarter of a
thousandth of a second. If keys keep trickling in, it sends what it has after 50 milliseconds. One batch holds up to
1,024 keys, and more keys mean a further batch.

So the "2 queries" in the table are what you get for up to 1,024 products. After that it is one more query per 1,024.
All three numbers are defaults, and the project changes none of them.

## What it remembers

A DataLoader also keeps a **cache**, a memory of the keys it already has. If two parts of the same query need the tags
of `MG-001`, the second one gets the answer of the first. The key travels to the database once.

The memory lasts for one GraphQL request. The next request starts with an empty one. That is on purpose. Within one
answer, everything agrees with itself, because a key is read once. And no visitor sees prices from an earlier request,
so nobody has to work out when a remembered value is too old. It also means that this cache does nothing for a second
visitor. A thousand visitors who open the storefront cause two thousand queries, two each.

A failure is shared as well. If the one query fails, every resolver that waits for it fails with it. The failed keys
are not remembered.

## Where the other DataLoader works

The project has a second one, `ProductDataLoader`, and it is easy to give it too much credit. The `products` field does
not use it. That field reads the whole collection through the repository, which is one query already, so there is
nothing to collect.

`ProductDataLoader` serves the other field, `product(stockcode)`. For one product it saves nothing. It helps when a
query asks for several by name:

```graphql
{
  cable: product(stockcode: "MG-001") { name price }
  strings: product(stockcode: "MG-002") { name price }
  again: product(stockcode: "MG-001") { wasPrice }
}
```

Three fields, two different codes, one query to MongoDB.

The two fields do not share a memory. A query that asks for `products` and also for `product(stockcode: "MG-001")` reads
that product twice, because `products` does not tell the DataLoader what it found.

::: details No line registers these classes
`Program.cs` and the GraphQL setup never mention the DataLoaders. HotChocolate creates one when a resolver has a
parameter of a DataLoader type, and keeps it for the rest of that request. Its documentation now recommends another
style, where you write a static method marked `[DataLoader]` and a
[source generator](https://learn.microsoft.com/dotnet/csharp/roslyn-sdk/source-generators-overview) writes the class
while the project compiles. The handwritten classes here do the same work, with every step in view.
:::

## Two rules for writing one

**Return by key, never by position.** The database returns the records it found in any order, and it leaves out the ones
that do not exist. That is why `LoadBatchAsync` returns a dictionary.

**A key must be unique in the result.** `ToDictionary` throws an exception when two records have the same code, and then
every product in the batch loses its tags. A unique index on `ProductTags.Stockcode` makes sure that this cannot happen.
The [migration job](/services/db-migration) creates it.

## Is there another way?

MongoDB can combine two collections in one query, with
[`$lookup`](https://www.mongodb.com/docs/manual/reference/operator/aggregation/lookup/). That would save the second
trip. The catch is that the combined query would run for every list, even when nobody asked for tags. You could also
store the tags inside the product, and one read would bring both. Here two programs would then write to the same record,
the Product worker for the price and the Tagging worker for the tags, and
[each write replaces the whole product](/concepts/documents).

The DataLoader keeps the two collections apart and costs one extra query, only when somebody asks for tags. For any list
that needs something from a second place, it is a good default. The idea also works without GraphQL. If you ever write a
loop with a query inside, collect the keys first and ask once.

<div class="deeper">

**Go deeper:** [The GraphQL side](/services/api/graphql) shows the DataLoaders among the other classes, and
[Look inside](/run/look-inside) shows where to watch the queries of one request.

</div>

## Learn more

- ChilliCream, [DataLoader](https://chillicream.com/docs/hotchocolate/v16/resolvers-and-data/dataloader)
- GraphQL Foundation, [DataLoader for JavaScript](https://github.com/graphql/dataloader), the original
- Microsoft, [Efficient querying in EF Core](https://learn.microsoft.com/ef/core/performance/efficient-querying), the
  same problem with a relational database
