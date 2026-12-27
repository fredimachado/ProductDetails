# Database migration

::: tip In short
The migration job prepares the database and then exits. It creates the three collections and their indexes, one numbered
step at a time, and writes down which steps are done so that it never repeats one. Today there are four steps, and the
fourth removes something the third created. The APIs and the workers start only after this job has finished.
:::

## The shop before opening day

Before a music shop opens, someone puts up the shelves and labels them: products here, stickers there, promotions in
that drawer. This happens once. When the shop later needs another shelf, nobody rebuilds the shop. Someone adds the one
shelf and writes it in the logbook, so the next person knows it is done.

A **migration** is one such change to a database's structure
([schema migration](https://en.wikipedia.org/wiki/Schema_migration) on Wikipedia). The migration job is a small .NET
program that holds the list of changes. On each start it reads the logbook, does the changes that are missing, and
stops.

[MongoDB](https://www.mongodb.com/docs/manual/introduction/) does not ask for much structure. It creates a
**collection**, a group of similar records, the first time something is saved in it. The part worth preparing is the
**unique index**, a rule that MongoDB itself enforces: no two records may have the same value in this field. The
project uses one to make sure a stock code belongs to one product only.

## How it starts

Besides the migrations, the program is two short files. The first connects to the database and registers the work:

```csharp
var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();

var db = await DB.InitAsync("ProductDetails",
    MongoClientSettings.FromConnectionString(builder.Configuration.GetConnectionString("MongoDb")));

builder.Services.AddSingleton(db);
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
```

Source: [`Program.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.DbMigration/Program.cs)

1. `AddServiceDefaults` adds the logs, traces and health checks that every .NET program here shares. See
   [AppHost and service defaults](/services/apphost).
2. `DB.InitAsync` comes from [MongoDB.Entities](https://mongodb-entities.com/), the library the project uses to talk to
   MongoDB. It opens the database `ProductDetails` and sends it a `ping`. If MongoDB does not answer, the program fails
   here, before it has changed anything.
3. `Worker` is registered as a hosted service, which is .NET's name for code that runs in the background while the
   program is alive.

The worker does the job and then stops the program:

```csharp
protected override async Task ExecuteAsync(CancellationToken stoppingToken)
{
    _logger.LogInformation("Running migrations...");

    await db.MigrateAsync();

    _logger.LogInformation("Migrations complete.");

    _hostApplicationLifetime.StopApplication();
}
```

Source: [`Worker.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.DbMigration/Worker.cs)

The last line matters. A .NET host with a background service runs until someone stops it. `StopApplication` makes this
program a one-shot job, so in the Aspire dashboard the resource `productdetails-dbmigration` ends as **Finished** while
the other services stay **Running**.

## How MigrateAsync decides what to run

`MigrateAsync` belongs to MongoDB.Entities. It works like the logbook:

```mermaid
flowchart TB
  A["Find every class that implements IMigration"] --> B["Read the highest number in _migration_history_"]
  B --> C{"Any migration with a higher number?"}
  C -- "yes" --> D["Run the lowest one"]
  D --> E["Save its number, name and duration"]
  E --> C
  C -- "no" --> F["Done"]
```

- The number comes from the class name. `_001_initialize_productdetails` is migration 1, named
  `initialize productdetails`.
- The logbook is a collection called `_migration_history_` in the same database. Each record holds `Number`, `Name` and
  `TimeTakenSeconds`.
- The library compares only with the **highest** number saved. If two people add migrations on two branches and number 6
  runs before number 5 is merged, number 5 is skipped for good on that database.

::: details What happens when a migration fails
The failed migration is not saved in `_migration_history_`, because saving happens after it succeeds. The error leaves
`ExecuteAsync`, the host stops, and since .NET 11 `Run` throws the error again, so the process ends with a failure code
([breaking change notes](https://learn.microsoft.com/dotnet/core/compatibility/extensions/11/ihost-runasync-stopasync-throw-backgroundservice-failure)).

The next start of the job tries again from the migration that failed. There is no rollback: whatever the migration did
before the error stays in the database. The APIs and the workers do not start, because they wait for the job to end
without an error. The dashboard shows each of them as **Failed to start**.
:::

## The four migrations and their story

Every migration is a class with one method, `UpgradeAsync`. This is the first one:

```csharp
public class _001_initialize_productdetails : IMigration
{
    public async Task UpgradeAsync()
    {
        await DB.Default.CreateCollectionAsync<ProductEntity>(options => { });

        await DB.Default.Index<ProductEntity>()
            .Key(p => p.Stockcode, KeyType.Ascending)
            .Option(o => o.Unique = true)
            .CreateAsync();
    }
}
```

Source: [`_001_initialize_productdetails.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.DbMigration/Migrations/_001_initialize_productdetails.cs)

The next two do the same for the other collections, and the last one takes something away:

| Migration | What it does |
|---|---|
| [`_001_initialize_productdetails`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.DbMigration/Migrations/_001_initialize_productdetails.cs) | Creates `Products` with a unique index on `Stockcode` |
| [`_002_initialize_producttags`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.DbMigration/Migrations/_002_initialize_producttags.cs) | Creates `ProductTags` with a unique index on `Stockcode` |
| [`_003_initialize_promotions`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.DbMigration/Migrations/_003_initialize_promotions.cs) | Creates `Promotions` with a unique index on `Stockcode` |
| [`_004_delete_promotions_stockcode_index`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.DbMigration/Migrations/_004_delete_promotions_stockcode_index.cs) | Drops the index that number 3 created |

For products and tags, "one record per stock code" is right. For promotions it is wrong. A promotion is not deleted when
it ends, so a unique stock code would allow each product one promotion in its whole life. The cable could go on sale
once and never again.

The repository's history shows how it went. Migration 3 arrived together with the first version of the Promotion API.
Four days later, on the day the code for creating promotions was added, migration 4 dropped the index:

```csharp
await DB.Default.Index<PromotionEntity>()
    .DropAsync("Stockcode(Asc)");
```

`Stockcode(Asc)` is the name MongoDB.Entities gives an index when nobody chooses one: the field and its direction.

The rule that replaced the index is softer and more exact: a product may have many promotions, but two of them may not
overlap in time. A unique index cannot express that, so the check lives in the code that creates a promotion. See
[Promotion API](/services/promotion-api).

### Why not just edit migration 3?

Because databases already exist where migration 3 has run. Its number is in their logbook, so an edited version would
never run there, and those databases would keep the old index. A new migration reaches every database, old and new. On a
brand-new one, the job creates the index and drops it moments later, which costs nothing.

That is the working rule for migrations: once one has run anywhere that matters, leave it alone and add another.

## Who waits for the job

The AppHost starts the job like this:

```csharp
var dbMigration = builder.AddDotnetProject("productdetails-dbmigration",
    "../ProductDetails.DbMigration/ProductDetails.DbMigration.csproj")
    .WithReferenceWait(mongoDb);
```

Source: [`Program.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.AppHost/Program.cs) of the AppHost

So the job waits until MongoDB is healthy. It does not need RabbitMQ. In the other direction, both APIs and all three
workers wait for the job. Each of them has this line:

```csharp
    .WaitForCompletion(dbMigration)
```

[`WaitForCompletion`](https://aspire.dev/hub/glossary/waitforcompletion/) holds a program back until the job has ended,
and ended without an error. `WaitFor`, which the programs use for MongoDB and RabbitMQ, would be the wrong one here. It
waits until something is running, and a job that is running has not done its work yet.

```mermaid
flowchart TB
  M[("MongoDB")] --> J["Migration job"]
  J -- "finished" --> S["Two APIs and three workers"]
  R[("RabbitMQ")] --> S
  S -- "the web app waits for the two APIs" --> W["Web app"]
```

On every start after the first, the job finds nothing to do and the wait is over in a moment. The first start is the one
that needs it. If the services began side by side with the job, one of them could use a database that has no indexes
yet:

- **Reads would be fine.** Asking for products in a collection that does not exist returns an empty list. The Promotion
  worker would find no promotions.
- **A save would create the collection early.** The migration would still work, because MongoDB accepts a request to
  create a collection that already exists with the same options
  ([MongoDB docs](https://www.mongodb.com/docs/manual/reference/command/create/)).
- **Two products with the same stock code could both be saved.** `ProductRepository` does not look for an existing
  product first. It inserts and lets the unique index refuse the second one. Without the index both would succeed, and
  then migration 1 would fail, because MongoDB cannot build a unique index over duplicates.

The last case is rare, and tedious to repair. One line for each program rules it out.

`WaitForCompletion` works only while the AppHost runs the programs on your machine. In a deployed system the traffic is
real, and something else has to make sure that the job goes first.

<div class="deeper">

**Go deeper:** [Deploying it](/beyond/deploying) covers running migrations before the new version of the
services starts.

</div>

## Running it again

The job runs on every start of the AppHost, and running it twice changes nothing. Two things to know:

- **Emptying the collections is not a reset.** The [seed script](/run/seed-data) deletes the documents and leaves
  `_migration_history_` and the indexes alone, so the job has nothing to do afterwards.
- **Deleting the MongoDB volume is a full reset.** The logbook goes with it, and all four migrations run again on the
  next start. See [Reset the data](/operations/reset).

If someone drops a collection by hand, its indexes go too, but the logbook still says the migration ran. The job will
not bring the index back.

::: details Two copies of the job at the same time
`MigrateAsync` takes no lock. Two copies started together would both read the same highest number and both run the same
migrations. Creating the same index twice is harmless. Dropping one twice is an error, so the slower copy could fail at
migration 4, and a migration that changes data could apply its change twice. The AppHost starts one copy, so this comes
up only in a deployment that runs several.
:::

## Adding a migration

Suppose promotions became slow to look up, because after migration 4 no index helps to find the promotions of a
product. The next step would be a fifth class in the
[`Migrations`](https://github.com/fredimachado/ProductDetails/tree/main/src/ProductDetails.DbMigration/Migrations)
folder. This is a sketch, not code from the repository:

```csharp
public class _005_index_promotions_by_stockcode : IMigration
{
    public async Task UpgradeAsync()
    {
        await DB.Default.Index<PromotionEntity>()
            .Key(p => p.Stockcode, KeyType.Ascending)
            .Key(p => p.EndDateUtc, KeyType.Ascending)
            .CreateAsync();
    }
}
```

There is no list to update. The library finds the class by its interface. Use the next free number, keep the name
short, and write it so that a second run after a failure in the middle does no harm.

The entity classes, such as `PromotionEntity`, belong to
[`ProductDetails.Infrastructure`](https://github.com/fredimachado/ProductDetails/tree/main/src/ProductDetails.Infrastructure/Data)
and are internal to it. The project file gives the migration job access. This saves a second description of the same
records. The cost is that old migrations use today's entity: rename `Stockcode` and migration 1 changes with it.

<div class="deeper">

**Go deeper:** [Data model](/reference/data-model) lists every collection, field and index after the four migrations.

</div>