# Ports and URLs

::: tip In short
A port is the door number of a program on a machine. This page lists all of them when the project runs under Aspire,
where each number is set, and what to do when a door is already taken.
:::

Several programs can share one machine because each listens on a **port** of its own, a number from 1 to 65535. In
`http://localhost:5076`, `localhost` is your own machine and `5076` is the port. Two programs cannot listen on the same
one.

## The addresses you open

| What | Address |
|---|---|
| Storefront | A new port on every start. The dashboard has the link, next to `productdetails-web`. |
| Admin area | The storefront's address with `/admin` at the end |
| GraphQL editor | `http://localhost:5076/graphql` |
| Product API, page to try its endpoints | `http://localhost:5076/swagger` |
| Promotion API, page to try its endpoints | `http://localhost:5110/swagger` |
| RabbitMQ management | `http://localhost:45672` |
| Aspire dashboard | `https://localhost:17141` |

Two of them ask for a login:

- **RabbitMQ management** has the user `guest`. The dashboard shows the password in the details of `rabbitmq`.
- **The Aspire dashboard** wants a token. The link that the AppHost prints when it starts contains it, so open that
  link and not the bare address.

## Everything that listens

| Resource | Port on your machine | Port inside the container | Set in |
|---|---|---|---|
| `mongodb` | 57017 | 27017 | AppHost `Program.cs` |
| `rabbitmq` | 55672 | 5672 | AppHost `Program.cs` |
| `rabbitmq`, management page | 45672 | 15672 | AppHost `Program.cs` |
| `productdetails-api` | 5076 | | Its `launchSettings.json` |
| `productdetails-promotion-api` | 5110 | | Its `launchSettings.json` |
| `productdetails-web` | Chosen by Aspire | | The variable `PORT` |

The fixed ports belong to a helper program of Aspire called `dcp`, which passes each call on to the right container or
API. That is why `docker ps` shows other port numbers for the two containers. Look for them by name there: `mongodb-` and
`rabbitmq-`, each followed by a few letters.

The three workers and the migration job do not listen on any port. They only make connections of their own, so nothing
can call them.

The APIs use plain `http`, so requests, the admin password among them, are not encrypted on the way. On one machine that
is fine. [Deploying it](/beyond/deploying) says what changes elsewhere.

::: details Why the web app gets a new port each time
The AppHost adds the web app without naming a port. Aspire then picks a free one and passes it in the variable `PORT`,
which `vite.config.js` reads. The APIs accept calls from any address, so they do not need to know it.

If you start the web app by itself with `npm run dev`, there is no `PORT`, and it uses 3000.
:::

## The Aspire dashboard's own ports

They are in the AppHost's
[`launchSettings.json`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.AppHost/Properties/launchSettings.json),
which has two profiles. `https` comes first, so it is the one that `dotnet run` uses.

| Purpose | Profile `https` | Profile `http` |
|---|---|---|
| The dashboard page | `https://localhost:17141` and `http://localhost:15244` | `http://localhost:15244` |
| Receiving logs, metrics and traces | `https://localhost:21060` | `http://localhost:19249` |
| Telling the dashboard about the resources | `https://localhost:22092` | `http://localhost:20142` |

The `http` profile is for a machine where the development certificate for `https` makes trouble. Aspire refuses
unencrypted addresses for its dashboard unless the environment variable `ASPIRE_ALLOW_UNSECURED_TRANSPORT` is `true`, so
the profile sets it. Start it with `dotnet run --project src/ProductDetails.AppHost --launch-profile http`.

## Paths

| Program | Paths |
|---|---|
| Product API | `/graphql`, `/auth/login`, `/products/...`, `/hubs/products`, `/swagger`, `/healthz`, `/health`, `/alive` |
| Promotion API | `/promotions`, `/promotions/stop`, `/swagger`, `/healthz`, `/health`, `/alive` |
| Web app | `/admin` for the Admin area, everything else for the storefront |

[REST endpoints](/reference/rest-endpoints) and [GraphQL schema](/reference/graphql-schema) describe what they do.

## Connecting a tool of your own

[MongoDB Compass](https://www.mongodb.com/products/tools/compass) and similar tools connect to `localhost:57017`. The
complete address, with user, password and options, is on the dashboard: select `productdetails-api` and look for the
environment variable `ConnectionStrings__mongodb`. To look at the data without installing anything, use the shell
inside the container. [Look inside](/run/look-inside) has the command.

## The documentation site

`npm run dev` in `docs/` serves this site at `http://localhost:5173`, the default of
[VitePress](https://vitepress.dev/). If that port is taken, it tries the next number.

## When a port is taken

A fixed port has one drawback: only one program can hold it. If another one got there first, stop that program or change
the number.

| To move | Change |
|---|---|
| MongoDB or RabbitMQ | The number in the AppHost's `Program.cs` |
| An API | `applicationUrl` in its `launchSettings.json` |

Under Aspire, the web app learns an API's new address by itself. The [seed script](/run/seed-data) does not, so pass it
`-ApiUrl` or `-PromotionApiUrl`. The defaults in `config.js` matter only when the web app runs without Aspire.

This shows which program uses a port, here 5076:

```powershell
Get-Process -Id (Get-NetTCPConnection -LocalPort 5076 -State Listen).OwningProcess
```

If the answer is `dcp`, an AppHost is still running. Stop it as [Run with Aspire](/run/aspire) describes.
