# Configuration

::: tip In short
Under Aspire you choose one setting yourself, the admin password. Everything else has a value already or gets one from
the AppHost. This page lists every setting, where it is read and what happens without it. The last part lists the
values that are fixed in the code.
:::

A **setting** is a value that a program reads when it starts, so that the same program can run in different places
without being changed. Think of a shop assistant who gets a card on the first day, with the address of the stockroom and
the key to it. The work is the same in every branch. Only the card differs.

## Where a setting comes from

The .NET programs read their settings from several places. Where two places have the same setting, the later one in
this list wins:

1. `appsettings.json`, next to the program's code
2. `appsettings.Development.json`, only in the Development environment
3. [User secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets), a file in your user folder, only in
   the Development environment
4. Environment variables
5. Arguments on the command line

Settings can be nested. `RabbitMq:ExchangeName` is the field `ExchangeName` inside `RabbitMq`. In an environment
variable, two underscores replace the colon: `RabbitMq__ExchangeName`. Upper and lower case do not matter to .NET.

The AppHost hands out its values as environment variables, so they win over the files.

## AppHost parameters

A **parameter** is a value that the AppHost needs from outside. All four are secret, so the dashboard hides them.

| Parameter | Where the value comes from | Used for |
|---|---|---|
| `admin-password` | You. Optional. | The login of the Admin area |
| `admin-jwt-signing-key` | Made on the first run, kept in Aspire's secret store | Signing and checking tokens |
| `mongodb-password` | Made on the first run, kept in Aspire's secret store | MongoDB's user `admin` |
| `rabbitmq-password` | `appsettings.Development.json` of the AppHost | RabbitMQ's user `guest` |

Set the admin password once, then restart the AppHost:

```sh
aspire secret set Parameters:admin-password "<admin password>"
```

