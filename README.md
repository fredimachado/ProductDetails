# Product Details

Experiments with GraphQL, FastEndpoints and RulesEngine.

## Screenshots

The storefront and the Admin area after running the seed script (`scripts/Seed-MusicGear.ps1`):

![Storefront showing the seeded music gear with sale prices, Save badges and Flash Deal and Best Seller tags](docs/images/storefront.png)

![Admin Products tab listing the seeded catalog with prices, was prices and tags](docs/images/admin.png)

## ProductDetails.Api

This project is a GraphQL API that exposes endpoints for querying product details using
using the [HotChocolate](https://hotchocolate.io/) library.

## Fetching Product Details:

Product details can be fetched by stockcode using the following GraphQL query:

```graphql
query {
  product(stockcode: "1-1") {
    description
    name
    price
    stockcode
  }
}
```

This will result in the following response:

```json
{
  "data": {
    "product": {
      "description": "Laptop with Intel i5, 16Gb RAM and 1TB SSD",
      "name": "Intel Laptop",
      "price": 1900,
      "stockcode": "1-1"
    }
  }
}
```

## Product Tags

The Product model was extended to include tags. Tags can be added to a product using the following query:

```graphql
query {
  product(stockcode: "1-1") {
    description
    name
    price
    stockcode
    tags {
      category
      kind
      text
      value
    }
  }
}
```

Which will result in the following response:

```json
{
  "data": {
    "product": {
      "description": "Laptop with Intel i5, 16Gb RAM and 1TB SSD",
      "name": "Intel Laptop",
      "price": 1900,
      "stockcode": "1-1",
      "tags": [
        {
          "category": "New",
          "kind": "Information",
          "text": "New",
          "value": ""
        }
      ]
    }
  }
}
```

## DataLoader to avoid the N+1 problem

Fetching multiple products can result in the N+1 problem, which will cause multiple database queries to be executed,
due to GraphQL field resolvers being atomic and not knowing about the query as a whole.
This can be avoided by using a DataLoader, which will batch all requests together into one query to the database.

Data Loaders were implemented for both Product and ProductTag models.

## Managing Products

The Api project also exposes REST API endpoints for managing products. Swagger UI can be used to interact with the API.

## Security

Write endpoints on both REST APIs (`POST /products/insert`, `POST /products/update`, `POST /promotions`,
`POST /promotions/stop`) need an admin bearer token. GraphQL reads are public.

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

Limitation: run a single Api instance. Its RabbitMQ queue is exclusive, so a second instance cannot subscribe and its clients
would miss worker changes.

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
