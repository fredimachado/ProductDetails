# The ideas in plain words

::: tip In short
This project uses close to thirty ideas that come up again and again in real systems. This page explains each one in a
few sentences, with an example from the music shop, and links to the page that goes deeper. Read it once from top to
bottom. Come back when a word on another page is unfamiliar.
:::

## Splitting the work

**Service.** A program that does one job, runs on its own and is ready to work with others. The shop has two services
that answer requests and three that work in the background.
→ [Services and workers](/concepts/services-and-workers)

**API.** A program, or a set of web addresses, that other programs send requests to. The storefront asks the Product
API for the list of products. The Admin area asks the Promotion API to start a sale.
→ [REST endpoints and validation](/concepts/rest-apis)

**Worker.** A program with no page and no visitors. It waits for something to happen, does its part and waits again.
The Tagging worker does nothing all day until it hears that a sale has begun or ended.
→ [Services and workers](/concepts/services-and-workers)

**Domain and infrastructure.** The domain is the shop's own rules, such as "a sale price must be below the regular
price". The infrastructure is the technical part, such as how a product is stored. The project keeps them in separate
folders, so you can read and test the rules without a database.
→ [Domain and infrastructure](/concepts/layers)

## Asking and changing

**GraphQL.** A language for asking a server for data. The page names the fields it wants, "code, price and tags",
and gets exactly those, in one request. In this project GraphQL only reads.
→ [GraphQL](/concepts/graphql)

**DataLoader.** A helper that collects many small lookups and does them as one. Twelve products each need their tags.
Without a DataLoader that is twelve trips to the database, like walking to the stockroom once per product. With it, it
is one trip with a list.
→ [DataLoaders and the N+1 problem](/concepts/dataloaders)

**REST endpoint.** A web address that does one job when you send it a request, such as `POST /promotions`, which
creates a promotion. In this project every change that an admin makes goes through one.
→ [REST endpoints and validation](/concepts/rest-apis)

**Validation.** Checking a request before doing anything with it. A price of zero or a product with no name is refused
at the door, with a message that says which field is wrong.
→ [REST endpoints and validation](/concepts/rest-apis)

**Command and handler.** A command is a small object that says what should happen: "stop the promotion on `MG-002`". Its
handler is the one class that does it. To find out how a sale is stopped, you open one file.
→ [Commands and handlers](/concepts/commands)

## Keeping data

**Document database.** A database that stores each record as one document with named fields, like a filled-in card,
instead of spreading it over rows in several tables. All the tags of a product sit on one card.
→ [Storing data in MongoDB](/concepts/documents)

**Repository.** A class whose only job is to load and save one kind of thing. The rules ask a repository for "the
product with this code" and never see how the database is asked.
→ [Storing data in MongoDB](/concepts/documents)

**Migration.** A numbered step that prepares or changes the database, such as "create the products collection". A
small job runs the steps that have not run yet, once each, and exits.
→ [Database migration](/services/db-migration)

## Telling each other

**Message and message broker.** A message is a short note from one program to whoever is interested, such as "the sale
on `MG-002` has begun". The broker is the program that takes in messages and hands them out. This project uses
RabbitMQ.
→ [Messaging with RabbitMQ](/concepts/messaging)

**Exchange, queue and routing key.** An exchange is the counter where messages are handed in. A queue is a waiting line
that belongs to one listener. The routing key is the label on a message, which the broker uses to decide which queues
get a copy.
→ [Messaging with RabbitMQ](/concepts/messaging)

**Acknowledgement.** When a program has finished with a message, it tells the broker "done". It can also say "I could
not handle this one". Here that second answer means that the message is thrown away.
→ [Messaging with RabbitMQ](/concepts/messaging)

**Fan-out.** One message, several listeners, each with its own copy. "The sale has begun" goes to the program that
changes prices and to the program that adds stickers. You could add a third listener without touching those two.
→ [One event, several consumers](/concepts/fan-out)

## Time and order

**Work on a timer.** Nobody clicks when a sale ends at midnight on Sunday. A worker looks at the stored promotions
every 10 seconds and acts on the ones whose time has come, like a person who checks the calendar on the wall.
→ [Work on a timer](/concepts/scheduled-work)

**Eventual consistency.** For a moment after a change, the parts of the system disagree: the price has changed and the
sticker has not. They agree again shortly after. Many systems accept that gap, because it lets each part work alone.
→ [Eventual consistency](/concepts/consistency)

**Live updates.** Normally a page learns about a change only when it asks. The storefront also keeps a connection
open, and the server taps it on the shoulder when products change. The page then asks for the new list.
→ [Live updates](/concepts/real-time)

## Letting the right people in

**Login and token.** The admin types a password once and gets a **token**, a signed pass that is good for one hour.
Every later request shows the pass, so the password does not travel again. Both APIs accept the same pass.
→ [Login and tokens](/concepts/authentication)

**Rate limiting.** Allowing only so many tries in a period. After five login attempts in a minute, the next one is
refused, right password or not. That makes guessing passwords slow.
→ [Login and tokens](/concepts/authentication)

## Running and watching it

**Container.** A packaged program with everything it needs to run. MongoDB and RabbitMQ run in
[Docker](https://docs.docker.com/get-started/docker-overview/) containers, so you do not install them yourself.
→ [What to install](/run/prerequisites)

**Aspire.** A tool that starts every piece with one command, tells each one where to find the others and shows them all
on a dashboard.
→ [Run with Aspire](/run/aspire)

**Observability.** Being able to tell what a running system is doing from what it reports: logs (what happened),
metrics (how much, how fast) and traces (the path of one piece of work through several programs).
→ [Observability](/concepts/observability)

**Fake.** A simple stand-in used in a test, such as a repository that keeps products in a list, or a clock that you set
by hand. With them, a test can ask "what happens when this sale ends?" without a database and without waiting.
→ [Testing without the outside world](/concepts/testing)

## When it goes wrong

**Lost message.** A message that nobody was there to receive, or that was dropped after an error. The work it asked for
never happens. In this project that is possible, and worth understanding.
→ [Lost messages](/operations/lost-messages)

**Outbox.** A way to make sure that a message is sent if the change it announces was saved, even when a program crashes
between the two. This project does not have one. Many real systems do.
→ [The outbox](/beyond/outbox)

**Duplicates and conflicts.** The same message can arrive twice, and two programs can change the same product at the
same time. Both need care, or the second change quietly undoes the first.
→ [Duplicates and conflicts](/beyond/duplicates-and-conflicts)
