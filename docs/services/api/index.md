# Product API

::: tip In short
The Product API is the program that the web app talks to most. It answers questions about products, lets an admin
change them, checks the admin's password, and tells open storefronts when something changed. This page shows what is in
it, how it starts and what a request passes on its way in. The four pages after it take one part each.
:::

## One counter with four windows

Picture the counter of the music shop. At the first window anyone can ask what is for sale and what it costs. The
second is for staff only: there they add a product, correct a price or put a **Best Seller** sticker on something. At
the third, staff show the password and get a pass for the second. The fourth is a bell. When it rings, everybody in the
shop looks at the shelves again.

The Product API has the same four parts, all in the project
[`ProductDetails.Api`](https://github.com/fredimachado/ProductDetails/tree/main/src/ProductDetails.Api):

| Part | Address | Who may use it | Page |
|---|---|---|---|
| Questions about products, in GraphQL | `/graphql` | Everyone | [The GraphQL side](/services/api/graphql) |
| Changes to products and tags, in REST | `/products/...` | An admin with a token | [Products and tags](/services/api/products-and-tags) |
| The admin login | `POST /auth/login` | Everyone, 5 tries a minute | [Login](/services/api/login) |
| The live signal | `/hubs/products` | Everyone | [The products hub](/services/api/live-updates) |

[GraphQL](/concepts/graphql) is a language in which the page names the fields it wants. [REST](/concepts/rest-apis)
gives each action its own web address. The project uses GraphQL for all reads and REST for all writes.

Promotions are not here. Creating and stopping one belongs to the [Promotion API](/services/promotion-api), and the
two APIs never call each other.

## What it is connected to

```mermaid
flowchart TB
  WEB["Web app: storefront and Admin area"] -- "GraphQL, REST, login" --> API[Product API]
  API -- "products changed" --> WEB
  API -- "reads and writes products and tags" --> DB[(MongoDB)]
  PW[Product worker] -- "ProductChangedMessage" --> MQ[["RabbitMQ: product exchange"]]
  TW[Tagging worker] -- "ProductChangedMessage" --> MQ
  MQ --> API
```

The API only listens to RabbitMQ, the program that passes messages between the services. It never sends a message
itself. It uses what it hears for one thing: to signal the open storefronts.

## How it starts

[`Program.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/Program.cs) is the whole
setup, in about seventy lines. The first half says which parts the program has:

```csharp
builder.AddServiceDefaults();

builder.Services.AddProductDetailsGraphQL()
                .AddInfrastructure(builder.Configuration)
                .AddRepositories()
                .AddMediatR<AssignProductTagCommand>();

builder.Services.AddAdminAuth(builder.Configuration)
                .AddLoginRateLimit()
                .AddAllowAllCors();
// ...
builder.AddRabbitMQClient("rabbitmq");
builder.Services.AddRabbitMqConsumerService(builder.Configuration);
```

Each line adds one block:

- `AddServiceDefaults` turns on logs, metrics, traces and health checks, the same way in every service. See
  [AppHost and service defaults](/services/apphost).
- `AddInfrastructure` and `AddRepositories` set up MongoDB and the classes that load and save data. See
  [Storing data in MongoDB](/concepts/documents).
- `AddMediatR` registers the command handlers. This API uses commands only for tags. See
  [Commands and handlers](/concepts/commands).
- `AddAdminAuth` reads the admin password and the key that signs tokens. The Promotion API calls the same method, which
  is why a token from here works there.
- `AddRabbitMqConsumerService` adds the background part that receives messages. See
  [The messaging code](/services/messaging-library).

When the program runs, it first connects to RabbitMQ, then checks that MongoDB answers, then creates its queue, and only
then opens the web server that accepts requests. So nobody can ask for products before the database answered once.

It refuses to start when something it needs is not there:

| The problem | What happens |
|---|---|
| `ADMIN_JWT_SIGNING_KEY` is not set, or is shorter than 32 bytes | An `InvalidOperationException` that names the variable, before anything else runs |
| RabbitMQ does not answer | Up to five more tries, with a longer pause before each one, then the start fails |
| MongoDB does not answer | The start fails after about 30 seconds, the MongoDB driver's default wait |
| Another copy of the API already has the queue | The start fails with `RESOURCE_LOCKED`, RabbitMQ's answer for a queue that belongs to somebody else |

A missing admin password is not on that list. Without `ADMIN_PASSWORD` the API starts, and nobody can log in. That is
the read-only mode described in [Login](/services/api/login).

::: details Deeper: why the API stops when it cannot listen
Without its queue the API could still answer every request. Only one thing would be missing: storefronts would no longer
hear about changes made by the workers. A fault like that can stay unnoticed for days. So the code lets the error
through, and the program stops with the reason in its log.

You meet this when a second copy of the API starts next to the first. The queue belongs to the first copy's connection,
and RabbitMQ refuses to share it.
:::

## What a request passes on its way in

The second half of `Program.cs` lines up the **middleware**, small steps that every request passes in order
([Microsoft Learn](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/)):

```csharp
app.UseAllowAllCors();
// ...
app.UseSwaggerGen()
   .UseRateLimiter()
   .UseAuthentication()
   .UseAuthorization()
   .UseExceptionHandler(useGenericReason: app.Environment.IsProduction())
   .UseFastEndpoints();
```

1. **CORS.** The web app and the API have different addresses, and a browser lets a page read an answer from another
   address only if that server agrees ([MDN](https://developer.mozilla.org/docs/Web/HTTP/Guides/CORS)). This API
   agrees with every address. It comes first, so the page can also read an error such as 429.
2. **Swagger.** Serves the list of REST endpoints at `/swagger`, where you can try them.
3. **Rate limiter.** Counts login attempts. No other endpoint has a limit.
4. **Authentication.** Checks the token, if the request has one.
5. **Authorization.** Refuses a request to a protected endpoint without a valid admin token.
6. **Exception handler.** Turns an error from the code into an answer in JSON.
7. **The endpoint** itself.

The order matters in two places. A login attempt over the limit is turned away before the API looks at the password.
And a request without a token never reaches the code that would check its fields, so it gets 401 even if its body is
wrong too.

### How errors become answers

The shop's rules throw exceptions that inherit from `DomainException`, for example `DuplicateProductException`. The
exception handler sorts them from everything else:

| What was thrown | Status | `reason` in the answer |
|---|---|---|
| A `DomainException` | 400 | The message, for example "Product MG-001 already exists." |
| Anything else, in development | 500 | The message of the exception |
| Anything else, in production | 500 | "An unexpected error has occurred." |

```json
{
  "status": "Bad Request",
  "code": 400,
  "reason": "Product MG-001 already exists.",
  "note": "See application log for stack trace."
}
```

The answer's type is `application/problem+json`, the one for errors. [REST endpoints](/concepts/rest-apis) says more
about it.

A broken rule always gets 400, also for a product that does not exist, where many APIs would answer 404. The handler is
shared with the Promotion API:
[`ExceptionHandlerExtensions.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/ExceptionHandlerExtensions.cs).
GraphQL does not use it, because it reports errors inside its own answer.

## The other addresses

- `/graphql` opened in a browser shows Nitro, a page for writing queries. It comes with
  [HotChocolate](https://chillicream.com/docs/hotchocolate), the GraphQL library.
- `/healthz` always answers "Ok". It proves only that the web server runs.
- `/health` and `/alive` exist only in development. `/health` also checks the connection to RabbitMQ. No health check
  looks at MongoDB.

::: details Deeper: printing the GraphQL schema from the command line
The last line of `Program.cs` is `app.RunWithGraphQLCommands(args)` instead of `app.Run()`. Without arguments it does the
same. With arguments it offers HotChocolate's commands, such as `schema print`, which writes the GraphQL schema to the
console. The setup code above that line still runs first, so the signing key must be set for this too.
:::

## One copy only

Run a single Product API. Its queue in RabbitMQ is **exclusive**: only the connection that made it may use it, and it
disappears when that connection closes. So a second copy stops at startup. The signal also reaches only browsers
connected to the copy that sends it. A real system needs both solved before it adds a second copy, and
[More than one instance](/beyond/scaling) shows how.

<div class="deeper">

**Go deeper:** [The GraphQL side](/services/api/graphql) starts with the part that every visitor uses.
[What happens when a part fails](/operations/failures) says what visitors see while this API is stopped.

</div>
