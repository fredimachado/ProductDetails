# Run with Aspire

::: tip In short
Choose an admin password, then run one command. It starts MongoDB and RabbitMQ in containers, creates the database's
indexes, and starts the two APIs, the three workers and the web app. A dashboard shows every piece, and that is where
you find the link to the shop.
:::

## What Aspire does

The shop is made of nine pieces. Starting them by hand means nine terminals, a set of addresses and passwords to copy
from one to another, and the right order. [Aspire](https://aspire.dev/) does that for you.

Think of the person who opens the shop in the morning. They unlock the stockroom before the staff arrive and tell each
person where to find the others. In this project that person is the **AppHost**, a small C# program,
[`ProductDetails.AppHost`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.AppHost/Program.cs),
that lists every piece and what it needs. Aspire calls each piece a **resource**.

Here is how it describes the web app:

```csharp
builder.AddViteApp("productdetails-web", "../productdetails-web")
    .WithReference(api)
    .WaitFor(api)
    .WithReference(promotionApi)
    .WaitFor(promotionApi)
    .WithEnvironment("VITE_API_URL", api.GetEndpoint("http"))
    .WithEnvironment("VITE_PROMOTION_API_URL", promotionApi.GetEndpoint("http"));
```

`WaitFor` holds the web app back until both APIs are running. `WithEnvironment` gives it their addresses, so no address
has to be written in the web app's own settings.

## Set the admin password

The Admin area needs a password, and the repository does not contain one. Choose your own and store it in Aspire's
[secret store](https://aspire.dev/reference/cli/commands/aspire-secret/), a file in your user folder, outside the
repository. From the repository root:

```sh
aspire secret set Parameters:admin-password "<admin password>"
```

Do it before you start. If everything is already running, stop it and start it again, because both APIs read the
password only when they start.

::: details If you set the password with `dotnet user-secrets` before
Older versions of Aspire read the .NET user secrets. Aspire 17 copies them into its own store the first time it runs the
project and never looks at them again. From then on only `aspire secret` changes anything.
:::

You can skip this step. The storefront then works, but nobody can log in and nothing can be changed. The script that
loads the sample data needs the password too, so on a first run you want it.

## Start it

Make sure Docker is running. Then, from the repository root, use one of these:

::: code-group
```sh [Without the Aspire CLI]
dotnet run --project src/ProductDetails.AppHost
```
```sh [Aspire CLI]
aspire run
```
```sh [Aspire CLI, in the background]
aspire start
```
:::

The first start takes longer, because Docker downloads MongoDB and RabbitMQ, .NET builds the projects and `npm`
downloads the web app's packages.

The first two commands stay in the foreground and print a link to the dashboard. `aspire start` gives you your terminal
back once the AppHost is running, and `aspire ps` shows the dashboard's address at any time. In an editor such as Visual
Studio you can set `ProductDetails.AppHost` as the startup project and run it.

## What starts, and in what order

The arrows point from what must be ready to what waits for it.

```mermaid
flowchart TB
  M[("mongodb")]
  R[["rabbitmq"]]
  MIG["productdetails-<br/>dbmigration"]
  API["productdetails-api"]
  PAPI["productdetails-<br/>promotion-api"]
  WK["the three workers"]
  WEB["productdetails-web"]

  M --> MIG
  MIG --> API & PAPI & WK
  R --> API & PAPI & WK
  API --> WEB
  PAPI --> WEB
```

1. Aspire starts the containers `mongodb` and `rabbitmq`, and waits until both report that they are healthy.
2. As soon as MongoDB is ready, it starts the migration job, `productdetails-dbmigration`. The job creates the
   collections and indexes and then exits.
3. When the job has finished, it starts both APIs and the three workers.
4. When both APIs are running, it starts the web app.

On the dashboard, the migration job shows as finished while everything else is running. That is normal.

::: details Why everything waits for the migration job
The job creates the index that stops two products from sharing a code. If the Product API started next to it, that rule
would be missing for a moment on the very first start.

The wait also means that a job that fails keeps the APIs and workers from starting. If they never leave the waiting
state, look at the log of the job first. [Database migration](/services/db-migration) has more about it.
:::

## The dashboard

The dashboard is a web page that Aspire serves while the shop runs. Open it with the link from the terminal. The link
contains a login token, so it logs you in.

The address without the token is `https://localhost:17141`. The first page lists each resource with its state, a colored
dot, and its addresses:

| Resource | What it is |
|---|---|
| `mongodb`, `rabbitmq` | The two containers |
| `productdetails-dbmigration` | The migration job |
| `productdetails-api` | Product API, at `http://localhost:5076` |
| `productdetails-promotion-api` | Promotion API, at `http://localhost:5110` |
| `productdetails-promotion-worker` | Promotion worker |
| `productdetails-worker` | Product worker |
| `productdetails-tagging-worker` | Tagging worker |
| `productdetails-web` | The web app |

You may also see a helper resource that installs the web app's packages before it starts.

## Open the shop

Click the address of `productdetails-web` on the dashboard. Aspire picks its port, so it can change between runs. You
see the heading **Music gear** and nothing under it, because the shop is empty. Add `/admin` to the address to open the
Admin area.

[Load the sample data](/run/seed-data) fills the shelves.

## Data and passwords

Both containers keep their data in Docker [volumes](https://docs.docker.com/engine/storage/volumes/), which are storage
that outlives the container. Your products and promotions are still there the next time you start.

| What | User | Where the password comes from |
|---|---|---|
| Admin area | none | You set it, as above |
| MongoDB | `admin` | Aspire creates it on the first run |
| RabbitMQ | `guest` | A fixed value for development, in the AppHost's `appsettings.Development.json` |

The AppHost also creates `admin-jwt-signing-key`, the key that signs the passes the Product API hands out at login.
Aspire stores the values it creates in the same place as your password, so they stay the same from run to run.

To read the login of a container, select `mongodb` or `rabbitmq` in the list and look at its environment
variables. RabbitMQ's are `RABBITMQ_DEFAULT_USER` and `RABBITMQ_DEFAULT_PASS`.

::: warning The RabbitMQ password is public
It is in the repository, so everyone can read it. That is acceptable for a broker that only runs on your own machine
with toy data. Never reuse it anywhere else. [Security in a real system](/beyond/security) says where such a value
belongs.
:::

## Stop it

- After `dotnet run` or `aspire run`, press **Ctrl+C**.
- After `aspire start`, run `aspire stop`.

The programs stop, and so do the containers. The volumes, and your data, stay. To start over with empty data, see
[Reset the data](/operations/reset).

<div class="deeper">

**Go deeper:** [AppHost and service defaults](/services/apphost) goes through the AppHost's code line by line, and
[Look inside](/run/look-inside) shows what the dashboard can tell you.

</div>

## Learn more

- Aspire, [What is Aspire?](https://aspire.dev/get-started/what-is-aspire/)
- Aspire, [Explore the dashboard](https://aspire.dev/dashboard/explore/)
- Aspire, [Install the CLI](https://aspire.dev/get-started/install-cli/)
