# The messaging code

::: tip In short
Four of the programs send or receive messages, and they all use the same few small files in
`ProductDetails.Infrastructure/Messaging`. This page reads those files in order: how a message is published, how a
program says what it wants to hear, and what happens to each message that arrives. It also shows what the code leaves
out, because it is short enough to see that clearly.
:::

## The notice board in the back room

In the music shop, the person who runs promotions does not walk to every colleague. They pin a note on the board under a
heading, such as "promotion started". Each colleague has a tray, and a helper copies every note with a heading that
colleague cares about into that tray. The colleague takes one note at a time, does the work, and throws the note away.

[RabbitMQ](https://www.rabbitmq.com/tutorials/amqp-concepts) is the board and the helper:

- The **exchange** is the board, the named place where messages are sent.
- The **routing key** is the heading on the note.
- A **queue** is a tray that keeps messages until someone takes them.
- A **binding** is the instruction "copy notes with this heading into that tray".
- An **ack**, short for acknowledgement, is telling RabbitMQ that a message is done and can go.

[Messaging with RabbitMQ](/concepts/messaging) explains the idea at length. This page is about the code.

## The files

| File | What it does |
|---|---|
| [`RabbitMqPublisher`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqPublisher.cs) | Sends a message |
| [`RabbitMqMessageSubscriber`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqMessageSubscriber.cs) | Remembers which message types a program wants, and the code to run for each. Its interface is `IMessageSubscriber`. |
| [`RabbitMqConsumerService`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqConsumerService.cs) | Creates the queues and runs that code when a message arrives |
| [`RabbitMqExchangeInitializer`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqExchangeInitializer.cs) | Creates the program's own exchange when it starts |
| [`RabbitMqHelper`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqHelper.cs) | The exchange's settings and the trace tags, shared by the others |
| [`ExchangeNameProvider`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/ExchangeNameProvider.cs) | The exchange name from the settings, or the program's name when there is none |
| [`RabbitMqSettings`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqSettings.cs) | The two settings, `ExchangeName` and `QueuePrefix` |

The code that sends messages never mentions RabbitMQ. It asks for an `IBusPublisher`, an interface in
[`ProductDetails.Domain`](https://github.com/fredimachado/ProductDetails/tree/main/src/ProductDetails.Domain/Messaging).
See [Domain and infrastructure](/concepts/layers) for why the interface and the class live apart.

## One connection per program

Each program that uses messages calls `builder.AddRabbitMQClient("rabbitmq")`. It comes from
[Aspire's RabbitMQ package](https://aspire.dev/integrations/messaging/rabbitmq/). It reads the
connection string named `rabbitmq` and shares one connection inside the program. If RabbitMQ does not answer, it tries
again up to five times, waiting longer each time, and then the program fails to start.

Inside a connection, the code opens **channels**, which are cheap, separate conversations over the same connection.

## Publishing a message

This is the whole path of a message on its way out:

```csharp
public async Task Publish<T>(T message) where T : class, IBusMessage
{
    var routingKey = JsonNamingPolicy.SnakeCaseLower.ConvertName(typeof(T).Name);
    var exchange = ExchangeNameProvider.Get(_settings.ExchangeName);

    // ...
    await using var channel = await _connection.CreateChannelAsync(
        new CreateChannelOptions(
            publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true));

    // ...

    var body = JsonSerializer.SerializeToUtf8Bytes(message);

    // ...

    await channel.BasicPublishAsync(exchange,
                                    routingKey,
                                    mandatory: false,
                                    basicProperties,
                                    body);
    // ...
}
```

1. **The routing key is the class name in snake case.** `ProductChangedMessage` becomes `product_changed_message`.
   Nobody writes routing keys by hand, so the two sides cannot disagree about spelling. Renaming the class changes the
   key.
2. **The exchange comes from the program's settings.** The Promotion worker has `promotion`. The Product worker and the
   Tagging worker have `product`.
3. **A new channel is opened for every message** and closed afterwards. That costs a round trip to RabbitMQ each time.
   With a handful of messages a minute nobody notices. The two options are explained below.
4. **The body is JSON**, with property names exactly as in C#: `Stockcode`, not `stockcode`.
5. **The properties** carry a random message id, a random correlation id and the time. The correlation id is meant to
   tie related messages together. Here every message gets a new one, so it ties nothing.

The two options ask for [publisher confirms](https://www.rabbitmq.com/docs/confirms), the receipt with which RabbitMQ
says that it has the message. With them, `BasicPublishAsync` returns only when the receipt has arrived, and throws an
error if RabbitMQ refuses the message. So when `Publish` returns, the message is at RabbitMQ. When it throws, the caller
knows that it has to try again, and the [Promotion worker](/services/promotion-worker#publish-first-then-mark) does.

The receipt does not say that anybody will read the message. With `mandatory: false`, RabbitMQ silently drops a message
that no queue wants, and confirms it all the same.

## Saying what you want to hear

A program registers its handlers in `Program.cs`, before it starts. This is the Product worker:

```csharp
host.UseMessageSubscriber()
   .Subscribe<ProductPromotionMessage>(async (services, message) =>
   {
       var mediator = services.GetRequiredService<IMediator>();
       await mediator.Send(new AddPromotionPriceCommand(
           message.PromotionId,
           message.Stockcode,
           message.Price,
           message.PromotionalPrice));
       await services.GetRequiredService<IBusPublisher>().Publish(new ProductChangedMessage(message.Stockcode));
   })
```

Source: [`Program.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Worker/Program.cs) of the Product worker

`Subscribe` only writes the message type and the function into a dictionary. Nothing talks to RabbitMQ yet. A type can
have one handler: a second `Subscribe` for the same message is ignored without a warning, because the code uses
`TryAdd` and does not look at the result.

There is a shorter form, `SubscribeAndSend`, for a handler that only sends one command. No program uses it today,
because every handler also has something to announce afterwards.

## Creating the queue

When the program starts, `RabbitMqConsumerService` goes through the dictionary and sets up each message type:

```csharp
var exchange = GeAttribute(type)?.ExchangeName ?? ExchangeNameProvider.Get(_settings.ExchangeName);
var routingKey = JsonNamingPolicy.SnakeCaseLower.ConvertName(type.Name);
var queue = $"{_settings.QueuePrefix}/{exchange}.{routingKey}";
```

The names come from three places. The exchange is on the message class, as in `[Message("promotion")]`. The routing key
is the class name again. The queue prefix is a setting, different for each program, so the Product worker listens on
`productdetails-worker/promotion.product_promotion_message` and the Tagging worker has its own queue for the same
message. Then the code creates everything it needs:

```csharp
await RabbitMqHelper.DeclareExchangeAsync(channel, exchange, cancellationToken);
await channel.QueueDeclareAsync(queue, cancellationToken: cancellationToken);

await channel.QueueBindAsync(queue, exchange, routingKey, cancellationToken: cancellationToken);
await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancellationToken: cancellationToken);
```

- **Both sides declare the exchange.** Declaring means "create it unless it exists". A consumer can start before the
  publisher and still find something to bind to. That only works while both sides use the same settings, so
  `RabbitMqHelper` holds them once: a [topic](https://www.rabbitmq.com/tutorials/tutorial-five-dotnet) exchange that is
  durable, which means it survives a restart of RabbitMQ.
- **The queue is declared with only a name.** Every other choice is left to the library, and this is where the project's
  biggest trade-off hides.
- **A prefetch of 1** means RabbitMQ hands over one message and waits for its ack before it sends the next one.

These are the defaults that `QueueDeclareAsync` in RabbitMQ.Client 7.2.2 fills in:

| Setting | Default | What it means here |
|---|---|---|
| `durable` | `false` | The queue does not survive a restart of RabbitMQ |
| `exclusive` | `true` | Only the connection that created it may use it, and it goes away with that connection |
| `autoDelete` | `true` | It is also deleted when its last consumer leaves |
| `arguments` | none | No dead-letter queue, no time limit, no maximum length |

So a tray exists only while its owner is at work. When the Tagging worker stops, its queues disappear, and a message
sent in the meantime is not kept for it. A second copy of the same worker cannot join in either: RabbitMQ refuses to let
another connection use an exclusive queue.

<div class="deeper">

**Go deeper:** [Lost messages](/operations/lost-messages) shows how to notice and repair the damage, and
[Messages that survive](/beyond/durable-messaging) shows the settings that would prevent it.

</div>

::: details What happens when setting up a queue fails
`StartAsync` lets the error through, so the program stops at startup with the reason in its log. A program that went on
without its messages would look healthy and do nothing, which is harder to notice than one that is gone.

This is how a second copy of a worker ends. Its log names `RESOURCE_LOCKED`, which is RabbitMQ's answer when a queue
belongs to another connection.
:::

## When a message arrives

```mermaid
flowchart TB
  A["A message arrives"] --> B["Create a scope, start a trace activity"]
  B --> C{"Read the JSON"}
  C -- "an object" --> D["Run the handler"]
  C -- "null or not valid" --> G
  D -- "finished" --> F["Ack: RabbitMQ deletes it"]
  D -- "threw an error" --> G["Log it, nack: RabbitMQ drops it"]
```

The code for those boxes is one `try` block:

```csharp
try
{
    // ...
    var message = JsonSerializer.Deserialize(args.Body.Span, type)
        ?? throw new JsonException("The message is empty.");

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

- **Each message gets its own scope**, a fresh set of services that is thrown away afterwards, much like a web request
  has.
- **The ack comes last.** If the worker dies in the middle of a handler, RabbitMQ has not heard that the message is
  done. With a lasting queue it would deliver the message again. Here the queue disappears with the connection, so the
  message is gone.
- **An error means one chance only.** A **nack** is the opposite of an ack. With `requeue: false`, RabbitMQ does not
  offer the message again. A queue can name another place for refused messages, a
  [dead-letter exchange](https://www.rabbitmq.com/docs/dlx). These queues do not, so the message is dropped, and the
  log entry is all that remains. If MongoDB stays unreachable for longer than its driver waits, 30 seconds by default,
  that price change is lost.

The code reads the message id, the correlation id and the time, and then does nothing with them. In particular, it does
not notice when the same message comes twice. The handlers have to cope with that. See
[Duplicates and conflicts](/beyond/duplicates-and-conflicts).

::: details Why an empty message is an error
The body of a message can be the JSON word `null`. That is valid JSON, so reading it does not fail, but there is nothing
to handle. The code turns it into an error, "The message is empty.", and the message goes the way of every other
failure: logged, nacked, dropped.

The answer matters. With a prefetch of 1, RabbitMQ sends a consumer nothing more until it has answered the current
message. One message without an ack or a nack would stop the whole queue. No code in the project sends an empty message,
but anyone can from RabbitMQ's management page.
:::

## Following a message in the traces

A **trace** is the record of one piece of work as it passes through several programs. RabbitMQ.Client writes the current
trace's id into the headers of each message and picks it up on the other side, and `AddRabbitMQClient` turns those
activities on. The consumer adds one of its own, named after the routing key, for example
`product_promotion_message receive`, with the message and its destination as tags. That is how publishing and handling
show up as one trace in the Aspire dashboard. [Observability](/concepts/observability) covers traces.

::: details After RabbitMQ restarts
RabbitMQ.Client reconnects by itself, trying every five seconds, and then declares the exchanges, queues, bindings and
consumers again. Both are on by default. The queues come back empty, because the old ones were not durable.

Messages published while the connection is down fail with an error in the publisher, so the Promotion worker sends them
at a later pass. One gap remains. If the publisher is back before a receiver has its queue again, RabbitMQ confirms the
message and drops it.
:::

## Two sides, two ways to find the exchange

The consumer takes the exchange name from the `[Message]` attribute on the class. The publisher ignores the attribute
and uses its own program's `ExchangeName` setting. They meet only because the settings are right: the Promotion worker
publishes the two messages marked `promotion` and its setting says `promotion`.

If the Product worker one day published a promotion message, it would go to the exchange `product`, where nobody is
bound to that key, and RabbitMQ would drop it without a word. Reading the attribute in the publisher too would close the
gap. Until then, check both places when you [add a message](/contributing/add-a-message).

<div class="deeper">

**Go deeper:** [Messages](/reference/messages) lists every message with its exchange, routing key, queues and a JSON
example.

</div>