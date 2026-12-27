# REST endpoints

::: tip In short
This page lists every HTTP address of the two APIs: what to send, which rules apply, what comes back, and the exact
text of each refusal. It ends with the live connection for storefront pages. Reading products is not here, because that
goes through [GraphQL](/reference/graphql-schema).
:::

An **endpoint** is one address of a web service that does one job. All the endpoints that change something use the HTTP
method `POST` and take [JSON](https://developer.mozilla.org/docs/Glossary/JSON). For the ideas behind them, read
[REST endpoints and validation](/concepts/rest-apis).

| Endpoint | What it does | Login |
|---|---|---|
| [`POST /auth/login`](#post-auth-login) | Swaps the admin password for a token | No |
| [`POST /products/insert`](#post-products-insert) | Adds a product | Admin |
| [`POST /products/update`](#post-products-update) | Replaces a product's details | Admin |
| [`POST /products/tags/assign`](#post-products-tags-assign) | Adds a tag by hand | Admin |
| [`POST /products/tags/remove`](#post-products-tags-remove) | Removes a tag by hand | Admin |
| [`POST /promotions`](#post-promotions) | Creates a promotion | Admin |
| [`POST /promotions/stop`](#post-promotions-stop) | Ends the running promotion of a product | Admin |

The first five belong to the Product API at `http://localhost:5076`, the last two to the Promotion API at
`http://localhost:5110`. Each API has a page at `/swagger`, in every environment, where you can read and try its
endpoints.

## Rules for every endpoint

### Names and types

JSON names are in camel case: `promotionalPrice`. When reading, the APIs ignore upper and lower case. Prices are
numbers. Dates are [ISO 8601](https://en.wikipedia.org/wiki/ISO_8601) text with a time zone, such as
`2026-12-31T18:00:00Z`.

### The token

Endpoints marked **Admin** need the token from the login in a header:

```http
Authorization: Bearer eyJhbGciOiJIUzI1NiIs...
```

The same token works on both APIs for one hour. Without a good one, the answer has no body:

| Status | When |
|---|---|
| 401 | No token, or one that is damaged, expired or signed with another key |
| 403 | The token is good, but this server was started without `ADMIN_PASSWORD`, so admin access is off |

The token is checked before the body is read, so a request with a bad token and a bad body gives 401.

### When a field breaks a rule

The answer is 400 with every problem at once, grouped by field:

```json
{
  "statusCode": 400,
  "message": "One or more errors occurred!",
  "errors": {
    "stockcode": [
      "'stockcode' must not be empty.",
      "The length of 'stockcode' must be at least 2 characters. You entered 0 characters."
    ],
    "price": ["'price' must be greater than '0'."]
  }
}
```

The content type is `application/problem+json`, although the shape is the one
[FastEndpoints](https://fast-endpoints.com/), the library behind the endpoints, uses and not the
[Problem Details](https://www.rfc-editor.org/rfc/rfc9457) standard. These are the texts:

| Rule | Text |
|---|---|
| Not empty | `'stockcode' must not be empty.` |
| At least 2 characters | `The length of 'stockcode' must be at least 2 characters. You entered 1 characters.` |
| At most 10 characters | `The length of 'stockcode' must be 10 characters or fewer. You entered 12 characters.` |
| Greater than 0 | `'price' must be greater than '0'.` |

A longer name is split into words, as in `'promotional Price'`.

::: details Bodies that are not valid JSON, and other languages
- JSON that cannot be read gives the same shape with one entry named `serializerErrors`. A value of the wrong type, such
  as `"price": "cheap"`, is reported under the field's name.
- A body with another content type than `application/json` is refused with 415. A body without any content type is not
  read, so the answer complains about missing fields.
- [FluentValidation](https://docs.fluentvalidation.net/en/latest/localization.html), which makes these texts, has them in
  many languages and picks by the server's language settings. The texts on this page are the English ones. Texts that
  the project writes itself, such as "'End Date Utc' must be in the future.", are always in English.
- The endpoints also read fields from the query string, and a value there replaces the one in the body. Only the
  password is protected from that, because addresses end up in log files.
:::

### When the shop says no

A request can be well formed and still break a rule of the shop. Then the answer is also 400, with another shape:

```json
{
  "status": "Bad Request",
  "code": 400,
  "reason": "The product MG-099 was not found.",
  "note": "See application log for stack trace."
}
```

Every such refusal is a 400, also "not found" and "already exists", for which many APIs would use 404 and 409. Read
`reason` to tell them apart. The content type is `application/problem+json`, but the field names are not the ones of
that standard. Prices and dates inside `reason` are written in the server's language settings.

### When something breaks

Any other error gives 500 with the same shape. `status` is then `Internal Server Error!`, and `reason` holds the text of
the error. In the Production environment, `reason` is only "An unexpected error has occurred."

Source: [`ExceptionHandlerExtensions.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/ExceptionHandlerExtensions.cs)

## Product API

### POST /auth/login

```json
{ "password": "your-admin-password" }
```

| Field | Rules |
|---|---|
| `password` | Not empty, at most 200 characters |

| Status | Body | When |
|---|---|---|
| 200 | `token` and `expiresAtUtc` | The password is right |
| 400 | Field errors | A rule is broken |
| 401 | None | The password is wrong |
| 429 | None | More than 5 attempts in a minute from one address |
| 503 | Problem details | The server has no admin password |

```json
{
  "token": "eyJhbGciOiJIUzI1NiIs...",
  "expiresAtUtc": "2026-12-27T15:30:00+00:00"
}
```

The checks run in this order: attempts, field rules, admin password set, password right. Every attempt counts towards
the five, also a successful one. The 503 is real Problem Details, with the title "Admin login is disabled". More in
[Login](/services/api/login).

### POST /products/insert

```json
{
  "stockcode": "MG-013",
  "name": "Capo",
  "description": "Spring capo for acoustic and electric guitars.",
  "image": "picks",
  "price": 15.5
}
```

| Field | Rules |
|---|---|
| `stockcode` | Not empty, 2 to 10 characters |
| `name` | Not empty, 2 to 50 characters |
| `description` | Not empty, 2 to 2,000 characters |
| `image` | Not empty. Otherwise any text is accepted. |
| `price` | Greater than 0 |

| Status | `reason` |
|---|---|
| 200 | No body |
| 400 | `Product MG-013 already exists.` |

Afterwards, all open storefront pages are told to refresh.

::: details Why an image is required
The GraphQL schema promises that `image` is never `null`. One product without it would make the whole product list fail
for every query that asks for images, and the storefront's query does. The API cannot check more than that. If the web
app has no picture with that name, the product is saved and the storefront shows a broken image.
:::

### POST /products/update

The body and field rules are the same as for `insert`. The product is found by its `stockcode`, and all other fields
are replaced. There is no way to send only one of them.

During a sale, `price` means the regular price. The sale price stays as it is.

| Status | `reason` |
|---|---|
| 200 | No body |
| 400 | `The product MG-013 was not found.` |
| 400 | `The regular price 18 of product MG-001 must be higher than its current sale price 18.9.` |

Afterwards, all open storefront pages are told to refresh.

### POST /products/tags/assign

```json
{ "stockcode": "MG-002", "category": "Clearance" }
```

| Field | Rules |
|---|---|
| `stockcode` | Not empty |
| `category` | Exactly `New`, `BestSeller` or `Clearance`, with these capitals. Otherwise: `Category must be one of New, BestSeller, Clearance.` |

| Status | `reason` |
|---|---|
| 200 | No body |
| 400 | `The product MG-099 was not found.` |

Assigning a tag that the product already has changes nothing and gives 200. Storefront pages are told to refresh in any
case.

### POST /products/tags/remove

The same body, rules and answers as `assign`. If the product does not have the tag, nothing changes and the answer is
still 200. `Save` and `FlashDeal` cannot be removed here, because they belong to a promotion.

## Promotion API

### POST /promotions

```json
{
  "stockcode": "MG-002",
  "promotionalPrice": 9.9,
  "startDateUtc": "2026-12-28T09:00:00Z",
  "endDateUtc": "2026-12-31T18:00:00Z"
}
```

| Field | Rules |
|---|---|
| `stockcode` | Not empty, 2 to 10 characters |
| `promotionalPrice` | Greater than 0. Also below the regular price, which the shop's rules check. |
| `startDateUtc` | None. A time in the past means "start now". |
| `endDateUtc` | In the future: `'End Date Utc' must be in the future.` Also later than the start: `'end Date Utc' must be greater than '...'.` |

The shop's rules are checked in this order:

| Status | `reason` |
|---|---|
| 400 | `Promotion {id} overlaps with new promotion for product MG-002 from {start} to {end}.` |
| 400 | `The product MG-099 was not found.` |
| 400 | `Product MG-001 is already on sale at 18.9 (regular price 20.5). Schedule the new promotion after the current sale ends.` |
| 400 | `The promotional price 21 of product MG-001 must be lower than its regular price 20.5.` |
| 200 | No body |

- `{id}` is the promotion that is already there. `{start}` and `{end}` are the dates of the new one.
- Two promotions overlap if they share any moment. One may start exactly when the other ends. Promotions that are over
  count too, so a start far in the past, or a missing one, can collide with an old promotion.
- The third refusal applies only to a promotion that would start right away.
- In the last one, the regular price of a product on sale is its `wasPrice`.

A 200 means the promotion is saved. The price changes later, when the
[Promotion worker](/services/promotion-worker) finds it. An admin can lower the regular price before that. If it is then
no longer above the promotional price, the workers refuse the promotion, and only their logs say so.

### POST /promotions/stop

```json
{ "stockcode": "MG-001" }
```

| Field | Rules |
|---|---|
| `stockcode` | Not empty, 2 to 10 characters |

| Status | `reason` |
|---|---|
| 200 | No body |
| 400 | `The product MG-099 was not found.` |
| 400 | `Product MG-002 is not on sale, so there is no promotion to stop.` |

It moves the end of the running promotion to now, and the regular price returns on the Promotion worker's next pass.
Calling it again before that gives 200 and changes nothing. A promotion that has not started yet cannot be stopped
here, because the product is not on sale.

## Health and tools

| Address | API | What it gives |
|---|---|---|
| `GET /healthz` | Both | The text `Ok`, always |
| `GET /health` | Both, Development only | `Healthy` or `Unhealthy`, from all health checks |
| `GET /alive` | Both, Development only | The same, from the check `self` only |
| `/swagger` | Both | A page to read and try the endpoints |
| `/swagger/v1/swagger.json` | Both | The same description as a file in the OpenAPI format, for tools |
| `/graphql` | Product API | [GraphQL queries](/reference/graphql-schema) and an editor for them |

[AppHost and service defaults](/services/apphost) says what the health checks look at.

## The products hub

Storefront pages keep a [SignalR](https://learn.microsoft.com/aspnet/core/signalr/introduction) connection to
`/hubs/products` on the Product API. No login is needed.

| Direction | Name | Data |
|---|---|---|
| Server to page | `ProductsChanged` | None |
| Page to server | None | |

`ProductsChanged` goes to every connected page after a product or tag was saved through the Product API, and after a
worker announced a change. It says only that something is different. The page then asks for the products again. See
[The products hub](/services/api/live-updates).

::: details Calling the endpoints from a file
The repository has two `.http` files. Visual Studio, Rider and the REST Client extension for Visual Studio Code can send
the requests in them, one click for each.

- [`ProductDetails.Api.http`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/ProductDetails.Api.http)
  asks for the products with a GraphQL query. It needs no token.
- [`ProductDetails.Promotion.Api.http`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Promotion.Api/ProductDetails.Promotion.Api.http)
  creates a promotion for `MG-001`. Put the token from [`POST /auth/login`](#post-auth-login) in the line that starts
  with `@Token`, and choose dates that are not over. Don't commit the file with your token in it.
:::
