# The storefront

::: tip In short
The storefront is one page with one list. It asks the Product API for the products, draws a tile for each, and then
listens. When the API says that something changed, it asks for the whole list again. This page follows a product from
the query to its tile, and then shows what the page does when a sale starts, when the connection drops and when the API
is away.
:::

## A shelf that relabels itself

In a real shop, a shelf label shows the name and the price. During a sale somebody sticks a yellow "Save $1.60" on it
and crosses out the old price. A customer who stands in front of the shelf sees the new label the moment it is there.

The storefront does the same on a screen. A visitor who has the page open sees a sale begin without pressing refresh.

![The storefront with twelve product tiles. Six show a crossed-out regular price and a yellow Save sticker, and three of those also have a red Flash Deal flag](/images/storefront.png)

## One question

[`ProductList.jsx`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/components/ProductList.jsx)
sends one [GraphQL](/concepts/graphql) query, a request that names the fields it wants back:

```graphql
{
  products {
    description
    image
    name
    price
    wasPrice
    stockcode
    tags {
      category
      kind
      text
      value
    }
  }
}
```

`price` is what the visitor pays now. `wasPrice` is the regular price, and it has a value only during a sale. The
storefront never works out whether something is on sale. It shows a crossed-out price if there is one.

The component sends the query with `useQuery`, a hook from Apollo Client, and handles the three things that can come
back:

```js
const { data, loading, error, refetch } = useQuery(PRODUCTS_QUERY);
useProductsChanged(() => refetch());

if (loading && !data) return "Loading...";
if (error) return <pre>{error.message}</pre>
```

- **Nothing yet:** the word "Loading...". The check `!data` matters. When the list is fetched again later, the old tiles
  stay on the screen until the new ones are here, so the page does not flicker.
- **An error:** the message as plain text, in place of the tiles. This also happens when the list was already on the
  screen and only fetching it again failed.
- **Data:** the heading "Music gear" and a grid of tiles, in the order the API returned them. Neither the page nor the
  API sorts, so the order is whatever MongoDB gives back.

## One tile

[`ProductTile.jsx`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/components/ProductTile.jsx)
draws, from top to bottom: the picture, a flag in its top right corner, the price, the offer stickers and the name.

```mermaid
flowchart TB
  L["ProductList: query and grid"] --> T["ProductTile: one per product"]
  T --> F["ProductTagTop: the flag on the picture"]
  T --> P["ProductPrice: price and old price"]
  T --> O["ProductTag: the yellow offer sticker"]
  L --> H["useProductsChanged: listens for changes"]
```

The picture comes from the web app's own files. The product stores only a short name such as `cable`, and the tile
builds `images/products/cable-sm.png` from it. If no such file exists, the browser shows its broken-image icon and the
product's name. The API refuses an empty image name, but it cannot know which files exist. So this can really happen
when a product is added through the API.

[`ProductPrice.jsx`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/components/ProductPrice.jsx)
splits the price so that the dollars are large and the cents small:

```js
const [dollars, cents] = price.toFixed(2).split(".");
```

