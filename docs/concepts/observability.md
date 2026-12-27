# Observability

::: tip In short
A sale that does not appear may have stopped in any of five programs. Logs, metrics and traces help you find out where
without guessing. This page explains the three, shows how every program here collects them with one line of code, and
follows a trace through RabbitMQ. It also says where the trace breaks off, and which failures it does not show.
:::

## Finding the lost label

"The cable should be on sale, and the price is still the old one." In the music shop you would ask around. Did somebody
write it in the notebook? Did anyone call it out? Who was supposed to swap the label?

It goes faster if people leave notes behind. There are three useful kinds:

- **A diary.** "14:03, swapped the label on MG-001." It tells you what happened, in words.
- **A tally sheet.** How many labels were swapped today, how long it took on average. It tells you if today is normal.
- **A slip that travels with the task.** Everybody who works on it writes down when they began and finished. It tells you
  where one particular task got stuck.

In software these are **logs**, **metrics** and **traces**. Being able to answer questions about a running system from
the outside, including questions you did not think of before, is called **observability**.

## One line in every program

Each program calls `AddServiceDefaults()` as its first step. The method is in a small shared project and sets up all
three with [OpenTelemetry](https://opentelemetry.io/docs/what-is-opentelemetry/), an open standard that many tools
understand. This is the part for metrics and traces:

```csharp
builder.Services.AddOpenTelemetry()
    .WithMetrics(metrics =>
    {
        metrics.AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddRuntimeInstrumentation();
    })
    .WithTracing(tracing =>
    {
        tracing.AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddHotChocolateInstrumentation()
            .AddSource("ProductDetails.Messaging.Consumer");
    });
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.ServiceDefaults/Extensions.cs)

Nearly all of it is ready-made. ASP.NET Core reports web requests, HotChocolate reports GraphQL queries, and the .NET
runtime reports memory and threads. Two more sources are added elsewhere, for MongoDB commands and for RabbitMQ. The name
in the last line is the project's own.

Where does it all go? A program sends its data to the address in the environment variable
`OTEL_EXPORTER_OTLP_ENDPOINT`. Aspire sets that variable to its [dashboard](https://aspire.dev/dashboard/overview/). If you
start a program without Aspire and set nothing, it sends nothing, and you have only the log lines in the console. In
production, the same variable points to whatever tool you use there. The code stays the same.

## Logs with fields

A log line in this project is written like this:

```csharp
_logger.LogInformation("Subscribed to {MessageType} with routing key {RoutingKey} on exchange {Exchange}.",
    type.Name, routingKey, exchange);
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqConsumerService.cs)

The names in braces are not decoration. The logger keeps each value as a field beside the text. In the dashboard you can
then ask for all lines whose `Exchange` is `promotion`, instead of searching in sentences. If you built the text yourself
with `$"..."`, the fields would be lost.

A good question for each log line is who will read it, and when. This project writes one before and one after every
[command](/concepts/commands), and one for each message sent or received, with its content. That is a lot, and in a demo
it is welcome. With real customers, think twice before writing whole messages to a log. They may hold personal details,
and logs are kept for long and read by many.

## Following one sale through RabbitMQ

