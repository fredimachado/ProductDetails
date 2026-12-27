# Follow one promotion

::: tip In short
Mia runs the shop and puts a pack of guitar strings on sale. Leo has the storefront open in a browser. This page
follows that one sale from Mia's click to the new price on Leo's screen, and then back to the regular price when the
sale ends. Five programs take part, and none of them waits for the whole job to finish.
:::

## Before the sale

The product is **Electric Guitar Strings**, with the product code `MG-002`. The code is how every program refers to
it. The strings cost $12.00 and carry no stickers. Leo is looking at the storefront.

## The sale begins

### Writing the decision down

1. **Mia fills in a form.** In the Admin area, on the **Promotions** tab, Mia picks the strings, types the sale price
   9.00, leaves the end at one week from now, and clicks **Create promotion**. Mia's browser first checks that the sale
   price is below the current price and that the end is in the future. Then it sends the promotion to the Promotion
   API, with "now" as the start.
2. **The Promotion API checks and saves.** It makes sure that Mia is logged in, that the strings exist, that they are
   not on sale already, that no other promotion for them covers the same time and that $9.00 is below the regular price.
   Then it stores the promotion in the database, MongoDB, and answers "OK".

Mia sees "Promotion created. The sale price appears once the promotion worker applies it, usually within about 10
seconds." So far only a record exists. The strings still cost $12.00 on Leo's screen.

### Noticing that it has begun

3. **The Promotion worker looks.** Every 10 seconds this background program reads the stored promotions and asks two
   questions. Which ones have ended? Which ones have begun and were not announced yet? This time it finds Mia's.
4. **It announces the promotion, then marks it.** It sends a message called `ProductPromotionMessage` to RabbitMQ, the
   program that passes messages around. The message holds the id of the promotion, the product code, the regular price,
   the sale price and the end time. When RabbitMQ has confirmed that it has the message, the worker notes on the
   promotion that it was announced, so the next look skips it.

### Doing the work

5. **RabbitMQ makes two copies.** Two programs have asked for this kind of message, and each has its own **queue**, a
   waiting line for messages. RabbitMQ puts a copy in each.
6. **The Product worker changes the price.** It takes its copy, sets the price of the strings to $9.00 and stores the
   old $12.00 next to it as the "was price".
7. **The Tagging worker adds the sticker.** At about the same time it takes the other copy and stores a **Save** tag
   worth $3.00. Had the sale less than two days to go, it would add a **Flash Deal** tag too.

The two workers do not wait for each other, and neither knows that the other exists.

### Telling Leo

8. **Each worker says that something changed.** After its work, each one sends a second kind of message,
   `ProductChangedMessage`, which holds only the product code.
9. **The Product API passes the word on.** It receives both messages. For each, it sends a signal to every open
   storefront. The signal means "the products changed" and carries no other data.
10. **Leo's browser asks again.** It waits until 0.3 seconds have passed without another signal, so two signals in a
    row usually cause one request. Then it fetches the product list. The strings now show **$9.00**, a crossed-out
    $12.00 and a yellow **Save $3.00** badge. Leo did not reload the page.

Almost all the waiting is in step 3. If Mia clicks just after the worker has looked, the promotion waits close to 10
seconds for the next look.

## The same story as a sequence

Solid arrows are requests. Dashed arrows are answers, messages and signals. The database and RabbitMQ are left out to
keep the picture small.

```mermaid
sequenceDiagram
  actor Mia
  participant PA as Promotion API
  participant PS as Promotion worker
  participant W as Product worker
  participant T as Tagging worker
  participant A as Product API
  actor Leo

  Mia->>PA: create promotion
  PA-->>Mia: OK, saved
  Note over PS: next look,<br/>up to 10 s later
  PS-->>W: sale begun
  PS-->>T: sale begun
  W-->>A: product changed
  T-->>A: product changed
  A-->>Leo: products changed
  Leo->>A: give me the products
```

The four arrows between a worker and another program all pass through RabbitMQ.

::: details What Leo can see in between
The price and the tag are saved by two programs at slightly different moments. If Leo's browser fetches the list
between the two, it can show the new price without the badge, or the badge at the old price. The second worker's signal
follows and the next fetch shows both. [Eventual consistency](/concepts/consistency) lists every such gap.
:::

## The sale ends

A sale ends in one of two ways. Either its end time passes, or Mia clicks **Stop** on the **Promotions** tab. Both
follow the same path:

1. **The end is in the past.** If Mia clicked **Stop**, the Promotion API moves the promotion's end to this moment. It
   does nothing else. If the end time passed by itself, nothing has to be written.
2. **The Promotion worker notices** on its next look. It sends `ProductPromotionExpiredMessage` and then marks the
   promotion as ended.
3. **The Product worker** moves $12.00 back into the price and clears the "was price".
4. **The Tagging worker** turns off the tags that came from this promotion. It leaves any other tag alone.
5. **Leo's screen** follows, by the same signal as before. The strings cost $12.00 again.

The product remembers which promotion set its sale price. If a message about some other promotion arrives, the Product
worker sees that it does not match and leaves the price as it is.

## When a program is missing

Suppose the Product worker is stopped when step 5 happens. RabbitMQ has no queue for it, so there is one copy instead
of two, and it goes to the Tagging worker. The strings get a **Save $3.00** badge and still cost $12.00. Starting the
Product worker again does not help, because the Promotion worker has already marked the promotion as announced and will
not repeat it.

That is a real weakness of this project, and a good one to learn from. You can cause it yourself in
[Break it yourself](/run/break-it), repair it with [Lost messages](/operations/lost-messages), and read how real
systems prevent it in [Messages that survive](/beyond/durable-messaging).

If RabbitMQ is the one that is stopped, the Promotion worker cannot announce anything. It marks nothing either, so it
tries again on its next look. If the Promotion worker itself is stopped, no message is lost. The promotion waits in the
database, and the worker finds it when it starts again. Only a promotion that ends before then never becomes a sale.

<div class="deeper">

**Go deeper:** [Promotion worker](/services/promotion-worker), [Product worker](/services/product-worker) and
[Tagging worker](/services/tagging-worker) show the code behind each step.
[One event, several consumers](/concepts/fan-out) explains why each worker gets its own copy.

</div>