This prints everything in the [secret store](https://aspire.dev/reference/cli/commands/aspire-secret/), with the
passwords in plain text:

```sh
aspire secret list
```

::: warning Passwords and volumes belong together
MongoDB writes its password into its data volume the first time it starts. If you delete the secrets and keep the
volume, Aspire makes a new password that the old data does not accept. [Reset the data](/operations/reset) explains how
to start over.
:::

The RabbitMQ password is in the repository for everyone to read. That is acceptable for a container that only your own
machine can reach, and nowhere else. See [Security in a real system](/beyond/security).

## Environment variables

| Variable | Read by | Without it |
|---|---|---|
| `ADMIN_PASSWORD` | Both APIs | Read-only: the login answers 503, and no token is accepted |
| `ADMIN_JWT_SIGNING_KEY` | Both APIs | The API stops at startup |
| `ConnectionStrings__mongodb` | Every .NET program | The value in `appsettings.json`, if there is one |
| `ConnectionStrings__rabbitmq` | Product API and the three workers | The value in `appsettings.json`, if there is one |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | Every .NET program | Logs, metrics and traces are not sent anywhere |
| `ASPNETCORE_ENVIRONMENT` | Both APIs | Production |
| `DOTNET_ENVIRONMENT` | The workers and the migration job | Production |

- **The signing key** must be at least 32 bytes long, which is 32 plain letters or digits. Otherwise the program stops
  with "ADMIN_JWT_SIGNING_KEY must be set to at least 32 UTF-8 bytes." Both APIs need the same key, because one checks
  tokens that the other has made.
- **The Promotion API** needs `ADMIN_PASSWORD` too, although nobody logs in there. It uses it only to know whether admin
  access is on.
- **The environment** is Development when you start a project with `dotnet run` or through Aspire, because every
  `launchSettings.json` says so. In Development, the APIs also offer `/health` and `/alive`. In Production, the text of
  unexpected errors is hidden.

Source: [`AdminAuthSettings.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Auth/AdminAuthSettings.cs)

## Settings files

Besides the settings below, the files of both APIs have `AllowedHosts`. It is ASP.NET Core's list of the host names,
such as `localhost`, that a request may be addressed to. The value `*` accepts any name.

### Connection strings

A **connection string** is an address with a user name and password in one line of text.

| Program | `MongoDb` in `appsettings.json` | `RabbitMq` in `appsettings.json` |
|---|---|---|
| Product API | `mongodb://localhost:27017` | Missing |
| Promotion API | Missing | Not needed |
| Promotion worker | Missing | Missing |
| Product worker | `mongodb://localhost:27017` | Port 5672 on `localhost`, a sample user |
| Tagging worker | `mongodb://localhost:27017` | Port 5672 on `localhost`, a sample user |
| Migration job | `mongodb://localhost:27017` | Not needed |

Aspire supplies both strings, so these matter only if you start a program by itself. The files are not a complete set
for that: where the table says "Missing", you have to pass the value as an environment variable. The addresses in the
files are also not those of Aspire's containers, which use [other ports](/reference/ports).

A program without a MongoDB connection string stops at startup. So does a worker without one for RabbitMQ, with "Invalid
RabbitMq configuration." The Product API does not check that one. Without it, the API looks for RabbitMQ on `localhost` at
port 5672, the RabbitMQ library's default.

### RabbitMQ

| Setting | What it does | Default |
|---|---|---|
| `RabbitMq:ExchangeName` | The exchange that the program publishes to | The program's own name |
| `RabbitMq:QueuePrefix` | The first part of its queue names | Empty |
| `RabbitMq:InitializeExchange` | Whether to create that exchange at startup | `false` |

| Program | `ExchangeName` | `QueuePrefix` | `InitializeExchange` |
|---|---|---|---|
| Product API | | `productdetails-api` | |
| Promotion worker | `promotion` | | `true` |
| Product worker | `product` | `productdetails-worker` | `true` |
| Tagging worker | `product` | `tagging-worker` | `true` |

The exchange a program listens to is not a setting. It is written on each message class. [Messages](/reference/messages)
has the full names. If you change `ExchangeName` in one worker, it publishes where nobody listens, and nothing reports
an error.

Aspire's own RabbitMQ library reads a section called `Aspire:RabbitMQ:Client`. The project does not use it, so its
defaults apply. `MaxConnectRetryCount`, for example, is 5: how often a program tries again when RabbitMQ does not
answer at startup.

### Promotion worker

| Setting | `appsettings.json` | `appsettings.Development.json` | Default |
|---|---|---|---|
| `FetchFrequencyInSeconds` | 5 | 10 | 10 |

It is the pause between two looks at the promotions. Under Aspire the environment is Development, so it is 10 seconds.

### Logging

Every program logs from the level `Information` upwards. The exceptions:

| Program | Category | Level |
|---|---|---|
| Both APIs, AppHost | `Microsoft.AspNetCore` | `Warning` |
| Promotion API | `Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware` | `None` |
| Migration job | `Microsoft.Hosting.Lifetime` | `Warning` |
| AppHost | `Aspire.Hosting.Dcp` | `Warning` |

The second line silences ASP.NET Core's own report of an error, because the project's error handler already logs each
one. The Product API does not have that line, so there an error can show up twice.

## The web app

| Variable | What it is | Default |
|---|---|---|
| `VITE_API_URL` | Address of the Product API | `http://localhost:5076` |
| `VITE_PROMOTION_API_URL` | Address of the Promotion API | `http://localhost:5110` |
| `PORT` | Port of the development server | `3000` |

[Vite](https://vite.dev/guide/env-and-mode), the tool that builds the web app, writes the two addresses into the
JavaScript files. Changing them later in the environment of a finished build has no effect, so build again. They are
also visible to every visitor. Never put a secret in a variable that starts with `VITE_`.

Source: [`config.js`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/config.js)
and [`vite.config.js`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/vite.config.js)

## The seed script

| Parameter | What it is | Default |
|---|---|---|
| `-AdminPassword` | The admin password | The environment variable `ADMIN_PASSWORD` |
| `-ApiUrl` | Address of the Product API | `http://localhost:5076` |
| `-PromotionApiUrl` | Address of the Promotion API | `http://localhost:5110` |
| `-TimeoutSeconds` | How long it waits for the promotions to be applied | 90 |

[Load the sample data](/run/seed-data) shows it in use.

## Values fixed in the code

These need a code change:

| Value | Where | Set to |
|---|---|---|
| Database name | `MongoDbInitializer.cs` and the migration job's `Program.cs` | `ProductDetails` |
| Lifetime of a token | `AdminAuthSettings.cs` | 1 hour |
| Login attempts | Product API, `Auth/Login` | 5 per minute and address |
| Messages handled at once | `RabbitMqConsumerService.cs` | 1 per message type and program |
| What counts as a flash deal | `AddPromotionTagsCommand.cs` | Less than 2 days left |
| Pause before the storefront refreshes | `useProductsChanged.js` | 300 milliseconds |
| Who may call the APIs from a browser | `CorsExtensions.cs` | Any website |
