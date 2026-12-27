# Atualizações ao vivo

::: tip Em resumo
Quando um preço muda, uma vitrine aberta o mostra sem recarregar a página. O servidor envia um sinal curto por uma conexão
que fica aberta, e o navegador busca os produtos de novo. O sinal não leva dado nenhum. Esta página explica por que isso é
uma boa ideia, como o navegador lida com muitos sinais de uma vez e o que acontece quando a conexão cai.
:::

## A campainha no balcão {#the-bell-on-the-counter}

Um cliente na loja de música está lendo o quadro de preços. Nos fundos, alguém muda um preço nele. Como o cliente percebe?

O cliente poderia olhar para cima a cada poucos segundos. Isso cansa, e quase sempre nada mudou. A loja poderia mandar
alguém dizer ao cliente: "O cabo custa $18.90 agora." Funciona até dois mensageiros com preços diferentes chegarem na
ordem errada. Ou a loja toca uma pequena campainha. Ela não diz nada além de "olhe o quadro de novo". O quadro está sempre
certo, então a campainha não tem como estar errada.

Este projeto usa a campainha.

Na web, o primeiro jeito se chama [polling](/pt-BR/concepts/scheduled-work). Os outros dois precisam de algo que as
requisições web comuns não oferecem. Normalmente o navegador pergunta, o servidor responde, e a conversa acaba. Um
servidor não pode chamar um navegador que não perguntou. Para isso, o navegador abre uma conexão e a mantém aberta, em
geral com um [WebSocket](https://developer.mozilla.org/docs/Web/API/WebSockets_API).

O [SignalR](https://learn.microsoft.com/aspnet/core/signalr/introduction) é a biblioteca do .NET que cuida disso. Ele
escolhe um tipo de conexão que o navegador e o servidor suportam e entrega mensagens com nome a todos os navegadores
conectados. O lugar no servidor onde os navegadores se conectam se chama **hub**.

## Da mensagem até a tela {#from-the-message-to-the-screen}

```mermaid
flowchart TB
  W["Product worker ou<br/>Tagging worker"] -- "ProductChangedMessage<br/>pelo RabbitMQ" --> Api["Product API"]
  Adm["Um admin muda um produto<br/>ou uma etiqueta"] --> Api
  Api -- "ProductsChanged<br/>pelo SignalR, sem dados" --> B["Toda vitrine aberta"]
  B -- "após 0,3 s de silêncio:<br/>consulta GraphQL" --> Api
```

Os workers não alcançam os navegadores. Nem os conhecem. A Product API tem todas as conexões, então os workers avisam a
API com uma [mensagem](/pt-BR/concepts/messaging), e a API toca a campainha. Ela também faz isso por conta própria
depois que um admin acrescentou ou mudou um produto, ou pôs ou tirou uma etiqueta.

No servidor, a campainha é uma linha:

```csharp
public sealed class ProductsChangedNotifier(IHubContext<ProductsHub> hub) : IProductsChangedNotifier
{
    public Task NotifyAsync(CancellationToken cancellationToken = default) =>
        hub.Clients.All.SendAsync(ProductsHub.ProductsChanged, cancellationToken);
}
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/Realtime/ProductsChangedNotifier.cs)

A única coisa enviada é o nome, `ProductsChanged`. O hub em si é uma classe vazia, porque os navegadores nunca o chamam.
Só escutam. Qualquer um pode se conectar a ele sem login, o que não faz mal, já que o sinal não diz nada que a vitrine
pública não mostre.

## Por que o sinal é vazio {#why-the-signal-is-empty}

Pareceria mais eficiente mandar o produto novo junto. O navegador poderia mostrá-lo direto e economizar uma requisição.
Isto é o que você assumiria em troca:

- **Ordem.** Duas atualizações do mesmo produto podem chegar na ordem errada. O navegador precisaria de um número de
  versão para saber qual é a mais nova.
- **Lacunas.** Um navegador que ficou um minuto sem conexão perdeu atualizações. Ele precisa buscar tudo de qualquer
  jeito, então o código que busca é necessário em todo caso.
- **Dois formatos.** O produto seria descrito duas vezes, no schema [GraphQL](/pt-BR/concepts/graphql) e no sinal. Os
  dois precisam mudar juntos.
- **Permissões.** Dados enviados a todos precisam servir para todos. Um sinal vazio não traz essa questão, porque o
  navegador busca os dados pelo caminho normal, com as verificações normais.

Com um sinal vazio, um que se perde, vem dobrado ou chega tarde faz pouco mal. Qualquer sinal seguinte leva ao estado
atual.

O preço é a carga. Todo sinal faz toda vitrine aberta buscar a lista completa. Com 12 produtos e alguns visitantes,
ninguém nota. Com milhares de páginas abertas, uma mudança de preço causaria milhares de requisições quase no mesmo
instante. Aí você enviaria o código do produto e buscaria só aquele produto, faria cada navegador esperar um tempo
aleatório ou poria um [cache](https://pt.wikipedia.org/wiki/Cache) na frente da resposta.

## Muitos sinais, uma requisição {#many-signals-one-request}

Uma oferta começa com dois sinais, um de cada worker. Cinco produtos cuja oferta começa na mesma passada causam dez.
Buscar a lista dez vezes seria um desperdício, então o navegador espera um momento de silêncio:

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

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/components/useProductsChanged.js)

Cada sinal joga fora o temporizador que está correndo e inicia um novo. Só quando 300 milissegundos passam sem um sinal o
navegador busca, com `latest.current()`. Essa técnica se chama
[debouncing](https://developer.mozilla.org/docs/Glossary/Debounce).

Ela tem um lado fraco. Se os sinais continuassem chegando com menos de 300 milissegundos entre eles, o temporizador nunca
terminaria, e a página ficaria velha enquanto isso durasse. Nesta loja uma rajada acaba logo. Para um fluxo constante você
usaria [throttling](https://developer.mozilla.org/docs/Glossary/Throttle), "no máximo uma vez por segundo", ou um debounce
com um tempo máximo de espera.

::: details Dois pequenos ajustes nesse código
`withCredentials: false` diz ao navegador para não enviar cookies. A Product API aceita requisições de qualquer site, e os
navegadores recusam essa combinação junto com cookies. O site não usa nenhum, então nada se perde.

`latest.current` aponta sempre para a versão mais nova da função que busca. O React cria essa função de novo cada vez que
desenha a lista, e a conexão não deveria ser fechada e aberta por causa disso.
:::

## Quando a conexão cai {#when-the-connection-breaks}

Um notebook entra em suspensão. A API reinicia. Essas coisas acontecem com toda conexão longa, e
`withAutomaticReconnect()` cuida das mais comuns. Por padrão o SignalR tenta de novo na hora, depois após 2, 10 e 30
segundos.

Os sinais enviados nesse meio-tempo se perderam. O SignalR não os guarda para depois. Por isso o código chama `notify`
também depois de uma reconexão. Ele supõe que algo se perdeu e busca a lista. Como o sinal é vazio, recuperar o atraso é
uma requisição comum.

Há três casos que ele não cobre:

- **Uma queda longa.** Depois da quarta tentativa sem sucesso, o SignalR desiste e não começa de novo. A página continua
  mostrando a última lista até alguém recarregá-la.
- **Uma primeira conexão que falha.** A nova tentativa automática só vale para conexões que funcionaram uma vez. Se a API
  não pode ser alcançada quando a página abre a conexão, o código escreve "Product updates unavailable:" no console do
  navegador e fica por isso mesmo.
- **Uma conexão que morre em silêncio**, por exemplo quando alguém puxa o cabo de rede. O navegador percebe depois de 30
  segundos sem sinal de vida do servidor, e aí começam as novas tentativas.

Em todos eles a vitrine continua funcionando. Ela só não está mais ao vivo, e não avisa. Para uma vitrine, essa ordem de
importância faz sentido. Uma página em que as pessoas agem com base no que veem, como a tela de quem opera na bolsa,
deveria mostrar com clareza que os dados pararam de se mexer. Deveria também continuar tentando, e buscar uma vez quando a
janela do navegador volta para a frente.

## Com mais de uma Product API {#with-more-than-one-product-api}

`Clients.All` quer dizer "todos os navegadores conectados a mim". Com duas cópias da Product API, metade dos navegadores
estaria conectada a cada uma. Se só uma cópia recebesse a mensagem do RabbitMQ, só a metade dela ouviria a campainha.

A resposta do SignalR é um **backplane**, um canal compartilhado entre as cópias, para o qual o
[Redis](https://learn.microsoft.com/aspnet/core/signalr/scale) é a escolha usual. Neste projeto há um jeito mais simples,
porque a campainha já começa com uma mensagem. Se cada cópia tivesse a sua própria fila, com um nome só dela, cada uma
receberia toda `ProductChangedMessage` e tocaria para os seus navegadores. Isso cobre as mensagens dos workers. As quatro
ações do admin tocam a campainha direto, então também teriam de enviar uma mensagem.
[Mais de uma instância](/pt-BR/beyond/scaling) descreve a mudança.

## Quando você não precisa de nada disso {#when-you-don-t-need-any-of-this}

Uma conexão para cada página aberta custa memória no servidor, e o código acima existe para lidar com as falhas dela. Se um
preço de um minuto atrás serve, busque a lista a cada minuto e pronto. É uma linha na maioria das bibliotecas, não tem como
quebrar no meio e se conserta sozinha. As atualizações ao vivo valem o custo quando as pessoas deixam uma página aberta
por muito tempo e notam a diferença.

<div class="deeper">

**Para ir mais fundo:** [O hub de produtos](/pt-BR/services/api/live-updates) mostra o lado do servidor por completo, e
[A vitrine](/pt-BR/services/web/storefront) mostra como a página usa o hook.
[Consistência eventual](/pt-BR/concepts/consistency) lista o que um visitante pode ver antes de o sinal chegar.

</div>

## Para saber mais {#learn-more}

- Microsoft, [Overview of ASP.NET Core SignalR](https://learn.microsoft.com/aspnet/core/signalr/introduction)
- Microsoft, [SignalR JavaScript client](https://learn.microsoft.com/aspnet/core/signalr/javascript-client), com a parte
  sobre reconexão
- MDN, [The WebSocket API](https://developer.mozilla.org/docs/Web/API/WebSockets_API)
