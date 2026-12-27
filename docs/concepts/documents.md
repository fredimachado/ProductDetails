# Storing data in MongoDB

::: tip In short
MongoDB stores each record as one document, close to how you would write it on an index card. Product Details keeps
three kinds of cards: products, promotions and tags. Small classes called repositories translate between those cards and
the shop's own objects. This page shows a stored document, the code around it, what the indexes guard, and what can go
wrong when two programs rewrite the same card.
:::

## Cards in a box

Picture the music shop's records as cards in a box. One card for each product, with everything about it: code, name,
description, picture, price. A second box holds the stickers, one card per product, and on that card a list with as
many stickers as there are.

A [relational database](https://en.wikipedia.org/wiki/Relational_database) would store the same facts as rows in
tables. A row cannot hold a list, so each sticker would get its own row in a second table, with the product code next to
it. To show a product, you put the matching rows back together.

A [document database](https://www.mongodb.com/resources/basics/databases/document-databases) keeps what belongs together
on one card. Reading the stickers of a product is one lookup. The cards of a box may even differ from each other. That
is handy when the shape changes over time, and it also means that the database won't complain when a field is missing.

[MongoDB](https://www.mongodb.com/docs/manual/) calls a card a **document** and a box a **collection**.

## What is in the database

| Collection | One document is | Written by |
|---|---|---|
| `Products` | One product | Product API, Product worker |
| `Promotions` | One promotion, past, present or future | Promotion API, Promotion worker |
| `ProductTags` | All the tags of one product | Product API, Tagging worker |

While the sale on the instrument cable runs, its card in `ProductTags` looks like this. The promotion id and the
notation for the numbers are shortened, and the card's own `_id` is left out:

```json
{
  "Stockcode": "MG-001",
  "Tags": [
    {
      "Kind": "Promotion",
      "Category": "Save",
      "PromotionId": "66f1...",
      "IsEnabled": true,
      "Value": 1.60
    },
    {
      "Kind": "Promotion",
      "Category": "FlashDeal",
      "PromotionId": "66f1...",
      "IsEnabled": true,
      "Value": null
    }
  ]
}
```

When the sale ends, the tags are not deleted. `IsEnabled` becomes `false`, and reads leave such tags out. The old ones
stay on the card until a new tag of the same category takes their place.

Three details matter for reading the data by hand:

- Kinds and categories are stored as text. The program sets a rule for that at startup, so you see `"FlashDeal"` and not
  the number 4.
- Prices are stored as [`Decimal128`](https://www.mongodb.com/docs/manual/reference/bson-types/), which keeps 18.90
  exactly 18.90. The usual kind of floating-point number cannot store every amount of cents exactly.
- Dates are stored as MongoDB dates in [UTC](https://en.wikipedia.org/wiki/Coordinated_Universal_Time), so they sort and
  compare correctly.

## Two classes for one product

The rules work with `Product`, a class of the [domain](/concepts/layers) that knows how a sale starts and ends. What
goes to the database is another class, `ProductEntity`:

```csharp
[Collection("Products")]
// ...
{
    public string Stockcode { get; init; } = stockcode;
    public string Name { get; init; } = name;
    // ...
    public decimal Price { get; init; } = price;
    public decimal? WasPrice { get; init; } = wasPrice;
    public string? PromotionId { get; init; } = promotionId;
}
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Products/ProductEntity.cs)

It has fields and nothing else. The base class `Entity` adds an id. It comes from
[MongoDB.Entities](https://mongodb-entities.com/), a library on top of MongoDB's own driver that makes common queries
shorter.

With two classes, the shop's rules carry no database attributes, and the stored shape can stay the same while the rules
change. `PromotionEntity` shows it best. It has two fields that say whether the promotion's start and end were announced.
The domain's `Promotion` does not have them, because they belong to the bookkeeping of a worker.

## A repository in between

A **repository** is a class that loads and saves one kind of object. The rest of the code asks it for products and never
sees a query:

```csharp
public async Task<Product?> GetByStockcodeAsync(string stockcode, CancellationToken cancellationToken)
{
    return await Db.Find<ProductEntity, Product>()
        .Match(p => p.Stockcode == stockcode)
        // ...
        .ExecuteFirstAsync(cancellationToken);
}
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Products/ProductRepository.cs)

`Match` chooses the card. The line left out copies its fields into a `Product`. The result is `null` when there is no such
card.

## The index that says no

An **index** is a sorted list that the database keeps next to a collection, like the one at the back of a book. It makes
finding a product by its code quick. A **unique** index does one more job. It refuses a second document with the same
code.

`Products` and `ProductTags` each have a unique index on `Stockcode`, and the check for a duplicate product relies on
it. The repository tries to insert and listens for the refusal:

```csharp
try
{
    await Db.InsertAsync(entity, cancellation: cancellationToken);
}
catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
{
    throw new DuplicateProductException(product.Stockcode);
}
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Products/ProductRepository.cs)

Looking first and inserting second would seem more natural. But two admins could both look, both find nothing, and both
insert. The database decides in one step, so exactly one of them wins.

`Promotions` has no such guard. The code looks for an overlapping promotion and then inserts, in two steps. Two requests
at the same moment can both pass, and one product then has two promotions for the same time. The price is safe, because
the Product worker refuses to put a second sale on top of the first. The Tagging worker only looks for tags of the same
promotion, so a second Save tag may appear.

`Promotions` has no index on `Stockcode` at all. The third migration created a unique one, and the fourth
[removed it](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.DbMigration/Migrations/_004_delete_promotions_stockcode_index.cs).
It had allowed each product one promotion ever, and the shop wants to have another sale next month. As a result, every
pass of the [Promotion worker](/services/promotion-worker) reads through the whole collection, twice. With a few dozen
promotions that is nothing. After years of daily sales it would be time for an index on what the worker asks for.

::: details The indexes come from a job that runs first
The [migration job](/services/db-migration) creates the collections and indexes, notes which steps it has done, and
exits. The AppHost starts the other .NET programs only after the job has finished without an error. So on the first
start with an empty database, no product can be stored before the unique index exists. The programs themselves do not
check this. Where they run without the AppHost, somebody has to run the job first.
:::

## One card at a time

MongoDB guarantees that a write to one document happens completely or not at all. That promise ends at the edge of the
document. When a sale starts, the price goes to `Products` and the tag goes to `ProductTags`, and nothing ties the two
together.

MongoDB does have
[transactions](https://www.mongodb.com/docs/manual/core/transactions/) for several documents. They need a
[replica set](https://www.mongodb.com/docs/manual/replication/), a group of servers that keep the same data, or a single
server set up as one. The AppHost starts a plain single server. And here a transaction would not help, because two
different programs do the two writes. [Eventual consistency](/concepts/consistency) describes how the project lives with
the gap.

## When two programs rewrite the same card

This is the repository's update:

```csharp
await Db.Update<ProductEntity>()
    .Match(p => p.Stockcode == product.Stockcode)
    .ModifyWith(entity)
    .ExecuteAsync(cancellationToken);
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Products/ProductRepository.cs)

`ModifyWith` sets every field of the document to the value in memory, including fields that nobody meant to change. Most
of the time that is harmless. Now an admin corrects a typo in the cable's name in the same instant in which a sale
starts:

| Step | Product API, saving the name | Product worker, starting the sale |
|---|---|---|
| 1 | Reads the cable: $20.50 | |
| 2 | | Reads the cable: $20.50 |
| 3 | | Writes $18.90, was $20.50 |
| 4 | Writes the new name and $20.50 | |

The name is right and the sale is gone. This is called a
[lost update](https://en.wikipedia.org/wiki/Write%E2%80%93write_conflict). Nobody repairs it either. The promotion is
already marked as announced, so the scheduler does not start it again. The Save tag may still show, next to the regular
price, until the promotion ends.

The window is the time between a read and the write that follows it, normally a few milliseconds. A demo shop can live
with that. In a real one there are two usual ways out. One is to write only the fields that changed, so that saving the
name does not touch the price. The other is a version number on the card. A write says "change version 7", and if the card
is at version 8 by then, the writer has to start again from the new card. That is called
[optimistic concurrency](https://en.wikipedia.org/wiki/Optimistic_concurrency_control).
[Duplicates and conflicts](/beyond/duplicates-and-conflicts) shows both.

Tags have the same weakness between the Product API, where an admin picks "Clearance", and the Tagging worker. `SaveAsync`
reads the card once more just before writing and merges the two lists, which makes the window small without closing it.

<div class="deeper">

**Go deeper:** [Data model](/reference/data-model) lists every field of the three collections.
[Database migration](/services/db-migration) explains how the indexes are created, and
[Look inside](/run/look-inside) shows how to open the database and read the cards yourself.

</div>

## Learn more

- MongoDB, [Data modeling](https://www.mongodb.com/docs/manual/data-modeling/)
- MongoDB, [Unique indexes](https://www.mongodb.com/docs/manual/core/index-unique/)
- MongoDB.Entities, [Documentation](https://mongodb-entities.com/)
- Martin Fowler, [Repository](https://martinfowler.com/eaaCatalog/repository.html)