A [screen reader](https://developer.mozilla.org/docs/Glossary/Screen_reader), a program that reads the page aloud,
would stumble over three separate pieces. So the paragraph carries the whole price in an `aria-label`, and the
crossed-out price starts with the word "Was", which is hidden from the eye and read aloud.

## Which stickers appear

A product can have several tags, and a tile has room for few.
[`productTags.js`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/components/productTags.js)
decides. It is the only place in the storefront with a rule in it:

```js
// Flag slot: top-right of the image, one per card, highest priority first.
export const FLAG_COLORS = {
  FlashDeal: 'bg-tag-flash',
  Clearance: 'bg-tag-clearance',
  BestSeller: 'bg-tag-bestseller',
  New: 'bg-tag-new',
};

// Offer slot: under the price, at most two.
const OFFER_CATEGORIES = ['Save'];
const MAX_OFFERS = 2;
```

- **The flag** is a single tag. If a product is a best seller and a flash deal at once, only **Flash Deal** shows,
  because it comes first in the list. The Best Seller tag is still stored and comes back into view when the deal ends.
- **The offers** are the yellow stickers under the price, two at most. Only `Save` counts today, so there is normally one.
  Two can appear if the tag of an earlier sale was never switched off, because the message that should do it was lost.
- **A category that is in neither list** shows nothing. A new kind of tag can be added on the server first, and old
  pages ignore it until the web app learns about it.

The words on the sticker come from the server, in `tag.text`. The page picks only the place and the color.

::: details Why the sticker and the price agree on the dollar sign
The page writes `$` in front of every price itself. The text `Save $1.60` is made by the Product API. The API writes the
same sign and always uses a point for the cents, whatever the language settings of its machine. Otherwise, on a machine
set to Brazilian Portuguese, the sticker could read `Save $1,60` next to a price of `$18.90`. The code that makes the
text is
[`TagText.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/GraphQL/ProductTags/TagText.cs).
:::

## Listening for changes

[`useProductsChanged.js`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/components/useProductsChanged.js)
holds a [SignalR](/concepts/real-time) connection to the Product API open for as long as the page is:

```js
let timer;
const notify = () => {
  clearTimeout(timer);
  timer = setTimeout(() => latest.current(), 300);
};
const connection = new HubConnectionBuilder()
  .withUrl(`${API_URL}/hubs/products`, { withCredentials: false })
  .withAutomaticReconnect()
  .build();
connection.on("ProductsChanged", notify);
connection.onreconnected(notify);
connection.start().catch((err) => console.warn("Product updates unavailable:", err));
```

**The signal carries no data.** `ProductsChanged` means "something is different, look again". It does not say what. The
page answers by sending its one query again, so there is only one way for a price to reach the screen.

**A burst becomes one question.** When a sale starts, the Product worker changes the price and the Tagging worker changes
the tags, and each announces it. The page waits until 300 milliseconds have passed without another signal, and only then
asks. Waiting for a quiet moment like this is called
[debouncing](https://developer.mozilla.org/docs/Glossary/Debounce). The clock starts again with every signal, so a very
long stream of signals closer together than that would hold the refresh back until it ends.

**Coming back counts as a signal.** While the connection is down, signals are lost, because the server does not keep them
for anyone. So after a reconnect the page asks once, in case it missed something.

### A sale, seen from the page

```mermaid
sequenceDiagram
  participant W as Workers
  participant A as Product API
  participant S as Storefront
  W->>A: price changed
  A->>S: ProductsChanged
  Note over S: wait 300 ms
  W->>A: tags changed
  A->>S: ProductsChanged
  Note over S: wait 300 ms again
  S->>A: products query
  A-->>S: new prices and tags
```

If the second signal comes later than that, the page asks twice. For a moment the tile then shows the lower price
without its Save sticker, or the sticker with its flag before the price has dropped. The next refresh puts it right.
[Eventual consistency](/concepts/consistency) explains why the project accepts this.

## When the connection fails

| What happens | What the visitor sees |
|---|---|
| The connection drops for a short time | Nothing. SignalR tries again at once, then after 2, 10 and 30 seconds. After a success the page refreshes the list. |
| All four attempts fail | The prices stay as they are and the page no longer listens. Reloading helps. |
| The API is away when the page opens | An error text instead of the products. The page does not try again by itself. |
| Only the live connection cannot be opened | The products show, without live updates. The browser's console says "Product updates unavailable:". |

`withAutomaticReconnect` covers a connection that once worked. It does not repeat a first attempt that failed, and this
code does not either. In none of these cases does the page tell the visitor that it may be out of date. A real shop
would add a small notice and keep trying.

::: details A warning in the console while developing
In development, [React's StrictMode](https://react.dev/reference/react/StrictMode) mounts each component, unmounts it
and mounts it again, to bring forgotten cleanup to light. The first connection is stopped while it is still starting, so
"Product updates unavailable:" can appear in the console once even when all is well. A build for release does not do
this.
:::

## Two details worth knowing

- **Tiles do not lead anywhere.** There is no page for a single product. The API can answer for one product, and the
  storefront does not ask.
- **The Admin area does not listen.** Only the storefront uses this hook. See [The Admin area](/services/web/admin) for
  how that page refreshes.

<div class="deeper">

**Go deeper:** [The products hub](/services/api/live-updates) shows the server's side of the connection, and
[The GraphQL side](/services/api/graphql) shows how the API answers the query.

</div>
