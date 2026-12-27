# Messages that survive

::: tip In short
Today a message in this project lives only as long as the program that is listening for it. If the Product worker is
stopped when a sale begins, the message is gone and nobody sends it again. RabbitMQ can keep messages, offer them again
after an error and set the hopeless ones aside. It can also tell the sender that they arrived, which this project uses
already. This page shows what each of those needs here, and the new problems that come with them.
:::

## A note for someone at lunch

Mia calls into the stockroom: "Strings are on sale, nine dollars!" If the person with the price gun is there, the label
changes. If that person is at lunch, the words are gone. Mia has already written "announced" in the calendar, so nobody
calls again.

A written note on a hook would still be there after lunch. It takes a little more work: a hook that stays on the wall,
ink that does not fade, and a rule for notes that nobody can carry out. Messaging has the same three parts.

## What happens to a message today

A consumer asks RabbitMQ for its queue with a name and nothing else:

```csharp
await RabbitMqHelper.DeclareExchangeAsync(channel, exchange, cancellationToken);
await channel.QueueDeclareAsync(queue, cancellationToken: cancellationToken);

await channel.QueueBindAsync(queue, exchange, routingKey, cancellationToken: cancellationToken);
```

Source: [`RabbitMqConsumerService.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqConsumerService.cs)

The rest comes from the defaults of [RabbitMQ.Client](https://www.rabbitmq.com/client-libraries/dotnet), the .NET library:

| Setting | Default | What it means here |
|---|---|---|
| `durable` | `false` | The queue is not kept when RabbitMQ restarts |
| `exclusive` | `true` | Only this connection may use the queue, and it is deleted when the connection closes |
| `autoDelete` | `true` | The queue is deleted when its last consumer leaves |

So a message can be lost in several ways:

1. **The worker is stopped.** Its queue does not exist. The exchange has nowhere to put the copy and drops it. The
   publisher passes `mandatory: false`, so RabbitMQ does not mention it.
2. **The connection breaks.** The client reconnects by itself after about 5 seconds and creates the queue again, empty.
   Whatever was in it, or arrived in between, is gone.
3. **RabbitMQ restarts.** The queues go, and so do the messages. The publisher does not mark them as persistent.
4. **The handler fails.** One exception is enough. The consumer answers with `BasicNackAsync` and `requeue: false`. No
   place is set for rejected messages, so RabbitMQ deletes it.
The way to RabbitMQ is not on this list. The publisher waits for a receipt, and the Promotion worker sends a message
again if there was none. [Knowing that it arrived](#knowing-that-it-arrived) shows how.

For a demo this is easy to live with. Everything starts together, and the
[seed script](/run/seed-data) puts the shop back in order. [Lost messages](/operations/lost-messages) explains how to
notice one and repair it by hand.

## A queue that stays

A **durable** queue is still there after RabbitMQ restarts. It must also stop being exclusive and auto-deleted, or it
leaves together with the worker. This is the hook on the wall:

```csharp
// Not in the repository.
await channel.QueueDeclareAsync(
    queue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: new Dictionary<string, object?>
    {
        ["x-queue-type"] = "quorum",
        ["x-delivery-limit"] = 5,
        ["x-dead-letter-exchange"] = "dead-letters",
    },
    cancellationToken: cancellationToken);
```

A [quorum queue](https://www.rabbitmq.com/docs/quorum-queues) is RabbitMQ's durable queue with copies on several
servers. On one server it works too, with a single copy. The project gains something else from it: it counts the failed
deliveries of each message. The last two arguments are explained [below](#try-again-then-set-aside).

RabbitMQ refuses to declare an existing queue with different settings. That is no obstacle here. Today's queues vanish
when the workers stop, so the new version finds an empty wall.

## Not every queue should stay

The Product API also has a queue, for `ProductChangedMessage`. That message only means "ask for the product list again".
When the API is down, no browser is connected to it. When a browser reconnects, the storefront refetches the list by
itself. A pile of old "something changed" notes would help nobody.

So the temporary queue is right for the API and wrong for the two workers. The choice belongs in the settings of each
program, next to `queuePrefix`, not in one line for everyone.

## A message that stays

A durable queue does not make its messages durable. In a classic queue, a message that is not marked **persistent** is
dropped when RabbitMQ restarts. The publisher creates the properties, so the change is one line there:

```csharp
// Not in the repository: the last line.
var basicProperties = new BasicProperties
{
    MessageId = Guid.NewGuid().ToString("N"),
    CorrelationId = Guid.NewGuid().ToString("N"),
    Timestamp = new AmqpTimestamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds()),
    Persistent = true,
};
```

A quorum queue keeps every message on disk, marked or not. Setting `Persistent` still says what you mean, and it stays
true if someone changes the queue type.

## Knowing that it arrived

[Publisher confirms](https://www.rabbitmq.com/docs/confirms#publisher-confirms) are RabbitMQ's receipt. With them on,
`BasicPublishAsync` waits for the answer and throws a `PublishException` when RabbitMQ refuses the message. The
project's publisher turns them on:

```csharp
await using var channel = await _connection.CreateChannelAsync(
    new CreateChannelOptions(
        publisherConfirmationsEnabled: true,
        publisherConfirmationTrackingEnabled: true));
```

Source: [`RabbitMqPublisher.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqPublisher.cs)

What the receipt promises depends on the queue. For a persistent message in a durable queue, it comes after the message
is safe on disk. In a quorum queue it comes after most of the copies have it. Today's queues are neither, so it says
only that RabbitMQ has taken the message.

