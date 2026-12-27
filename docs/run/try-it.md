# Try it out

::: tip In short
This is a guided tour of the running shop. You look at the storefront, log in to the Admin area, change a price, give a
product a label, and start and stop a sale while the storefront is open next to it. At the end you do the same without
the web pages: a question in GraphQL, and a change through REST with a token.
:::

## Before you start

You need the shop [running](/run/aspire) with an admin password, and the [sample data](/run/seed-data) loaded. The
tour uses the products from the script. If you changed them, run the script again to put them back.

Open the web app in **two** browser windows and place them side by side. Its address is on the dashboard, on the
`productdetails-web` row. Keep the storefront in one. In the other, add `/admin` to the address.

## 1. Look around the storefront

Under the heading **Music gear** you see twelve products.

- **Instrument Cable 3m** costs $18.90. Its regular price, $20.50, is crossed out. A yellow badge says "Save $1.60",
  and a flag in the corner says "Flash Deal".
- **Crash Cymbal 20 inch** is on sale too, but has no flag. Its sale lasts 30 days, and only a sale with less than two
  days to go is a flash deal.
- **Ukulele** has a "Best Seller" flag and no sale.

That is the whole storefront. The tiles are not links.

::: details The badge shows another currency
The badge's text is written by the Product API, which formats the amount with the regional settings of the machine it
runs on. The prices are formatted by the web page, always with a dollar sign. On a machine set to Brazilian Portuguese,
for example, the badge says "R$" next to a price in "$". The numbers are the same.
:::

## 2. Log in to the Admin area

1. The second window shows **Admin login**. Type the password you set for the AppHost and click **Log in**.
2. You see the **Products** tab: a table with every product's price, its "was price" during a sale, and its tags.

