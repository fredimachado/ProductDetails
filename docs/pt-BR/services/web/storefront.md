# A vitrine

::: tip Em resumo
A vitrine é uma página com uma lista. Ela pede os produtos à Product API, desenha um quadro para cada um e depois fica
escutando. Quando a API diz que algo mudou, ela pede a lista inteira de novo. Esta página acompanha um produto da
consulta até o quadro dele e depois mostra o que a página faz quando uma oferta começa, quando a conexão cai e quando a
API está fora do ar.
:::

## Uma prateleira que troca as próprias etiquetas {#a-shelf-that-relabels-itself}

Em uma loja de verdade, a etiqueta de preço mostra o nome e o preço. Durante uma oferta, alguém cola nela um adesivo
amarelo "Save $1.60" e risca o preço antigo. Um cliente parado na frente da prateleira vê a etiqueta nova no instante em
que ela aparece.

A vitrine faz o mesmo em uma tela. Um visitante com a página aberta vê uma oferta começar sem precisar recarregar.

![A vitrine com doze quadros de produtos. Seis mostram o preço normal riscado e um adesivo amarelo Save, e três deles também têm uma faixa vermelha Flash Deal](/images/storefront.png)

## Uma pergunta só {#one-question}

O [`ProductList.jsx`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/components/ProductList.jsx)
envia uma consulta [GraphQL](/pt-BR/concepts/graphql), uma requisição que diz os nomes dos campos que quer receber:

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

`price` é o que o visitante paga agora. `wasPrice` é o preço normal, e só tem valor durante uma oferta. A vitrine nunca
calcula se algo está em oferta. Ela mostra um preço riscado se houver um.

O componente envia a consulta com `useQuery`, um hook do Apollo Client, e trata as três coisas que podem voltar:

```js
const { data, loading, error, refetch } = useQuery(PRODUCTS_QUERY);
useProductsChanged(() => refetch());

if (loading && !data) return "Loading...";
if (error) return <pre>{error.message}</pre>
```

- **Nada ainda:** o texto "Loading...". A verificação `!data` é importante. Quando a lista é buscada de novo mais tarde,
  os quadros antigos ficam na tela até os novos chegarem, então a página não pisca.
- **Um erro:** a mensagem como texto simples, no lugar dos quadros. Isso também acontece quando a lista já estava na tela
  e só a nova busca falhou.
- **Dados:** o título "Music gear" e uma grade de quadros, na ordem em que a API os devolveu. Nem a página nem a API
  ordenam, então a ordem é a que o MongoDB entregar.

## Um quadro {#one-tile}

O [`ProductTile.jsx`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/components/ProductTile.jsx)
desenha, de cima para baixo: a imagem, uma faixa no canto superior direito dela, o preço, os adesivos de oferta e o nome.

```mermaid
flowchart TB
  L["ProductList: consulta e grade"] --> T["ProductTile: um por produto"]
  T --> F["ProductTagTop: a faixa sobre a imagem"]
  T --> P["ProductPrice: preço e preço antigo"]
  T --> O["ProductTag: o adesivo amarelo de oferta"]
  L --> H["useProductsChanged: escuta as mudanças"]
```

A imagem vem dos arquivos da própria aplicação web. O produto guarda só um nome curto, como `cable`, e o quadro monta
`images/products/cable-sm.png` a partir dele. Se esse arquivo não existe, o navegador mostra o ícone de imagem quebrada
e o nome do produto. A API recusa um nome de imagem vazio, mas não tem como saber quais arquivos existem. Então isso
pode mesmo acontecer quando um produto é cadastrado direto pela API.

O [`ProductPrice.jsx`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/components/ProductPrice.jsx)
divide o preço para que os dólares fiquem grandes e os centavos, pequenos:

```js
const [dollars, cents] = price.toFixed(2).split(".");
```

