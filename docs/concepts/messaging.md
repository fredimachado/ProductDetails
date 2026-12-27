# Messaging with RabbitMQ

::: tip In short
The programs of this project tell each other what happened by sending small messages through RabbitMQ. This page explains
exchanges, queues, routing keys and acknowledgements, and how the project names them. It also explains a detail that is
easy to miss in the code. The queues exist only while a program is listening, so a message that nobody is there to
receive is gone.
:::

## Pigeonholes in the back room

The music shop has a wall of pigeonholes, the small open boxes that offices use for internal mail. Someone at a sorting
desk receives every note. On each note is a keyword, such as "sale begins". Each box has a label that says which
keywords belong in it. The sorter puts a copy of the note into every box whose label matches. People empty their own box
when they have time.

The person who wrote the note does not know who reads it. If three boxes have the label "sale begins", three copies are
made. If no box has it, the note goes into the bin, and nobody tells the writer.

A [message broker](https://en.wikipedia.org/wiki/Message_broker) is a program that does this between programs. This
project uses [RabbitMQ](https://www.rabbitmq.com/), and its parts have these names:

- A **message** is the note: a few fields that say what happened.
- An **exchange** is the sorting desk. It receives messages and stores none.
- A **routing key** is the keyword on a message.
- A **queue** is a box. It holds messages in order until its reader takes them.
- A **binding** is the label on a box: "this queue wants messages with this key".
- A **consumer** is the reader of a queue.

```mermaid
flowchart TB
  P["Promotion worker"] -- "routing key<br/>product_promotion_message" --> X{{"exchange<br/>promotion"}}
  X --> Q1[("queue of the<br/>Product worker")]
  X --> Q2[("queue of the<br/>Tagging worker")]
  Q1 --> C1["Product worker"]
  Q2 --> C2["Tagging worker"]
```

## The three messages

| Message | Exchange | Sent by | Received by |
|---|---|---|---|
| `ProductPromotionMessage` | `promotion` | Promotion worker | Product worker, Tagging worker |
| `ProductPromotionExpiredMessage` | `promotion` | Promotion worker | Product worker, Tagging worker |
| `ProductChangedMessage` | `product` | Product worker, Tagging worker | Product API |

The first says that a sale has begun, the second that it has ended, and the third that something about a product is
different now. Each is a small C# record, sent as [JSON](https://developer.mozilla.org/docs/Glossary/JSON) text.

The two exchanges are [topic exchanges](https://www.rabbitmq.com/tutorials/tutorial-five-dotnet). Their bindings may
contain wildcards, which stand for whole words between dots. `product.#` would match every key whose first word is
`product`. This project does not use that, and its keys have no dots. Each binding names one exact key.

## Names come from the class

Nobody writes a queue name by hand. The code that listens builds all three names from the message class and one setting:

```csharp
var exchange = GeAttribute(type)?.ExchangeName ?? ExchangeNameProvider.Get(_settings.ExchangeName);
var routingKey = JsonNamingPolicy.SnakeCaseLower.ConvertName(type.Name);
var queue = $"{_settings.QueuePrefix}/{exchange}.{routingKey}";
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqConsumerService.cs)

| Name | Made from | Example |
|---|---|---|
| Exchange | The `[Message("promotion")]` label on the class | `promotion` |
| Routing key | The class name in snake case | `product_promotion_message` |
| Queue | The program's `QueuePrefix`, the exchange and the key | `tagging-worker/promotion.product_promotion_message` |

The queue prefix is what gives each program a queue of its own. It is a setting in the program's `appsettings.json`.

There is a trap in the first row. `[Message]` tells a consumer where to listen. The sender does not read it. It sends to
the exchange named in its own setting `RabbitMq:ExchangeName`, whatever the class says. Today the two agree, because the
Promotion worker's setting is `promotion` and that of the other two workers is `product`. If the Promotion worker sent a
`ProductChangedMessage` tomorrow, it would go to `promotion`, where nobody listens for it, and no error would say so.

## Listening

A program says which messages it wants in its `Program.cs`:

```csharp
host.UseMessageSubscriber()
   .Subscribe<ProductPromotionMessage>(async (services, message) =>
   {
       // ...
   })
   .Subscribe<ProductPromotionExpiredMessage>(async (services, message) =>
   {
       // ...
   });
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Tagging.Worker/Program.cs)

When the program starts, the class `RabbitMqConsumerService` sets up each of them in turn. It opens a channel, which is
a light connection inside the real one. It declares the exchange and the queue, which creates them if they are missing.
It binds the queue to the exchange, and starts to consume.

Sender and receiver both declare the exchange, so it does not matter which program starts first. Whether a queue is there
in time is another matter, as you will see below.

### Done, or not done

A consumer has to tell the broker how each message went. The answer "done" is called an **acknowledgement**, or ack.
Until it arrives, RabbitMQ keeps the message on its list as handed out and not finished. The other answer is a negative
acknowledgement, or **nack**. This is the heart of the consumer:

```csharp
try
{
    // ...
    await handler(scope.ServiceProvider, message);

    await channel.BasicAckAsync(args.DeliveryTag, multiple: false);
    // ...
}
catch (Exception ex)
{
    _logger.LogError(ex, "Error while handling message.");

    await channel.BasicNackAsync(args.DeliveryTag, multiple: false, requeue: false);
}
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqConsumerService.cs)

The ack comes after the work, which is the right order. An ack before the work would promise something that may still
fail.

The number of messages that RabbitMQ hands out before it wants an answer is called the
[prefetch](https://www.rabbitmq.com/docs/consumer-prefetch). Here it is 1, so each queue's messages are handled one by
one, in order.

### When a handler fails

`requeue: false` means "don't give it to me again". RabbitMQ then looks for a
[dead-letter exchange](https://www.rabbitmq.com/docs/dlx) on the queue, a place for messages that could not be handled.
If there is one, the message goes there and somebody can look at it later. If there is none,
[RabbitMQ discards it](https://www.rabbitmq.com/docs/confirms#consumer-nacks-requeue). This project sets up none. So a
message has one chance, and after a failure only the log line is left.

The other choice, `requeue: true`, would put it back in the queue at once. If the reason for the failure is permanent,
such as a product that does not exist, the same message would then fail again and again, as fast as the program can go.
A real system sits between the two: a few tries with a pause in between, and then the dead-letter queue.

## How long a queue lives

This is the line that creates every queue in the project:

```csharp
await channel.QueueDeclareAsync(queue, cancellationToken: cancellationToken);
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqConsumerService.cs)

It gives a name and nothing else. The [client library](https://github.com/rabbitmq/rabbitmq-dotnet-client), version
7.2.2, fills in the rest:

| Flag | Value | What it means |
|---|---|---|
| `durable` | `false` | The queue does not survive a restart of RabbitMQ |
| `exclusive` | `true` | Only the connection that declared it may use it, and it is deleted when that connection closes |
| `autoDelete` | `true` | It is deleted when its last consumer stops |

The queue behaves like a box that its owner brings along in the morning and takes home at night, with everything in it.
That has consequences:

- **A worker that stops loses its queue.** The messages that were waiting are deleted with it, and so is the one that it
  was working on.
- **While it is away, its messages go nowhere.** The exchange finds no matching queue and drops the message. The sender
  could ask to be told, with a flag called `mandatory`. This code sets it to `false`.
- **A second copy of the same program cannot listen.** It would declare a queue of the same name, and RabbitMQ refuses,
  because the queue belongs to another connection. The second copy then stops at startup, with RabbitMQ's answer,
  `RESOURCE_LOCKED`, in its log.

The same line creates all five queues, so the last point is true for the Product API and for both workers.

For the Product API the flags are a reasonable choice. Its one message means "tell the browsers to refresh", and an old
one is worth nothing. For the workers the price is higher. The Promotion worker sends the message that starts a sale,
and RabbitMQ confirms that it has it. The confirmation comes even if the Product worker is restarting at that moment and
has no queue. The sale then never reaches the price, and nothing tries again.

It can happen at startup too. All the workers start together. If the Promotion worker makes its first pass before the
other two have declared their queues, the messages of that pass are dropped.

::: details What happens when the connection drops for a moment
The client library reconnects by itself. By default it tries every 5 seconds, and then it declares the queues and
consumers again. The program carries on without a restart. The queue it gets back is a new and empty one, because the old
one was deleted with the old connection.
:::

::: details Why every message needs an answer
RabbitMQ waits for an ack or a nack, and with a prefetch of 1 it hands out nothing more from that queue until it has
one. So the consumer answers in every case, also when a message holds nothing. If the body is the JSON word `null`, the
code treats it as an error, "The message is empty.", and sends a nack. The project's own sender never sends such a body,
but somebody can publish one by hand from the RabbitMQ management page.
:::

## At most once

Put together, each worker handles a message once or not at all, as long as it is sent once. This promise is called
[at-most-once delivery](https://www.rabbitmq.com/docs/reliability). Its unpleasant side is that some work may never be
done, and no error is shown to anyone but the log.

The first part of the way is better protected. The sender waits until RabbitMQ
[confirms](https://www.rabbitmq.com/docs/confirms#publisher-confirms) that it has the message. If that fails, the
Promotion worker sends it again at its next pass. Now and then it sends one twice, when it could not write down that the
first one was out. That is the opposite promise, **at least once**, and it is why the workers have to cope with a
repeat. [Duplicates and conflicts](/beyond/duplicates-and-conflicts) shows how they do.

Most systems that change data want at least once all the way. Then nothing is lost. That also takes durable queues,
messages marked as persistent, and a dead-letter queue. [Messages that survive](/beyond/durable-messaging) makes those
changes one by one.

For a demo shop on your own machine, the simple version has a real advantage. Every start begins with empty queues, and
nothing from yesterday's experiment gets in the way.

<div class="deeper">

**Go deeper:** [The messaging code](/services/messaging-library) goes through every class.
[Lost messages](/operations/lost-messages) shows how to notice a loss and repair it by hand,
[Messages](/reference/messages) lists every field, and [One event, several consumers](/concepts/fan-out) looks at the two
readers of one message.

</div>

## Learn more

- RabbitMQ, [Queues](https://www.rabbitmq.com/docs/queues), on durable, exclusive and auto-delete queues
- RabbitMQ, [Consumer acknowledgements and publisher confirms](https://www.rabbitmq.com/docs/confirms)
- RabbitMQ, [Tutorials for .NET](https://www.rabbitmq.com/tutorials/tutorial-one-dotnet)
- Gregor Hohpe and Bobby Woolf,
  [Publish-subscribe channel](https://www.enterpriseintegrationpatterns.com/patterns/messaging/PublishSubscribeChannel.html)
