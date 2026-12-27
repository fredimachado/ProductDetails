# The Admin area

::: tip In short
The Admin area is the back office at `/admin`. After a login it shows two tabs: one to add and edit products and their
tags, one to start and stop promotions. It holds no rules of its own that matter. The APIs check everything again. This
page follows the password, the token and each kind of change, and shows what happens when the token runs out in the
middle of your work.
:::

## The key to the back office

At the shop's back door you say the password once and get a day pass. From then on you show the pass, not the password.
The pass has an end time printed on it, and nobody can extend it.

Here the pass is a **token**, a signed piece of text that proves you logged in. It is valid for one hour.
[Login and tokens](/concepts/authentication) explains how it is made. This page shows what the web app does with it.

![The Admin area with the Products tab open: a table with picture, stock code, name, price, regular price, tags and an Edit button for each of the twelve products](/images/admin.png)

## The files

| File | What it does |
|---|---|
| [`AdminApp.jsx`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/admin/AdminApp.jsx) | Shows the login form or the two tabs, and ends the session |
| [`LoginForm.jsx`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/admin/LoginForm.jsx) | The password form |
| [`session.js`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/admin/session.js) | Saves, reads and deletes the token |
| [`adminApi.js`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/admin/adminApi.js) | Every call that changes something, and the error handling |
| [`ProductsAdmin.jsx`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/admin/ProductsAdmin.jsx), `ProductForm.jsx`, `ProductTagsCell.jsx`, `productImages.js` | The Products tab |
| [`PromotionsAdmin.jsx`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/admin/PromotionsAdmin.jsx) | The Promotions tab |

## Logging in

The form sends the password to `POST /auth/login` on the Product API. If the password is right, the answer holds a token
and the time it runs out:

```json
{
  "token": "eyJhbGciOiJIUzI1NiIs...",
  "expiresAtUtc": "2026-12-27T15:30:00+00:00"
}
```

