# What is Product Details?

::: tip In short
Product Details is a pretend music shop written in .NET. Visitors see the products on a web page, and an admin can put
any of them on sale. The shop is small on purpose. What you learn from it is what happens between the click that starts
a sale and the new price on a visitor's screen, because five separate programs each do one part of that work.
:::

## A shop that puts things on sale

Picture a small music shop with real shelves. A pack of guitar strings hangs above a shelf label that says $12.00. The
owner decides to sell the strings for $9.00 until Sunday. Someone now has to:

1. Write the decision down: which product, what price, until when.
2. Look at the list of decisions now and then, and notice that this one has begun.
3. Put $9.00 on the shelf label, and leave the old $12.00 on it with a line through it.
4. Add a yellow "Save $3.00" sticker.
5. Do steps 3 and 4 in reverse on Sunday.

In a small shop one person does all of it. In a big one, different people do, and they have to tell each other when it
is their turn. Product Details copies the big shop. Each job belongs to its own program:

| Program | Its job in the shop |
|---|---|
| **Promotion API** | Writes down the decision to put a product on sale, or to end a sale early |
| **Promotion worker** | Checks the list every few seconds and announces "this sale has begun" or "this sale is over" |
| **Product worker** | Hears the announcement and changes the price on the label, or changes it back |
| **Tagging worker** | Hears the same announcement and adds the stickers, or takes them off |
| **Product API** | Answers anyone who asks what the shop sells and at what price, and tells open pages when something changed |

An [API](https://en.wikipedia.org/wiki/API) is a program that waits for requests and answers them. A **worker** is a
program that nobody asks anything. It runs in the background and acts when something happens.

## What you see

The **storefront** is the page a visitor opens. It lists the products with their prices:

![The storefront with twelve music products. The instrument cable costs $18.90 instead of $20.50, with a yellow Save $1.60 badge and a red Flash Deal flag](/images/storefront.png)

The cable in the first tile is on sale. Its regular price, $20.50, is crossed out, a yellow badge says how much you
save, and a red flag marks it as a **Flash Deal**, a sale that had less than two days to go when it began. The programs
above put all of that there. The ukulele is not on sale. Its **Best Seller** flag is a label that a person gives to a
product.

The **Admin area** is where the person who runs the shop works. It needs a password:

![The Admin area with a table of the twelve products, their prices, their regular prices during a sale and their tags, and buttons to add and edit products](/images/admin.png)

Its **Products** tab, in the picture, lists the catalog and lets you add products, edit them and give them labels. Its
**Promotions** tab starts and stops sales.

This site uses two words for a sale. A **promotion** is the record of the decision: product, price, start and end. A
**sale** is what the visitor sees because of it.

## Why a sale is worth studying

Putting something on sale sounds like changing one number. Look closer and it has several parts:

- It starts at one moment and ends at another, and nobody may be at the keyboard at either.
- It changes two things, the price and the stickers, and must undo exactly what it did.
- It has to remember the regular price while the sale runs.
- People who already have the page open should see the change without reloading.

Those four needs bring in ideas that large systems use every day: work on a timer, messages between programs, one
announcement that several programs hear, and live updates in the browser. Here they appear in a project small enough to
read in an afternoon or two.

## What you can learn from it

Each idea has its own page under **Concepts**. You do not need to know any of them yet.

- [Services and workers](/concepts/services-and-workers): why the work is split, and what the split costs.
- [GraphQL](/concepts/graphql) and [REST endpoints](/concepts/rest-apis): two ways for a web page to talk to a server.
- [Commands and handlers](/concepts/commands): one small class for each action the system can perform.
- [Storing data in MongoDB](/concepts/documents): a database that keeps documents instead of table rows.
- [Messaging with RabbitMQ](/concepts/messaging) and [one event, several consumers](/concepts/fan-out): programs that
  announce things instead of calling each other.
- [Work on a timer](/concepts/scheduled-work): how a sale starts and ends with nobody watching.
- [Live updates](/concepts/real-time): how an open page learns that a price changed.
- [Login and tokens](/concepts/authentication): how the Admin area keeps strangers out.
- [Observability](/concepts/observability): how you find out what a set of running programs is doing.

## Who it is for

You should be able to read a little C# or JavaScript. That is all. The first part of every page explains the idea
without code, and each new term is explained where it first appears.

If you already build systems like this, read on past the first sections. The pages also give the exact behavior: what
happens when two things arrive in the wrong order, which messages are lost when a program is down, and what a real
system would do differently.

## What it is not

Product Details is a learning project, and it leaves things out to stay readable.

- **You cannot buy anything.** There is no cart, no order, no payment and no stock count. The storefront is one page
  with a list of products.
- **There are no user accounts.** One shared password opens the Admin area.
  [Security in a real system](/beyond/security) says what a real shop would need.
- **It is not advice to split a shop this small.** Prices and stickers are handled by two programs to show one
  announcement reaching two listeners. A real shop of this size could do everything in one program, and
  [Services and workers](/concepts/services-and-workers) compares the two.
- **It can lose a message.** If a worker is stopped at the wrong moment, a price or a sticker stays wrong until someone
  repairs it. The site shows you how to cause that, how to notice it and
  [how to prevent it](/beyond/durable-messaging).

## Where to go next

- [The big picture](/guide/big-picture) shows all the programs and how they connect.
- [Follow one promotion](/guide/follow-a-promotion) walks one sale through the whole system.
- If you would rather try it first, go to [What to install](/run/prerequisites).
