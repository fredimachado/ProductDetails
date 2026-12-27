# What happens when a part fails

::: tip In short
Each part of the shop can stop on its own, and the others go on. Some parts catch up when they come back. Others have
missed something for good. The table shows which is which. The sections below follow each failure through the code, so
you know what to expect and what to do.
:::

| Stopped | What people notice | When it is back |
|---|---|---|
| [Product API](#product-api) | New pages show an error. No login, no product edits | Fine at once. Pages open for long need a reload |
| [Promotion API](#promotion-api) | Nobody can create or stop a sale | Fine at once |
| [Promotion worker](#promotion-worker) | Sales neither start nor end | It catches up |
| [Product worker](#product-worker) | Sales start and end without changing the price | **Missed prices stay wrong** |
| [Tagging worker](#tagging-worker) | Prices change, badges do not | **Missed badges stay wrong** |
| [RabbitMQ](#rabbitmq) | Sales neither start nor end | Sales that were due follow. **A worker that reconnects late misses them** |
| [MongoDB](#mongodb) | Nearly everything fails | Sales that were due follow. **A message that was being handled is lost** |
| Web app | The pages do not load. Pages that are open still work | Fine at once |

What is in bold needs a person. [Lost messages](/operations/lost-messages) has the repairs.

## Why some parts catch up and others do not

Think of two colleagues in the music shop who go to lunch. One works from the calendar on the wall. After lunch they
look at it, and everything that became due is still written there. The other works from what people call out. Whatever
was said during lunch, they never heard.

The Promotion worker reads a list from the database, so it is the first kind. The Product worker and the Tagging worker
listen for messages. Their queues in RabbitMQ exist only while they are connected, so they are the second kind.

This is the path of a sale. Everything after a stopped part waits or goes without:

```mermaid
flowchart TB
  A["Promotion API stores the promotion"] --> DB[(MongoDB)]
  DB --> B["Promotion worker announces it"]
  B --> MQ[["RabbitMQ"]]
  MQ --> C["Product worker: price"]
  MQ --> D["Tagging worker: tags"]
  C --> E["Product API signals the storefronts"]
  D --> E
```

You can stop and start each part on the Aspire dashboard. [Break it yourself](/run/break-it) turns several of these
cases into exercises.

## Product API

**What people see.** A storefront that is already open keeps its products and prices. A page opened now shows an error
message instead of products. Nobody can log in or change a product.

**What goes on.** The Promotion API and the workers do not need the Product API, so sales start and end as planned. The
workers' "a product changed" messages find no queue and are dropped. That does no harm, because a page that connects
later asks for the full list anyway.

**When it is back.** An open page tries to reconnect at once and then after 2, 10 and 30 seconds. If one of the tries
works, it loads the list again. After the last one it gives up, and shows old prices until somebody reloads it.

## Promotion API

**What people see.** The Admin area cannot create or stop a sale. Everything else works, and sales that were already
planned start and end on time, because they are in the database.

**When it is back.** There is nothing to catch up on. A request that failed was never stored, so send it again.

## Promotion worker

**What people see.** The Admin area says "Promotion created", and nothing happens. Sales that should be over go on.
**Stop** is accepted and has no visible effect yet.

**When it is back.** Its first pass finds everything that became due. It announces the overdue ends first and then the
starts whose period is still running. A sale whose whole period passed in the meantime never happens.

An error does not stop this worker. A pass that fails leaves "Promotion pass failed." in its log, with the reason, and
the next pass starts after the usual pause. If sales have stopped moving although the worker is running, look for that
line first.

## Product worker

**What people see.** A sale that starts gets its **Save** badge and keeps the regular price. A sale that ends loses its
badge and **keeps the sale price**.

**Why it does not heal.** The Promotion worker sent the message, RabbitMQ confirmed it, and the promotion got its mark.
The Product worker's queue was gone, so RabbitMQ dropped that copy without an error. Nothing sends it again.

**What to do.** Start the worker, then repair the promotions that changed while it was away. A missed end is the more
expensive case, because the shop goes on selling too cheaply until somebody notices.

## Tagging worker

**What people see.** A sale that starts has the right price and no badge. A sale that ends returns to the regular price
and leaves its **Save** and **Flash Deal** tags behind.

**What to do.** The same as above: start it, then repair. Until then the shop looks wrong and charges the right price.

## RabbitMQ

**What people see.** Browsing, logging in and editing products all work, and edits even reach open storefronts, because
the Product API signals them directly. Promotions can be created. No sale starts or ends.

**What happens inside.** The programs react differently:

- **The Product worker, the Tagging worker and the Product API** lose their connection and keep running. The RabbitMQ
  library [tries to reconnect](https://www.rabbitmq.com/client-libraries/dotnet-api-guide#recovery) every 5 seconds and
  creates the queues again when it succeeds. Messages that were waiting in the old queues are gone.
- **The Promotion worker** reconnects in the same way. Until then, every pass in which a promotion is due fails when it
  publishes. The error goes to the log, nothing is marked, and the next pass tries again.

So no promotion is marked without having been announced. When the connection is back, the next pass announces everything
that became due in the meantime.

**What to do.** Start RabbitMQ. All the programs reconnect without a restart, and their five queues appear again on
RabbitMQ's management page. Then check the sales that were due during the failure, as
[Lost messages](/operations/lost-messages#how-to-notice) describes.

The check is needed because each program reconnects at its own moment. If the Promotion worker is back a few seconds
before the Tagging worker, it announces a sale that the Tagging worker has no queue for yet. RabbitMQ confirms the
message and drops that copy. If you want to be sure, stop the Promotion worker before you start RabbitMQ, and start it
again when all five queues are there.

## MongoDB

**What people see.** Open storefronts keep what they show. New pages and all changes fail, but not at once. The
[MongoDB driver](https://www.mongodb.com/docs/drivers/csharp/current/) looks for its server for up to 30 seconds before
it gives up. GraphQL has its own time limit for a request, also 30 seconds, and then answers with status 500 and the
message "The request exceeded the configured timeout of `00:00:30`."

**What happens inside.** The Promotion worker cannot read the promotions. After about 30 seconds the pass fails, the
error goes to the log, and the worker tries again. If MongoDB goes away just after a message was published, the mark is
missing, and a later pass sets it or announces the promotion a second time. Both are harmless.

The Product API goes on running, and its `/health` address still says `Healthy`, because no health check asks MongoDB.
If the Product worker or the Tagging worker is handling a message at that moment, the handler fails, and the message is
dropped.

**What to do.** Start MongoDB. All the programs use the database again by themselves. Then check the promotions that
changed around the time of the failure.

## When a handler throws

A **handler** is the code that runs for one message. If it throws an exception, the program goes on, and only this
message is lost, for this worker. The log of the worker says "Error while handling message." with the reason. These are
the causes that the code can produce:

| Cause | Price | Tags |
|---|---|---|
| The sale price is not below the regular price. The Promotion API checks this at creation, but the regular price can drop before the sale starts | Refused | Refused |
| The Promotion worker announced the same promotion twice | The repeat is refused | The repeat changes nothing |
| Two overlapping promotions were created at the same instant | The second is refused | Both are added |
| MongoDB did not answer | Not changed | Not changed |
| RabbitMQ went away after the change was saved | Changed, open pages not told | Changed, open pages not told |

In the first three rows the message deserved to be dropped. In the fourth, a second try would have worked, and there is
none. [Messages that survive](/beyond/durable-messaging) shows how to add it.

::: details Why a refused promotion causes a second error later
The Promotion worker does not know that its message was refused. When the promotion's end comes, it announces the end
too. The Product worker finds no sale to undo and logs an `InvalidWasPriceException`: "Invalid Was Price '' for product
MG-002." This one is harmless. Look further back in the log for the error at the start.
:::

## When everything starts at once

Aspire starts the three workers together, as soon as MongoDB and RabbitMQ are ready and the migration job has finished.
The Promotion worker makes its first pass right away. If a sale ended while the whole shop was off, its end is announced
in that pass, and the other two may not have created their queues yet. RabbitMQ then confirms the message and drops it,
so it is lost, although nothing failed.

It is a matter of moments, and it will not happen every time. If you start the shop in the morning and last night's sale
is still on the shelf, this is the likely reason. The sample data makes it easy to meet, because three of its sales end
after 47 hours.

<div class="deeper">

**Go deeper:** [Lost messages](/operations/lost-messages) is the next step when a sale did not start or end.
[What to watch in production](/beyond/monitoring) shows how to hear about these failures before a customer does.

</div>
