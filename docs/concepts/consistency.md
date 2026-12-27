# Eventual consistency

::: tip In short
After an admin saves a promotion, the shop needs some seconds until the price, the tag and every open browser agree with
it. For a while, different parts tell slightly different stories. This page lists what a visitor can see in between,
explains why that is fine here, and separates "a little late" from "never", which is a different problem.
:::

## Two labels, a few steps apart

A sale on an instrument cable begins in the music shop. One helper swaps the price label. The other is still on the way
with the "Save $1.60" sticker. A customer who walks past at that moment sees $18.90 and no sticker. Ten steps later the
sticker is up, and the shelf is right again.

Nobody made a mistake. The work has several parts, and the parts don't happen at the same instant. To hide that, the
shop would have to block the aisle until everything is done.

In software, this is called **eventual consistency**. If nothing new happens, all parts agree in the end, and until then
they may differ. The opposite is **strong consistency**. Whoever looks after a change sees all of it, wherever they look.

## Where the time goes

Seen from the admin's click, these are the gaps, one after another:

```mermaid
flowchart TB
  Save["Admin saves the promotion"] -- "up to 10 s" --> Pass["Promotion worker looks"]
  Pass -- "message" --> Price["Price changes"]
  Pass -- "message" --> Tag["Tag appears"]
  Price -- "message, signal" --> Wait["Browser waits for 0.3 s of quiet"]
  Tag -- "message, signal" --> Wait
  Wait --> Fetch["Browser fetches the products"]
```

The first gap is the long one. It is the pause of the [Promotion worker](/concepts/scheduled-work), 10 seconds in the
Development setup. The next steps start as soon as a message arrives. The last pause is 300 milliseconds, on purpose, so
that two signals in a row cause one request.

The first gap exists for the admin too. The Promotions tab says so in plain words: "Promotion created. The sale price
appears once the promotion worker applies it, usually within about 10 seconds." This is the simplest tool against
confusion. A screen that promises "done" when only the first step is done would be wrong. One that says what comes next
is honest and costs one sentence.

## What a visitor can see in between

The price and the tag are changed by two programs that don't wait for each other. Take the cable, $20.50 before and
$18.90 during the sale:

| Moment | Price shown | Tag shown | What happened |
|---|---|---|---|
| Sale begins | $18.90, was $20.50 | None yet | The Product worker was faster |
| Sale begins | $20.50 | Save $1.60 | The Tagging worker was faster |
| Sale ends | $20.50 | Save $1.60 | The Product worker was faster |
| Sale ends | $18.90, was $20.50 | None any more | The Tagging worker was faster |

The two middle rows look odd, because they promise a saving on a regular price. They last until the slower worker is done
and the browser has fetched again.

A visitor whose browser is not connected sees older data for longer. A storefront that has lost its connection keeps the
last list on screen until it connects again or somebody reloads the page. The Admin area does not listen to the signals
at all. Its Promotions tab has a **Refresh** button instead.

### Two reads in one answer

There is one more gap, and it is easy to overlook. The answer to a single request can mix two moments. To answer the
`products` query, the API reads all products and then, in a second query, all their tags. If a worker writes between the
two reads, the answer holds old prices and new tags. The next signal repairs this as well, because the worker sends its
message after it has written.

## Fewer copies, fewer contradictions

The Save tag stores an amount, 1.60. The product stores two prices whose difference is also 1.60. That is one fact in
two places, and the two can drift apart. For example, an admin may raise the regular price to $21.00 while the sale is
on. The stored tag still says 1.60.

The API avoids the contradiction by not trusting the copy:

```csharp
public static TagModel[] WithCurrentSaving(ProductModel product, TagModel[] tags)
{
    if (product.WasPrice is not { } wasPrice)
    {
        return tags;
    }

    var saving = wasPrice - product.Price;
    return tags.Select(tag => tag.Category == nameof(TagCategory.Save)
        ? tag with { Value = saving, Text = For(TagCategory.Save, saving) }
        : tag).ToArray();
}
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/GraphQL/ProductTags/TagText.cs)

While the product is on sale, the amount is worked out again from the two prices each time somebody asks. The visitor
sees "Save $2.10", which matches the prices beside it. This is a useful habit. A value that you compute when you read
it cannot be out of date.

The Flash Deal tag is the opposite case. The Tagging worker decides once, when the sale begins, whether it ends in less
than two days. Nobody looks again. A sale of five days never gets the tag, not even on its last day.

## Why this is acceptable here

Ask what goes wrong if somebody sees the older state. Here the answer is short. A visitor reads the old price for a
few seconds, and nothing is sold on this site.

What does the shop get in return? Every part can work alone. Saving a promotion succeeds while the Tagging worker is
stopped. A slow worker never makes an admin wait. And no program needs a transaction that spans two programs.

With a checkout the question gets harder, but the answer is the same in most shops. The price on the shelf may be a few
seconds old, and the price on the receipt may not. One program decides at the moment of the order, from the product
itself, and tells the customer if the price has changed.

Some data should not be eventually consistent at all. The rule "one sale per product" is an example. The Product worker
reads the product right before it writes, checks the rule there, and refuses a second sale. That leaves only a tiny gap
between the reading and the writing, which [Duplicates and conflicts](/beyond/duplicates-and-conflicts) closes. When a
rule must hold, check it where the data is written, not from a copy.

## Late is not the same as never

The word "eventually" is a promise, and something has to keep it. In this project the promise holds as long as every
program is running. When one is stopped, a message can be lost, and then the difference is permanent. The shop does not
become right after ten seconds, or after ten hours.

| | Late | Never |
|---|---|---|
| Example | Price changed, tag not yet | Price changed, tag never comes |
| Cause | The other worker is still busy | The other worker was stopped, or its handler failed |
| What repairs it | Waiting | Somebody who notices |

There are two ways to keep the promise. The first is to lose no messages, with durable queues and retries, as in
[Messages that survive](/beyond/durable-messaging). The second is a **reconciliation**, a job that runs now and then,
compares what is with what should be, and repairs the difference. For this shop it would ask: for each promotion that is
running, does its product carry the sale price and the tag? Large systems often have both, because the second one also
finds mistakes that nobody thought of.

::: details Another meaning of the same term
Many texts explain eventual consistency with copies of one database on several servers. A write goes to one server and
reaches the others a moment later, so a reader who asks another server sees the old value. Here there is one MongoDB
server, and a read after a write sees it. The delay in this project comes from work that is done later, by another
program. The effect on a reader is much the same, and so are the questions to ask.
:::

## Questions for your own system

- How old may this data be before somebody is harmed or annoyed? Ten seconds and one hour lead to different designs.
- Does the person who made the change see it? People forgive a late update for others. They worry when their own click
  seems to do nothing.
- How do you find out that "late" has become "never"? Measure it. The number of promotions that have begun and are not
  on their product should be zero nearly all the time.

<div class="deeper">

**Go deeper:** [Follow one promotion](/guide/follow-a-promotion) walks through the same seconds step by step.
[Live updates](/concepts/real-time) explains the signal to the browsers, and [Lost messages](/operations/lost-messages)
shows how to repair a difference that does not go away.

</div>

## Learn more

- Werner Vogels, [Eventually consistent](https://www.allthingsdistributed.com/2008/12/eventually_consistent.html)
- Microsoft, [Challenges and solutions for distributed data management](https://learn.microsoft.com/dotnet/architecture/microservices/architect-microservice-container-applications/distributed-data-management)
- Wikipedia, [Eventual consistency](https://en.wikipedia.org/wiki/Eventual_consistency)
