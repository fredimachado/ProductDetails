# The products hub

::: tip In short
An open storefront changes its prices without a reload. The Product API makes that happen with very little code: a hub
that browsers connect to, a class that sends one signal to all of them, and a subscription that turns messages from the
workers into that signal. The signal carries no data. It only says "ask again".
:::

## The bell in the shop

Several customers stand in the music shop. An employee changes a shelf label at the back. Nobody reads the new price out
loud. A bell rings, everyone looks at the shelves again, and each person sees what is there.

The bell has a nice property. If two labels change at once and it rings twice, nothing goes wrong, because looking twice
gives the same picture. And the bell can never announce a wrong price, because it announces none.

In the code the bell is [SignalR](https://learn.microsoft.com/aspnet/core/signalr/introduction), the ASP.NET Core library
for sending something to a browser that did not ask. The browser opens a connection and keeps it open.
[Live updates](/concepts/real-time) explains the idea.

## The hub

A **hub** is the place where browsers connect. This one is at `/hubs/products`, and this is all of it:

```csharp
public sealed class ProductsHub : Hub
{
    public const string ProductsChanged = "ProductsChanged";
}
```

Source: [`ProductsHub.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/Realtime/ProductsHub.cs)

Public methods on a hub can be called by the browser. There are none, so a visitor can listen and do nothing else. That
is why the hub needs no login: the only thing to learn from it is that something in a public catalog changed.

The constant is the name of the signal. The web app listens for the same word.

## Ringing it

```csharp
public sealed class ProductsChangedNotifier(IHubContext<ProductsHub> hub) : IProductsChangedNotifier
{
    public Task NotifyAsync(CancellationToken cancellationToken = default) =>
        hub.Clients.All.SendAsync(ProductsHub.ProductsChanged, cancellationToken);
}
```

`IHubContext` lets code outside the hub send to its clients. `Clients.All` is every browser connected to this copy of the
API. `SendAsync` gets a name and no arguments, so the browser learns that products changed and not which ones.

The class sits behind the interface `IProductsChangedNotifier`, so a test can use a stand-in that only counts the calls.

## Who rings it

There are two ways to the bell, because products change in two places.

```mermaid
flowchart TB
  ADM["Admin saves a product or a tag"] --> EP["Endpoint of the Product API"]
  EP --> N[ProductsChangedNotifier]
  PW["Product worker: price changed"] -- "ProductChangedMessage" --> MQ[["RabbitMQ: product exchange"]]
  TW["Tagging worker: tags changed"] -- "ProductChangedMessage" --> MQ
  MQ --> SUB["Subscription in the Product API"]
  SUB --> N
  N -- "ProductsChanged" --> B["Every open storefront"]
```

**The API's own endpoints** call the notifier directly after saving. This path has no RabbitMQ in it.

**The workers** are other programs, and browsers are not connected to them. They publish a `ProductChangedMessage`, and
the API subscribes to it in `Program.cs`:

```csharp
app.UseMessageSubscriber()
   .Subscribe<ProductChangedMessage>((services, _) =>
       services.GetRequiredService<IProductsChangedNotifier>().NotifyAsync());
```

The message holds the stock code of the product. The handler ignores it, which is what the `_` says. The code is still
useful to a person who reads the message in the logs, and to a future consumer that cares about one product.

## The queue behind it

The message arrives through a queue that belongs to this API:

| Part | Name |
|---|---|
| Exchange | `product` |
| Routing key | `product_changed_message` |
| Queue | `productdetails-api/product.product_changed_message` |

The queue exists only while the API is connected. Messages sent while the API is stopped are dropped. For this message
that does no harm: while the API is down, no browser is connected to it either, and whoever comes back asks for the
full list. A lost `ProductPromotionMessage` is another story, told in [Lost messages](/operations/lost-messages).

## How many signals one sale makes

When a sale starts, the Product worker changes the price and the Tagging worker adds the tags. Each one sends its own
message, so every storefront gets **two** signals.

The web app expects that. On each signal it starts a 300 millisecond timer and drops the one before. Two signals close
together cause one request. If they arrive further apart, the page asks twice, and between the two it can show the new
price without the badge, or the other way round. [Eventual consistency](/concepts/consistency) explains why that gap is
acceptable.

The API does no grouping itself. Loading the [sample data](/run/seed-data) adds twelve products and sends twelve signals
for those alone.

## When a browser was not connected

SignalR does not keep signals for later. A browser that was offline for ten seconds has missed whatever happened in
them. The web app makes up for it in
[`useProductsChanged.js`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/components/useProductsChanged.js):

```js
const connection = new HubConnectionBuilder()
  .withUrl(`${API_URL}/hubs/products`, { withCredentials: false })
  .withAutomaticReconnect()
  .build();
connection.on("ProductsChanged", notify);
connection.onreconnected(notify);
```

After a reconnect it behaves as if a signal had arrived, and fetches the list. This only works because the signal has no
data in it. Had it carried "`MG-001` now costs $18.90", the page would have to find out which of those it missed.

Two gaps stay open:

- `withAutomaticReconnect()` tries [four times](https://learn.microsoft.com/aspnet/core/signalr/javascript-client): at
  once, then after 2, 10 and 30 seconds. If the API is away for longer, the page stops trying and no longer updates
  until it is reloaded.
- It covers a connection that was lost, not one that never started. If the API is down when the page opens, the browser's
  console says "Product updates unavailable:" and there is no second try.

In both cases the page looks normal and slowly goes out of date. A real shop would keep trying, or show that the
connection is gone.

::: details Why the page connects without credentials
The web app and the API have different addresses, and the API allows every address to read its answers. Browsers do not
accept that generous permission together with cookies
([MDN](https://developer.mozilla.org/docs/Web/HTTP/Guides/CORS)). The SignalR client sends cookies by default, so the
page switches that off with `withCredentials: false`. The hub uses no cookies, so nothing is missing.
:::

## Why one copy of the API

`Clients.All` means the browsers connected to **this process**. With two copies of the API behind one address, half of
the visitors would be connected to each, and a signal from one copy would never reach the other half.

The queue has its own limit. It is exclusive to the first copy's connection, so a second copy could not subscribe at all
and would only signal the edits made through itself. SignalR calls the missing piece a
[backplane](https://learn.microsoft.com/aspnet/core/signalr/scale), a channel through which copies share their signals.
[More than one instance](/beyond/scaling) shows what it takes.

<div class="deeper">

**Go deeper:** [The storefront](/services/web/storefront) shows the browser's side in full.
[The messaging code](/services/messaging-library) shows how the subscription becomes a queue.

</div>
