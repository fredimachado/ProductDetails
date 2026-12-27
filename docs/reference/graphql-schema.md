# GraphQL schema

::: tip In short
The Product API answers GraphQL queries at `/graphql`. The schema is small: one query type with two fields, and two
types for products and tags. This page lists all of it, with an example for each question. There are no mutations and no
subscriptions. Changes go through [REST endpoints](/reference/rest-endpoints).
:::

[GraphQL](https://graphql.org/learn/) is a language in which the caller names the fields it wants. The **schema** is the
list of everything one can ask for. For how the idea works, read [GraphQL](/concepts/graphql). For how this schema is
built, read [The GraphQL side](/services/api/graphql).

## The whole schema

```graphql
schema {
  query: ProductQueries
}

type ProductQueries {
  product(stockcode: String!): ProductModel
  products: [ProductModel!]!
}

type ProductModel {
  stockcode: String!
  name: String!
  description: String!
  image: String!
  price: Decimal!
  wasPrice: Decimal
  tags: [TagModel!]!
}

type TagModel {
  kind: String!
  category: String!
  text: String!
  value: Decimal
}

scalar Decimal
```

An exclamation mark means that the value is never `null`. `[TagModel!]!` is a list that is always there, possibly empty,
and never contains `null`. `Decimal` is a number that keeps cents exact, which suits money.

Nobody writes this text by hand. [HotChocolate](https://chillicream.com/docs/hotchocolate), the GraphQL library, derives
it from the C# classes, and the type names are the class names. The exact file from a running API is at
`http://localhost:5076/graphql?sdl`.

That file has a few lines more than the block above, all of them from the library:

- `product`, `products` and `tags` end with `@cost(weight: "10")`. The weight counts towards the
  [cost limit](#errors-and-limits). A line that starts with `directive @cost` explains it.
- `Decimal` has a description and a link to its rules.
- An enum called `ApplyPolicy` belongs to the library's login rules. No field here uses it.

## Queries

### products

Returns every product. It takes no arguments: there is no filter, no sorting and no paging, and the order is whatever
MongoDB returns.

```graphql
{
  products {
    stockcode
    name
    price
    wasPrice
    tags {
      category
      text
    }
  }
}
```

```json
{
  "data": {
    "products": [
      {
        "stockcode": "MG-001",
        "name": "Instrument Cable 3m",
        "price": 18.9,
        "wasPrice": 20.5,
        "tags": [
          { "category": "Save", "text": "Save $1.60" },
          { "category": "FlashDeal", "text": "Flash Deal" }
        ]
      },
      {
        "stockcode": "MG-002",
        "name": "Electric Guitar Strings",
        "price": 12,
        "wasPrice": null,
        "tags": []
      }
    ]
  }
}
```

### product

Returns one product, or `null`.

| Argument | Type | Rule |
|---|---|---|
| `stockcode` | `String!` | Required. Compared exactly, so upper and lower case matter. |

An unknown code and a blank one both give `null`, without an error.

```graphql
query OneProduct($code: String!) {
  product(stockcode: $code) {
    name
    description
    price
  }
}
```

With the variables `{ "code": "MG-006" }`:

```json
{
  "data": {
    "product": {
      "name": "Ukulele",
      "description": "Soprano ukulele with a mahogany body, nylon strings and geared tuners.",
      "price": 46
    }
  }
}
```

## Types

### ProductModel

| Field | Type | What it is |
|---|---|---|
| `stockcode` | `String!` | The stock code, unique, for example `MG-001` |
| `name` | `String!` | The name on the tile |
| `description` | `String!` | A longer text. The storefront asks for it and does not show it. |
| `image` | `String!` | The start of a file name. `cable` stands for `cable-sm.png` in the web app. |
| `price` | `Decimal!` | What a visitor pays now. During a sale, the sale price. |
| `wasPrice` | `Decimal` | The regular price during a sale, `null` otherwise |
| `tags` | `[TagModel!]!` | The product's active tags. Loaded only if the query asks for it. |

Source: [`ProductModel.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/GraphQL/Products/ProductModel.cs)

The product's database record also has a `PromotionId`. The schema leaves it out.

### TagModel

| Field | Type | What it is |
|---|---|---|
| `kind` | `String!` | Where the tag comes from: `Promotion` or `Information` |
| `category` | `String!` | Which tag it is. See the table below. |
| `text` | `String!` | The words for the sticker |
| `value` | `Decimal` | For `Save`, the amount saved. `null` for all others. |

Source: [`TagModel.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/GraphQL/ProductTags/TagModel.cs)

| `category` | `kind` | `text` | Set by |
|---|---|---|---|
| `New` | `Information` | `New` | Admin |
| `BestSeller` | `Information` | `Best Seller` | Admin |
| `Clearance` | `Information` | `Clearance` | Admin |
| `Save` | `Promotion` | `Save` and the amount | Tagging worker |
| `FlashDeal` | `Promotion` | `Flash Deal` | Tagging worker |

`kind` and `category` are plain strings in the schema, not GraphQL enums, so a tool cannot list the allowed values for
you. In the C# code both also have a value `Unknown`, and `TagKind` has `Stock`. Nothing in the project creates tags with
them.

::: details How the Save amount is worked out
While the product has a `wasPrice`, the API ignores the stored amount and works out `wasPrice` minus `price` for each
answer. If an admin raises the regular price during a sale, the sticker is right at once. If the tag arrives before the
price has changed, `wasPrice` is still `null` and the stored amount is used.

`text` always has a dollar sign, a comma between the thousands and a point before the cents, as in `Save $1,234.50`. The
language settings of the machine the API runs on do not change it.
:::

## Sending a query

A query is an HTTP `POST` with JSON. No login is needed.

```sh
curl http://localhost:5076/graphql \
  -H "Content-Type: application/json" \
  -d '{"query":"{ product(stockcode: \"MG-001\") { name price } }"}'
```

A `GET` with the query in the address works too. In a browser, the same address opens
[Nitro](https://chillicream.com/docs/nitro), an editor that knows the schema and completes field names.
[Try it out](/run/try-it) uses it.

## Errors and limits

A query that asks for a field that does not exist is refused before any code runs. The answer has a list called `errors`
and no `data`.

If an exception stops the code behind a field, the message is only "Unexpected Execution Error", unless a debugger is
attached to the API. HotChocolate does not write the reason to the log. The [trace](/concepts/observability) of the
request names the type of the exception.

A database that does not answer looks different, because the time limit below ends the query first. After 30 seconds the
answer has status 500, the code `HC0045` and the message "The request exceeded the configured timeout of
`00:00:30`."

The project sets no limits of its own. These come from HotChocolate 16.7.8:

| Limit | Value |
|---|---|
| Time for one query | 30 seconds |
| Cost of one query | 1,000 for fields and 10,000 for types, counted by HotChocolate's own rules |
| Size of a request | 20,480,000 bytes |
| Queries running at once | 64 |
| Asking for the schema itself through a query | Allowed only in the Development environment |

The last limit does not cover the address `/graphql?sdl`. It gives the schema to anyone, in every environment.

::: details Save the schema to a file
`Program.cs` ends with `RunWithGraphQLCommands`, which adds commands to the program. This one writes the schema to a file
without starting the web server:

```sh
dotnet run --project src/ProductDetails.Api -- schema export
```

It creates two files in `src/ProductDetails.Api`: `schema.graphqls` with the schema, and `schema-settings.json` with
settings for other GraphQL tools. The program still reads its own settings first, so `ADMIN_JWT_SIGNING_KEY` must be set
to a text of at least 32 characters, or it stops with an error.
:::

<div class="deeper">

**Go deeper:** [DataLoaders and the N+1 problem](/concepts/dataloaders) shows why asking for `tags` on twelve products
takes one database call and not twelve.

</div>
