# Product Details

A small music-gear store built to learn how a set of .NET services fit together: a GraphQL read API, REST write
APIs, background workers that talk over RabbitMQ, MongoDB for storage, live updates over SignalR, and .NET Aspire to
run it all locally. A React storefront shows the catalog, and an Admin area manages products, tags and promotions.

It is a learning project, not a production shop: one admin password, no carts or orders, and simple choices where a
real system would need more (see [Limitations](#limitations)).

## Screenshots

The storefront and the Admin area after running the seed script (`scripts/Seed-MusicGear.ps1`):

![Storefront showing the seeded music gear with sale prices, Save badges and Flash Deal and Best Seller tags](docs/images/storefront.png)

![Admin Products tab listing the seeded catalog with prices, was prices and tags](docs/images/admin.png)

## What you can learn here

| Topic | Where to look |
|-------|---------------|
| GraphQL with [HotChocolate](https://chillicream.com/docs/hotchocolate), including DataLoaders against the N+1 problem | `src/ProductDetails.Api/GraphQL` |
| REST endpoints with [FastEndpoints](https://fast-endpoints.com/) (one folder per endpoint: request, validator, endpoint, Swagger summary) | `src/ProductDetails.Api/Products`, `src/ProductDetails.Promotion.Api/Promotions` |
| Commands and handlers with [MediatR](https://github.com/jbogard/MediatR), plus a logging pipeline behavior | `src/ProductDetails.Domain/*/Commands`, `src/ProductDetails.Infrastructure/Behaviors` |
| MongoDB through [MongoDB.Entities](https://mongodb-entities.com/), with repositories behind domain interfaces | `src/ProductDetails.Infrastructure/Data` |
| Schema migrations run as their own service | `src/ProductDetails.DbMigration` |
| Messaging with RabbitMQ topic exchanges: a small publisher/subscriber built on the raw client | `src/ProductDetails.Infrastructure/Messaging` |
| Scheduled work in a `BackgroundService`, made testable with `TimeProvider` | `src/ProductDetails.Promotion.Worker`, `src/ProductDetails.Domain/Promotions/PromotionScheduler.cs` |
| Real-time updates with SignalR, fed by RabbitMQ events | `src/ProductDetails.Api` (hub at `/hubs/products`), `src/productdetails-web` |
| JWT bearer auth shared by two APIs, with a rate-limited login | `src/ProductDetails.Infrastructure/Auth` |
| Local orchestration, service discovery, secrets and OpenTelemetry with [.NET Aspire](https://aspire.dev/) | `src/ProductDetails.AppHost`, `src/ProductDetails.ServiceDefaults` |
| A React 19 front end with Apollo Client and Tailwind CSS, run by Vite | `src/productdetails-web` |
| Unit tests for domain logic and in-memory API tests with `TestHost` | `tests/` |

## Architecture

```mermaid
flowchart LR
    web["Web app<br/>React + Apollo"]
    api["ProductDetails.Api<br/>GraphQL, product REST, SignalR hub"]
    papi["Promotion.Api<br/>promotion REST"]
    pworker["Promotion.Worker<br/>scheduler"]
    worker["ProductDetails.Worker<br/>prices"]
    tworker["Tagging.Worker<br/>tags"]
    mongo[("MongoDB")]
    rabbit{{"RabbitMQ<br/>promotion / product exchanges"}}

    web -- "GraphQL reads, REST writes" --> api
    web -- "REST writes" --> papi
    api -- "ProductsChanged (SignalR)" --> web
    api --- mongo
    papi --- mongo
    pworker -- "polls promotions" --> mongo
    pworker -- "promotion started / expired" --> rabbit
    rabbit --> worker
    rabbit --> tworker
    worker --- mongo
    tworker --- mongo
    worker -- "product changed" --> rabbit
    tworker -- "product changed" --> rabbit
    rabbit -- "product changed" --> api
```

### How a promotion flows through the system

1. An admin creates a promotion in the Admin area. `Promotion.Api` stores it in MongoDB. Nothing else happens yet.
2. `Promotion.Worker` checks the promotions every few seconds (`FetchFrequencyInSeconds`: 10 under the AppHost).
   For a promotion that has started, it publishes `ProductPromotionMessage` on the `promotion` exchange. When a
   promotion has ended (or an admin pressed **Stop**, which moves its end to now), it publishes
   `ProductPromotionExpiredMessage`.
3. Two workers receive each message on their own queues:
   - `ProductDetails.Worker` sets the sale price and keeps the regular price as the "was" price, or restores it.
   - `Tagging.Worker` adds or removes the Save and Flash Deal (ending within 2 days) tags.
4. Each worker then publishes `ProductChangedMessage` on the `product` exchange. `ProductDetails.Api` forwards it to
   SignalR clients as `ProductsChanged`, and the storefront refetches its products.

The two APIs never call each other, and the workers never call the APIs: they share data only through MongoDB and
events. Splitting the price and tag work into separate workers is deliberate, to show one event driving several
independent consumers.

### Projects

| Project | Role |
|---------|------|
| `ProductDetails.AppHost` | Aspire AppHost: starts MongoDB, RabbitMQ, every service and the web app, and passes configuration and secrets |
| `ProductDetails.ServiceDefaults` | Shared Aspire defaults: OpenTelemetry, health checks, service discovery, HTTP resilience |
| `ProductDetails.Domain` | Entities, commands and handlers, messages, the promotion scheduler, domain exceptions. No infrastructure code |
| `ProductDetails.Infrastructure` | MongoDB repositories, RabbitMQ publisher and subscriber, JWT auth, MediatR behaviors |
| `ProductDetails.DbMigration` | Creates the collections and indexes, then exits |
| `ProductDetails.Api` | GraphQL reads, product and tag REST writes, login, SignalR hub |
| `ProductDetails.Promotion.Api` | Promotion REST writes (create, stop) |
| `ProductDetails.Promotion.Worker` | Publishes promotion start and expiry events on a timer |
| `ProductDetails.Worker` | Applies and reverts sale prices |
| `ProductDetails.Tagging.Worker` | Applies and removes promotion tags |
| `productdetails-web` | React storefront and Admin area |

## Getting started

### Prerequisites

- [.NET 11 SDK](https://dotnet.microsoft.com/download)
- [Aspire CLI](https://aspire.dev/) (optional: `dotnet run` on the AppHost works too)
- Docker (Aspire runs MongoDB and RabbitMQ in containers)
- Node.js 22 or later (for the web app; Aspire runs `npm` for you)

### Run it

```bash
# Optional: set an admin password so the Admin area works (see Security)
dotnet user-secrets set Parameters:admin-password <admin password> --project src/ProductDetails.AppHost

aspire start          # or: dotnet run --project src/ProductDetails.AppHost
```

The Aspire dashboard opens with every resource, its logs, traces and metrics. Fixed ports:

| What | URL |
|------|-----|
| GraphQL (Nitro IDE) | http://localhost:5076/graphql |
| ProductDetails.Api Swagger | http://localhost:5076/swagger |
| Promotion.Api Swagger | http://localhost:5110/swagger |
| RabbitMQ management | http://localhost:45672 |
| MongoDB | `localhost:57017` |

The web app gets a port from Aspire; open it from the dashboard. Then load the sample data (see
[Seeding sample data](#seeding-sample-data)).

### Run the tests

```bash
dotnet test ProductDetails.slnx
```

The tests need no running services. For the web app: `npm run lint` and `npm run build` in `src/productdetails-web`.

## GraphQL

`ProductDetails.Api` exposes two queries: `product(stockcode)` and `products`. A product with its tags:

```graphql
query {
  product(stockcode: "MG-001") {
    stockcode
    name
    price
    wasPrice
    tags {
      category
      kind
      text
      value
    }
  }
}
```

With the seeded data, while its Flash Deal runs:

```json
{
  "data": {
    "product": {
      "stockcode": "MG-001",
      "name": "Instrument Cable 3m",
      "price": 18.90,
      "wasPrice": 20.50,
      "tags": [
        { "category": "Save", "kind": "Promotion", "text": "Save $1.60", "value": 1.60 },
        { "category": "FlashDeal", "kind": "Promotion", "text": "Flash Deal", "value": null }
      ]
    }
  }
}
```

`wasPrice` is `null` when the product is not on sale. Promotion tags (Save, Flash Deal) come from the workers;
information tags (New, Best Seller, Clearance) are assigned by an admin.

### DataLoaders and the N+1 problem

GraphQL resolvers run per field, so a `products` query that asks for `tags` would query the tags collection once per
product. `ProductDataLoader` and `ProductTagDataLoader` collect the keys requested in one query and load them in a
single batch.

## Security

Write endpoints on both REST APIs (`POST /products/insert`, `POST /products/update`, `POST /products/tags/assign`,
`POST /products/tags/remove`, `POST /promotions`, `POST /promotions/stop`) need an admin bearer token. GraphQL reads
are public.

Log in with the admin password to get a token valid for one hour on both APIs:

```bash
curl -X POST http://localhost:5076/auth/login -H "Content-Type: application/json" -d '{"password":"<admin password>"}'
# {"token":"<jwt>","expiresAtUtc":"..."}
```

Swagger UI on either API can call the endpoints with that token (Authorize button). After 5 login attempts in a
minute from one IP address the endpoint answers 429.

Both APIs read two environment variables:

| Variable | Purpose |
|----------|---------|
| `ADMIN_PASSWORD` | The admin password. When it is not set, login returns 503 and every admin token is rejected: the site is read-only. |
| `ADMIN_JWT_SIGNING_KEY` | Key that signs and validates admin tokens, at least 32 bytes. The APIs do not start without it. |

The Aspire AppHost passes both. It generates the signing key on the first run and keeps it in its secret store, so
tokens survive restarts. No password is committed: set one in the AppHost user secrets, then (re)start the AppHost:

```bash
dotnet user-secrets set Parameters:admin-password <admin password> --project src/ProductDetails.AppHost
```

Remove it (`dotnet user-secrets remove Parameters:admin-password --project src/ProductDetails.AppHost`) and restart
to make the site read-only again.

## Admin area

Open `/admin` on the web app and log in with the password set in the AppHost user secrets
(`Parameters:admin-password`).

- **Products** lists the catalog and lets you add products or edit their details and regular prices. It also assigns and removes the New, Best Seller and Clearance tags; Save and Flash Deal come from promotions.
- **Promotions** creates promotions and shows which products are on sale based on their current prices. Use
  **Refresh** to see the sale price after the worker applies it. **Stop** on an on-sale row ends that promotion now;
  the worker restores the regular price and removes its Save and Flash Deal tags on its next pass, so use **Refresh**
  again to see the row go.

Promotions start immediately. The worker applies new promotions on its next pass even if a future start time was
specified through the API. The form only offers products at their regular price because a second promotion on a
sale item could overwrite its regular price.

## Live storefront updates

ProductDetails.Api serves a SignalR hub at `/hubs/products`. It sends `ProductsChanged`, with no arguments, after each admin
write (insert, update, tag assign, tag remove) and whenever the product or tagging worker applies or expires a promotion.

The workers publish `ProductChangedMessage` on the RabbitMQ `product` exchange; the Api forwards it to the hub.

The storefront refetches its product list on each event (at most once per 300 ms burst) and once after reconnecting, so
visitors see changes without reloading. The Admin area does not subscribe.

## Seeding sample data

With the Aspire AppHost running, reset the database and load the music-gear catalog (12 products with
Save, Flash Deal and Best Seller tags):

```powershell
./scripts/Seed-MusicGear.ps1 -AdminPassword <admin password>
```

The script deletes all products, promotions and tags, then creates products and promotions through the APIs so the
workers apply sale prices and tags the same way they do in normal operation. The seed still writes the Best Seller
tags directly to MongoDB. It logs in with the admin password first (`-AdminPassword`, or the `ADMIN_PASSWORD`
environment variable), so a wrong password stops it before any data is deleted.

Flash Deals are promotions ending within 2 days, so they expire about 47 hours after seeding. Run the script again to
restore them. Pass `-ApiUrl` / `-PromotionApiUrl` if the APIs run on different ports.

## Limitations

These are deliberate simplifications for a learning project:

- Run a single `ProductDetails.Api` instance. Its RabbitMQ queue is exclusive, so a second instance cannot subscribe
  and its clients would miss worker changes.
- Price and tag changes are eventually consistent: they appear after the next promotion worker pass, not when the
  admin saves.
- One shared admin password, no user accounts.
- Only running promotions can be stopped; a scheduled one cannot be cancelled yet.
