# Web app

::: tip In short
The web app is everything a person sees: the storefront for visitors and the Admin area for the shop's owner. It is one
[React](https://react.dev/) program that runs in the browser and talks to the two APIs. This page covers how it starts,
how it picks which of the two to show, how it finds the APIs, and how the folder is laid out.
:::

## One shop window, one back office

A music shop has a window that anyone can look through and a back office behind a locked door. They are different rooms
in the same building, with the same lights and the same paint. The web app is that building:

- **The storefront** at `/` shows the products, their prices and their stickers. No login. See
  [The storefront](/services/web/storefront).
- **The Admin area** at `/admin` asks for a password, then lets you edit products, tags and promotions. See
  [The Admin area](/services/web/admin).

The code is in
[`src/productdetails-web`](https://github.com/fredimachado/ProductDetails/tree/main/src/productdetails-web). It is
plain JavaScript in `.jsx` files, which mix JavaScript with HTML-like markup. There is no TypeScript.

## What it is made of

| Tool | What it does here |
|---|---|
| [React](https://react.dev/learn) 19 | Builds the page from **components**, functions that return a piece of the page |
| [Vite](https://vite.dev/guide/) 8 | Serves the files while you develop, and packs them for release |
| [Apollo Client](https://www.apollographql.com/docs/react) 4 | Sends [GraphQL](/concepts/graphql) queries and keeps the answers |
| [SignalR's JavaScript client](https://learn.microsoft.com/aspnet/core/signalr/javascript-client) | Holds the connection on which the server says "something changed" |
| [Tailwind CSS](https://tailwindcss.com/docs/styling-with-utility-classes) 4 | Styles, written as short class names in the markup |

There is no router library, no state library and no form library. Two screens do not need them.

## How it starts

The browser loads `index.html`, an almost empty page with one `div` and one script. The script,
[`main.jsx`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/main.jsx), draws the
`App` component into that `div`. `App` is the whole top of the program:

```js
const client = new ApolloClient({
  link: new HttpLink({ uri: GRAPHQL_URL }),
  cache: new InMemoryCache()
});

const App = () => {
  return (
    <ApolloProvider client={client}>
      {window.location.pathname.startsWith("/admin") ? <AdminApp /> : <ProductList />}
    </ApolloProvider>
  )
}
```

Source: [`App.jsx`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/App.jsx)

1. One `ApolloClient` is created for the page. It knows the address of the GraphQL endpoint and keeps answers in
   memory.
2. `ApolloProvider` makes that client available to every component below it.
3. One line decides which half to show, from the address. This is all the routing there is.

The line is short, and it has consequences. The address is read once, so moving between the storefront and the Admin
area is a full page load. The link **View store** in the Admin area is an ordinary link, and the answers in memory start
empty after it. Any path that begins with `/admin`, even `/administrator`, shows the Admin area, and every other path
shows the storefront. There is no "page not found".

::: details What a web server must do when you publish this
There is no file called `admin` anywhere. Vite's development server answers every unknown path with `index.html`, which
is why `/admin` works on your machine
([appType](https://vite.dev/config/shared-options#apptype) in Vite's docs). A plain file server would answer 404. If you
host the result of `npm run build` yourself, configure the same fallback.
:::

## Three ways to the back end

```mermaid
flowchart TB
  subgraph B["Browser"]
    S["Storefront"]
    A["Admin area"]
  end
  S -- "GraphQL: product list" --> P["Product API"]
  P -- "SignalR: ProductsChanged" --> S
  A -- "GraphQL: product list" --> P
  A -- "REST: login, products, tags" --> P
  A -- "REST: promotions" --> Q["Promotion API"]
```

- **Reading** always goes through GraphQL. Each screen has its own query. The storefront asks for tags and
  descriptions, the promotions tab only for stock codes, names and prices.
- **Writing** always goes through [REST endpoints](/concepts/rest-apis), with a login token. Only the Admin area writes.
- **Hearing about changes** goes through a [SignalR](/concepts/real-time) connection. Only the storefront listens.

The browser never talks to MongoDB, RabbitMQ or the workers.

The web app and the APIs have different addresses, so the browser asks each API whether it accepts calls from this page
([CORS](https://developer.mozilla.org/docs/Web/HTTP/Guides/CORS)). Both APIs answer yes to everyone. That is convenient
on your machine and [too generous in a real system](/beyond/security).

## How it finds the APIs

Three lines hold every address:

```js
export const API_URL = import.meta.env.VITE_API_URL ?? "http://localhost:5076";
export const PROMOTION_API_URL = import.meta.env.VITE_PROMOTION_API_URL ?? "http://localhost:5110";
export const GRAPHQL_URL = `${API_URL}/graphql`;
```

Source: [`config.js`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/config.js)

`import.meta.env` is Vite's way of handing over settings. The AppHost sets both variables when it starts the web app.
Without them, the code uses the ports the two APIs have in their own launch settings, so it also works when you start
each piece by hand.

::: details These settings are baked in
Vite replaces `import.meta.env.VITE_API_URL` with the value while it serves or builds the files. A build made with one
address keeps it. To point it at another API, build again. For the same reason, never put a secret in a `VITE_`
variable: everyone who opens the page can read it.
:::

The port of the web app itself is in
[`vite.config.js`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/vite.config.js):

```js
server: {
  // The AppHost assigns the port via PORT; 3000 is the standalone default.
  port: Number(process.env.PORT) || 3000
}
```

## The folder

| Path | What is in it |
|---|---|
| `index.html`, `src/main.jsx`, `src/App.jsx` | The start of the program |
| `src/config.js` | The API addresses |
| `src/components/` | The storefront: list, tile, price, tags and the hook that listens for changes |
| `src/admin/` | The Admin area: login, session, API calls and the two tabs |
| `src/index.css` | Colors, sizes and the font |
| `public/images/products/` | Two pictures per product, `-sm` and `-lg`. The code uses only the small ones. |

A **hook** is a function whose name starts with `use` and that gives a component a skill, such as remembering a value
or running code when it appears ([React docs](https://react.dev/reference/react/hooks)).

## Styling

`src/index.css` defines the design once, as names: `--color-deal` is the yellow of a Save sticker, `--color-tag-flash`
the red of a flash deal. Tailwind turns each name into class names, so a component writes `bg-deal` or `text-text-muted`
and never a color code. To change the color of every Save sticker, change one line.

The font is Figtree, loaded from Google Fonts, and `index.html` loads a second stylesheet from Adobe's `use.typekit.net`.
Both need an internet connection. Without one, the page falls back to the browser's own sans-serif font.

## Run it on its own

You rarely need to, because the AppHost starts it. If you only work on the looks, start the APIs any way you like and
then:

```sh
cd src/productdetails-web
npm install
npm run dev
```

It listens on `http://localhost:3000`. `npm run lint` checks the code for mistakes, and `npm run build` writes the
packed files to `dist`. There are no automated tests for the web app. See [Run the checks](/contributing/checks).

<div class="deeper">

**Go deeper:** [The storefront](/services/web/storefront) follows a product from the query to its tile, and
[The Admin area](/services/web/admin) follows a password from the form to a token.

</div>
