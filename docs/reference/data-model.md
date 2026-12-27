# Data model

::: tip In short
All data is in one MongoDB database called `ProductDetails`, in three collections: products, their tags, and
promotions. A fourth one records which migrations have run. This page lists every field and index, how values are
stored, and which program reads and writes what.
:::

A **collection** is a group of similar records, and each record is a **document**, a set of named values that can hold
lists and other sets of values. [Storing data in MongoDB](/concepts/documents) explains how this differs from tables.

```mermaid
erDiagram
  Products ||--o| ProductTags : "same Stockcode"
  Products ||--o{ Promotions : "same Stockcode"
  Promotions |o--o| Products : "PromotionId during a sale"
```

The lines in the diagram are only in the code. MongoDB does not check that a promotion's product exists, and no program
deletes products, tags or promotions. Only the [seed script](/run/seed-data) empties the collections.

The examples below use [extended JSON](https://www.mongodb.com/docs/manual/reference/mongodb-extended-json/), MongoDB's
way of writing types that JSON does not have, such as `$numberDecimal` for an exact decimal.

## Products

One document per product.

| Field | Stored as | What it is |
|---|---|---|
| `_id` | text | The document's own id. Nothing in the project uses it. |
| `Stockcode` | text | The stock code that everything else refers to |
| `Name` | text | The name |
| `Description` | text | A longer text |
| `Image` | text | The start of the picture's file name |
| `Price` | decimal | The current price, so during a sale the sale price |
| `WasPrice` | decimal or `null` | The regular price during a sale. `null` means "not on sale". |
| `PromotionId` | text or `null` | The `_id` of the promotion that set the sale price |

```json
{
  "_id": "6750a1e0c3d4e5f607182931",
  "Stockcode": "MG-001",
  "Name": "Instrument Cable 3m",
  "Description": "Shielded 3m instrument cable with straight 1/4 inch jacks ...",
  "Image": "cable",
  "Price": { "$numberDecimal": "18.9" },
  "WasPrice": { "$numberDecimal": "20.5" },
  "PromotionId": "6750a1f2c3d4e5f60718293a"
}
```

`WasPrice` does two jobs. It is the crossed-out price on the tile, and it is how every program sees that a product is on
sale.

Indexes: `_id`, and `Stockcode(Asc)`, which is unique. The unique index is what refuses a second product with the same
stock code.

Source: [`ProductEntity.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Products/ProductEntity.cs)

## ProductTags

At most one document per product, created with its first tag.

| Field | Stored as | What it is |
|---|---|---|
| `_id` | text | The document's own id |
| `Stockcode` | text | The product |
| `Tags` | list | One entry per kind of tag the product has had |

Each entry in `Tags`:

| Field | Stored as | What it is |
|---|---|---|
| `Kind` | text | `Promotion` or `Information` |
| `Category` | text | `New`, `Save`, `BestSeller`, `FlashDeal` or `Clearance` |
| `PromotionId` | text | The promotion the tag belongs to. Empty text for a tag set by hand. |
| `IsEnabled` | true or false | Whether the tag shows |
| `Value` | decimal or `null` | The amount saved for `Save`, otherwise `null` |

```json
{
  "_id": "6750a1f9c3d4e5f607182950",
  "Stockcode": "MG-001",
  "Tags": [
    {
      "Kind": "Promotion",
      "Category": "Save",
      "PromotionId": "6750a1f2c3d4e5f60718293a",
      "IsEnabled": true,
      "Value": { "$numberDecimal": "1.6" }
    }
  ]
}
```

Tags are switched off, not removed. After a sale, its `Save` entry stays in the list with `IsEnabled` set to `false`.
The next sale replaces it, because saving a tag takes the place of any switched-off entry with the same `Kind` and
`Category`. The list is therefore short, and it is no history of past sales. If the message that ends a sale is lost, the
old `Save` entry stays on. The next sale then adds a second one next to it, and both show.

Indexes: `_id`, and `Stockcode(Asc)`, which is unique.

Source: [`ProductTagEntity.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Tags/ProductTagEntity.cs)
and [`Tag.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Tags/Tag.cs)

## Promotions

One document per promotion. They stay after the promotion is over.

| Field | Stored as | What it is |
|---|---|---|
| `_id` | text | The promotion's id, called `PromotionId` everywhere else |
| `Stockcode` | text | The product |
| `PromotionalPrice` | decimal | The sale price |
| `StartDateUtc` | date | When it may begin |
| `EndDateUtc` | date | When it ends. Stopping a promotion moves this to now. |
| `PublishedDateUtc` | date or `null` | When the Promotion worker announced the start |
| `PublishedExpiry` | true or `null` | `true` once the worker announced the end |

```json
{
  "_id": "6750a1f2c3d4e5f60718293a",
  "Stockcode": "MG-001",
  "PromotionalPrice": { "$numberDecimal": "18.9" },
  "StartDateUtc": { "$date": "2026-12-27T15:00:00Z" },
  "EndDateUtc": { "$date": "2026-12-29T14:00:00Z" },
  "PublishedDateUtc": { "$date": "2026-12-27T15:00:06.214Z" },
  "PublishedExpiry": null
}
```

There is no status field. The last two fields and the clock tell you where a promotion is:

| `PublishedDateUtc` | `PublishedExpiry` | Meaning |
|---|---|---|
| `null` | `null` | Waiting for its start, or missed: it ended before it was ever announced |
| a date | `null` | The start was announced. The sale should be running. |
| a date | `true` | The end was announced. It is over. |

"Announced" means that RabbitMQ had confirmed the message when the field was set. It does not prove that a worker got
the message or that the price changed. [Lost messages](/operations/lost-messages) covers the difference. If the message
went out and the field could not be set, the next pass sorts it out.

Index: only `_id`. A migration once created a unique index on `Stockcode`, and a later one dropped it. See
[Database migration](/services/db-migration).

Source: [`PromotionEntity.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Promotions/PromotionEntity.cs)

## Migration history

The collection `_migration_history_` has one document per migration that has run. The library MongoDB.Entities writes it.

| Field | What it is |
|---|---|
| `Number` | The number from the class name, 1 to 4 |
| `Name` | The rest of the class name, with spaces |
| `TimeTakenSeconds` | How long it took |

## Who reads and writes

| Collection | Written by | Read by |
|---|---|---|
| `Products` | Product API, Product worker | Product API, Promotion API, Promotion worker, Product worker |
| `ProductTags` | Product API, Tagging worker, seed script | Product API, Tagging worker |
| `Promotions` | Promotion API, Promotion worker | Promotion API, Promotion worker |
| `_migration_history_` | Migration job | Migration job |

Two programs write to `Products`, and both do it the same way: read the document, change it in memory, write all its
fields back. If an admin saves a product at the moment the Product worker applies a sale, the later save wins and the
earlier one is lost. The same is true of `ProductTags`. There is no version number that would notice it. See
[Duplicates and conflicts](/beyond/duplicates-and-conflicts).

No save covers two collections at once. Price and tags are saved by two programs at two moments.

## How values are stored

| In C# | In MongoDB |
|---|---|
| `decimal` | `Decimal128`, which keeps cents exact |
| `DateTimeOffset` | `Date`, in UTC with milliseconds. The original time zone is not kept. |
| `enum` | Its name as text, such as `FlashDeal` |
| `null` | Stored as `null`, not left out |
| The entity's `ID` | `_id`, a text of 24 hex digits |

Field names are the C# property names, with a capital first letter. In `mongosh`, write
`db.Products.find({ Stockcode: "MG-001" })`, with that capital, because MongoDB distinguishes upper and lower case.

::: details What happens when the entity and the data differ
The programs read documents by asking for the fields they need. A field in the database that the C# class does not know
is ignored. A field that is missing in an old document comes back as `null` or a default value. `PromotionId` on
products is such a case: it was added after the first sales had been stored, and the code still handles a product on
sale without one.
:::

<div class="deeper">

**Go deeper:** [Look inside](/run/look-inside) shows how to open this database on your machine, and
[One database, several services](/beyond/shared-database) asks what would change if each service had its own.

</div>
