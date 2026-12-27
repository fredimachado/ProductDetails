# Deploying it

::: tip In short
Product Details runs on a developer's computer. Nothing in the repository puts it on a server: there is no Dockerfile, no
deployment script and no description of a server environment, and nothing on this page has been tried. The page lists what
a deployment would need, piece by piece, and which of today's shortcuts would hurt first.
:::

## Opening a second shop

In Mia's first shop, one switch by the door turns everything on. To open a second shop in another street, Mia needs what
the switch hides: which machines there are, which cable goes where, who holds the keys, and what must be ready before the
door opens.

Here the switch is the [AppHost](/services/apphost). It starts everything on your computer, hands out addresses and
passwords and shows it all on a dashboard. A **deployment** has to do the same work on other computers, where nobody is
watching.

## What has to run

| Piece | What it is on a server |
|---|---|
| Product API, Promotion API | Two web programs, reachable from outside |
| Promotion worker, Product worker, Tagging worker | Three programs with no address, always running |
| The migration job | A program that runs once for each new version and exits |
| The web app | Static files: HTML, JavaScript and images |
| MongoDB, RabbitMQ | Two servers with data that must survive |

The usual package for a program is a **container image**, a file with the program and everything it needs
([Docker's introduction](https://docs.docker.com/get-started/docker-concepts/the-basics/what-is-an-image/)). The .NET SDK
can build one without a Dockerfile, for web programs and for workers:

```sh
dotnet publish src/ProductDetails.Worker --os linux --arch x64 /t:PublishContainer
```

[Microsoft Learn](https://learn.microsoft.com/dotnet/core/containers/sdk-publish) describes the options, such as the
registry to send the image to.

## Configuration

A program gets its settings from outside, so the same image can run anywhere. These are the ones that matter:

| Setting | Used by | Today, from the AppHost |
|---|---|---|
| `ConnectionStrings__MongoDb` | All .NET programs | The local container |
| `ConnectionStrings__RabbitMq` | Product API and the workers | The local container |
| `ADMIN_PASSWORD` | Both APIs | A parameter you set |
| `ADMIN_JWT_SIGNING_KEY` | Both APIs | Generated once and kept |
| `VITE_API_URL`, `VITE_PROMOTION_API_URL` | The web app | The two local addresses |

Two of these need care.

**Some programs have a fallback.** The `appsettings.json` files of the Product API, the Product worker, the Tagging worker
and the migration job contain a MongoDB address on `localhost`. The two workers have one for RabbitMQ too, with a
placeholder login. If the real setting is missing on a server, these programs don't say so. They try `localhost` and
report a connection error, which points at the wrong place.

**The web app's addresses are baked in.** [Vite](https://vite.dev/guide/env-and-mode) replaces
`import.meta.env.VITE_API_URL` with its value when it builds the files. In the finished JavaScript it is plain text. So a
build for the test server can't be reused on the real one, unless the app reads its addresses from a small file when it
starts. For the same reason, never put a secret in a `VITE_` variable: every visitor can read it.

## Secrets

The admin password, the signing key and both connection strings are secrets. On your computer the first two are in
[Aspire's secret store](https://aspire.dev/reference/cli/commands/aspire-secret/), a file in your user folder outside the
repository. That store is for development only.

On a server they belong in the platform's secret store, such as
[Kubernetes Secrets](https://kubernetes.io/docs/concepts/configuration/secret/) or a cloud key vault. Make new ones for
every environment. In particular, don't reuse the RabbitMQ password from the AppHost's development settings. It is in the
repository, so everyone has it.

Both APIs need the same signing key. If they get different ones, login works and every promotion fails with
401, because the Promotion API can't verify a token that the Product API signed.

## The database goes first

New code often expects a new index or collection, so the [migration job](/services/db-migration) should finish before
the new programs start. In the AppHost every other .NET program waits for it. That line,
[`WaitForCompletion`](/services/apphost), works on your computer only and has no effect on a deployment.

On a server it becomes a step of its own: run the job, check that it exits without an error, then start the rest. During
that time the **old** programs still run against the **new** database. So a migration may add things, but it must not
remove or rename what the old code uses. Removal waits for a later version. This is known as
[expand and contract](https://martinfowler.com/bliki/ParallelChange.html).

::: details The fourth migration, seen this way
Migration 3 made the product code unique in `Promotions`, and migration 4 dropped that index so that a product can have
several promotions. Dropping a limit is safe in this order. Old code runs happily without the index.

The other direction is not. A new unique index can fail on data that is already there, and it can make old code fail on
data that it was used to writing.
:::

## Stopping without losing a sale

This is the shortcut that would hurt first. A worker's queue is deleted when the worker stops
([Messages that survive](/beyond/durable-messaging)). A sale that begins while the Product worker restarts is lost.

Until the queues are durable, the order of the update can protect you. The Promotion worker is the only program that
starts and ends sales, and it loses nothing by being off. On its next pass it finds everything that became due in the
meantime. Only a promotion that began and ended while it was off is skipped.

```mermaid
flowchart TB
  A["Stop the Promotion worker"] --> B["Wait until the other workers are done"]
  B --> C["Run the migration job"]
  C --> D["Update the Product worker, the Tagging worker and the APIs"]
  D --> E["Check in RabbitMQ that both workers have their queues"]
  E --> F["Start the Promotion worker"]
```

The storefront stays up the whole time, apart from the restart of the Product API. Sales that are due start a little
late.

Many platforms do a **rolling update** instead: they start the new copy before they stop the old one. With today's
exclusive queues the new worker is refused and stops at startup, as long as the old one is there. The platform then
starts it again and again, or gives up on the update. For the workers, choose "stop first, then start", which Kubernetes
calls
[`Recreate`](https://kubernetes.io/docs/concepts/workloads/controllers/deployment/#strategy).
[More than one instance](/beyond/scaling) has the details.

## Is it healthy?

A platform asks each program whether it is well and restarts it if not. The answers here are thin:

- `/healthz` on both APIs always answers `Ok`, whether or not MongoDB is reachable.
- `/health` and `/alive` exist only in the Development environment.
- The workers have no address at all. The platform sees only whether the process is running, and a Promotion worker
  whose every pass fails is.

## What the AppHost can generate

The AppHost already knows every program, connection and secret, and Aspire can turn that into files for a real target.
[`aspire publish`](https://aspire.dev/deployment/deploy-with-aspire/) writes them, and `aspire deploy` also applies them.
Both need a **compute environment** in the AppHost, which names the target: Docker Compose, Kubernetes, Azure Container
Apps and others. This AppHost has none, so today the commands have nothing to do.

Adding one would leave some decisions open:

- **The web app.** At publish time it is only files, and something has to
  [serve them](https://aspire.dev/integrations/frameworks/javascript/).
- **The addresses in the browser.** `VITE_API_URL` must be the public address of the API, known when the files are built.
- **MongoDB and RabbitMQ.** The AppHost runs one container of each, with a volume on the same machine. Nobody backs that
  up. On a server, use a managed service, or plan the backup before the first real product.

## What this project would add first

1. **Durable queues,** so that an update no longer needs a careful order.
2. **Health checks that check something,** including one for the workers.
3. **HTTPS and a proxy in front,** with the [forwarded address](/beyond/security#limits-behind-a-proxy) set up.
4. **A Docker Compose environment in the AppHost.** It is the smallest target, and it shows what else is missing.

<div class="deeper">

**Go deeper:** [What to watch in production](/beyond/monitoring) is the next question after "is it running?". NCafe has
a page on [changing a system while it is in use](https://fredimachado.github.io/NCafe/beyond/deploying).

</div>
