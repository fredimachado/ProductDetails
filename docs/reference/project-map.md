# Project map

::: tip In short
This page says what is in every folder of the repository, and in which one to look for a given thing. The code is in
`src/`: seven programs, three shared libraries and the web app. The tests are in `tests/`, and this site is in `docs/`.
:::

Finding your way in new code is like the first day in a big shop: it helps to know which shelf is which before you look
for one item. Start with the table at the end if you already know what you want to change.

## The top folder

| Path | What it holds |
|---|---|
| [`src/`](https://github.com/fredimachado/ProductDetails/tree/main/src) | All programs, the shared libraries and the web app |
| [`tests/`](https://github.com/fredimachado/ProductDetails/tree/main/tests) | Two test projects |
| [`scripts/`](https://github.com/fredimachado/ProductDetails/tree/main/scripts) | `Seed-MusicGear.ps1`, which [loads the sample data](/run/seed-data) |
| `docs/` | This site and the PDF books |
| `.github/` | Workflows that GitHub runs to build the site and the books |
| [`ProductDetails.slnx`](https://github.com/fredimachado/ProductDetails/blob/main/ProductDetails.slnx) | The solution: the list of all .NET projects, for the editor and for `dotnet` |
| [`aspire.config.json`](https://github.com/fredimachado/ProductDetails/blob/main/aspire.config.json) | Tells the Aspire command line which project is the AppHost |
| [`README.md`](https://github.com/fredimachado/ProductDetails/blob/main/README.md) | A short introduction |

## How the projects depend on each other

An arrow means "uses the code of".

```mermaid
flowchart TB
  P["Two APIs, three workers, migration job"] --> I["ProductDetails.Infrastructure"]
  P --> S["ProductDetails.ServiceDefaults"]
  I --> D["ProductDetails.Domain"]
  AT["ProductDetails.Api.Tests"] -- "Product API only" --> P
  DT["ProductDetails.Domain.Tests"] --> D
  H["ProductDetails.AppHost"] -. "starts" .-> P
  H -. "starts" .-> W["productdetails-web"]
```

`ProductDetails.Domain` depends on no other project. That is deliberate, and
[Domain and infrastructure](/concepts/layers) explains why. The AppHost starts the programs by the path of their
project files and uses none of their code.

## Programs

| Project in `src/` | What it is | Guide |
|---|---|---|
| `ProductDetails.Api` | Product API | [Product API](/services/api/) |
| `ProductDetails.Promotion.Api` | Promotion API | [Promotion API](/services/promotion-api) |
| `ProductDetails.Promotion.Worker` | Starts and ends promotions on time | [Promotion worker](/services/promotion-worker) |
| `ProductDetails.Worker` | Changes prices | [Product worker](/services/product-worker) |
| `ProductDetails.Tagging.Worker` | Switches a promotion's tags on and off | [Tagging worker](/services/tagging-worker) |
| `ProductDetails.DbMigration` | Prepares the database, then ends | [Database migration](/services/db-migration) |
| `ProductDetails.AppHost` | Starts everything on your machine | [AppHost and service defaults](/services/apphost) |

Each has a `Program.cs`, where it begins, and most have an `appsettings.json` with their
[settings](/reference/configuration) and a `Properties/launchSettings.json` with their port or environment. The Product
worker and the Tagging worker consist of little else, because their work is in the Domain project.

### Inside ProductDetails.Api

| Folder or file | What it holds |
|---|---|
| `Auth/Login` | The login endpoint and its limit on attempts |
| `GraphQL/Products` | The queries, the product type and its DataLoader |
| `GraphQL/ProductTags` | The tag type, its DataLoader and the words on the stickers |
| `GraphQL/ServiceCollectionExtensions.cs` | Registers the GraphQL server and its types |
| `Products/Insert`, `Products/Update` | One endpoint each |
| `Products/Tags` | What the two tag endpoints share, with `Assign` and `Remove` below it |
| `Realtime` | The SignalR hub and the class that sends the signal |

An endpoint folder usually has the same files: `Endpoint.cs` does the work, `Request.cs` describes the body,
`Validator.cs` holds the rules and `Summary.cs` the text for the Swagger page.

### Inside the other programs

| Folder or file | What it holds |
|---|---|
| `ProductDetails.Promotion.Api/Promotions/Create` | `POST /promotions` |
| `ProductDetails.Promotion.Api/Promotions/Stop` | `POST /promotions/stop` |
| `ProductDetails.Promotion.Worker/Worker.cs` | The loop that looks for due promotions |
| `ProductDetails.DbMigration/Migrations` | One class per migration, numbered |
| `ProductDetails.AppHost/Hosting` | A small helper that combines "give the address" and "wait for it" |

## Shared libraries

### ProductDetails.Domain

The rules of the shop. It does not know about HTTP, MongoDB or RabbitMQ.

| Folder | What it holds |
|---|---|
| `Products` | The product with its price rules, and the interface of its repository |
| `Products/Commands` | Putting a product on sale and ending the sale |
| `Promotions` | The promotion, its repository's interface, and `PromotionScheduler.cs`, which picks the due ones |
| `Promotions/Commands` | Creating and stopping a promotion |
| `Tags` | A product's tags, the kinds and categories |
| `Tags/Commands` | Adding and removing tags, by hand or for a promotion |
| `Messages` | The three [messages](/reference/messages) |
| `Messaging` | The interface for sending a message |
| `Exceptions` | One class per rule that can be broken, with its text |

### ProductDetails.Infrastructure

The connection between those rules and the outside world.

| Folder or file | What it holds |
|---|---|
| `Auth` | Admin password, tokens and the Admin policy |
| `Behaviors` | A log line around every command |
| `Data` | The entities stored in MongoDB and the repositories that read and write them |
| `Messaging` | [Sending and receiving with RabbitMQ](/services/messaging-library) |
| `CorsExtensions.cs` | Lets any website call the APIs from a browser |
| `ExceptionHandlerExtensions.cs` | Turns an exception into an [error answer](/reference/rest-endpoints#when-the-shop-says-no) |
| `ServiceCollectionExtensions.cs` | Registers all of this, for `Program.cs` to call |

### ProductDetails.ServiceDefaults

One file, `Extensions.cs`, with the logs, metrics, traces and health checks that all programs share.

## The web app

`src/productdetails-web` holds the storefront and the Admin area, which are one React app.

| Path | What it holds |
|---|---|
| `index.html`, `src/main.jsx` | Where the app begins: the empty page, and the code that draws the app in it |
| `src/App.jsx` | Chooses between storefront and Admin area by the address |
| `src/components` | The [storefront](/services/web/storefront) |
| `src/admin` | The [Admin area](/services/web/admin) |
| `src/config.js` | The addresses of the two APIs |
| `src/index.css` | The styles, with Tailwind CSS |
| `public/images/products` | The product pictures. Each has a small and a large file, and the app uses the small ones. |
| `vite.config.js`, `eslint.config.js`, `tailwind.config.js` | Settings of the build tool, the code checker and Tailwind CSS |

## Tests

| Project in `tests/` | What it checks |
|---|---|
| `ProductDetails.Domain.Tests` | Price rules, creating and stopping promotions, the scheduler, tags |
| `ProductDetails.Api.Tests` | Login and tokens, who may call the tag endpoints, validation, tag texts, the live signal |

They use neither MongoDB nor RabbitMQ. [Testing without the outside world](/concepts/testing) shows how, and
[Run the checks](/contributing/checks) how to start them.

Some code in the Domain project is `internal`, which means that other projects cannot see it. Its project file makes an
exception for the Domain tests. The entities and repositories in Infrastructure are `internal` too, with an exception for
the migration job.

## Documentation

| Path in `docs/` | What it holds |
|---|---|
| `guide`, `run`, `concepts`, `services`, `reference`, `operations`, `beyond`, `contributing` | The English pages |
| `index.md` | The home page |
| `pt-BR` | The same pages in Brazilian Portuguese |
| `images` | Pictures and screenshots, also used by the README |
| `public` | The logo and the flags of the language menu |
| `scripts` | A script that copies `images` to where the site can show them |
| `.vitepress` | The site's settings, menu, translations check and theme |
| `book` | What turns the pages into PDF books |

## Names that can mislead

- `Promotions/IProductRepository.cs` in the Domain project contains `IPromotionRepository`. The file name is a leftover.
  The product repository's interface is in `Products/IProductRepository.cs`.
- The classes in `Promotions/Create` of the Promotion API have the namespace `Promotions.Insert`.
- `GraphQL/ProductTags/ProductExtensions.cs` in the Product API contains `ProductTagsExtensions`, the class that adds
  `tags` to a product.
- The Tagging worker's `launchSettings.json` calls its profile `ProductDetails.Consumer`.
- The `README.md` in `src/productdetails-web` is the one from Vite's project template. It says nothing about this app.
- `ProductDetails.Worker` is the **Product worker**. The other two workers have their subject in the project name,
  `Promotion` and `Tagging`. This one does not.
- There are two classes called `Tag`: one in the Domain project with the rules, one in Infrastructure as it is stored.

## Where to change what

| To change | Go to |
|---|---|
| A price rule | `ProductDetails.Domain/Products/Product.cs` |
| When a promotion starts or ends | `ProductDetails.Domain/Promotions/PromotionScheduler.cs` |
| What counts as a flash deal | `ProductDetails.Domain/Tags/Commands/AddPromotionTagsCommand.cs` |
| The words on a sticker | `ProductDetails.Api/GraphQL/ProductTags/TagText.cs` |
| Which tags show, and where | `productdetails-web/src/components/productTags.js` |
| Colors | `productdetails-web/src/index.css` |
| A validation rule | `Validator.cs` next to the endpoint |
| What a program does with a message | The `Subscribe` calls in its `Program.cs` |
| A stored field | The entity in `ProductDetails.Infrastructure/Data` |
| Ports, passwords and what starts | `ProductDetails.AppHost/Program.cs` |