The page saves both in
[session storage](https://developer.mozilla.org/docs/Web/API/Window/sessionStorage), a small store that belongs to one
browser tab. It survives a reload and is gone when the tab closes. A second tab has to log in again. The password is
not saved anywhere.

When the login fails, `adminApi.js` turns the status code into a sentence:

| Status | What the form says |
|---|---|
| 401 | Wrong password |
| 429 | Too many attempts, wait a minute |
| 503 | Admin login is disabled on this server |

The last one means that the server was started without an admin password. See [Login](/services/api/login).

## Sending a change

Every change goes through one function, `postJson`. Before it sends anything, it looks at the saved session again:

```js
if (token !== undefined) {
  // Read storage again so expiry is checked at the time of the request.
  const session = loadSession();
  if (session?.token !== token) {
    notifyUnauthorized(!session);
    throw new AdminApiError(0, ["Your admin session is no longer valid"]);
  }
  headers.Authorization = `Bearer ${token}`;
}
```

`loadSession` returns nothing for a token that has run out, so an expired one never leaves the browser. Otherwise the
token travels in the `Authorization` header, and the API checks it.

If the API refuses the change, the function looks for the best explanation it can find:

```js
const error = await response.json().catch(() => null);
const messages = Object.values(error?.errors ?? {}).flat();
throw new AdminApiError(
  response.status,
  messages.length ? messages : [error?.reason ?? `HTTP ${response.status}`],
);
```

The APIs have two shapes of error. A form that breaks a simple rule comes back with a list under `errors`. A shop rule
that says no, such as a second promotion in the same week, comes back with one sentence under `reason`, and so does
an unexpected error. An answer with neither shows as its number, such as `HTTP 404`. [REST endpoints](/reference/rest-endpoints) lists them all.

## When the token runs out

```mermaid
stateDiagram-v2
  [*] --> LoggedOut
  LoggedOut --> LoggedIn: right password
  LoggedIn --> LoggedOut: Logout
  LoggedIn --> Expired: window gets focus after an hour
  LoggedIn --> Expired: a change is sent after an hour
  LoggedIn --> LoggedOut: an API answers 401 or 403
  Expired --> LoggedIn: right password
```

There is no timer. The page notices an expired token at one of two moments: when you come back to the browser window,
or when you try to save something. It then deletes the session and shows the login form with "Your session expired, log
in again". Whatever you had typed into an open form is lost. If you reload the page instead, the login form comes up without
that message.

If an API answers 401 or 403, the session also ends, but the login form shows no message. This happens, for example,
when the server was restarted without an admin password. The token still looks fine to the browser, and the server no
longer accepts any.

The two parts of the page find out through a browser event named `productdetails-admin-unauthorized`. The function that
talks to the API sends it, and `AdminApp` listens. That way each tab does not need its own code for "you are logged
out".

::: details Logging out does not cancel the token
**Logout** deletes the token from the browser. The server keeps no list of tokens, so a copy of it would still work
until its hour is over. [Security in a real system](/beyond/security) covers this, and also why a token in session
storage can be read by any script that runs on the page.
:::

## The Products tab

The table comes from the same GraphQL list that the storefront uses, with `fetchPolicy: "network-only"`: opening the tab
always asks the server and never shows an old answer first.

**Adding and editing** use one form.

- The **stock code** cannot be changed once the product exists, because everything else refers to it.
- The **image** is chosen from twelve names in `productImages.js`. The list is written by hand, so a new picture file
  needs a line there too.
- The **price** field is called "Regular price" and shows `wasPrice ?? price`. During a sale you edit the regular price,
  and a note under it says which sale price is kept. The new regular price must stay above the sale price, or the API
  refuses it.
- When adding, the form first looks for the stock code in the list on the screen. The API checks too. The first check
  only saves a trip.

**Tags** are changed right in the table. You can add and remove **New**, **Best Seller** and **Clearance**. **Save** and
**Flash Deal** appear without a remove button, because they belong to a promotion, and the Tagging worker owns them.

After each change, the page asks for the list again. While a tag is being saved, or while the form is open, the tag
controls in every row are switched off.

## The Promotions tab

The left side is a form with three fields: product, promotional price and end. The right side lists what is on sale now.

The page has no list of promotions, because neither API offers one. It works from the products: a product with a
`wasPrice` is on sale. That has effects you can see:

- The form offers only products that are not on sale.
- **On sale now** cannot show when a sale ends, and it does not show a promotion that has been saved and is waiting for
  its turn.

The form checks three things before it sends: a product is chosen, the price is lower than the current one, and the end
is in the future. The price check is worth noticing, because the Promotion API does not make it. A promotional price
above the regular one, sent without this form, is accepted and fails later, in the workers. See
[Promotion API](/services/promotion-api).

A promotion always starts now:

```js
await createPromotion(token, {
  stockcode: product.stockcode,
  promotionalPrice: price,
  startDateUtc: now.toISOString(),
  endDateUtc: end.toISOString(),
});
```

`now` is the clock of the browser's computer. To plan a sale for next week, you have to
[call the API yourself](/run/try-it). The end defaults to seven days from now. You enter it in your own time zone, and
`toISOString` turns it into UTC, the world's shared clock time.

### Why nothing changes when you click

**Create promotion** answers quickly with "Promotion created", and the table on the right stays as it was. Saving a
promotion only writes it down. The Promotion worker finds it on its next pass, up to ten seconds later, and then the
price changes. **Stop** works the same way in the other direction.

The Admin area does not hear about it, since only the storefront listens for changes. Click **Refresh** to see the new
state. Until you do, the form still offers a product whose sale has begun, and the **Stop** button of a finished sale is
still there. Clicking either is harmless: the API answers with a sentence that explains why not.

<div class="deeper">

**Go deeper:** [Follow one promotion](/guide/follow-a-promotion) shows everything that happens after the click, and
[Work on a timer](/concepts/scheduled-work) explains the ten seconds.

</div>
