# AppHost and service defaults

::: tip In short
Two projects in the solution have nothing to do with selling guitar strings. The AppHost is a small program that starts
everything else, in order, and hands each program its addresses and passwords. ServiceDefaults is a shared library that
gives every .NET program the same logs, traces and health checks. This page walks through both.
:::

## Opening the shop in the morning

Someone opens the music shop every day. They unlock the stockroom first, because nobody can work without it. Then they
let the staff in and give each person the key they need, and only the keys they need. The front door opens last.

The **AppHost** is that person. It is an ordinary C# program that uses [Aspire](https://aspire.dev/), and its
[`Program.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.AppHost/Program.cs) reads
like a list of who works here. Aspire calls each entry a **resource**. [Run with Aspire](/run/aspire) shows how to start
it. This page is about what the list says.

## The two stores come first

```csharp
var mongoDb = builder.AddMongoDB("mongodb", port: 57017)
    .WithDataVolume();

var rabbitMq = builder.AddRabbitMQ("rabbitmq", port: 55672)
    .WithDataVolume()
    .WithManagementPlugin(port: 45672);
```

Each line starts a [container](https://docs.docker.com/get-started/docker-concepts/the-basics/what-is-a-container/), a
packaged program that Docker runs in isolation. Aspire 17.0.0 picks the images `mongo:9.0` and `rabbitmq:4.4-management`.

- **The ports are fixed**, and unusual so that they stay out of the way: `57017` instead of MongoDB's own `27017`, and
  `55672` instead of RabbitMQ's `5672`. A database that already runs on your machine is not disturbed.
- **`WithDataVolume`** keeps the data in a Docker
  [volume](https://docs.docker.com/engine/storage/volumes/), which outlives the container. Your products are still there
  tomorrow.
- **`WithManagementPlugin`** adds RabbitMQ's web page, where you can look at exchanges and queues.

## Passwords and keys

A **parameter** is a value the AppHost needs from outside. There are two in the code:

```csharp
// Optional: unset => both APIs start read-only (login 503, admin tokens rejected). Set it locally with
// aspire secret set Parameters:admin-password <pw>
var adminPassword = builder.AddParameter("admin-password", secret: true)
    .AsOptional();

// Generated on the first run and kept in Aspire's secret store for this AppHost, so tokens survive restarts.
var adminJwtSigningKey = builder.AddParameter("admin-jwt-signing-key",
    new GenerateParameterDefault { MinLength = 32, Special = false }, secret: true, persist: true);
```

- **`admin-password`** is yours to choose. `AsOptional` means the AppHost does not stop to ask for it. Without it, both
  APIs start read-only: logging in answers 503 and no admin token is accepted.
- **`admin-jwt-signing-key`** is the secret that signs login tokens. Nobody needs to know it, so Aspire makes one up.
  `persist: true` saves it, and a token issued before a restart still works after it. See
  [Login and tokens](/concepts/authentication).

Saved values go to [Aspire's secret store](https://aspire.dev/reference/cli/commands/aspire-secret/), a file in your user
folder outside the repository. To put the password there, run this in the repository root, then stop and start the
AppHost:

```sh
aspire secret set Parameters:admin-password "<admin password>"
```

If you have used `dotnet user-secrets`, .NET's own store, for this project before: Aspire copies those values once, on
the first start, and uses only its own file from then on. After that, `dotnet user-secrets` has no effect here.

`secret: true` hides the value in the dashboard.

::: details The passwords of MongoDB and RabbitMQ
Aspire adds a parameter for each: `mongodb-password` and `rabbitmq-password`. A volume remembers the password from its
first start, so the value must stay the same from one run to the next.

- For MongoDB, Aspire generates one and saves it in its secret store.
- For RabbitMQ, the repository sets `Parameters:rabbitmq-password` in the AppHost's
  [`appsettings.Development.json`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.AppHost/appsettings.Development.json).
  It protects only a container on your own machine. Still, a password in a repository is a habit to avoid, and Aspire
  would generate this one too if the line were removed. Anyone who already has the volume would then have to delete it.
:::

## The programs

Each .NET program is one entry. This is the Product API:

```csharp
var api = builder.AddDotnetProject("productdetails-api", "../ProductDetails.Api/ProductDetails.Api.csproj")
    .WithExternalHttpEndpoints()
    .WithReferenceWait(mongoDb)
    .WaitForCompletion(dbMigration)
    .WithReferenceWait(rabbitMq)
    .WithEnvironment("ADMIN_PASSWORD", adminPassword)
    .WithEnvironment("ADMIN_JWT_SIGNING_KEY", adminJwtSigningKey);
```

`WithReferenceWait` is not part of Aspire. It is a short extension method in this project, because the two calls inside
it always go together:

```csharp
return builder.WithReference(source, connectionName, optional)
              .WaitFor(source);
```

Source: [`ResourceBuilderExtensions.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.AppHost/Hosting/ResourceBuilderExtensions.cs)

