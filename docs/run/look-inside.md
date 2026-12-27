# Look inside

::: tip In short
The web app shows only the end result. This page opens the parts behind it: the Aspire dashboard for logs and traces,
RabbitMQ's management page for messages, MongoDB for the stored records, and the pages where you can send requests to
the APIs by hand. Each section says where to go and what to look for.
:::

## Why look inside

When you start a sale, the storefront changes a few seconds later. If it does not, the page cannot tell you why. The
answer is in the back room: the list of promotions, the notes the workers pass around, and the diary each program
keeps.

| Tool | Address | What you see |
|---|---|---|
| [Aspire dashboard](#the-aspire-dashboard) | The link from the terminal | Every program, its logs and traces |
| [RabbitMQ management](#rabbitmq-exchanges-and-queues) | `http://localhost:45672` | Exchanges, queues and connections |
| [MongoDB](#mongodb-the-stored-records) | `localhost:57017`, or a shell in its container | Products, tags and promotions |
| [Nitro](#the-graphql-page-and-swagger) | `http://localhost:5076/graphql` | The GraphQL schema, and a place to run queries |
| [Swagger](#the-graphql-page-and-swagger) | `/swagger` on each API | Every REST endpoint |

## The Aspire dashboard

[Run with Aspire](/run/aspire#the-dashboard) says how to open it. Its pages:

- **The first page**, behind the house icon, lists every piece with its state and address. Select one to see its details
  and environment variables. You can stop and start a single piece here, which [Break it yourself](/run/break-it) uses.
- **Console logs** shows what each program prints, as it would in a terminal.
- **Structured logs** shows the same entries as records with fields, from all programs together. You can filter them.
- **Traces** shows pieces of work that passed through several programs.
- **Metrics** shows numbers over time, such as how many requests an API answered.

Start a sale and watch **Structured logs**. These entries tell the story in order:

| Program | Log entry starts with | Meaning |
|---|---|---|
| `productdetails-promotion-api` | `Started processing CreatePromotionCommand` | The promotion is being checked and saved |
| `productdetails-promotion-worker` | `Publishing promotion:` | A look found the promotion, and it has begun |
| `productdetails-worker` | `Received ProductPromotionMessage Message:` | The Product worker got its copy |
| `productdetails-tagging-worker` | `Received ProductPromotionMessage Message:` | The Tagging worker got its own copy |
| both workers | `Published ProductChangedMessage message` | The work is done and announced |
| `productdetails-api` | `Received ProductChangedMessage Message:` | The Product API is about to signal the storefronts |

An entry that says `Error while handling message.` is the one to look for when a price or a tag did not change. It
carries the reason, and it means that the message was thrown away.

## Follow a sale in a trace

A **trace** is the record of one piece of work as it moves through the system. Each step in it is a **span**, with a
name, a start and a length. [Observability](/concepts/observability) explains both from zero.

On the **Traces** page, look for a trace named `productdetails-promotion-worker: publish product_promotion_message`.
Open it. Each row is a span. A row that sits further to the right belongs to the one above it, and `MSG` marks a span
about a message. This is what the rows mean:

| Row | Program next to it | What happened |
|---|---|---|
| `MSG rabbitmq promotion` | `productdetails-promotion-worker` | It sent the message that the sale has begun |
| `MSG rabbitmq promotion`, twice | `productdetails-worker` and `productdetails-tagging-worker` | Each of them received its own copy |
| `find` and `update`, with `Products` or `ProductTags` | The same two workers | The arrow points to MongoDB. The Product worker read and saved the product, the Tagging worker the tags |
| `MSG rabbitmq product`, twice | The same two workers | Each of them sent the message that the product changed |
| `MSG rabbitmq product`, twice | `productdetails-api` | It received both of those messages |

![The trace of one sale in the Aspire dashboard: 16 rows with bars on a timeline. Below the Promotion worker's message, the bars of the Tagging worker and the Product worker overlap, and each ends with a message to the Product API](/images/aspire-trace.png)

The two workers received the same message and worked on it at the same time. That is
[one event with several consumers](/concepts/fan-out), drawn on a timeline.

Below every row for a received message there is one more, which says only `MSG rabbitmq`. The upper one comes from the
RabbitMQ library, which delivers the message. The lower one comes from the project's own code and lasts as long as the
work does. These names are short. Click a row to see the span's full name, such as `product_promotion_message receive`,
and its details.

Notice what is missing: the click on **Create promotion**. That request has a trace of its own, which ends when the
promotion is saved. The Promotion worker finds the record later and nothing in it says which request created it. So one
sale leaves two traces, with the wait in MongoDB between them.

::: details How the trace crosses RabbitMQ
The RabbitMQ client library adds the id of the current span to the headers of each message it sends. On the other side,
the same library reads the header and makes the sender's span the parent of its own. Aspire's RabbitMQ package turns
this on. The spans whose full name ends in `receive` come from the project's own code, in
[`RabbitMqConsumerService`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqConsumerService.cs).
:::

## RabbitMQ: exchanges and queues

RabbitMQ's management page is at `http://localhost:45672`. The user is `guest`. The password is on the dashboard: select
`rabbitmq` and look for `RABBITMQ_DEFAULT_PASS`.

**Exchanges.** An exchange is the counter where messages are handed in. RabbitMQ creates a few of its own:
`(AMQP default)` and some with names that start with `amq.`. The project adds two:

| Exchange | Who sends to it | Messages |
|---|---|---|
| `promotion` | Promotion worker | "A sale has begun", "a sale has ended" |
| `product` | Product worker, Tagging worker | "A product changed" |

**Queues.** A queue holds messages for one listener until it takes them. There are five:

| Queue | Read by |
|---|---|
| `productdetails-worker/promotion.product_promotion_message` | Product worker |
| `productdetails-worker/promotion.product_promotion_expired_message` | Product worker |
| `tagging-worker/promotion.product_promotion_message` | Tagging worker |
| `tagging-worker/promotion.product_promotion_expired_message` | Tagging worker |
| `productdetails-api/product.product_changed_message` | Product API |

![The Queues page of RabbitMQ's management site: five queues with the marks AD and Excl, all running and with no messages waiting](/images/rabbitmq-queues.png)

The name says it all: who reads it, then the exchange, then the kind of message. Open one and look at **Bindings**. A
binding is the rule that says "put a copy of messages with this label in this queue".

The queues are nearly always empty, because each program takes a message as soon as it arrives. Each queue is
**exclusive**: it belongs to the connection of the program that made it, and it disappears when that program stops.
That is why the page refuses to show you messages with **Get messages**, and it is also why a stopped worker misses
announcements.

**Try it: send a message yourself.** Open the `product` exchange and find **Publish message**. Type
`product_changed_message` as the routing key and this as the payload:

```json
{ "Stockcode": "MG-001" }
```

The Product API receives it like any other and signals every open storefront. To see that, open the storefront, open
your browser's developer tools on the **Network** tab, and publish the message again. A request to `graphql` appears.
Nothing on the page changes, because no product did.

## MongoDB: the stored records

The simplest way in is the shell inside the container. Find the container's name:

```sh
docker ps --filter "name=mongodb-" --format "{{.Names}}"
```

Then open `mongosh`, MongoDB's shell, in the shop's database. The command reads the user and password from the
container itself, so you do not have to type them. Run it in PowerShell 7.3 or later, or in Bash:

```sh
docker exec -it <container> sh -c 'mongosh ProductDetails -u "$MONGO_INITDB_ROOT_USERNAME" -p "$MONGO_INITDB_ROOT_PASSWORD" --authenticationDatabase admin --tls --tlsAllowInvalidCertificates --tlsAllowInvalidHostnames'
```

The three options that start with `--tls` are for the encrypted connection, which Aspire sets up when your machine has a
[development certificate](/run/prerequisites#trust-the-development-certificate). Without one, leave them out.

Now you can ask for records:

```js
show collections
db.Products.find({ Stockcode: "MG-001" })
db.ProductTags.find({ Stockcode: "MG-001" })
db.Promotions.find({ Stockcode: "MG-001" })
```

| Collection | What to look at |
|---|---|
| `Products` | During a sale, `Price` is the sale price, `WasPrice` the regular one, and `PromotionId` says which promotion did it |
| `ProductTags` | One document for each product that ever had a tag. A tag that was removed is still there, with `IsEnabled: false` |
| `Promotions` | `PublishedDateUtc` is set once the start was announced, and `PublishedExpiry` once the end was |
| `_migration_history_` | The migrations that have run |

Start a sale and run the `Promotions` query twice, right away and ten seconds later. `PublishedDateUtc` has no value the
first time and a time the second. That field is how the Promotion worker knows what is left to do.

Type `exit` to leave. [Data model](/reference/data-model) lists every field.

::: warning Look, but be careful with changes
Nothing checks what you write here, and no program is told about it. An open storefront does not notice until
something else makes it ask again.
:::

## The GraphQL page and Swagger

**Nitro**, at `http://localhost:5076/graphql`, is a page for exploring the GraphQL side of the Product API. Besides
running queries, it shows the schema: every type and field you can ask for.
[Try it out](/run/try-it#_8-ask-with-graphql) has a query to start with.

**Swagger** lists the REST endpoints and lets you call them, with an **Authorize** button for the token:

- Product API: `http://localhost:5076/swagger`
- Promotion API: `http://localhost:5110/swagger`

## Health endpoints

Both APIs also answer small requests that only ask "are you there?". Such an address is called a
[health check](https://learn.microsoft.com/aspnet/core/host-and-deploy/health-checks).

| Path | When it answers | What it says |
|---|---|---|
| `/alive` | In development only | The program responds |
| `/health` | In development only | Every health check passed |
| `/healthz` | Always | `Ok`, without checking anything |

None of them asks MongoDB, so an API whose database is gone still says that it is healthy. The workers have no web
server, so they have no such address.

<div class="deeper">

**Go deeper:** [Observability](/concepts/observability) explains logs, metrics and traces.
[What happens when a part fails](/operations/failures) uses these tools to find out what went wrong.

</div>

## Learn more

- Aspire, [Explore the dashboard](https://aspire.dev/dashboard/explore/)
- RabbitMQ, [Management plugin](https://www.rabbitmq.com/docs/management)
- MongoDB, [mongosh](https://www.mongodb.com/docs/mongodb-shell/)
