# The big picture

::: tip In short
Product Details is a web app, two APIs, three workers and one short job that prepares the database. They share one
database, MongoDB, and send each other announcements through a message broker, RabbitMQ. The two APIs answer the
browser. The workers do the rest in the background. This page names each piece and shows how they connect.
:::

## The whole shop on one page

The diagram shows every program and the path a promotion takes through them. The numbers are the steps:

1. An admin creates a promotion on the Admin page, or presses **Stop** to end one now.
2. The Promotion API saves it in MongoDB. Nothing else happens yet.
3. The Promotion worker finds promotions that have started or ended, and announces them on RabbitMQ.
4. The Product worker and the Tagging worker each get their own copy. One sets prices, the other sets tags.
5. Both announce that a product changed.
6. The Product API hears that.
7. It tells every open storefront, and each one asks for the products again.

![The web app, two APIs, three workers, the migration job, MongoDB and RabbitMQ, with the seven steps of a promotion numbered on the arrows between them](/images/service-flow.svg)

Read it from left to right:

- **Left:** the web app, which runs in a browser. Visitors use the storefront, and the admin uses the Admin area.
- **Next to it:** the two APIs. They are the only programs the web app talks to.
- **Middle:** the Promotion worker, and below it MongoDB, the database, where products, tags and promotions are stored.
- **Right:** the other two workers. The two orange shapes are the places in RabbitMQ that announcements pass through.

The diagram uses the names from the code. `ProductDetails.Api` is the Product API, `Promotion.Worker` is the Promotion
worker, and `ProductDetails.Worker` is the Product worker.

## What each piece does

| Piece | What it is | What it does |
|---|---|---|
| [Web app](/services/web/) | A [React](https://react.dev/) program that runs in the browser | Shows the storefront and the Admin area |
| [Product API](/services/api/) | A .NET web service | Gives out the product list, saves edits to products and tags, checks the admin password, and tells open pages when something changed |
| [Promotion API](/services/promotion-api) | A .NET web service | Saves a new promotion, or ends a running one early |
| [Promotion worker](/services/promotion-worker) | A .NET background program | Looks for promotions that have begun or ended, every 10 seconds, and announces each one |
| [Product worker](/services/product-worker) | A .NET background program | Sets the sale price, and later puts the regular price back |
| [Tagging worker](/services/tagging-worker) | A .NET background program | Adds the Save and Flash Deal tags, and later turns them off |
| [Migration job](/services/db-migration) | A .NET program that runs once and exits | Creates the database's collections and indexes |
| [MongoDB](https://www.mongodb.com/docs/manual/introduction/) | A [document database](https://en.wikipedia.org/wiki/Document-oriented_database) | Stores products, tags and promotions |
| [RabbitMQ](https://www.rabbitmq.com/) | A [message broker](https://en.wikipedia.org/wiki/Message_broker) | Takes announcements from one program and hands a copy to every program that asked for them |

A **collection** is MongoDB's word for a group of similar records, and an **index** is what lets it find one of them
quickly, like the index at the back of a book.

You do not start these nine pieces by hand. A tool called [Aspire](/run/aspire) starts them all with one command and
shows them on a dashboard.

## Four ways the pieces talk

The arrows in the diagram have four styles, because there are four kinds of conversation.

**A question that waits for an answer.** The browser sends a request over
[HTTP](https://developer.mozilla.org/docs/Web/HTTP/Guides/Overview), the protocol of the web, and waits for the reply.
It asks for the product list with [GraphQL](/concepts/graphql), a language for saying exactly which data you want. It
sends changes, such as "save this product", to [REST endpoints](/concepts/rest-apis), web addresses that each do one
job.

**An announcement that waits for nobody.** A worker tells RabbitMQ "the sale on the strings has begun" and goes back to
its own work. It does not know who is listening. RabbitMQ gives a copy to each program that asked for this kind of
announcement. These announcements are called **messages**.

**A tap on the shoulder.** The Product API keeps a connection open to every storefront page. When something changes, it
sends the signal `ProductsChanged` down that connection, and the page asks for the products again. This uses
[SignalR](https://learn.microsoft.com/aspnet/core/signalr/introduction), a .NET library for
[live updates](/concepts/real-time).

**Reading and writing the shared records.** The APIs and the workers all read and write MongoDB directly.

## Three rules that shape everything

### APIs answer, workers react

The two APIs do short work while someone waits. They check the request, save something and reply. Anything that takes
time or must happen later belongs to a worker. That is why **Create promotion** answers right away and the price
changes a few seconds later.

### The programs never call each other

No API calls another API, and no worker calls an API. They leave data in MongoDB and messages in RabbitMQ. So you can
stop the Tagging worker and the shop still sells at the right price, only without new stickers. The other side of this
rule is that a program that is stopped does not hear the announcements made while it is away. In this project those are
lost, and [Lost messages](/operations/lost-messages) explains why.

### Everyone sees the change, but not at the same moment

A sale passes through several programs, so its price, its stickers and the visitor's screen change one after another,
usually within about ten seconds of the click. In between, the pieces disagree for a moment and then agree again. This
is called [eventual consistency](/concepts/consistency).

## Who writes what

All programs use one database. This table shows which of them change each collection:

| Collection | Holds | Changed by |
|---|---|---|
| `Products` | Name, description, image, price, and during a sale the regular price | Product API, Product worker |
| `ProductTags` | The tags of each product | Product API, Tagging worker |
| `Promotions` | Each promotion, and whether its start and end were announced | Promotion API, Promotion worker |

Sharing one database keeps the project small. It also ties the programs together: change the shape of a product, and
every program that reads products must agree. [One database, several services](/beyond/shared-database) shows how you
would split it.

## Where each piece lives in the code

Everything is under
[`src`](https://github.com/fredimachado/ProductDetails/tree/main/src). The [project map](/reference/project-map) lists
every folder. In short:

| Folder | What it holds |
|---|---|
| `ProductDetails.Domain` | The shop's rules: what a product, a tag and a promotion may do |
| `ProductDetails.Infrastructure` | The code that talks to MongoDB and RabbitMQ, and checks logins |
| `ProductDetails.Api`, `ProductDetails.Promotion.Api` | The two APIs |
| `ProductDetails.Promotion.Worker`, `ProductDetails.Worker`, `ProductDetails.Tagging.Worker` | The three workers |
| `ProductDetails.DbMigration` | The migration job |
| `productdetails-web` | The web app |
| `ProductDetails.AppHost`, `ProductDetails.ServiceDefaults` | The Aspire program that starts everything, and settings every service shares |

## Where to go next

- [Follow one promotion](/guide/follow-a-promotion) shows these pieces working together, step by step.
- [The ideas in plain words](/guide/key-ideas) explains every idea on this page in a paragraph each.