A **trace** is the slip that travels along. It has an id, and it consists of **spans**, each with a name, a start and
an end. Between two programs, the id has to travel with the request. For HTTP there is a
[standard header](https://www.w3.org/TR/trace-context/) called `traceparent`, and .NET adds it by itself.

What about messages? The project's own code does not put a trace id into them. The RabbitMQ client library does, since
its version 7. It writes `traceparent` into the headers of each message when it sends, and reads it when it delivers.
Nothing would come of it if nobody collected the library's spans. Aspire's RabbitMQ package takes care of that.

So one trace covers everything that follows from one message:

```mermaid
flowchart TB
  P["Promotion worker<br/>publish product_promotion_message"] --> D1["Product worker<br/>deliver"]
  P --> D2["Tagging worker<br/>deliver"]
  D1 --> R1["product_promotion_message receive"]
  D2 --> R2["product_promotion_message receive"]
  R1 --> M1["MongoDB commands"]
  R1 --> C1["publish product_changed_message"]
  R2 --> M2["MongoDB commands"]
  R2 --> C2["publish product_changed_message"]
  C1 --> A["Product API<br/>deliver, receive"]
  C2 --> A
```

The Aspire dashboard shortens these names. The row of a "publish" or a "deliver" reads `MSG rabbitmq promotion`, with
the name of the exchange at the end, and the row of the "receive" inside it reads only `MSG rabbitmq`. Click a row to
see the full name of the span.

Why are there two, one inside the other? The library creates the first. The second is the project's own span, from the
source `ProductDetails.Messaging.Consumer`. It was there to make consumers visible, and with version 7 of the library it
adds little.

## Where the trace breaks off

A trace is only as long as the chain that passes the id on. In this project there are two gaps.

**Between the admin and the sale.** The admin's request is one trace. It ends when the promotion is in MongoDB. Seconds
or days later the Promotion worker finds it, and nothing in the stored promotion says which request created it. The
worker's message starts a new trace. This is right in a way, because a sale planned a week ahead is hardly one
operation. The logs don't connect the two either. The worker's lines show the promotion's id, but those of the admin's
request only name the command, `CreatePromotionCommand`. One more log line when a promotion is saved, with its id and
product code, would close the gap.

**Between the Product API and the browser.** The browser takes no part in tracing here. The
[signal](/concepts/real-time) and the request that follows it are not connected with the message that caused them.

::: details A correlation id that correlates nothing
Each message also has a `CorrelationId`. The usual idea is that all messages belonging to one task carry the same value.
The publisher makes a new random one for every message, and the consumer reads it and does not use it. Before trace ids
were common, this was how people connected log lines. Here the trace id does the job.
:::

## What a trace does not tell you

A message that failed looks healthy in the trace. The consumer catches the exception, writes "Error while handling
message." to the log and rejects the message. It does not mark its span as failed. When a rule of the shop refuses the
message, nothing in the list of traces turns red. Only a MongoDB command that fails marks its own span. So look for
errors in the logs. The log line has the trace id with it, so you can go from there to the trace. Marking the span takes
one line in the `catch` block:

```csharp
// Sketch, not in the repository.
activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
```

A lost message leaves even less behind. If no queue was there to receive it, the trace has a "publish" and nothing
after it. No error was raised anywhere. You only find it if you know that a "deliver" should follow. For such cases a
number is the better tool. For example, count the promotions that have begun and whose product has no sale price. The
project has no metric of its own yet. [What to watch in production](/beyond/monitoring) suggests some.

::: details Details of one span get overwritten
The publisher writes some tags on whatever span is active, such as the exchange and the routing key. Inside a handler,
the active span is the consumer's "receive". The Product worker receives a `ProductPromotionMessage` and then publishes a
`ProductChangedMessage`, so its "receive" span ends up with the tags of the second message. The name of the span is still
right. Trust the name.
:::

## Is it alive?

A **health check** is a short question to a program: "are you all right?" Tools that run programs ask it every few
seconds and restart those that don't answer. Both APIs have two addresses for it, in the Development environment:

| Address | Says yes when |
|---|---|
| `/alive` | The program can answer at all |
| `/health` | The above, and in the Product API also the connection to RabbitMQ is fine |

A third address, `/healthz`, exists in every environment. It checks nothing and answers "Ok" as long as the program
runs.

None of them asks MongoDB, so an API whose database is gone still reports that it is healthy. The three workers have no
addresses, since they are not web servers. The only sign of life is that the process runs. That tells you a little. A
worker that cannot subscribe to its queues ends at startup, so a running one is listening. It does not tell you that the
work succeeds. When a pass of the [Promotion worker](/concepts/scheduled-work) fails, or a handler in one of the other
two, the program writes an error to the log and goes on. For the workers, watch the errors as well as the process.

Keeping the two questions apart is useful in general. "Can it answer?" decides whether to restart a program. "Can it do
its work?" decides whether to send it visitors. Restarting an API because its database is down helps nobody.

<div class="deeper">

**Go deeper:** [Look inside](/run/look-inside) shows where to find logs and traces in the Aspire dashboard.
[AppHost and service defaults](/services/apphost) goes through the shared project, and
[Troubleshooting](/operations/troubleshooting) goes from a symptom to the right log line.

</div>

## Learn more

- OpenTelemetry, [Observability primer](https://opentelemetry.io/docs/concepts/observability-primer/)
- OpenTelemetry, [Context propagation](https://opentelemetry.io/docs/concepts/context-propagation/)
- Microsoft, [.NET observability with OpenTelemetry](https://learn.microsoft.com/dotnet/core/diagnostics/observability-with-otel)
- Microsoft, [Health checks in ASP.NET Core](https://learn.microsoft.com/aspnet/core/host-and-deploy/health-checks)
