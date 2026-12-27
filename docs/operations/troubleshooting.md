# Troubleshooting

::: tip In short
Each entry on this page has a symptom, its cause and a fix. All of them come from how the code and its setup really
work. Most problems turn out to be one program that is not running, so start by looking at that.
:::

## First, see what is running

If the bread is not on the shelf, ask first whether the baker came in. Open the
[Aspire dashboard](/run/look-inside) and check three things:

1. **Resources.** Both containers and every program should be running, except `productdetails-dbmigration`, which
   finishes and stays finished.
2. **Structured logs.** Filter by errors. "Error while handling message." means that a worker dropped a message, and the
   entry says why.
3. **RabbitMQ's queues,** at `http://localhost:45672`. There should be five. A missing one belongs to a program that is
   not listening.

## Starting the shop

### The containers do not start

- **Symptom.** `mongodb` and `rabbitmq` do not get to a running state, and everything else waits.
- **Cause.** Docker is not running.
- **Fix.** Start Docker Desktop or the Docker service, check it with `docker info`, and start the shop again.

### A port is already in use

- **Symptom.** One part does not start, and a log says that an address or port is already in use.
- **Cause.** The project uses fixed ports for the APIs (5076 and 5110), MongoDB (57017) and RabbitMQ (55672 and 45672).
  Something else has one of them. Often it is a second copy of this project.
- **Fix.** Stop the other program. [Ports and URLs](/reference/ports) lists every port and where it is set.

### A program fails when you start it without Aspire

- **Symptom.** You run one project with `dotnet run`, and it stops with "ADMIN_JWT_SIGNING_KEY must be set to at least 32
  UTF-8 bytes.", with an error about `connectionString`, or after a while because it cannot reach RabbitMQ or MongoDB.
- **Cause.** The AppHost normally hands every program its addresses, passwords and keys. Without it, some have no address
  at all, and others look for MongoDB and RabbitMQ on their standard ports, not on the ones the AppHost uses.
- **Fix.** Start the AppHost. To run a program by itself, give it the values as environment variables.
  [Configuration](/reference/configuration) lists them.

### MongoDB refuses every program

- **Symptom.** The programs stop at the start, and their logs say that the authentication failed.
- **Cause.** Aspire's secrets were deleted and MongoDB's volume was kept. Aspire made a new password, and the
  database still has the old one.
- **Fix.** Remove the volume as well, which deletes the data. [Reset the data](/operations/reset#everything-from-zero)
  has the commands.

### The shop is empty, and it was not before

- **Symptom.** Products are gone after you moved, renamed or cloned the repository folder.
- **Cause.** The names of the Docker volumes depend on the folder of the AppHost. The new folder got new, empty ones.
- **Fix.** Move the folder back, or [load the sample data](/run/seed-data) again.

## The Admin area

### "Admin login is disabled on this server"

- **Cause.** No admin password is set, so the site is read-only.
- **Fix.** [Set the password](/run/aspire), then stop the AppHost and start it again. The APIs read it only when they
  start.

### "Too many attempts, wait a minute", with the right password

- **Cause.** The API allows five login requests a minute from one address, and it counts the correct ones too. The seed
  script's login counts as well.
- **Fix.** Wait a minute. Restarting the Product API also clears the count.

### The login form comes back while you work

- **Cause.** The token is an hour old, the signing key has changed, or the server no longer has a password. The first is
  the usual one.
- **Fix.** Log in again. What you typed into the open form is lost.

## Sales

### "Promotion created", and the price does not change

- **Cause, most likely first.**
  1. Ten seconds have not passed yet.
  2. The Promotion worker is not running. An error with RabbitMQ or MongoDB ends it.
  3. The Product worker was not listening when the sale was announced, or it refused the message.
- **Fix.** Start the worker that is stopped. In the second case the sale then appears by itself, unless a RabbitMQ
  failure ended the worker. The first sale that was due then counts as announced and was not. In that case, and in the
  third, use [Lost messages](/operations/lost-messages) to repair it.

### A promotion for next week does not appear now

- **Cause.** That is how it should be. The Promotion worker announces a promotion when its start time has come.
- **Fix.** None needed. To start a sale now, send a start time that has already passed.

### A "Save" badge at the regular price, or a sale without a badge

- **Cause.** One of the two workers missed the message. For a few moments after a start or an end this is normal, because
  they work independently.
- **Fix.** If it stays, see [Only one worker missed the start](/operations/lost-messages#only-one-worker-missed-the-start).

### Stop says OK, and the sale stays

- **Cause.** For up to ten seconds, this is normal. After that, either the Promotion worker is stopped, or the end was
  announced before and the Product worker missed it.
- **Fix.** Start the Promotion worker. If it was running all along, follow
  [A lost end](/operations/lost-messages#a-lost-end-the-sale-stays). Clicking **Stop** again changes nothing.

### "overlaps with new promotion", and nothing is on sale

- **Cause.** Another promotion for the product covers part of the same time. It may be planned for later, or it was
  refused or lost at its start. The Admin area does not show either kind.
- **Fix.** List them in a [MongoDB shell](/run/look-inside) with `db.Promotions.find({ Stockcode: "MG-002" })`. End the
  new one before the other starts, or repair the lost one. A promotion whose `PublishedDateUtc` is `null` has not touched
  the product yet, so you can delete it with `db.Promotions.deleteOne({ _id: "<promotion id>" })`.

### "is already on sale", right after you stopped the sale

- **Cause.** **Stop** only moves the promotion's end. The price is still the sale price until the workers have acted.
- **Fix.** Wait about ten seconds and try again.

## The storefront

### Prices change only after a reload

- **Cause, most likely first.**
  1. The page lost its connection for more than about 40 seconds, or was opened while the Product API was down. It does
     not try again after that.
  2. The Product API is running but not subscribed. Its log has "There was an error while subscribing to RabbitMQ." This
     happens when a second copy of it is running.
- **Fix.** Reload the page. In the second case, stop the other copy and restart the Product API.

### The Save badge shows another currency

- **Cause.** The Product API writes the badge with the regional settings of the machine it runs on. The prices come from
  the web app, always with a dollar sign.
- **Fix.** It is only a difference in display. To change it, set the culture in the API, or let the web app format the
  amount from the tag's `value`.

### A product has a broken picture

- **Cause.** Its `image` does not match a file in the web app. The API accepts any text there.
- **Fix.** Edit the product in the Admin area and choose a picture from the list.

## A worker is running and does nothing

- **Symptom.** The dashboard shows it as running, sales are announced, and its log has no "Received" entries.
- **Cause.** It could not create its queues at the start. The log says "There was an error while subscribing to
  RabbitMQ." Usually a second copy of the same worker already has them, because each queue belongs to one connection.
- **Fix.** Stop the second copy, then restart the one you want to keep. It subscribes only when it starts. Then check the
  sales that changed in the meantime.

## The seed script stops

[Load the sample data](/run/seed-data) explains each of its errors. The one that puzzles people most is "mongosh failed".
The script connects to MongoDB with encryption, and Aspire turns that on only if your machine has a
[development certificate](/run/prerequisites). Create one with `dotnet dev-certs https --trust` and restart the shop.

<div class="deeper">

**Go deeper:** [What happens when a part fails](/operations/failures) explains the behavior behind these entries.
[Break it yourself](/run/break-it) lets you cause several of them on purpose.

</div>
