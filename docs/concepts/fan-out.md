# One event, several consumers

::: tip In short
When a sale begins, two things must happen: the price changes and a Save tag appears. Two separate programs do that, and
one message starts both. This page explains how one event reaches several consumers, what each of them gains and loses by
working alone, and how you would add a third without touching the first two.
:::

## One shout, two helpers

It is Friday morning in the music shop. Someone reads the notebook and shouts: "The sale on the drumsticks starts now!"
One helper walks to the shelf and changes the price label. Another takes a "Save $3.00" sticker and puts it up. Neither
waits for the other. The person who shouted does not know who listened.

The other way to do it is a list of names. "Tell Anna to change the price, then tell Ben to add the sticker." It works,
and the person with the list now has to know everyone's job. When a third helper joins to update the website banner,
somebody has to change the list.

The shout is an **event**, a fact about something that happened. The helpers are **consumers**. Sending one event to
several independent consumers is called **fan-out**, or
[publish and subscribe](https://en.wikipedia.org/wiki/Publish%E2%80%93subscribe_pattern).

## Two programs, one message

The Promotion worker sends a `ProductPromotionMessage`. The Product worker and the Tagging worker have both subscribed
to it, with the same code but a different job inside:

```csharp
.Subscribe<ProductPromotionMessage>(async (services, message) =>
{
    var mediator = services.GetRequiredService<IMediator>();
    await mediator.Send(new AddPromotionTagsCommand(
        message.PromotionId,
        message.Stockcode,
        message.Price,
        message.PromotionalPrice,
        message.EndDate));
    // ...
})
```

[Source, Tagging worker](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Tagging.Worker/Program.cs)
and [the same place in the Product worker](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Worker/Program.cs)

The line left out at the end sends a `ProductChangedMessage`, which says that the product is different now.

What makes it a fan-out is that each program has a [queue](/concepts/messaging) of its own. RabbitMQ puts a copy of the
message in every queue that asked for it. The queue names begin with the program's `QueuePrefix` setting,
`productdetails-worker` for one and `tagging-worker` for the other. That one word per program is what keeps them apart.

```mermaid
flowchart TB
  S["Promotion worker"] -- "a sale has begun" --> X{{"exchange promotion"}}
  X -- "copy" --> A["Product worker<br/>sets the sale price"]
  X -- "copy" --> B["Tagging worker<br/>adds Save, Flash Deal"]
  A -- "product changed" --> Y{{"exchange product"}}
  B -- "product changed" --> Y
  Y --> Api["Product API<br/>signals the browsers"]
```

The lower half of the picture is the opposite of a fan-out. Two senders use the same kind of message, and one consumer
reads it. The Product API does not know which of the two wrote it, and has no reason to care.

## Sharing work is something else

Two consumers can also share one queue. Then each message goes to only one of them. That pattern is called
[competing consumers](https://www.enterpriseintegrationpatterns.com/patterns/messaging/CompetingConsumers.html), and it
is easy to mix up with fan-out:

| | Fan-out | Competing consumers |
|---|---|---|
| Queues | One for each consumer | One, shared |
| Who gets a message | Every consumer | One of them |
| Used for | Different jobs for the same event | More hands for the same job |
| Here | Product worker and Tagging worker | Not possible yet |

A real system often uses both. Each job has its own queue, and several copies of the same program share it. In this
project a second copy of a worker cannot join. Each queue belongs to one connection only, so the copy stops at startup.
[Messaging with RabbitMQ](/concepts/messaging) explains the flags behind that, and
[More than one instance](/beyond/scaling) changes them.

## What each worker gains by working alone

Each worker has its own copy of the message, its own place in line and its own acknowledgement. If the Tagging worker is
slow, the price still changes on time. If it is stopped, the price changes and no tag appears. Its code can be read,
tested and changed without the other's.

The independence has a price:

- **They finish at different times.** For a moment the sale price is there and the tag is not, or the other way round.
  [Eventual consistency](/concepts/consistency) follows what a visitor sees.
- **One can fail and the other succeed.** Nothing undoes the first one's work. If the Product worker refuses a sale, the
  Tagging worker does not hear about it.
- **Nobody knows when "all" is done.** The sender cannot tell, because it does not know how many consumers there are. If
  you ever need that answer, somebody has to collect it.

When two steps must always succeed together, don't split them. Put them into one consumer and one database transaction.

## What goes into a shared event

One message serves both consumers, so it carries what either might need.
[`ProductPromotionMessage`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Messages/ProductPromotionMessage.cs)
has five fields: the promotion's id, the product code, the regular price, the sale price and the end date.

Only the Tagging worker looks at the end date, to decide whether this is a Flash Deal. It also uses the regular price
from the message, to work out how much a customer saves. The Product worker ignores that field. It reads the price from
the product at the moment it applies the sale.

`ProductChangedMessage` goes to the other extreme and carries only the product code. Its reader does nothing with the
content, because its whole job is to say "ask again".

Both styles are common. A full message lets a consumer work without asking anyone, and its content can be a little old
when it arrives. A thin one is never old, and the consumer has to look the rest up. Whichever you choose, the fields are
a promise to readers you may not know. Add fields freely, but rename or remove one only when every reader is ready.

## Adding a third consumer

Suppose the shop wants to send an email when a sale begins. You would write a new worker, give it a `QueuePrefix` of its
own, and subscribe. This sketch is not in the repository:

```csharp
// Sketch, not in the repository: the Program.cs of a new worker.
host.UseMessageSubscriber()
   .Subscribe<ProductPromotionMessage>(async (services, message) =>
   {
       await services.GetRequiredService<INewsletter>()
           .AnnounceSaleAsync(message.Stockcode, message.PromotionalPrice);
   });
```

The Promotion worker does not change, and neither do the other two. That is the main reason to choose this design. The
cost of the next feature does not grow with the number of features that listen already.

Three things to know before you do it. The new worker receives only what is sent while it is running, so it will not
learn about sales that began before. The same message can also come twice, because the Promotion worker sends it again
when it could not write down that it had. A price can only be changed once, but a customer would get two emails, so the
new worker has to remember which promotions it has written about. And with queues as they are today, a restart at the
wrong moment means that an email is never sent. [Add a message and a consumer](/contributing/add-a-message) goes through
the steps in this codebase.

::: details One handler for each message in a program
A program can subscribe to a message type once. A second `Subscribe` for the same type is ignored without a word, because
the list of handlers is a dictionary with the type as its key. If one program should do two things for one event, do both
in one handler, or make them two programs.
:::

::: details Beginning and end travel in different queues
Each worker has two queues, one for "begun" and one for "ended". RabbitMQ keeps the order within a queue. Between two
queues there is no order. The Promotion worker sends the two messages of one promotion in separate passes, at least
several seconds apart, so in practice the first one is long finished.

Suppose a worker were stuck on the first message for longer than that. The "ended" message could then overtake it. The
Product worker would find no sale to end, log an error and drop the message. Afterwards it would start the sale, and
nothing would be left to end it. A design that cannot have this problem sends both kinds through one queue, or checks
the end date before it starts a sale.
:::

## Is it worth two programs?

For a price and a tag, one worker with two lines in its handler would do. Both changes would then come from one place, in
a known order. The project's README says that the split is deliberate, to show one event driving independent consumers.

In your own system, split when the jobs have different owners, a different pace or a different tolerance for failure.
Changing a price and sending ten thousand emails are such a pair. A price and its label are usually not.

<div class="deeper">

**Go deeper:** [Product worker](/services/product-worker) and [Tagging worker](/services/tagging-worker) show what each
consumer does with its copy. [What happens when a part fails](/operations/failures) stops one of them and looks at the
result.

</div>

## Learn more

- RabbitMQ, [Publish/subscribe tutorial for .NET](https://www.rabbitmq.com/tutorials/tutorial-three-dotnet)
- Martin Fowler, [What do you mean by "event-driven"?](https://martinfowler.com/articles/201701-event-driven.html)
- Microsoft, [Publisher-subscriber pattern](https://learn.microsoft.com/azure/architecture/patterns/publisher-subscriber)
