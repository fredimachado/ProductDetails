# Services and workers

::: tip In short
Product Details is several small programs instead of one large one. Two of them answer requests, three work in the
background, and one prepares the database and exits. This page explains the difference between the two kinds, what the
split buys, and what the programs pay for sharing one database.
:::

## The counter and the back room

Picture a small music shop. At the counter, somebody answers customers: "How much is this cable?" In the office, the
manager writes in a notebook: "Instrument cable, $18.90 from today until Friday." Three more people work in the back.
One reads the notebook every few seconds and calls out when a sale should begin or end. One walks to the shelf and
swaps the price on the label. One puts a "Save $1.60" sticker next to it.

The person at the counter waits for somebody to ask. The people in the back never talk to a customer. They react to the
clock or to somebody calling out. If the person with the stickers goes to lunch, the counter stays open.

Programs can be split the same way. A **service** is a program that runs on its own, does one job and works together
with others. This project has two kinds:

- An **API** ([application programming interface](https://en.wikipedia.org/wiki/API)) is the counter. It waits for a
  request, answers it, and waits again.
- A **worker** is somebody in the back. Nobody sends it a request. Something else starts its work, such as a timer or a
  message.

## The programs in this project

| Program | What starts its work | What it writes |
|---|---|---|
| Product API | A request, or a "product changed" message | Products and the tags an admin picks |
| Promotion API | A request | Promotions |
| Promotion worker | A timer | Marks on promotions |
| Product worker | A promotion message | Prices |
| Tagging worker | A promotion message | The tags of a sale |
| Migration job | Its own start, once | Collections and indexes |

The web app is a seventh program. It runs in the visitor's browser and keeps no shop data of its own. It asks the two
APIs.

```mermaid
flowchart TB
  Web["Web app"] --> Api["Product API"]
  Web --> PromoApi["Promotion API"]
  Api <--> Mongo[("MongoDB")]
  PromoApi <--> Mongo
  Mongo <--> Sched["Promotion worker"]
  Sched -- "a sale began or ended" --> Rabbit{{"RabbitMQ"}}
  Rabbit --> Price["Product worker"]
  Rabbit --> Tag["Tagging worker"]
  Price -- "new price" --> Mongo
  Tag -- "new tags" --> Mongo
```

No program calls another one directly, apart from the web app calling the APIs. The rest talk in two ways. They leave
data in [MongoDB](https://www.mongodb.com/docs/manual/), the database, and they send messages through
[RabbitMQ](https://www.rabbitmq.com/), a program that passes messages on. The picture leaves out one arrow. After its
work, each of the last two workers sends a "product changed" message, and the Product API receives it.

## The same start, with or without a web server

Both kinds are .NET console programs with a `Program.cs` that builds a
[host](https://learn.microsoft.com/dotnet/core/extensions/generic-host), the object that holds the program's services
and keeps it running. An API starts with `WebApplication.CreateBuilder(args)`, which includes a web server. A worker
starts with `Host.CreateApplicationBuilder(args)`, which does not. This is the whole start of the Promotion worker:

```csharp
var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddInfrastructure(builder.Configuration)
                .AddRepositories();

builder.AddRabbitMQClient("rabbitmq");

builder.Services.AddRabbitMqPublisher(builder.Configuration);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<PromotionScheduler>();
builder.Services.AddHostedService<Worker>();

var host = builder.Build();

host.Run();
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Promotion.Worker/Program.cs)

`AddHostedService` registers a class that the host starts with the program. In this worker it is a loop on a timer. In
the other two it is the class that listens to RabbitMQ.

A worker opens no port, so nothing can call it. That is less to protect, and also less to look at. You cannot open a
worker in a browser to see if it is well. You learn what it does from its logs and
[traces](/concepts/observability), and from the data it changes.

Each program takes only the parts it needs. The Promotion API never touches RabbitMQ. The Promotion worker sends
messages and receives none. Both use the same two shared projects, `ProductDetails.Domain` and
`ProductDetails.Infrastructure`, which the compiler puts into every program. [Domain and infrastructure](/concepts/layers)
explains what goes in which.

## What the split buys

**Parts can stop alone.** The storefront needs the Product API and MongoDB. If every worker stops, visitors still see
the catalog, with the prices as they were. The Admin area can still create promotions, and they wait in MongoDB. When
the Promotion worker comes back, it starts the ones whose time has come and has not passed.

The other two workers are less forgiving. A message sent while the Product worker is stopped does not wait for it, and
that sale never reaches the price. The reason is in how the queues are declared, which
[Messaging with RabbitMQ](/concepts/messaging) explains.

**One event can start several jobs.** The Promotion worker says once that a sale began. Changing the price and adding
the tag are two programs that know nothing about each other. The project's README calls this split deliberate, to show
the idea. [One event, several consumers](/concepts/fan-out) covers it.

**Each part can change on its own schedule.** You can stop, change and restart the Tagging worker without touching the
others, as long as the messages and the stored data keep their shape.

A split often buys one more thing, running more copies of the busy part. This code cannot do that yet, for reasons
that [More than one instance](/beyond/scaling) lists.

## What sharing one database costs

All of the programs use one MongoDB database, called `ProductDetails`. Here is who uses which collection. A collection
is MongoDB's word for a group of similar records.

| Collection | Written by | Also read by |
|---|---|---|
| `Products` | Product API, Product worker | Promotion API, Promotion worker |
| `Promotions` | Promotion API, Promotion worker | |
| `ProductTags` | Product API, Tagging worker | |

A common rule for this style of system is that each service owns its data and nobody else opens its database.
Microsoft describes it as
[data sovereignty per microservice](https://learn.microsoft.com/dotnet/architecture/microservices/architect-microservice-container-applications/data-sovereignty-per-microservice).
Product Details breaks that rule, and the reward is real. The Promotion API can check that a product exists by looking
it up. The Promotion worker reads the current price at the moment it announces a sale. Nobody keeps a second copy of the
products that could fall behind.

The bill comes in three parts:

- **The stored shape is a contract.** Rename a field of a product, and four programs must agree on the new name. You
  can no longer release them one by one. All of them compile the same `ProductEntity` class, so the change is easy to
  make in the code. It is harder to roll out while old and new versions run side by side.
- **Two programs write the same record.** The Product API and the Product worker both save products, and each save
  writes the whole product. A save can undo another one that landed a moment before.
  [Storing data in MongoDB](/concepts/documents) shows how.
- **One database is one thing to lose.** While MongoDB is down, none of the programs can do its job, however many there
  are.

Seen from the data, this is one application cut into several programs. That is a fair design for a system this size.
Call it what it is, and don't expect the independence that separate databases would give.

## Would one program do?

For a shop with twelve products, yes. One web application could answer the requests and run the timer as a background
service. When a sale begins, it would call one method for the price and another for the tags. It would not need
RabbitMQ, because a method call inside one program does not get lost on the way. The signal to the browsers would be one
more method call.

| | One program | This project |
|---|---|---|
| Starting a sale | A method call | A message to two workers |
| Price and tags | Can be saved one after the other | Saved by two programs, in any order |
| A crash | Stops everything | Stops one job |
| Finding a problem | One log | Six logs, joined by traces |
| Running it | One program and a database | Seven programs, a database and RabbitMQ |

If you are starting something new, begin with the left column. Keep the parts apart inside the one program, in separate
projects or folders with clear interfaces, a style known as a modular monolith. Split a part off when you can name the
reason: it needs more copies than the rest, another team owns it, or it must keep running while the rest is down.

This project is split because it exists to show how the pieces talk to each other. Read it for how the split works, and
not as advice to split.

<div class="deeper">

**Go deeper:** [One database, several services](/beyond/shared-database) shows how to give each service its own data.
[What happens when a part fails](/operations/failures) goes through the programs one at a time, and
[AppHost and service defaults](/services/apphost) shows how one command starts them all.

</div>

## Learn more

- Microsoft, [Worker services in .NET](https://learn.microsoft.com/dotnet/core/extensions/workers)
- Martin Fowler, [Monolith first](https://martinfowler.com/bliki/MonolithFirst.html)
- Chris Richardson, [Database per service](https://microservices.io/patterns/data/database-per-service.html) and
  [Shared database](https://microservices.io/patterns/data/shared-database.html)
