# O hub de produtos

::: tip Em resumo
Uma vitrine aberta muda os preços sem recarregar a página. A Product API faz isso com muito pouco código: um hub a que os
navegadores se conectam, uma classe que envia um sinal a todos eles e uma assinatura que transforma mensagens dos workers
nesse sinal. O sinal não leva dados. Ele só diz "pergunte de novo".
:::

## O sino da loja {#the-bell-in-the-shop}

Vários clientes estão na loja de música. Lá no fundo, um funcionário troca uma etiqueta de preço. Ninguém lê o
preço novo em voz alta. Um sino toca, todos olham para as prateleiras de novo, e cada um vê o que está lá.

O sino tem uma boa propriedade. Se duas etiquetas mudam ao mesmo tempo e ele toca duas vezes, nada dá errado, porque
olhar duas vezes mostra a mesma coisa. E o sino nunca anuncia um preço errado, porque não anuncia nenhum.

No código, o sino é o [SignalR](https://learn.microsoft.com/aspnet/core/signalr/introduction), a biblioteca do ASP.NET
Core para enviar algo a um navegador que não pediu. O navegador abre uma conexão e a mantém aberta.
[Atualizações ao vivo](/pt-BR/concepts/real-time) explica a ideia.

## O hub {#the-hub}

Um **hub** é o lugar a que os navegadores se conectam. Este fica em `/hubs/products`, e é só isto:

```csharp
public sealed class ProductsHub : Hub
{
    public const string ProductsChanged = "ProductsChanged";
}
```

Fonte: [`ProductsHub.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/Realtime/ProductsHub.cs)

O navegador pode chamar os métodos públicos de um hub. Aqui não há nenhum, então um visitante pode escutar e nada mais.
É por isso que o hub não precisa de login: a única coisa que se descobre nele é que algo mudou em um catálogo público.

A constante é o nome do sinal. A aplicação web espera pela mesma palavra.

## Tocar o sino {#ringing-it}

```csharp
public sealed class ProductsChangedNotifier(IHubContext<ProductsHub> hub) : IProductsChangedNotifier
{
    public Task NotifyAsync(CancellationToken cancellationToken = default) =>
        hub.Clients.All.SendAsync(ProductsHub.ProductsChanged, cancellationToken);
}
```

`IHubContext` permite que um código fora do hub envie algo aos clientes dele. `Clients.All` são todos os navegadores
conectados a esta cópia da API. `SendAsync` recebe um nome e nenhum argumento, então o navegador fica sabendo que os
produtos mudaram, mas não quais.

A classe fica atrás da interface `IProductsChangedNotifier`, para que um teste possa usar um substituto que só conta as
chamadas.

## Quem toca {#who-rings-it}

Há dois caminhos até o sino, porque os produtos mudam em dois lugares.

```mermaid
flowchart TB
  ADM["Admin salva um produto ou uma etiqueta"] --> EP["Endpoint da Product API"]
  EP --> N[ProductsChangedNotifier]
  PW["Product worker: o preço mudou"] -- "ProductChangedMessage" --> MQ[["RabbitMQ: exchange product"]]
  TW["Tagging worker: as etiquetas mudaram"] -- "ProductChangedMessage" --> MQ
  MQ --> SUB["Assinatura na Product API"]
  SUB --> N
  N -- "ProductsChanged" --> B["Todas as vitrines abertas"]
```

**Os endpoints da própria API** chamam o notificador diretamente depois de gravar. Esse caminho não passa pelo RabbitMQ.

**Os workers** são outros programas, e os navegadores não estão conectados a eles. Eles publicam uma
`ProductChangedMessage`, e a API a assina no `Program.cs`:

```csharp
app.UseMessageSubscriber()
   .Subscribe<ProductChangedMessage>((services, _) =>
       services.GetRequiredService<IProductsChangedNotifier>().NotifyAsync());
```

A mensagem leva o código do produto. O handler o ignora, e é isso que o `_` diz. O código continua útil para uma pessoa
que lê a mensagem nos logs e para um futuro consumidor que se interesse por um só produto.

## A fila por trás {#the-queue-behind-it}

A mensagem chega por uma fila que pertence a esta API:

| Parte | Nome |
|---|---|
| Exchange | `product` |
| Routing key | `product_changed_message` |
| Fila | `productdetails-api/product.product_changed_message` |

A fila só existe enquanto a API está conectada. Mensagens enviadas com a API parada são descartadas. Para esta mensagem,
isso não faz mal: com a API fora do ar, nenhum navegador está conectado a ela, e quem volta pede a lista completa. Uma
`ProductPromotionMessage` perdida é outra história, contada em [Mensagens perdidas](/pt-BR/operations/lost-messages).

## Quantos sinais uma oferta gera {#how-many-signals-one-sale-makes}

Quando uma oferta começa, o Product worker muda o preço e o Tagging worker acrescenta as etiquetas. Cada um envia a sua
própria mensagem, então toda vitrine recebe **dois** sinais.

A aplicação web conta com isso. A cada sinal ela inicia um temporizador de 300 milissegundos e descarta o anterior. Dois
sinais próximos causam uma única requisição. Se chegam mais afastados, a página pergunta duas vezes, e entre as duas pode
mostrar o preço novo sem o selo, ou o contrário. [Consistência eventual](/pt-BR/concepts/consistency) explica por que essa
diferença é aceitável.

A API não agrupa nada. Carregar os [dados de exemplo](/pt-BR/run/seed-data) cadastra doze produtos e envia doze sinais só por eles.

## Quando um navegador não estava conectado {#when-a-browser-was-not-connected}

O SignalR não guarda sinais para depois. Um navegador que ficou dez segundos sem conexão perdeu o que aconteceu nesse
tempo. A aplicação web compensa isso em
[`useProductsChanged.js`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/components/useProductsChanged.js):

```js
const connection = new HubConnectionBuilder()
  .withUrl(`${API_URL}/hubs/products`, { withCredentials: false })
  .withAutomaticReconnect()
  .build();
connection.on("ProductsChanged", notify);
connection.onreconnected(notify);
```

Depois de reconectar, ela age como se um sinal tivesse chegado e busca a lista. Isso só funciona porque o sinal não leva
dados. Se ele dissesse "`MG-001` agora custa $18.90", a página teria que descobrir quais desses avisos ela perdeu.

Duas brechas continuam abertas:

- `withAutomaticReconnect()` tenta [quatro vezes](https://learn.microsoft.com/aspnet/core/signalr/javascript-client): na
  hora, e depois de 2, 10 e 30 segundos. Se a API ficar fora por mais tempo, a página para de tentar e não se atualiza
  mais até ser recarregada.
- Isso vale para uma conexão que caiu, não para uma que nunca começou. Se a API está fora do ar quando a página abre, o
  console do navegador diz "Product updates unavailable:" e não há segunda tentativa.

Nos dois casos a página parece normal e vai ficando desatualizada. Uma loja de verdade continuaria tentando ou mostraria
que a conexão caiu.

::: details Por que a página se conecta sem credenciais
A aplicação web e a API têm endereços diferentes, e a API permite que qualquer endereço leia as respostas dela. Os
navegadores não aceitam essa permissão tão ampla junto com cookies
([MDN](https://developer.mozilla.org/docs/Web/HTTP/Guides/CORS)). O cliente do SignalR envia cookies por padrão, então a
página desliga isso com `withCredentials: false`. O hub não usa cookies, então nada faz falta.
:::

## Por que uma só cópia da API {#why-one-copy-of-the-api}

`Clients.All` significa os navegadores conectados a **este processo**. Com duas cópias da API atrás de um mesmo endereço,
metade dos visitantes estaria conectada a cada uma, e um sinal de uma cópia nunca chegaria à outra metade.

A fila tem o seu próprio limite. Ela é exclusiva da conexão da primeira cópia, então uma segunda cópia nem conseguiria
assinar e só avisaria sobre as edições feitas por meio dela mesma. O SignalR chama a peça que falta de
[backplane](https://learn.microsoft.com/aspnet/core/signalr/scale), um canal por onde as cópias compartilham os sinais.
[Mais de uma instância](/pt-BR/beyond/scaling) mostra o que é preciso.

<div class="deeper">

**Para ir mais fundo:** [A vitrine](/pt-BR/services/web/storefront) mostra o lado do navegador por completo.
[O código de mensageria](/pt-BR/services/messaging-library) mostra como a assinatura vira uma fila.

</div>