- **`WithReference`** gives the program the address. It sets an
  [environment variable](https://en.wikipedia.org/wiki/Environment_variable) named `ConnectionStrings__mongodb`, with
  the port, user and password inside. .NET reads two underscores as a colon and ignores upper and lower case, so the
  code finds it as `ConnectionStrings:MongoDb`. It wins over the value in the program's own `appsettings.json`.
- **`WaitFor`** holds the program back until the store is ready. The MongoDB and RabbitMQ resources come with health
  checks, so "ready" means that the server answered, not only that its container started.
- **`WaitForCompletion`** is part of Aspire. It holds the program back until the [migration job](/services/db-migration)
  has ended without an error, so that nobody uses the database before its indexes exist.

`WithExternalHttpEndpoints` marks the two APIs as reachable from outside. It matters only when the AppHost is used to
publish the project, which this repository does not do.

### Who gets what

| Resource | Waits for | Also receives |
|---|---|---|
| `productdetails-dbmigration` | MongoDB | |
| `productdetails-api` | MongoDB, the migration job, RabbitMQ | Admin password, signing key |
| `productdetails-promotion-api` | MongoDB, the migration job, RabbitMQ | Admin password, signing key |
| `productdetails-promotion-worker` | MongoDB, the migration job, RabbitMQ | |
| `productdetails-worker` | MongoDB, the migration job, RabbitMQ | |
| `productdetails-tagging-worker` | MongoDB, the migration job, RabbitMQ | |
| `productdetails-web` | Both APIs | The addresses of both APIs |

```mermaid
flowchart TB
  M[("mongodb")] --> J["Migration job"]
  J --> A["Product API, Promotion API"]
  R[("rabbitmq")] --> A
  J --> W["Promotion, Product and Tagging workers"]
  R --> W
  A --> V["Web app"]
```

Two things in this picture are easy to miss.

**Nearly everything waits for the migration job.** If it fails, neither the APIs nor the workers start. That is on
purpose. A program that finds the database half prepared would fail later, and less clearly.

**The Promotion API waits for RabbitMQ and never uses it.** It only writes to MongoDB, and the Promotion worker does the
announcing. The reference does no harm, but if RabbitMQ does not come up, the Promotion API does not start either.

::: details What waiting does not cover
`WaitFor` is about the start. If MongoDB stops later, Aspire does not stop the programs that use it.

The web app waits for the two APIs, but the AppHost gives those no health check of their own, so for them "ready" means
that the process is running. A page opened in the very first second can meet an API that is not listening yet.
:::

## The web app

```csharp
builder.AddViteApp("productdetails-web", "../productdetails-web")
    .WithReference(api)
    .WaitFor(api)
    .WithReference(promotionApi)
    .WaitFor(promotionApi)
    .WithEnvironment("VITE_API_URL", api.GetEndpoint("http"))
    .WithEnvironment("VITE_PROMOTION_API_URL", promotionApi.GetEndpoint("http"));
```

`AddViteApp` runs `npm install` and then `npm run dev`. It picks a free port on each start and passes it in the
variable `PORT`, so the storefront's address changes. Take it from the dashboard.

The two `VITE_` variables are there because the web app runs in a browser, which cannot read environment variables.
[Vite](https://vite.dev/guide/env-and-mode), the tool that serves it, copies variables whose names start with `VITE_`
into the JavaScript. See [Web app](/services/web/).

## Service defaults

Every .NET program calls `builder.AddServiceDefaults()` in its first lines. The method is in
[`Extensions.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.ServiceDefaults/Extensions.cs)
of `ProductDetails.ServiceDefaults`. It started as an Aspire template and has two additions for this project. Without
it, the same setup would be copied into six programs and slowly drift apart.

| What it adds | In detail |
|---|---|
| Logs | Sent through [OpenTelemetry](https://opentelemetry.io/docs/what-is-opentelemetry/), a common format for logs, metrics and traces, with the finished text and the scopes |
| Metrics | Web requests, outgoing HTTP calls and the .NET runtime |
| Traces | Web requests, outgoing HTTP calls, GraphQL, and the messages a program consumes |
| Health check | One called `self` that always says healthy, tagged `live` |
| HTTP clients | Retries, timeouts and service discovery for every `HttpClient` |

The GraphQL line and the source `ProductDetails.Messaging.Consumer` are the two additions. Database calls are traced
too, but that line is in `ProductDetails.Infrastructure`, next to the MongoDB code.

All of this is sent somewhere only if the variable `OTEL_EXPORTER_OTLP_ENDPOINT` is set. Aspire sets it to the
dashboard's address. Start a program by hand and it runs without sending anything.

The last row does nothing today, because no service in this project calls another one over HTTP.

### Health endpoints

`app.MapDefaultEndpoints()` adds two addresses to a web program, and only in the Development environment:

- `/health` answers 200 when all health checks pass. In the Product API that includes the connection to RabbitMQ, which
  Aspire's RabbitMQ package registers. In the Promotion API it is only `self`.
- `/alive` runs only the checks tagged `live`, so it says whether the process responds at all.

MongoDB is in neither. An API whose database is gone still reports healthy. Both APIs also have `/healthz`, a plain
address that always answers `Ok` and exists in every environment. [What to watch in production](/beyond/monitoring)
looks at better checks.

<div class="deeper">

**Go deeper:** [Observability](/concepts/observability) shows what these logs and traces tell you, and
[Deploying it](/beyond/deploying) covers what the AppHost can and cannot do outside your machine.

</div>

## Changing the list

To add a program, add an entry with its project path, give it the references it needs, and call `AddServiceDefaults` in
its `Program.cs`. If it uses RabbitMQ, give it a queue prefix of its own. [Configuration](/reference/configuration)
lists every setting, and [Ports and URLs](/reference/ports) every address.
