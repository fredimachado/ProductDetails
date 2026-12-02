# Product Details

Experiments with GraphQL, FastEndpoints and RulesEngine.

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

The REST API is secured using JWT tokens.

In local development environment, a token can be generated using the `user-jwt` tool.
Execute the following command from the ProductDetails.Api project directory:

```bash
dotnet user-jwts create --audience productdetails-api --audience productdetails-promotion-api --role Admin --claim "AdminId=1""
```

This will generate a JWT token that can be used to authenticate to both ProductDetails REST API and Promotion API.

## Seeding sample data

With the Aspire AppHost running, reset the database and load the music-gear catalog (12 products with
Save, Flash Deal and Best Seller tags):

```powershell
./scripts/Seed-MusicGear.ps1
```

The script deletes all products, promotions and tags, then creates products and promotions through the APIs so the
workers apply sale prices and tags the same way they do in normal operation. Best Seller tags have no API, so they
are written directly to MongoDB. It creates temporary Admin tokens with `dotnet user-jwts` and removes them when done, restoring the
`appsettings.Development.json` files that the tool rewrites.

Flash Deals are promotions ending within 2 days, so they expire about 47 hours after seeding. Run the script again to
restore them. Pass `-ApiUrl` / `-PromotionApiUrl` if the APIs run on different ports.
