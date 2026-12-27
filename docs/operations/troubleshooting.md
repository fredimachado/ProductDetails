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

- **Symptom.** `mongodb` runs but stays **Unhealthy** on the dashboard. The migration job, the APIs and the workers stay
  on **Waiting**.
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
  2. The Promotion worker is not running, or its passes fail because RabbitMQ or MongoDB is away. Then its log says
     "Promotion pass failed."
  3. The Product worker was not listening when the sale was announced, or it refused the message.
- **Fix.** Start the part that is stopped. In the second case the sale then appears by itself. In the third, use
  [Lost messages](/operations/lost-messages) to repair it.

### A promotion for next week does not appear now

- **Cause.** That is how it should be. The Promotion worker announces a promotion when its start time has come.
- **Fix.** None needed. To start a sale now, send a start time that has already passed.

### A "Save" badge at the regular price, or a sale without a badge

- **Cause.** One of the two workers missed the message. For a few moments after a start or an end this is normal,
  because they work independently.
- **Fix.** If it stays, find out which worker missed what, and [repair it](/operations/lost-messages#repair-it).

### Stop says OK, and the sale stays

- **Cause.** For up to ten seconds, this is normal. After that, either the Promotion worker is stopped, or the end was
  announced before and the Product worker missed it.
- **Fix.** Start the Promotion worker. If it was running all along, follow
  [A lost end](/operations/lost-messages#a-lost-end-the-sale-stays). Clicking **Stop** again changes nothing.

### "overlaps with new promotion", and nothing is on sale

- **Cause.** Another promotion for the product covers part of the same time. It may be planned for later, or it was
  refused or lost at its start. The Admin area does not show either kind.
- **Fix.** List them in a [MongoDB shell](/run/look-inside) with `db.Promotions.find({ Stockcode: "MG-002" })`. End the
  new one before the other starts, or repair the lost one. A promotion whose `PublishedDateUtc` is `null` has not
  started yet. If the product does not carry its id in `PromotionId` either, you can delete it with
  `db.Promotions.deleteOne({ _id: "<promotion id>" })`.

### "is already on sale", right after you stopped the sale

- **Cause.** **Stop** only moves the promotion's end. The price is still the sale price until the workers have acted.
- **Fix.** Wait about ten seconds and try again.

### "must be lower than its regular price"

- **Cause.** The promotional price is the same as the regular price, or higher. During a sale the regular price is the
  one that is crossed out. Somebody may also have changed it since you opened the form.
- **Fix.** Click **Refresh** to see the current price, and choose a lower one.

## The storefront

### Prices change only after a reload

- **Cause, most likely first.**
  1. The page lost its connection for more than about 40 seconds, or was opened while the Product API was down. It does
     not try again after that.
  2. The Product API has lost its connection to RabbitMQ. It answers requests, but it does not hear that a sale has
     begun or ended.
- **Fix.** Reload the page. In the second case, start RabbitMQ again. The API reconnects by itself.

### Prices and badges show dollars, whatever your settings

- **Cause.** The dollar sign is part of the code. The web app writes it in front of the prices, and
  [`TagText.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/GraphQL/ProductTags/TagText.cs)
  in the Product API writes it into the **Save** badge. Neither asks which language your computer uses.
- **Fix.** For another currency, change both places. They have to match, because they stand next to each other.

### A product has a broken picture

- **Cause.** Its `image` does not match a file in the web app. The API refuses an empty name and accepts any
  other text.
- **Fix.** Edit the product in the Admin area and choose a picture from the list.

## A worker stops right after it starts

- **Symptom.** The program ends while it is starting, and its log names `RESOURCE_LOCKED`.
- **Cause.** A second copy of the same worker is running and already has the queues. Each queue belongs to one
  connection, so RabbitMQ refuses the newcomer. A second Product API ends in the same way.
- **Fix.** Stop the other copy, then start the one you want to keep. Then check the sales that changed in the meantime.

## The seed script stops

[Load the sample data](/run/seed-data) explains each of its errors. The one that puzzles people most is "mongosh failed".
The script connects to MongoDB with encryption, and Aspire turns that on only if your machine has a
[development certificate](/run/prerequisites). Create one with `dotnet dev-certs https --trust` and restart the shop.

<div class="deeper">

**Go deeper:** [What happens when a part fails](/operations/failures) explains the behavior behind these entries.
[Break it yourself](/run/break-it) lets you cause several of them on purpose.

</div>
