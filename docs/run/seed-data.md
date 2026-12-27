# Load the sample data

::: tip In short
A new shop is empty. The script `Seed-MusicGear.ps1` fills it with twelve products and six sales. It first deletes every
product, promotion and tag that is there, so you can also use it to put a messy shop back in order. Most of the data
goes in through the two APIs, so the sales start the same way they do when an admin creates them.
:::

## What seeding is

Filling an empty system with example data is called **seeding**. Think of a shop that is about to open: before the doors
unlock, someone unpacks the boxes, puts price labels on everything and starts the opening sales.

There are two ways to do that. You can write records straight into the database, which is quick but skips every rule
and every worker. Or you can do what a person would do, through the same doors. This script mostly does the second. That
makes it a test of the whole system too: if the sales show up, the APIs, RabbitMQ, the Promotion worker and the Product
worker all did their part.

## Before you run it

- The shop is running, with an admin password set. [Run with Aspire](/run/aspire) covers both.
- You have [PowerShell 7.3 or later](/run/prerequisites#powershell).
- You can lose what is in the shop. The script deletes it without asking.

## Run it

Open PowerShell 7 (`pwsh`) in the repository root:

```powershell
./scripts/Seed-MusicGear.ps1 -AdminPassword "<admin password>"
```

The command stays in PowerShell's history, password included. To avoid that, type the password when asked and let the
script read it from an environment variable:

```powershell
$env:ADMIN_PASSWORD = Read-Host -MaskInput "Admin password"
./scripts/Seed-MusicGear.ps1
```

Keep the storefront open in a browser while it runs. The products appear without a reload, and the sale prices follow
within about ten seconds.

## What it does, step by step

1. **Logs in.** It sends the password to `POST /auth/login` and keeps the token it gets back. If the login fails, the
   script stops here and nothing has been deleted.
2. **Empties the shop.** It runs a line of JavaScript inside the MongoDB container that deletes every document in
   `Products`, `Promotions` and `ProductTags`. The collections, their indexes and the record of which migrations ran
   all stay.
3. **Adds twelve products**, one `POST /products/insert` each, at their regular prices.
4. **Creates six promotions** through the Promotion API. Each one starts one minute in the past, so it counts as begun
   the next time the Promotion worker looks.
5. **Adds the Best Seller tag** to the ukulele, written straight into MongoDB.
6. **Waits for the sales.** Every two seconds it asks the Product API for the products and counts how many have a
   "was price". When all six do, it prints a table and `Done.`

These are the sales it creates:

| Product | Regular price | Sale price | Lasts |
|---|---|---|---|
| `MG-001` Instrument Cable 3m | $20.50 | $18.90 | 47 hours |
| `MG-004` Crash Cymbal 20 inch | $99.00 | $80.00 | 30 days |
| `MG-005` Distortion Pedal | $89.00 | $79.90 | 30 days |
| `MG-008` Drumsticks | $14.00 | $11.00 | 47 hours |
| `MG-010` Dynamic Microphone | $95.00 | $86.00 | 30 days |
| `MG-011` Guitar T-Shirt | $29.00 | $24.00 | 47 hours |

A sale with less than two days to go gets a **Flash Deal** tag. That is why three of them last 47 hours. Two days
after you seed, those three sales are over and their prices are back to normal. Run the script again to bring them
back.

::: details What the script skips by writing to MongoDB directly
Two of its steps go around the APIs.

**Deleting** has no other way. Neither API has an endpoint that deletes a product, a promotion or a tag record.
Because the deletion sends no signal, an open storefront keeps showing the old products until the first new one is
added.

**The Best Seller tag** could go through `POST /products/tags/assign`, the endpoint that the Admin area uses. The
script writes the document itself, in the shape that the Product API would store. So the ukulele's tag proves nothing
about that endpoint.
:::

## Options

| Parameter | Default | Use it when |
|---|---|---|
| `-AdminPassword` | The `ADMIN_PASSWORD` environment variable | Always, unless the variable is set |
| `-ApiUrl` | `http://localhost:5076` | The Product API runs on another address |
| `-PromotionApiUrl` | `http://localhost:5110` | The Promotion API runs on another address |
| `-TimeoutSeconds` | `90` | Your machine needs longer to apply the sales |

The script finds the database by looking for a running container whose name starts with `mongodb-`. With two copies of
the shop running, it takes the first one it finds.

## When it stops with an error

| What you see | What it means |
|---|---|
| `Pass -AdminPassword or set ADMIN_PASSWORD` | You gave no password |
| A connection error at the login | The Product API is not running, or runs on another address |
| Status 401 at the login | The password is wrong |
| Status 429 at the login | More than five login attempts in a minute. Wait a minute |
| Status 503 at the login | The AppHost has no admin password. Set one and start it again |
| `MongoDB container not found` | No running container has a name that starts with `mongodb-` |
| `mongosh failed with exit code` | The script reached the container but not the database |
| `Only <n> of 6 promotions were applied` | Time ran out before every sale price changed |

In the first six cases nothing has been deleted. After the last two, the shop may be half filled. Fix the cause and run
the script again, because it always starts by emptying the shop.

For `mongosh failed`, first check the [development certificate](/run/prerequisites#trust-the-development-certificate).
The script always connects with encryption. Without a certificate, Aspire starts MongoDB without it, and the two cannot
talk.

For the last one, look at the Promotion worker and the Product worker on the dashboard. The message itself names the
tagging worker, but the script counts prices, and those come from the Product worker. With only the Tagging worker
stopped, the script says `Done.`, and the sales have no Save badges.

<div class="deeper">

**Go deeper:** [Follow one promotion](/guide/follow-a-promotion) tells what happens between steps 4 and 6.
[Reset the data](/operations/reset) shows the other ways to start over. The script is
[`Seed-MusicGear.ps1`](https://github.com/fredimachado/ProductDetails/blob/main/scripts/Seed-MusicGear.ps1).

</div>
