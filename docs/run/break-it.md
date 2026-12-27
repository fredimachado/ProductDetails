# Break it yourself

::: tip In short
Reading about failures is one thing. Causing them is how they stick. This page has six exercises: stop each of the
three workers around a sale, ask for two sales at once, guess the password too often, and take the password away. Each
one says what to do, what to expect and why it happens. In two of them a message is lost for good, and that is the
point.
:::

## Before you start

Start the shop with [Aspire](/run/aspire) and load the [sample data](/run/seed-data). Open the storefront, the Admin
area and the Aspire dashboard side by side.

To stop one program, click the square on its row on the dashboard's first page. The square becomes a triangle, which
starts the program again. With the Aspire CLI you can do the same from the repository root:

```sh
aspire resource productdetails-worker stop
aspire resource productdetails-worker start
```

The exercises use products that are not on sale in the sample data, a different one each time. To undo everything, start
all programs and run the [seed script](/run/seed-data) again.

## 1. Stop the Promotion worker

**Do.** Stop `productdetails-promotion-worker`. In the Admin area, create a promotion for the Ukulele (`MG-006`) at
40.00. Wait half a minute. Then start the worker again.

**Expect.** The form says that the promotion was created, and nothing else happens while the worker is stopped. Soon
after it starts, the storefront shows the ukulele at $40.00.

**Why.** The Promotion API saved the promotion in MongoDB, and its work ended there. The Promotion worker does not wait
to be told about promotions. It reads the list and looks for those that have begun and are not marked as announced. A
list in a database is still there after a break, so the worker catches up on its first look.

Nothing was lost. Keep that in mind for the next one.

## 2. Stop the Product worker

**Do.** Stop `productdetails-worker`. Create a promotion for the Gig Bag (`MG-007`) at 30.00, and set
**End (local time)** to about five minutes from now. Watch the storefront for ten seconds, then start the worker again.

**Expect.** The Gig Bag gets a red "Flash Deal" flag and a "Save $9.00" badge, and still costs $39.00. After you start
the worker, it stays that way. Under **On sale now**, a **Refresh** does not show the Gig Bag, so there is no **Stop**
button for it either.

**Why.** The Promotion worker announced the sale once. RabbitMQ handed a copy to each queue that existed, and the
Product worker's queues disappeared when it stopped. Only the Tagging worker got the message. The Promotion worker marked
the promotion as announced, so it never announces it again.

**How it heals.** When the five minutes are over, the Promotion worker announces the end. The Tagging worker turns
off its two tags. The Product worker is back and gets this message, but it finds no sale to undo, and logs
`Error while handling message.` with `Invalid Was Price '' for product MG-007.` The price was right all along, so the
shop is consistent again. The sale simply never happened.

::: details The worse way around
Stop the Product worker while a sale is running, and then end that sale. The tags go away, but the product keeps its
sale price, also after the worker is back. **Stop** in the Admin area still answers "Promotion stopped", but the
promotion has already ended and been announced, so nothing follows. No timer ends this. Someone has to repair the
record, or you run the seed script again. [Lost messages](/operations/lost-messages) shows how to notice it and how to
repair it by hand.
:::

## 3. Stop the Tagging worker

**Do.** Stop `productdetails-tagging-worker`. Create a promotion for the Dynamic Microphone with the code `MG-012` at
45.00, and leave the end as it is. After ten seconds, start the worker again.

**Expect.** The microphone costs $45.00, with $55.00 crossed out, and has no "Save" badge. The badge does not come after
the worker starts.

**Why.** It is the same loss as in exercise 2, on the other side. The two workers do not depend on each other, so the
price is right without the tags. That independence is what the split buys. What it costs is that a sale can be half
done, and no program checks whether both halves arrived.

**Clean up.** Click **Refresh**, then **Stop** on the microphone. The price goes back. The Tagging worker logs a warning that
starts with `Product tag not found`, because it has no tags to turn off, and carries on.

## 4. Ask for two sales at once

**Do.** Create a promotion for the Guitar Picks (`MG-003`) at 5.00. Without clicking **Refresh**, choose the Guitar
Picks again and create a second promotion at 4.00.

**Expect.** The second one is refused. The message starts with `Promotion`, the id of the first promotion and
`overlaps with new promotion for product MG-003`.

**Why.** The list of products in the form was loaded before the first sale, so it still offers the Guitar Picks. The
Promotion API checks for itself. It looks for a stored promotion of the same product whose period shares any time with
the new one. The rule protects the regular price: if a second sale began on top of the first, the "was price" would be
the first sale's price, and the real one would be forgotten.

Two promotions that touch are fine. One may begin at the exact moment the other ends. The Admin form always starts a
promotion now, so planning one for later takes a request to the Promotion API.

## 5. Guess the password too often

**Do.** Click **Logout** in the Admin area. Type a wrong password five times in a row, and then the right one.

**Expect.** The first five tries say "Wrong password". The sixth says "Too many attempts, wait a minute", although the
password is right. After a minute you can log in.

**Why.** The Product API counts login attempts per network address and allows five in a minute. It counts before it
looks at the password, so a right one is refused as well. At five tries a minute, a million guesses take more than four
months. A login you did just before counts too, so the limit may come one try earlier.

## 6. Take the password away

**Do.** Stop the shop, remove the password and start again:

```sh
aspire secret delete Parameters:admin-password
```

**Expect.** The storefront works, and running sales still end on time. When you try to log in, the page says "Admin
login is disabled on this server". If you were still logged in from before, your next change in the Admin area sends you
back to the login form.

**Why.** Without a password, both APIs start in **read-only mode**. The login answers 503, "not available", and every
token is refused, even one that has not expired. A shop with a forgotten setting is closed for changes instead of open
to everybody.

**Clean up.** [Set the password](/run/aspire#set-the-admin-password) again and restart.

## What the exercises have in common

Compare the first three. The Promotion worker reads a list that is stored, so it can be away and catch up. The other
two workers hear announcements, and an announcement that nobody hears is gone. Both kinds of work are useful, but only
the first survives a break in this project. [Messages that survive](/beyond/durable-messaging) shows what it takes to
give the second kind the same strength.

<div class="deeper">

**Go deeper:** [What happens when a part fails](/operations/failures) covers the parts this page leaves alone: the two
APIs, MongoDB and RabbitMQ.

</div>