You stay logged in for one hour, in this browser tab only. A new tab asks for the password again. If the page says
"Admin login is disabled on this server", the AppHost has no password. [Run with Aspire](/run/aspire#set-the-admin-password)
shows how to set one.

## 3. Change a price

1. On the `MG-009` row, Guitar Cable 3m, click **Edit**. A form titled **Edit MG-009** opens above the table.
2. Change **Regular price** from 9 to 9.5 and click **Save product**.
3. Look at the storefront. The cable costs $9.50, and you did not reload the page.

This change is immediate because only one program is involved. The Product API saves the product and signals every open
storefront itself.

Now try a product that is on sale:

1. Click **Edit** on `MG-001`. The form shows the regular price, 20.5, and a note that the product is on sale for
   $18.90 and that the sale price is kept.
2. Change **Regular price** to 18 and click **Save product**. The Product API refuses, and the form shows why: the
   regular price must be higher than the current sale price.
3. Click **Cancel**.

## 4. Give a product a label

1. On the `MG-002` row, Electric Guitar Strings, open the **Add tag** list and choose **Clearance**. The storefront
   shows a "Clearance" flag on the strings.
2. On the `MG-006` row, the ukulele, add **New**. The Admin table shows both tags, but the storefront still shows only
   "Best Seller". There is room for one flag per product, and the web app picks the first of these that the product
   has: Flash Deal, Clearance, Best Seller, New.
3. Click the **×** on both tags you added to remove them.

An admin can add and remove three labels: **New**, **Best Seller** and **Clearance**. **Save** and **Flash Deal** have
no ×, because they belong to a sale.

## 5. Start a sale

1. Click the **Promotions** tab.
2. Under **Create promotion**, open **Product** and choose Electric Guitar Strings. The list has only products that
   are not on sale.
3. Type `9` as the **Promotional price**. Leave **End (local time)** as it is, one week from now.
4. Click **Create promotion**. The page says "Promotion created. The sale price appears once the promotion worker applies
   it, usually within about 10 seconds."
5. Watch the storefront. Within about ten seconds the strings change to $9.00, with $12.00 crossed out and a "Save $3.00"
   badge.
6. Back in the Admin window, click **Refresh** next to **On sale now**. The strings are in the list. The Admin area
   does not update by itself.

What you waited for in step 5 is the Promotion worker, which looks for new promotions every 10 seconds.
[Follow one promotion](/guide/follow-a-promotion) tells the rest.

## 6. Stop the sale

1. On the strings' row under **On sale now**, click **Stop**. The page says "Promotion stopped. The regular price
   returns once the promotion worker reverts it, usually within about 10 seconds."
2. Watch the storefront. The strings go back to $12.00, and the badge disappears.
3. Click **Refresh**. The row is gone.

## 7. Make a flash deal

Start another sale on the strings, and this time set **End (local time)** to tomorrow. The strings get the red
"Flash Deal" flag as well as the badge. Stop the sale when you are done.

The decision is made once, when the sale begins. A sale that starts with a week to go does not turn into a flash deal
when its last day comes.

## 8. Ask with GraphQL

The storefront gets its data with [GraphQL](/concepts/graphql), and you can ask the same way. Open
`http://localhost:5076/graphql` in a browser. The Product API serves
[Nitro](https://chillicream.com/docs/nitro/) there, a page for writing and sending queries. Create a document, paste
this and run it:

```graphql
query {
  product(stockcode: "MG-001") {
    name
    price
    wasPrice
    tags {
      category
      text
    }
  }
}
```

The answer has the same shape as the question:

```json
{
  "data": {
    "product": {
      "name": "Instrument Cable 3m",
      "price": 18.9,
      "wasPrice": 20.5,
      "tags": [
        { "category": "Save", "text": "Save $1.60" },
        { "category": "FlashDeal", "text": "Flash Deal" }
      ]
    }
  }
}
```

Remove `wasPrice` from the query and send it again. It is gone from the answer too. No login is needed, because everyone
may read the catalog.

## 9. Change something with REST

Every change that an admin makes goes through a REST endpoint and needs a [token](/concepts/authentication), a signed
pass that you get by logging in. This does step 4 again, without the Admin area:

::: code-group
```powershell [PowerShell]
$api = "http://localhost:5076"
$json = "application/json"

$login = Invoke-RestMethod "$api/auth/login" -Method Post -ContentType $json `
    -Body '{ "password": "<admin password>" }'
$headers = @{ Authorization = "Bearer $($login.token)" }

Invoke-RestMethod "$api/products/tags/assign" -Method Post -ContentType $json `
    -Headers $headers -Body '{ "stockcode": "MG-002", "category": "Clearance" }'
```
```sh [Bash]
API=http://localhost:5076

curl -X POST $API/auth/login -H "Content-Type: application/json" \
  -d '{ "password": "<admin password>" }'

# Copy the token from the answer.
TOKEN="<token>"

curl -X POST $API/products/tags/assign -H "Content-Type: application/json" \
  -H "Authorization: Bearer $TOKEN" \
  -d '{ "stockcode": "MG-002", "category": "Clearance" }'
```
:::

The flag appears on the storefront. Send the second request without the `Authorization` header and the API answers
`401 Unauthorized`. Send the category `Save` and it answers `400`, with the message "Category must be one of New,
BestSeller, Clearance." To take the flag off again, send the same body to `/products/tags/remove`.

::: details The same with Swagger
Each API also serves [Swagger](https://swagger.io/tools/swagger-ui/), a page that lists its endpoints and lets you send
requests from the browser: `http://localhost:5076/swagger` for the Product API and `http://localhost:5110/swagger` for
the Promotion API. Send your password to `POST /auth/login` on the first one, copy the token from the answer, click
**Authorize** and paste it. The token works on both pages, but you have to paste it on each.
:::

## Put it back

Run the [seed script](/run/seed-data) again whenever you want the original twelve products back.

<div class="deeper">

**Go deeper:** [Look inside](/run/look-inside) shows the messages and records behind each step, and
[Break it yourself](/run/break-it) stops parts of the shop while you use it. [REST endpoints](/reference/rest-endpoints)
and [GraphQL schema](/reference/graphql-schema) list everything the APIs offer.

</div>
