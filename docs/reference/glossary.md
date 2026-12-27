---
outline: 2
---

# Glossary

::: tip In short
Every term this site uses, in alphabetical order, with a plain definition, what it means in this project and the page
that goes deeper. Use your browser's search (Ctrl+F or Cmd+F) or the site search to jump to a word.
:::

## A

### Acknowledgement
A consumer's answer to the broker that says "I have finished with this message, you can delete it". Often shortened to
**ack**. The opposite is a [nack](#nack). In this project: a program acks a message after its handler has finished
without an error. [RabbitMQ: consumer acknowledgements](https://www.rabbitmq.com/docs/confirms). See
[Messaging with RabbitMQ](/concepts/messaging).

### Admin area
The part of the web app where the shop is managed, at `/admin`. It has a **Products** tab and a **Promotions** tab and
needs the admin password. See [The Admin area](/services/web/admin).

### AMQP
Advanced Message Queuing Protocol, the language that programs and RabbitMQ speak to each other over the network.
[RabbitMQ: AMQP concepts](https://www.rabbitmq.com/tutorials/amqp-concepts). See
[Messaging with RabbitMQ](/concepts/messaging).

### API
Short for application programming interface: the set of requests that a program answers. In this project: two programs
are called APIs, the [Product API](/services/api/) and the [Promotion API](/services/promotion-api).
[Wikipedia](https://en.wikipedia.org/wiki/API).

### Apollo Client
A JavaScript library that sends GraphQL queries and keeps the answers. In this project: the web app uses it to read the
products. [Apollo Client](https://www.apollographql.com/docs/react). See [Web app](/services/web/).

### AppHost
The Aspire program that describes the whole system: every piece, what it needs and what it waits for. In this project:
`src/ProductDetails.AppHost`. See [AppHost and service defaults](/services/apphost).

### Aspire
A set of tools that starts a system made of many programs on your machine, connects them and shows them on a
[dashboard](#dashboard). [aspire.dev](https://aspire.dev/). See [Run with Aspire](/run/aspire).

### At-least-once delivery
A promise that a message arrives one or more times, never zero. Duplicates are possible, so handlers must cope with
them. In this project: the Promotion worker sends this way, because it tries again until RabbitMQ has the message and
the promotion is marked. From RabbitMQ to a worker there is no such promise. See [The outbox](/beyond/outbox).

### At-most-once delivery
A message arrives once or not at all. In this project: the way from RabbitMQ to each program works like this, because a
message that a program missed or could not handle is not delivered again. See
[Lost messages](/operations/lost-messages).

### Authentication and authorization
Authentication finds out who is asking. Authorization decides whether they may do it. In this project: the login does
the first, and the [admin policy](#policy) does the second.
[Microsoft Learn](https://learn.microsoft.com/aspnet/core/security/). See [Login and tokens](/concepts/authentication).

## B

### Backplane
A shared channel that lets several copies of a SignalR server reach each other's clients. In this project: there is
none, and it runs one copy of the Product API.
[Microsoft Learn](https://learn.microsoft.com/aspnet/core/signalr/scale). See
[More than one instance](/beyond/scaling).

### BackgroundService
A .NET base class for work that runs for as long as the program does. In this project: the Promotion worker's loop and
the migration job are built on it.
[Microsoft Learn](https://learn.microsoft.com/dotnet/core/extensions/workers). See
[Work on a timer](/concepts/scheduled-work).

### Batch
Several small pieces of work done as one. A [DataLoader](#dataloader) turns many lookups into one batch. See
[DataLoaders and the N+1 problem](/concepts/dataloaders).

### Best Seller
A label that an admin gives to a product by hand, like New and Clearance. It has nothing to do with sales figures,
because the shop has none. See [Manual tag](#manual-tag).

### Binding
RabbitMQ's rule that says "messages sent to this exchange with this routing key also go into this queue". In this
project: each consumer creates its own binding when it starts. See [Messaging with RabbitMQ](/concepts/messaging).

## C

### Claim
One fact inside a [token](#token), such as "role: Admin". The server that made the token signed it, so the fact cannot
be changed on the way. See [Login and tokens](/concepts/authentication).

### Collection
MongoDB's name for a group of similar documents, like a drawer of cards. In this project: `Products`, `ProductTags` and
`Promotions`, plus one that records migrations. See [Data model](/reference/data-model).

### Command
A small object that says what should happen, with the data for it. In this project: for example `StopPromotionCommand`,
which holds a product code. See [Commands and handlers](/concepts/commands).

### Competing consumers
Several copies of a program that read from the **same** queue, so each message goes to one of them. It shares the load.
The opposite is [fan-out](#fan-out), where each program has its own queue. In this project: not used.
[Enterprise Integration Patterns](https://www.enterpriseintegrationpatterns.com/patterns/messaging/CompetingConsumers.html).
See [One event, several consumers](/concepts/fan-out).

### Connection string
One line of text with everything a program needs to reach a database or broker: address, user and password. In this
project: Aspire hands them to each service as environment variables. See [Configuration](/reference/configuration).

### Constant-time comparison
Comparing two secrets so that the time it takes does not depend on how much of them matches. Otherwise an attacker
could measure the time and guess a password piece by piece. In this project: the login compares hashes this way. See
[Login](/services/api/login).

### Consumer
A program that receives messages from a queue. In this project: the Product worker, the Tagging worker and the Product
API. See [Messaging with RabbitMQ](/concepts/messaging).

### Container
A packaged program that runs apart from the rest of the machine with everything it needs. In this project: MongoDB and
RabbitMQ run in containers. [Docker](https://docs.docker.com/get-started/docker-overview/). See
[What to install](/run/prerequisites).

### Correlation id
An id that links messages and log lines belonging to the same story. In this project: every message gets a new random
one, and nothing uses it. [Traces](#trace) do that job. See [Observability](/concepts/observability).

### CORS
Cross-origin resource sharing, the rules by which a browser decides whether a page from one address may call a server at
another. In this project: both APIs allow every address.
[MDN](https://developer.mozilla.org/docs/Web/HTTP/Guides/CORS). See [Security in a real system](/beyond/security).

## D

### Dashboard
Aspire's web page that lists every running piece with its logs, traces and metrics. See
[Look inside](/run/look-inside).

### DataLoader
A helper that collects the lookups asked for during one GraphQL request and does them together, each key once. In this
project: `ProductDataLoader` and `ProductTagDataLoader`. See
[DataLoaders and the N+1 problem](/concepts/dataloaders).

### Dead-letter queue
A separate queue for messages that could not be handled, so that a person can look at them later. In this project: there
is none, and a message whose handler fails is dropped.
[RabbitMQ](https://www.rabbitmq.com/docs/dlx). See [Messages that survive](/beyond/durable-messaging).

### Debounce
Waiting for a short silence before acting, so a burst of signals causes one action. In this project: the storefront waits
300 milliseconds after the last signal before it asks for the products.
[MDN](https://developer.mozilla.org/docs/Glossary/Debounce). See [Live updates](/concepts/real-time).

### Dependency injection
A class says in its constructor what it needs, and the framework hands it over. That makes it easy to pass a
[fake](#fake) in a test. [Microsoft Learn](https://learn.microsoft.com/dotnet/core/extensions/dependency-injection). See
[Domain and infrastructure](/concepts/layers).

### Document
One record in MongoDB: named fields with values, which may be lists or other documents. In this project: one document
holds all the tags of one product. See [Storing data in MongoDB](/concepts/documents).

### Domain
The subject that a program is about, and its rules. In this project: the shop's rules about products, tags and
promotions, in `src/ProductDetails.Domain`. See [Domain and infrastructure](/concepts/layers).

### Domain exception
An error that means "the shop's rules do not allow this", such as a product that is already on sale. In this project: the
APIs turn it into the answer 400 with the reason. See [REST endpoints and validation](/concepts/rest-apis).

### Durable
Said of an exchange or queue that is still there after RabbitMQ restarts. In this project: the exchanges are durable and
the queues are not. [RabbitMQ](https://www.rabbitmq.com/docs/queues#durability). See
[Messages that survive](/beyond/durable-messaging).

## E

### Endpoint
One address on a server that does one job, such as `POST /promotions/stop`. See
[REST endpoints](/reference/rest-endpoints).

### Environment variable
A named value that a program receives from whoever starts it. In this project: Aspire passes addresses, passwords and
keys this way. [Wikipedia](https://en.wikipedia.org/wiki/Environment_variable). See
[Configuration](/reference/configuration).

### Event
A fact about something that has happened, such as "the sale on `MG-002` has begun". In this project: events travel as
[messages](#message), and the two words often mean the same. See
[One event, several consumers](/concepts/fan-out).

### Eventual consistency
The parts of a system disagree for a moment after a change and agree again soon. In this project: a price can change a
moment before its Save tag does. [Wikipedia](https://en.wikipedia.org/wiki/Eventual_consistency). See
[Eventual consistency](/concepts/consistency).

### Exchange
The place in RabbitMQ where programs hand in messages. It copies each one into the queues that asked for it and stores
nothing itself. In this project: `promotion` and `product`. See [Messaging with RabbitMQ](/concepts/messaging).

### Exclusive queue
A queue that belongs to one connection and is deleted when that connection closes. In this project: every queue is
exclusive, so a stopped program misses the messages sent while it is away, and a second copy of a program cannot start.
[RabbitMQ](https://www.rabbitmq.com/docs/queues#exclusive-queues). See [Lost messages](/operations/lost-messages).

## F

### Fake
A simple stand-in for something real, used in tests: a repository that keeps its data in memory, or a clock that you set
by hand. See [Testing without the outside world](/concepts/testing).

### Fan-out
One message copied to several consumers, each with its own queue. In this project: "a sale has begun" goes to the Product
worker and to the Tagging worker. See [One event, several consumers](/concepts/fan-out).

### FastEndpoints
A .NET library for writing [REST](#rest) endpoints as one small class each.
[FastEndpoints](https://fast-endpoints.com/). See [REST endpoints and validation](/concepts/rest-apis).

### Flash Deal
A tag for a sale that had less than two days to go when the Tagging worker heard about it. On the storefront it is a red
flag. See [Tagging worker](/services/tagging-worker).

### FluentValidation
A .NET library for writing the checks on a request as readable rules, such as "the price must be greater than zero".
[FluentValidation](https://docs.fluentvalidation.net/). See [REST endpoints and validation](/concepts/rest-apis).

## G

### GraphQL
A language for asking a server for data, in which the caller lists the fields it wants. In this project: all reading of
products goes through it, and no writing. [graphql.org](https://graphql.org/learn/). See [GraphQL](/concepts/graphql).

## H

### Handler
The code that does the work for one command or one message. See [Commands and handlers](/concepts/commands).

### Hash
A fixed-length fingerprint of a piece of data. The same input always gives the same fingerprint, and you cannot turn it
back into the input. In this project: the login compares SHA-256 hashes of the passwords.
[MDN](https://developer.mozilla.org/docs/Glossary/Hash_function). See [Login](/services/api/login).

### Health check
A small request that asks a program whether it is well. In this project: the APIs answer at `/alive`, `/health` and
`/healthz`. [Microsoft Learn](https://learn.microsoft.com/aspnet/core/host-and-deploy/health-checks). See
[Observability](/concepts/observability).

### Hot Chocolate
The .NET library that runs the GraphQL side of the Product API.
[Hot Chocolate](https://chillicream.com/docs/hotchocolate). See [The GraphQL side](/services/api/graphql).

### HTTP status code
The three-digit number at the start of a web server's answer. In this project you meet 200 (done), 400 (your request is
wrong), 401 (log in first), 403 (you may not), 429 (too many tries) and 503 (not available).
[MDN](https://developer.mozilla.org/docs/Web/HTTP/Reference/Status). See [REST endpoints](/reference/rest-endpoints).

### Hub
SignalR's name for the address that browsers connect to for [live updates](#live-update). In this project:
`/hubs/products` on the Product API. See [The products hub](/services/api/live-updates).

## I

### Idempotent
Said of work that has the same result when it is done twice as when it is done once. It matters because a message can
arrive twice. [Wikipedia](https://en.wikipedia.org/wiki/Idempotence). See
[Duplicates and conflicts](/beyond/duplicates-and-conflicts).

### Index
A sorted list that a database keeps next to the data, so it finds a record without reading all of them. In this project:
products and tag records have one on the product code. See [Storing data in MongoDB](/concepts/documents).

### Infrastructure
The technical code that the rules do not need to know about: MongoDB, RabbitMQ and token checks. In this project:
`src/ProductDetails.Infrastructure`. See [Domain and infrastructure](/concepts/layers).

### Instance
One running copy of a program. In this project: there is one of each. See [More than one instance](/beyond/scaling).

## J

### JSON
A text format for data, with names and values in braces. In this project: requests, answers and messages all use it.
[MDN](https://developer.mozilla.org/docs/Glossary/JSON). See [Messages](/reference/messages).

### JWT
JSON Web Token, a common format for a signed [token](#token). Anyone can read what is in it, but only the holder of the
[signing key](#signing-key) can make a valid one. [jwt.io](https://jwt.io/introduction). See
[Login and tokens](/concepts/authentication).

## L

### Live update
A change that shows up on an open page without a reload. In this project: the storefront has them, and the Admin area
does not. See [Live updates](/concepts/real-time).

### Log
The diary of a program: one entry for each thing it noted, with the time. A **structured log** keeps the values in
separate fields, so you can search by them. See [Look inside](/run/look-inside).

### Lost message
A message that did not reach its consumer, or that was dropped after an error, so the work it asked for never happens.
See [Lost messages](/operations/lost-messages).

## M

### Manual tag
A tag that an admin adds and removes: New, Best Seller or Clearance. The code calls its kind `Information`. See
[Products and tags](/services/api/products-and-tags).

### MediatR
A .NET library that takes a [command](#command) and finds the [handler](#handler) for it.
[MediatR](https://github.com/LuckyPennySoftware/MediatR). See [Commands and handlers](/concepts/commands).

### Message
A short note that one program sends through the broker to whoever is interested. In this project there are three:
`ProductPromotionMessage`, `ProductPromotionExpiredMessage` and `ProductChangedMessage`. See
[Messages](/reference/messages).

### Message broker
A program that takes in messages, keeps them in queues and hands them to consumers. In this project:
[RabbitMQ](#rabbitmq). [Wikipedia](https://en.wikipedia.org/wiki/Message_broker). See
[Messaging with RabbitMQ](/concepts/messaging).

### Metric
A number measured over time, such as requests per second. See [Observability](/concepts/observability).

### Migration
A numbered step that prepares or changes the database, run once. In this project: four of them, run by the migration job
at every start of the shop, which skips those that ran before. See [Database migration](/services/db-migration).

### MongoDB
A [document](#document) database. In this project: it holds all the data.
[MongoDB manual](https://www.mongodb.com/docs/manual/). See [Storing data in MongoDB](/concepts/documents).

### MongoDB.Entities
A .NET library that puts a simpler set of commands on top of MongoDB's own.
[MongoDB.Entities](https://mongodb-entities.com/). See [Storing data in MongoDB](/concepts/documents).

## N

### N+1 problem
One query fetches a list of N things, and then N more queries fetch one detail for each. A [DataLoader](#dataloader)
turns the N into one. See [DataLoaders and the N+1 problem](/concepts/dataloaders).

### Nack
Short for negative acknowledgement: a consumer tells the broker that it could not handle a message. The broker can then
put it back in the queue or drop it. In this project: it is dropped. See [Lost messages](/operations/lost-messages).

### Nitro
The page for writing and running GraphQL queries that Hot Chocolate serves at `/graphql`.
[Nitro](https://chillicream.com/docs/nitro/). See [Look inside](/run/look-inside).

## O

### Observability
Being able to tell what a running system is doing from what it reports: logs, metrics and traces. See
[Observability](/concepts/observability).

### OpenTelemetry
An open standard, with libraries, for producing logs, metrics and traces that many tools can read. In this project: the
services use it to send theirs to the Aspire dashboard. [OpenTelemetry](https://opentelemetry.io/docs/). See
[Observability](/concepts/observability).

### Optimistic concurrency
Letting two people change the same record, and refusing the second change if the record is no longer what that person
read. In this project: not used, so the last write wins.
[Wikipedia](https://en.wikipedia.org/wiki/Optimistic_concurrency_control). See
[Duplicates and conflicts](/beyond/duplicates-and-conflicts).

### Outbox
A list of messages still to be sent, saved together with the change they announce. A crash between saving and sending
then loses nothing. In this project: there is none, although the promotions with their marks work much like one.
[microservices.io](https://microservices.io/patterns/data/transactional-outbox.html). See
[The outbox](/beyond/outbox).

### Overlap
Two promotions of the same product whose periods share some time. In this project: the Promotion API refuses the second
one. See [Promotion API](/services/promotion-api).

## P

### Persistent message
A message that RabbitMQ also writes to disk, so it survives a restart when its queue does. In this project: messages are
not persistent. [RabbitMQ](https://www.rabbitmq.com/docs/persistence-conf). See
[Messages that survive](/beyond/durable-messaging).

### Pipeline behavior
Code that MediatR runs around every handler. In this project: one that logs when a command starts and when it has
finished. See [Commands and handlers](/concepts/commands).

### Policy
In ASP.NET Core, a named set of conditions that a request must meet. In this project: `AdminPolicy` guards every
endpoint that changes something, except the login itself.
[Microsoft Learn](https://learn.microsoft.com/aspnet/core/security/authorization/policies). See
[Login and tokens](/concepts/authentication).

### Polling
Asking again and again at fixed times whether something has changed. In this project: the Promotion worker polls MongoDB
every 10 seconds. [Wikipedia](https://en.wikipedia.org/wiki/Polling_%28computer_science%29). See
[Work on a timer](/concepts/scheduled-work).

### Port
A numbered door on a machine, at which one program listens. See [Ports and URLs](/reference/ports).

### Prefetch
How many messages RabbitMQ gives a consumer before it has acknowledged earlier ones. In this project: one at a time from
each queue. [RabbitMQ](https://www.rabbitmq.com/docs/consumer-prefetch). See
[The messaging code](/services/messaging-library).

### Problem details
A standard shape for error answers from a web API, with fixed field names. In this project: only the login follows it,
when the server has no admin password. The other error answers use field names of their own, such as `reason`.
[RFC 9457](https://www.rfc-editor.org/rfc/rfc9457). See [REST endpoints and validation](/concepts/rest-apis).

### Promotion
The stored record of a decision to sell a product for less: product code, sale price, start and end. What the visitor
sees because of it is a [sale](#sale). See [Promotion API](/services/promotion-api).

### Promotion tag
A tag that belongs to a sale, Save or Flash Deal. The Tagging worker adds it and turns it off. See
[Tagging worker](/services/tagging-worker).

### Publisher
A program that sends messages. In this project: the three workers. See [Messages](/reference/messages).

### Publisher confirm
The broker's answer to a publisher that it has taken a message. In this project: turned on, so sending fails when
RabbitMQ does not take the message. A message that no queue wanted is confirmed too.
[RabbitMQ](https://www.rabbitmq.com/docs/confirms#publisher-confirms). See
[The messaging code](/services/messaging-library).

## Q

### Query
A request that reads and changes nothing. In GraphQL it is also the name of the type that lists what you can read. In
this project: `products` and `product`. See [GraphQL schema](/reference/graphql-schema).

### Queue
A waiting line for messages, read by a consumer. In this project: five, named after their reader, the exchange and the
kind of message. See [Messaging with RabbitMQ](/concepts/messaging).

## R

### RabbitMQ
The [message broker](#message-broker) that this project uses. [RabbitMQ](https://www.rabbitmq.com/docs). See
[Messaging with RabbitMQ](/concepts/messaging).

### Race condition
A mistake that appears only when two things happen in an unlucky order. For example, two programs read the same product,
both change it, and the second save wipes out the first.
[Wikipedia](https://en.wikipedia.org/wiki/Race_condition). See
[Duplicates and conflicts](/beyond/duplicates-and-conflicts).

### Rate limiting
Allowing only so many requests in a period. In this project: five login attempts a minute from one address.
[Microsoft Learn](https://learn.microsoft.com/aspnet/core/performance/rate-limit). See [Login](/services/api/login).

### React
A JavaScript library for building pages from small parts called components. [react.dev](https://react.dev/). See
[Web app](/services/web/).

### Read-only mode
How the shop runs when no admin password is set: everyone can look, and nobody can log in or change anything. See
[Login and tokens](/concepts/authentication).

### Regular price
What a product costs when it is not on sale. During a sale it is kept as the [was price](#was-price). See
[Product worker](/services/product-worker).

### Repository
A class whose only job is to load and save one kind of thing. (Git uses the same word for a folder of code with its
history.) In this project: one each for products, tags and promotions. See
[Storing data in MongoDB](/concepts/documents).

### Resolver
The code that produces the value of one field in a GraphQL answer. See [GraphQL](/concepts/graphql).

### Resource
Aspire's name for one piece of the system: a program, a container or a setting. See [Run with Aspire](/run/aspire).

### REST
A style of web API in which each address stands for a thing or an action and is called with plain HTTP. In this project:
every change that an admin makes goes through REST. [Wikipedia](https://en.wikipedia.org/wiki/REST). See
[REST endpoints and validation](/concepts/rest-apis).

### Retry
Trying again after a failure, usually after a short wait. In this project: a message whose handler fails is not retried.
See [Messages that survive](/beyond/durable-messaging).

### Routing key
The label on a message, which the exchange compares with its [bindings](#binding). In this project: the message's class
name in small letters with underscores, such as `product_changed_message`. See [Messages](/reference/messages).

## S

### Sale
What a visitor sees while a [promotion](#promotion) runs: a lower price, the regular one crossed out, and a badge. See
[Follow one promotion](/guide/follow-a-promotion).

### Save tag
The tag that says how much a visitor saves. On the storefront it is the yellow badge. See
[Tagging worker](/services/tagging-worker).

### Scheduler
Code that decides what is due now. In this project: `PromotionScheduler`, which finds promotions that have begun or
ended. The word also means a ready-made tool that starts jobs at set times, which this project does not use. See
[Promotion worker](/services/promotion-worker).

### Schema
The full description of what a GraphQL server offers: its types, fields and queries. See
[GraphQL schema](/reference/graphql-schema).

### Secret store
A file in your user folder, outside the code, where Aspire keeps values that must not be shared. In this project: the
admin password, MongoDB's password and the signing key.
[aspire secret](https://aspire.dev/reference/cli/commands/aspire-secret/). See [Run with Aspire](/run/aspire).

### Seeding
Filling an empty system with example data. In this project: `scripts/Seed-MusicGear.ps1` does it. See
[Load the sample data](/run/seed-data).

### Service
A program that does one job and runs on its own. In this project: two APIs and three workers. See
[Services and workers](/concepts/services-and-workers).

### Service defaults
A small shared project that gives every service the same logging, tracing and health checks. In this project:
`src/ProductDetails.ServiceDefaults`. See [AppHost and service defaults](/services/apphost).

### Service discovery
Finding another service by its name instead of a fixed address. In this project: the service defaults turn it on, but no
service calls another one. [Microsoft Learn](https://learn.microsoft.com/dotnet/core/extensions/service-discovery). See
[AppHost and service defaults](/services/apphost).

### Session storage
A small store in the browser that belongs to one tab and is emptied when the tab closes. In this project: the Admin area
keeps its token there. [MDN](https://developer.mozilla.org/docs/Web/API/Window/sessionStorage). See
[The Admin area](/services/web/admin).

### SignalR
A .NET library, with a JavaScript part, for sending signals from a server to open pages.
[Microsoft Learn](https://learn.microsoft.com/aspnet/core/signalr/introduction). See
[Live updates](/concepts/real-time).

### Signing key
The secret that a server uses to sign tokens and to check the signature later. In this project: both APIs get the same
key, so a token from one works on the other. See [Login and tokens](/concepts/authentication).

### Span
One step inside a [trace](#trace), with a name, a start and a length. See [Observability](/concepts/observability).

### Stock code
The short code that identifies a product, such as `MG-001`. The code and the screens write it as one word, `stockcode`.
See [Data model](/reference/data-model).

### Storefront
The page that visitors see, with the list of products. See [The storefront](/services/web/storefront).

### Swagger
A page that lists the endpoints of an API and lets you call them from the browser.
[Swagger UI](https://swagger.io/tools/swagger-ui/). See [Try it out](/run/try-it).

## T

### Tag
A label on a product, such as Save, Flash Deal or Best Seller. Some come from a sale and some from an admin. See
[Products and tags](/services/api/products-and-tags).

### TestHost
A .NET library that runs a web API inside a test, without a network or a port.
[Microsoft Learn](https://learn.microsoft.com/aspnet/core/test/middleware). See
[Testing without the outside world](/concepts/testing).

### TimeProvider
.NET's built-in stand-in for "what time is it?". Code that asks it for the time can be tested with a clock that you set
by hand. [Microsoft Learn](https://learn.microsoft.com/dotnet/standard/datetime/timeprovider-overview). See
[Work on a timer](/concepts/scheduled-work).

### Token
A signed pass that a client shows with each request instead of a password. In this project: it is good for one hour on
both APIs. See [Login and tokens](/concepts/authentication).

### Topic exchange
An exchange that compares routing keys with patterns, in which `*` stands for exactly one word and `#` for any number of
words, even none. In this project: both exchanges are of this type, and every binding uses the full name of one message.
[RabbitMQ](https://www.rabbitmq.com/tutorials/tutorial-five-dotnet). See [Messaging with RabbitMQ](/concepts/messaging).

### Trace
The record of one piece of work as it passes through several programs, made of [spans](#span). See
[Look inside](/run/look-inside).

### Transaction
Several changes that a database makes completely or not at all. In this project: not used, because each step saves one
document. [Wikipedia](https://en.wikipedia.org/wiki/Database_transaction). See
[Storing data in MongoDB](/concepts/documents).

## U

### Unique index
An [index](#index) that refuses a second record with the same value. In this project: it stops two products from having
the same code. See [Storing data in MongoDB](/concepts/documents).

## V

### Validator
A class with the checks that a request must pass before anything happens. See
[REST endpoints and validation](/concepts/rest-apis).

### Vite
The tool that serves the web app while you develop it and packs it for release. [vite.dev](https://vite.dev/). See
[Web app](/services/web/).

### Volume
Storage that Docker keeps apart from a container, so the data outlives it. In this project: MongoDB and RabbitMQ have one
each. [Docker](https://docs.docker.com/engine/storage/volumes/). See [Reset the data](/operations/reset).

## W

### Was price
The regular price of a product while it is on sale, shown crossed out. In the code it is `WasPrice`, and it is empty when
there is no sale. See [Product worker](/services/product-worker).

### WebSocket
A connection between a browser and a server that stays open, so both can send at any time. SignalR uses it when it can.
[MDN](https://developer.mozilla.org/docs/Web/API/WebSockets_API). See [Live updates](/concepts/real-time).

### Worker
A program that runs in the background, without a page or an address, and acts when something happens. In this project:
the Promotion worker, the Product worker and the Tagging worker. See
[Services and workers](/concepts/services-and-workers).
