# What to watch in production

::: tip In short
When this project fails, it is usually quiet. A sale does not start, a sticker is missing, and no page shows an error.
This page lists the few questions worth asking all the time, where the answers are today, and which of them should wake
somebody up. The best one is about the shop itself: is every sale that should be running really running?
:::

## Walking through the shop

Mia does not check whether the lights use the right voltage. Mia walks through the shop and looks: is there a sticker on
everything that is on sale? Is the price list from this week? Is someone at the counter?

Watching software works the same way. Start with what a visitor would notice, which is a **symptom**. Look at the
machinery only to find the **cause**. A busy processor is not a problem if every sale begins on time. A calm system in
which no sale has begun since Tuesday is one.

## What the project reports today

Every .NET program sends logs, measurements and traces through
[OpenTelemetry](https://opentelemetry.io/docs/what-is-opentelemetry/) if `OTEL_EXPORTER_OTLP_ENDPOINT` is set. On your
computer Aspire sets it, and its dashboard shows them.
[Observability](/concepts/observability) explains the three kinds.

The dashboard is a tool for development. It keeps what it receives in memory and sends no alerts. In production you would
point the same setting at a system that stores the data and can call you.

The measurements are the general ones: web requests, outgoing requests and the .NET runtime. Nothing measures sales,
messages or logins as such. The two APIs answer `/healthz` with a fixed `Ok`, and the workers can't be asked anything.

## Four questions worth asking

### Did every sale start on time?

This is the most useful question here, because it catches almost every fault on the way: a stopped Promotion worker, a
RabbitMQ that is away, a lost message. The answer is in MongoDB. First, promotions that are due and were not published
within two minutes:

```js
db.Promotions.find({
  PublishedDateUtc: null,
  StartDateUtc: { $lt: new Date(Date.now() - 2 * 60 * 1000) },
  EndDateUtc: { $gt: new Date() },
});
```

The Promotion worker looks every few seconds, so two minutes is generous. One harmless case shows up as well: a promotion
that waits because the product is still on sale from an earlier one.

Then the promotions that count as published but whose product knows nothing about them. That is a lost start message,
or a sale that the Product worker refused, for example because the regular price was lowered in the meantime:

```js
db.Promotions.aggregate([
  { $match: {
      PublishedDateUtc: { $lt: new Date(Date.now() - 2 * 60 * 1000) },
      EndDateUtc: { $gt: new Date() } } },
  { $lookup: {
      from: "Products", localField: "_id", foreignField: "PromotionId", as: "product" } },
  { $match: { product: { $size: 0 } } },
]);
```

### Did every sale end?

A sale that goes on costs the shop money, so this one matters more to Mia. Look for products that are on sale because of
a promotion that is over:

```js
db.Products.aggregate([
  { $match: { PromotionId: { $ne: null } } },
  { $lookup: {
      from: "Promotions", localField: "PromotionId", foreignField: "_id", as: "promotion" } },
  { $match: {
      "promotion.EndDateUtc": { $lt: new Date(Date.now() - 2 * 60 * 1000) } } },
]);
```

These three run in [mongosh](https://www.mongodb.com/docs/mongodb-shell/), in the `ProductDetails` database. They only
read. For a shop of this size, running them once a minute costs next to nothing.

### Are the workers listening?

RabbitMQ knows, and it is the only one that does. While everything runs, there are five queues with one consumer each:

| Queue starts with | How many |
|---|---|
| `productdetails-worker/` | 2 |
| `tagging-worker/` | 2 |
| `productdetails-api/` | 1 |

Because the queues disappear with their program, the alarm sign today is a **missing** queue, not a long one. A worker
that can't create its queues stops at startup, so you notice that one anyway. A worker that has lost its connection and
keeps trying to get it back looks fine from outside, and is found only this way. After the change to
[durable queues](/beyond/durable-messaging) it is the other way round. The queue always exists, and you watch for zero
consumers, waiting messages and anything in a dead-letter queue.

RabbitMQ's [Prometheus plugin](https://www.rabbitmq.com/docs/prometheus) offers these numbers for collection. The path
`/metrics/detailed` gives them for each queue, once you name the groups of numbers you want in the address.

### Is someone guessing the password?

The Product API already measures every request, with its route and its status code, in
[`http.server.request.duration`](https://learn.microsoft.com/aspnet/core/metrics/http). For
`/auth/login`:

- **401** is a wrong password. A few a day are normal, a few hundred are not.
- **429** means that somebody used up the five attempts of a minute. A person rarely does. A script does all the time.
- **503** means that no admin password is set, so nobody can log in.

The log does not record the address of the caller. For that you need the log of the proxy in front.

## Two log lines to look for

| Log message | What it means |
|---|---|
| `Promotion pass failed. The next one starts in 10s.` | One look at the calendar failed. A single one is harmless. One after another means that no sale begins or ends |
| `Error while handling message.` | One message was thrown away, and one sale or one sticker is now wrong |

Both are logged as errors, with the exception. The first comes from the Promotion worker. The second one names no
product. The line "Received ... Message" just before it does.

Watch for restarts as well. The Product API, the Product worker and the Tagging worker stop at startup if RabbitMQ
refuses them a queue. If the platform starts one of them again and again, look for `RESOURCE_LOCKED` in its log. It
means that another copy still holds the queue.

## What deserves an alert

An alert should reach a person only if there is something for that person to do. Everything else belongs on a page that you
look at in the morning.

| Alert | When | First step |
|---|---|---|
| A sale has not ended | Any result for 5 minutes | Repair it as [Lost messages](/operations/lost-messages) shows |
| A sale has not started | Any result for 5 minutes | Is the Promotion worker running, and do its passes succeed? |
| A worker's queue is missing | For 2 minutes | Restart that worker |
| Many failed logins | More than 100 in 10 minutes | Look at the proxy's log, block the address |

The numbers are a starting point, not a measurement. Raise them if they call for nothing.

## A measurement of its own

The queries ask MongoDB from outside. The Promotion worker could also say how late it is, each time it publishes:

```csharp
// Not in the repository.
private static readonly Meter Meter = new("ProductDetails.Promotions");
private static readonly Histogram<double> StartDelay =
    Meter.CreateHistogram<double>("productdetails.promotion.start_delay", unit: "s");

// ... in PublishStartedPromotions, after the message is published:
StartDelay.Record((nowUtc - promotion.StartDateUtc).TotalSeconds);
```

`AddMeter("ProductDetails.Promotions")` in the [service defaults](/services/apphost) would send it along with the rest.

Such a number has a blind spot. A worker that has stopped reports nothing, and nothing looks a lot like "no delays". So
the queries stay the better alarm. The measurement helps with the question that comes after it, "since when?".

## What this project would add first

1. **The two checks for sales,** as a small job that runs every minute and logs an error for each result. It needs no
   new server and finds most faults.
2. **A health check for the workers** that fails when a worker has no connection to RabbitMQ or when several passes in a
   row have failed.
3. **A place to send logs and measurements,** with the four alerts above.

<div class="deeper">

**Go deeper:** [What happens when a part fails](/operations/failures) says what each fault looks like from outside. NCafe's
page on [monitoring](https://fredimachado.github.io/NCafe/beyond/monitoring) covers the general method.

</div>
