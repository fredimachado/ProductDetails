# One database, several services

::: tip In short
All the services here read and write one MongoDB database, through one shared library. That is simple, and the numbers
always agree. It also means that no service can change its data without asking what the others do with it. This page
shows who uses what today, how ownership could be made clear without moving anything, and what each service would have to
be told if the database were split.
:::

## One stockroom, five keys

In Mia's shop, everyone has a key to the stockroom. The person who plans sales walks in and looks at the price list. The
person with the price gun corrects it. Nobody has to ask anybody. Then Mia wants to reorganize the shelves and finds that
five people have learned where everything is.

The other way is a counter. Only the stockroom staff go in, and everyone else asks or is told. It takes longer, and the
shelves can change without anyone noticing.

## Who uses what today

There are three collections, which is MongoDB's word for a group of similar records:

| Collection | Written by | Read by |
|---|---|---|
| `Products` | Product API, Product worker | Product API, Product worker, Promotion API, Promotion worker |
| `ProductTags` | Product API, Tagging worker | Product API, Tagging worker |
| `Promotions` | Promotion API, Promotion worker | Promotion API, Promotion worker |

The migration job creates all three. [Data model](/reference/data-model) lists the fields.

Nothing in the code enforces this table. Both APIs and all three workers register every repository, with one line:

```csharp
public static IServiceCollection AddRepositories(this IServiceCollection services)
{
    services.AddSingleton<IProductRepository, ProductRepository>();
    services.AddSingleton<ITagRepository, TagRepository>();

    services.AddSingleton<IPromotionRepository, PromotionRepository>();

    return services;
}
```

Source: [`ServiceCollectionExtensions.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/ServiceCollectionExtensions.cs)

So the Tagging worker could change a price, and no tool would object.

## What sharing gives

It gives a lot, and a small project should not give it up lightly:

- **Fresh answers.** The Promotion API checks that a product exists by looking at the product, not at a copy.
- **No extra messages.** The Promotion worker reads the current regular price at the moment it needs it.
- **One place to look.** One database shows everything when something is wrong.

## What sharing costs

- **A change touches many programs.** Suppose that the price should become an amount and a currency. Four programs read or
  write `Products`, and all four need the new code at the same moment.
- **The rules can be walked around.** `Product` protects itself: a sale price must be below the regular price. That
  works because every program uses the same `ProductRepository`. A new program with its own code could skip it.
- **Writers get in each other's way.** Two programs write whole product records, so one can erase the other's change.
  [Duplicates and conflicts](/beyond/duplicates-and-conflicts) shows how.
- **They fail together.** If MongoDB is slow because of one service, it is slow for all.

Teams feel this most. With five programs and one person, "ask the others" is quick. With five teams, it is a meeting. The
common advice for that case is a [database per service](https://microservices.io/patterns/data/database-per-service.html):
each service owns its data, and the others get at it only through its API or its messages.

## Clear ownership without moving anything

Most of the benefit comes from knowing who owns what, and that needs no second database:

1. **Give each program only what it uses.** Split `AddRepositories` into three methods, one for each collection.
2. **Give read access its own interface.** The two promotion programs only read products. An interface with a single
   method, `GetByStockcodeAsync`, would say so, and the compiler would keep it that way.
3. **Give each program its own MongoDB user.** Today all of them use the same connection string. MongoDB's
   [roles](https://www.mongodb.com/docs/manual/core/collection-level-access-control/) can allow a user to read one
   collection and write another. Then the table above is enforced, whatever the code says.

::: details Why the first step is more than three methods
`AddMediatR` registers every handler in the Domain project, whichever program calls it. The Tagging worker registers the
handler that changes prices, although it never uses it. In the Development environment, .NET
[checks at startup](https://learn.microsoft.com/dotnet/core/extensions/generic-host#host-builder-settings) that every
registered class can be built. A Tagging worker with only the tag repository would fail that check and not start.

So the handlers have to be divided as well, for example into one project for products, one for tags and one for
promotions. That work shows where the parts really depend on each other.
:::

## Splitting it

If the shop grew into teams, promotions would be the first part to separate. They have their own two programs, and nobody
else touches their collection. The hard part is what they read from `Products`:

| Who needs it | What it reads today | What it would have to be told |
|---|---|---|
| Promotion API | Does the product exist? | A product was added |
| Promotion API | Is it on sale? | A sale began, a sale ended |
| Promotion worker | The regular price, for the message | The regular price changed |
| Promotion worker | Is another sale still running? | A sale began, a sale ended |

The two promotion programs would keep a small copy of these facts in their own database and update it from messages:

```mermaid
flowchart TB
  subgraph P["Products"]
    PA["Product API"] --> PD[("Products, tags")]
    PW["Product worker"] --> PD
  end
  subgraph R["Promotions"]
    RA["Promotion API"] --> RD[("Promotions, copy of product facts")]
    RW["Promotion worker"] --> RD
  end
  P -- "added, price changed, sale began or ended" --> R
  R -- "start a sale, end a sale" --> P
```

Today's `ProductChangedMessage` is not enough for that. It carries only the product code, which means "go and look", and
looking is what would no longer be possible. The new messages have to contain the facts.

The Tagging worker is almost split already. It touches only `ProductTags`, and the start message brings the prices and
the end date it needs. But the Product API writes to that collection too, when Mia adds **Best Seller**, and it reads
the tags for every page. Someone has to own them.

## What gets harder after a split

- **The copy is late.** Mia lowers a price, and a sale on the same product begins a second later. The start message may
  still carry the old regular price. The final check has to happen where the data is owned, in the Product worker.
- **A refusal needs a way back.** The Promotion API compares the prices when Mia creates a promotion, but the regular
  price can drop before the sale starts. Then the Product worker throws an exception, and the message is dropped. After
  a split, the Promotion side would believe that the sale is running. The Product worker would have to answer with a
  message such as "sale refused".
- **Lost messages do lasting damage.** A lost message means a copy that stays wrong. So
  [durable queues](/beyond/durable-messaging) and [an outbox](/beyond/outbox) come first, not later.
- **The first copy.** A new service starts with an empty copy and needs a way to load what already exists.

## Should this project split?

No. One person can hold it in mind, and one shop has one catalog. The programs are separate here to show how separate
programs work together, not because the shop needs them apart. For a real shop of this size, one program with clear parts
inside, a [modular monolith](https://fredimachado.github.io/NCafe/beyond/boundaries#start-with-a-modular-monolith), would
do the same with much less to run.

If you want to see the split version, NCafe works that way. Each of its services keeps its own data and learns about the
others [only from messages](https://fredimachado.github.io/NCafe/concepts/microservices#the-integration-rule).

## What this project would add first

1. **One registration method per collection,** with the handlers divided the same way, so that each `Program.cs` says what
   the program uses.
2. **A read-only interface for products** in the two promotion programs.
3. **Separate MongoDB users,** when it runs somewhere that matters.

<div class="deeper">

**Go deeper:** [Services and workers](/concepts/services-and-workers) explains why there are several programs in the first
place. [Domain and infrastructure](/concepts/layers) shows where the repositories fit.

</div>