::: details A receipt does not mean that every worker got a copy
If no queue is bound for the message, RabbitMQ still confirms it. With `mandatory: true` it sends the message back, and
the client throws a `PublishReturnException`. That helps only when there is no queue at all. A start message goes to two
queues. If one of them exists and the other does not, RabbitMQ is satisfied.

Durable queues solve this from the other side: after the first start, both queues exist whether or not the workers run.
On a brand new broker, start the workers before anything publishes.
:::

A receipt is only useful if the sender does something without it. The Promotion worker does. It marks a promotion as
published only after the receipt, so a promotion without one is published again at the next pass.
[The outbox](/beyond/outbox) explains that order.

## Try again, then set aside

Some failures pass. MongoDB restarts, and a minute later the same message would work. Others never will: a promotion for
a product that does not exist fails today and tomorrow. The first kind deserves a **retry**. The second belongs in a
**dead-letter queue**, a separate queue where failed messages wait for a person.

The consumer can tell them apart, because the project's own rules throw their own type:

```csharp
// Not in the repository.
catch (Exception ex)
{
    _logger.LogError(ex, "Error while handling message.");

    var worthRetrying = ex is not (DomainException or JsonException);
    await channel.BasicRejectAsync(args.DeliveryTag, requeue: worthRetrying);
}
```

With `requeue: true` the message goes back to the queue, and a quorum queue counts the failed attempt. After more attempts
than `x-delivery-limit` allows (20 if you don't set it), the queue stops offering it. With `requeue: false` it stops at
once. Either way the message moves to the exchange named in `x-dead-letter-exchange`.

The sketch calls `BasicRejectAsync` where today's code calls `BasicNackAsync`. Since RabbitMQ 4.3, a message that goes
back with a nack [is not counted](https://www.rabbitmq.com/docs/quorum-queues#when-is-delivery-count-incremented). The
limit would never apply, and the message would come back forever. The AppHost starts RabbitMQ 4.4.

```mermaid
flowchart TB
  A["Message delivered"] --> B{"Handler succeeded?"}
  B -- "yes" --> C["Ack: removed from the queue"]
  B -- "no" --> D{"Could it work later?"}
  D -- "yes, under the limit" --> A
  D -- "yes, over the limit" --> E["Dead-letter exchange"]
  D -- "no" --> E
  E --> F["Dead-letter queue, a person looks"]
```

Three details are easy to miss:

- That exchange must exist and have a queue bound to it. If it doesn't, RabbitMQ drops the message silently, and nothing
  has improved.
- Going straight back to the queue means trying again at once. Five attempts can be over before MongoDB is back. RabbitMQ
  4.3 added a [delay between attempts](https://www.rabbitmq.com/docs/quorum-queues#delayed-retry) for quorum queues. NCafe, another
  project by the same author, waits inside the consumer instead: it tries
  [up to four times](https://fredimachado.github.io/NCafe/concepts/messaging#when-a-handler-fails), with a short pause
  before each new attempt.
- A dead-letter queue that nobody reads is a slower way to lose messages. It needs an
  [alert](/beyond/monitoring) and a way to
  [send messages back](https://fredimachado.github.io/NCafe/operations/dead-letters#move-messages-back).

## What gets harder

Once messages survive, two things need more care than they do now.

**Messages arrive twice, and late.** Today a repeat comes only from the Promotion worker, and never after the
promotion's end. With queues that stay, RabbitMQ repeats messages too. If a worker saves the new price and crashes
before it answers, the message is delivered again, perhaps hours later. Every handler must then accept a repeat that
comes at any time. [Duplicates and conflicts](/beyond/duplicates-and-conflicts) goes through them.

**A sale can end before it begins.** Each message type has its own queue. Say the Product worker is down from 9:00 to
11:00, and a promotion runs from 9:30 to 10:30. At 11:00 the worker finds one message in each of two queues, and nothing
decides which is handled first:

1. The "expired" message wins. The strings are not on sale, so `DisablePromotionalPrice` throws
   `InvalidWasPriceException`.
2. The "start" message comes next. It works, and the strings now cost $9.00.
3. Nothing ends that sale. The Promotion worker has already noted that the expiry was published. **Stop** in the Admin
   area answers OK and changes nothing, because it only moves an end that is still in the future.

With today's queues both messages would be lost, and the price would stay right by accident. Durable queues alone would
make this case worse. Two cures work well together. The start message already carries `EndDate`, which the Product worker
ignores today, so it could refuse a sale that is over. And one queue per worker, bound to both routing keys, keeps the
two messages in order as long as neither has to be retried.

## What this project would add first

The order matters, because each step makes the next one safe:

1. **Handlers that accept a late message.** Check `EndDate` in both start handlers, and let the Product worker do
   nothing if the promotion is already applied.
2. **Durable quorum queues for the two workers,** and persistent messages. The Product API keeps its temporary queue.
3. **A dead-letter exchange with one queue per worker,** and the choice between trying again and setting aside.

The receipts for the sender are in place already, and so is the order that makes use of them.

<div class="deeper">

**Go deeper:** [The outbox](/beyond/outbox) is about the way before the message reaches RabbitMQ. To see most of this
running, read how NCafe uses [quorum queues](https://fredimachado.github.io/NCafe/concepts/messaging#quorum-queues) and
[dead-letter queues](https://fredimachado.github.io/NCafe/concepts/messaging#dead-letter-queues).

</div>