Um [leitor de tela](https://developer.mozilla.org/docs/Glossary/Screen_reader), um programa que lê a página em voz alta,
tropeçaria em três pedaços separados. Por isso o parágrafo leva o preço inteiro em um `aria-label`, e o preço riscado
começa com a palavra "Was", escondida dos olhos e lida em voz alta.

## Quais adesivos aparecem {#which-stickers-appear}

Um produto pode ter várias etiquetas, e um quadro tem lugar para poucas. Quem decide é o
[`productTags.js`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/components/productTags.js).
É o único lugar da vitrine com uma regra dentro:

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

- **A faixa** é uma etiqueta só. Se um produto é ao mesmo tempo best seller e flash deal, só **Flash Deal** aparece,
  porque vem primeiro na lista. A etiqueta Best Seller continua salva e volta a aparecer quando a flash deal termina.
- **As ofertas** são os adesivos amarelos embaixo do preço, no máximo dois. Hoje só `Save` conta, então normalmente há um.
  Dois podem aparecer se a etiqueta de uma oferta anterior nunca foi desligada, porque a mensagem que faria isso se perdeu.
- **Uma categoria que não está em nenhuma das duas listas** não mostra nada. Um novo tipo de etiqueta pode ser criado
  primeiro no servidor, e as páginas antigas o ignoram até a aplicação web aprender sobre ele.

As palavras do adesivo vêm do servidor, em `tag.text`. A página escolhe só o lugar e a cor.

::: details Por que o adesivo e o preço usam o mesmo cifrão
A própria página escreve `$` na frente de cada preço. O texto `Save $1.60` é feito pela Product API. Ela escreve o mesmo
sinal e sempre usa um ponto antes dos centavos, não importa o idioma configurado na máquina. Sem isso, em uma máquina
configurada em português do Brasil, o adesivo poderia dizer `Save $1,60` ao lado de um preço de `$18.90`. O código que
monta o texto é o
[`TagText.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/GraphQL/ProductTags/TagText.cs).
:::

## Escutar as mudanças {#listening-for-changes}

O [`useProductsChanged.js`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/components/useProductsChanged.js)
mantém uma conexão [SignalR](/pt-BR/concepts/real-time) com a Product API aberta enquanto a página estiver aberta:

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

**O sinal não carrega dados.** `ProductsChanged` significa "algo está diferente, olhe de novo". Ele não diz o quê. A
página responde enviando a mesma consulta outra vez, então só existe um caminho para um preço chegar à tela.

**Uma rajada vira uma pergunta.** Quando uma oferta começa, o Product worker muda o preço e o Tagging worker muda as
etiquetas, e cada um anuncia isso. A página espera até passarem 300 milissegundos sem outro sinal, e só então pergunta.
Esperar um momento de calma assim se chama
[debounce](https://developer.mozilla.org/docs/Glossary/Debounce). O relógio recomeça a cada sinal, então uma sequência
muito longa de sinais mais próximos do que isso seguraria a atualização até terminar.

**Voltar conta como um sinal.** Enquanto a conexão está fora, os sinais se perdem, porque o servidor não os guarda para
ninguém. Por isso, depois de se reconectar, a página pergunta uma vez, para o caso de ter perdido algo.

### Uma oferta, vista da página {#a-sale-seen-from-the-page}

```mermaid
sequenceDiagram
  participant W as Workers
  participant A as Product API
  participant S as Vitrine
  W->>A: o preço mudou
  A->>S: ProductsChanged
  Note over S: espera 300 ms
  W->>A: as etiquetas mudaram
  A->>S: ProductsChanged
  Note over S: espera 300 ms de novo
  S->>A: consulta products
  A-->>S: novos preços e etiquetas
```

Se o segundo sinal chega mais tarde do que isso, a página pergunta duas vezes. Por um momento, o quadro mostra o preço
menor sem o adesivo Save, ou o adesivo e a faixa antes de o preço ter caído. A atualização seguinte acerta tudo.
[Consistência eventual](/pt-BR/concepts/consistency) explica por que o projeto aceita isso.

## Quando a conexão falha {#when-the-connection-fails}

| O que acontece | O que o visitante vê |
|---|---|
| A conexão cai por pouco tempo | Nada. O SignalR tenta de novo na hora e depois de 2, 10 e 30 segundos. Quando consegue, a página atualiza a lista. |
| As quatro tentativas falham | Os preços ficam como estão e a página não escuta mais. Recarregar resolve. |
| A API está fora quando a página abre | Um texto de erro no lugar dos produtos. A página não tenta de novo sozinha. |
| Só a conexão ao vivo não abre | Os produtos aparecem, sem atualizações ao vivo. O console do navegador diz "Product updates unavailable:". |

`withAutomaticReconnect` cobre uma conexão que já funcionou. Ele não repete uma primeira tentativa que falhou, e este
código também não. Em nenhum desses casos a página avisa o visitante de que pode estar desatualizada. Uma loja de verdade
mostraria um pequeno aviso e continuaria tentando.

::: details Um aviso no console durante o desenvolvimento
Em desenvolvimento, o [StrictMode do React](https://react.dev/reference/react/StrictMode) monta cada componente, desmonta
e monta de novo, para revelar limpezas esquecidas. A primeira conexão é encerrada enquanto ainda está começando, então
"Product updates unavailable:" pode aparecer uma vez no console mesmo quando está tudo certo. Um build de publicação não
faz isso.
:::

## Dois detalhes que vale saber {#two-details-worth-knowing}

- **Os quadros não levam a lugar nenhum.** Não há uma página para um produto só. A API sabe responder por um produto, e a
  vitrine não pergunta.
- **A área Admin não escuta.** Só a vitrine usa este hook. Veja em [A área Admin](/pt-BR/services/web/admin) como aquela
  página se atualiza.

<div class="deeper">

**Para ir mais fundo:** [O hub de produtos](/pt-BR/services/api/live-updates) mostra o lado do servidor dessa conexão, e
[O lado GraphQL](/pt-BR/services/api/graphql) mostra como a API responde à consulta.

</div>
