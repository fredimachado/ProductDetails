# Live updates

::: tip In short
When a price changes, an open storefront shows it without a reload. The server sends a short signal over a connection
that stays open, and the browser fetches the products again. The signal carries no data at all. This page explains why
that is a good idea, how the browser copes with many signals at once, and what happens when the connection breaks.
:::

## The bell on the counter

A customer in the music shop is reading the price board. In the back, someone changes a price on it. How does the
customer notice?

The customer could look up every few seconds. That is tiring, and mostly nothing has changed. The shop could send
someone to tell the customer: "The cable is $18.90 now." That works until two messengers with different prices arrive in
the wrong order. Or the shop rings a small bell. It says nothing except "look at the board again". The board is always
right, so the bell cannot be wrong.

This project uses the bell.

On the web, the first way is called [polling](/concepts/scheduled-work). The other two need something that ordinary web
requests don't offer. Normally the browser asks, the server answers, and the conversation is over. A server cannot call
a browser that has not asked. For that, the browser opens a connection and keeps it open, usually with a
[WebSocket](https://developer.mozilla.org/docs/Web/API/WebSockets_API).

[SignalR](https://learn.microsoft.com/aspnet/core/signalr/introduction) is the .NET library that takes care of it. It
picks a kind of connection that browser and server both support, and it delivers named messages to all connected
browsers. The place on the server that browsers connect to is called a **hub**.

## From the message to the screen

```mermaid
flowchart TB
  W["Product worker or<br/>Tagging worker"] -- "ProductChangedMessage<br/>over RabbitMQ" --> Api["Product API"]
  Adm["Admin changes a product<br/>or a tag"] --> Api
  Api -- "ProductsChanged<br/>over SignalR, no data" --> B["Every open storefront"]
  B -- "after 0.3 s of quiet:<br/>GraphQL query" --> Api
```

The workers cannot reach the browsers. They don't know them. The Product API holds all the connections, so the workers
tell the API with a [message](/concepts/messaging), and the API rings the bell. It also does that by itself after an
admin has added or changed a product, or has set or removed a tag.

On the server, the bell is one line:

```csharp
public sealed class ProductsChangedNotifier(IHubContext<ProductsHub> hub) : IProductsChangedNotifier
{
    public Task NotifyAsync(CancellationToken cancellationToken = default) =>
        hub.Clients.All.SendAsync(ProductsHub.ProductsChanged, cancellationToken);
}
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/Realtime/ProductsChangedNotifier.cs)

The only thing sent is the name, `ProductsChanged`. The hub itself is an empty class, because browsers never call it.
They only listen. Anybody may connect to it without a login, which does no harm, since the signal says nothing that the
public storefront does not show.

## Why the signal is empty

It would look more efficient to send the new product along. The browser could show it directly and save a request. This
is what you would take on in return:

- **Order.** Two updates for the same product may arrive in the wrong order. The browser would need a version number to
  know which is newer.
- **Gaps.** A browser that was offline for a minute has missed updates. It has to fetch everything anyway, so the
  fetching code is needed in any case.
- **Two shapes.** The product would be described twice, in the [GraphQL](/concepts/graphql) schema and in the signal.
  Both have to change together.
- **Permissions.** Data pushed to everyone must be fit for everyone. An empty signal has no such question, because the
  browser fetches the data by the normal route, with the normal checks.

With an empty signal, a lost, doubled or late one does little harm. Any later signal leads to the current state.

The price is load. Every signal makes every open storefront fetch the complete list. With 12 products and a few
visitors, nobody notices. With thousands of open pages, a price change would cause thousands of requests at nearly the
same moment. Then you would send the product code and fetch only that product, let each browser wait a random moment, or
put a [cache](https://en.wikipedia.org/wiki/Cache_(computing)) in front of the answer.

## Many signals, one request

A sale begins with two signals, one from each worker. Five products whose sale begins in the same pass cause ten.
Fetching the list ten times would be a waste, so the browser waits for a quiet moment:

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
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/components/useProductsChanged.js)

Each signal throws away the running timer and starts a new one. Only when 300 milliseconds pass without a signal does
the browser fetch, with `latest.current()`. This technique is called
[debouncing](https://developer.mozilla.org/docs/Glossary/Debounce).

It has a weak side. If signals kept coming with less than 300 milliseconds between them, the timer would never run out,
and the page would stay old for as long as that lasted. In this shop a burst is over quickly. For a steady stream you
would use [throttling](https://developer.mozilla.org/docs/Glossary/Throttle), "at most once per second", or a debounce
with a longest waiting time.

::: details Two small settings in that code
`withCredentials: false` tells the browser to send no cookies. The Product API accepts requests from any website, and
browsers refuse that combination together with cookies. The site uses none, so nothing is lost.

`latest.current` always points to the newest version of the function that fetches. React creates that function again each
time it draws the list, and the connection should not be closed and opened for that.
:::

## When the connection breaks

A laptop goes to sleep. The API restarts. Such things happen to every long connection, and `withAutomaticReconnect()`
handles the common ones. By default SignalR tries again at once, then after 2, 10 and 30 seconds.

Signals sent in the meantime are gone. SignalR does not keep them for later. That is why the code calls `notify` after
a reconnect as well. It assumes that something was missed and fetches the list. Because the signal is empty, catching up
is one ordinary request.

There are three cases that it does not cover:

- **A long outage.** After the fourth failed try, SignalR gives up and does not start again. The page keeps showing the
  last list until somebody reloads it.
- **A failed first connection.** The automatic retry only covers connections that worked once. If the API is not
  reachable when the page opens the connection, the code writes "Product updates unavailable:" to the browser's console
  and leaves it at that.
- **A connection that dies silently**, for instance when the network cable is pulled. The browser notices after 30
  seconds without a sign of life from the server, and then the retries begin.

In all of them the storefront still works. It is just not live any more, and it does not say so. For a shop window that
is a sensible order of importance. A page where people act on what they see, such as a stock trader's screen, should
show clearly that its data has stopped moving. It should also keep trying, and fetch once when the browser window comes
back to the front.

## With more than one Product API

`Clients.All` means "all browsers connected to me". With two copies of the Product API, half of the browsers would be
connected to each. If only one copy received the message from RabbitMQ, only its half would hear the bell.

SignalR's answer is a **backplane**, a shared channel between the copies, for which
[Redis](https://learn.microsoft.com/aspnet/core/signalr/scale) is the usual choice. In this project there is a simpler
way, because the bell already starts with a message. If each copy had its own queue with a name of its own, each would
receive every `ProductChangedMessage` and ring for its own browsers. That covers the messages from the workers. The four
admin actions ring the bell directly, so they would have to send a message as well.
[More than one instance](/beyond/scaling) describes the change.

## When you don't need any of this

A connection for every open page costs memory on the server, and the code above exists to deal with its failures. If a
minute-old price is fine, fetch the list every minute and leave it at that. It is one line in most client libraries, it
cannot break in the middle, and it repairs itself. Live updates earn their keep when people keep a page open for long
and notice the difference.

<div class="deeper">

**Go deeper:** [The products hub](/services/api/live-updates) shows the server side in full, and
[The storefront](/services/web/storefront) shows how the page uses the hook.
[Eventual consistency](/concepts/consistency) lists what a visitor can see before the signal arrives.

</div>

## Learn more

- Microsoft, [Overview of ASP.NET Core SignalR](https://learn.microsoft.com/aspnet/core/signalr/introduction)
- Microsoft, [SignalR JavaScript client](https://learn.microsoft.com/aspnet/core/signalr/javascript-client), with the
  part on reconnecting
- MDN, [The WebSocket API](https://developer.mozilla.org/docs/Web/API/WebSockets_API)
