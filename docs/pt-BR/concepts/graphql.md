# GraphQL

::: tip Em resumo
Com GraphQL, a página que precisa de dados escreve exatamente quais campos quer, e o servidor devolve esses campos e
nada mais. Neste projeto toda leitura passa pelo GraphQL, num só endereço, e toda mudança passa por REST. Esta página
explica as palavras schema, query e resolver, mostra o C# por trás delas e diz quando REST puro é a escolha mais
simples.
:::

## Uma lista de compras no balcão {#a-shopping-list-at-the-counter}

Um cliente entra na loja de música e pede o catálogo. O vendedor entrega um folheto impresso com tudo sobre cada
produto. O cliente só queria os preços.

Outro cliente traz uma lista: "De cada produto, o nome e o preço. Só isso." O vendedor preenche a lista e a devolve. Um
terceiro cliente tem uma lista mais longa, que inclui os adesivos. O vendedor atende todos com a mesma prateleira, e a
loja nunca precisa imprimir um folheto novo.

O folheto é um endereço web clássico, que sempre devolve o mesmo formato de dados. A lista é uma **query**
[GraphQL](https://graphql.org/learn/), uma consulta. O cliente escreve o formato que quer, e a resposta volta nesse
formato.

Este projeto tem os dois clientes numa só aplicação web. A vitrine pede sete coisas de cada produto, incluindo as
etiquetas. A tela Promotions da área Admin precisa de quatro, então a lista dela é mais curta:

```graphql
query PromotionProducts {
  products {
    stockcode
    name
    price
    wasPrice
  }
}
```

O navegador envia esse texto para `http://localhost:5076/graphql`, e a resposta tem o mesmo encaixe:

```json
{
  "data": {
    "products": [
      {
        "stockcode": "MG-002",
        "name": "Electric Guitar Strings",
        "price": 12.00,
        "wasPrice": null
      }
    ]
  }
}
```

A resposta de verdade lista todos os produtos. Nenhuma das duas telas precisou de mudança no servidor.

## Schema, query, resolver {#schema-query-resolver}

Três palavras cobrem quase todo o GraphQL.

O **schema** é o cardápio. Ele lista todos os tipos, os seus campos e o que cada campo devolve. Um cliente só pode pedir
o que está nele, e o servidor confere cada query com ele antes de fazer qualquer trabalho. Uma query com um campo que
não existe recebe um erro que cita o campo.

Uma **query** é um pedido feito com o cardápio. Esta API oferece dois pontos de partida: `products` devolve o catálogo
inteiro, e `product(stockcode: "MG-001")` devolve um produto ou `null`.

Um **resolver** é o pedaço de código que busca um campo. O servidor percorre a query de cima para baixo. Primeiro roda o
resolver de `products`. Depois, para cada produto do resultado, preenche os campos. A maioria não precisa de código,
porque o valor já está em mãos. As etiquetas precisam, pois ficam guardadas em outra coleção.

```mermaid
flowchart TB
  Q["query: products com name, price, tags"] --> P["Resolver de products<br/>lê a coleção Products"]
  P --> A["Produto MG-001"]
  P --> B["Produto MG-002"]
  A --> A1["name, price<br/>já carregados"]
  A --> A2["Resolver de tags"]
  B --> B1["name, price<br/>já carregados"]
  B --> B2["Resolver de tags"]
  A2 --> D["Coleção ProductTags"]
  B2 --> D
```

Se a query não pede `tags`, o resolver delas nunca roda, e o servidor nem lê aquela coleção. É o que acontece na tela
Promotions.

## Em C#, os métodos são o schema {#in-c-the-methods-are-the-schema}

A Product API usa o [HotChocolate](https://chillicream.com/docs/hotchocolate), um servidor GraphQL para .NET. Você
escreve classes comuns, e ele deriva o schema delas. Este método é o campo `products`:

```csharp
public async Task<IEnumerable<ProductModel>> GetProductsAsync(
    [Service] IProductRepository productRepository,
    CancellationToken cancellationToken)
{
    var products = await productRepository.GetAllAsync(cancellationToken);

    return products.Select(product => new ProductModel(
            product.Stockcode,
            product.Name,
            product.Description,
            product.Image,
            product.Price,
            product.WasPrice))
        .ToList();
}
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/GraphQL/Products/ProductQueries.cs)

O HotChocolate tira `Get` e `Async` do nome e deixa a primeira letra minúscula, então `GetProductsAsync` vira
`products`. Os parâmetros não são argumentos da query. O HotChocolate reconhece o repositório como um serviço e o token
como algo dele, e os entrega. Já em `GetProductAsync`, o simples `string stockcode` vira um argumento.

`ProductModel` é um pequeno record feito para esta API. O `Product` do domínio também tem um `PromotionId`, e o
`ProductModel` o deixa de fora. O que não está no modelo não está no cardápio.

Os tipos do C# também passam para o schema. `decimal? WasPrice` pode ser `null` no schema, e `decimal Price` não pode. O
ponto de interrogação do C# vira uma promessa para todos os clientes.

### Um campo que vem de outro lugar {#a-field-from-somewhere-else}

As etiquetas não fazem parte do registro do produto, então uma classe separada acrescenta o campo:

```csharp
[ExtendObjectType<ProductModel>]
public class ProductTagsExtensions
{
    public async Task<IEnumerable<TagModel>> GetTagsAsync(
        [Parent] ProductModel product,
        ProductTagDataLoader productTagDataLoader,
        CancellationToken cancellationToken)
    {
        var productTags = await productTagDataLoader.LoadAsync(product.Stockcode, cancellationToken);

        return TagText.WithCurrentSaving(product, productTags ?? []);
    }
}
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/GraphQL/ProductTags/ProductExtensions.cs)

`[ExtendObjectType<ProductModel>]` diz "acrescente estes métodos como campos de um produto". `[Parent]` entrega o
produto que o servidor está preenchendo. A classe dos produtos não sabe que etiquetas existem.

Lido ao pé da letra, este método carrega as etiquetas de um produto, então uma lista de doze produtos significaria doze
leituras. O `ProductTagDataLoader` evita isso.
[DataLoaders e o problema N+1](/pt-BR/concepts/dataloaders) explica como.

## O que esta API deixa de fora {#what-this-api-leaves-out}

O GraphQL tem mais partes do que este projeto usa:

- **Mutations** são o jeito do GraphQL de mudar dados. Aqui toda mudança é um [endpoint REST](/pt-BR/concepts/rest-apis).
- **Subscriptions** empurram dados para o cliente. A vitrine recebe um sinal do [SignalR](/pt-BR/concepts/real-time) no
  lugar disso e então envia a sua query de novo.
- **Paginação** divide uma lista longa. `products` sempre devolve o catálogo inteiro, o que serve para doze produtos e
  não serviria para cem mil.
- **Autorização** está ligada na configuração, mas nenhum campo a exige. Qualquer pessoa pode ler tudo o que o schema
  oferece, e numa vitrine a ideia é essa.

## O que uma query aberta pode custar {#what-an-open-query-can-cost}

Um endereço REST faz uma quantidade conhecida de trabalho. Com GraphQL quem decide é o cliente, então um estranho pode
escrever uma query cara de propósito. O HotChocolate impõe alguns limites por padrão, e este projeto não acrescenta
nenhum:

- Ele dá a cada query um **custo** antes de rodá-la e recusa a que for cara demais. Por padrão a soma dos campos pode
  chegar a 1.000, e um campo que precisa de um resolver assíncrono conta 10. O cálculo não tem como saber o tamanho de
  `products`, porque nada no schema diz isso, e conta a lista como um item.
- Ele interrompe uma query que roda por mais de 30 segundos.
- Fora do ambiente Development ele desliga a [introspecção](https://graphql.org/learn/introspection/), o recurso que
  deixa uma query pedir o próprio schema. Isso não faz do schema um segredo. O endereço `/graphql?sdl` o entrega a
  qualquer pessoa, em todos os ambientes.

O schema aqui é pequeno e não tem voltas. Uma etiqueta não leva de novo ao produto, então ninguém consegue aninhar uma
query em cem níveis. Um truque continua aberto. Uma query pode pedir o mesmo campo muitas vezes com nomes diferentes, e
quem segura isso é o limite de custo.

### Quando algo quebra {#when-something-breaks}

O GraphQL responde com uma lista `errors` ao lado de `data`, então um campo que falha não precisa estragar o resto.
Isso só funciona com um campo que pode ser `null`. Aqui `products` e `tags` não podem. Se as etiquetas de um produto não
podem ser lidas, a lista `products` inteira se perde junto.

Suponha que alguém edite um produto à mão no banco e grave uma palavra como preço. O driver do banco não consegue
transformá-la em número e lança uma exceção. Uma exceção pode ter detalhes sobre o servidor, e o HotChocolate não os
envia. O cliente vê "Unexpected Execution Error", a menos que haja um depurador ligado à API. O motivo fica no servidor.
Lá, o [trace](/pt-BR/concepts/observability) da requisição marca o campo que falhou e diz o tipo da exceção.

Quando o MongoDB está fora do ar, o cliente vê outra coisa. O driver continua procurando o servidor, e depois de 30
segundos o limite de tempo encerra a query. A resposta tem o status 500, o código `HC0045` e a mensagem "The request
exceeded the configured timeout of `00:00:30`."

## Quando REST é mais simples {#when-rest-is-simpler}

O GraphQL tem um preço: uma biblioteca dos dois lados, um schema para cuidar e o padrão DataLoader para aprender. REST é
um começo melhor quando:

- **Há um cliente com um formato.** Se a vitrine fosse a única leitora, um só endereço que devolve os produtos com as
  etiquetas faria o mesmo trabalho com menos código.
- **Você quer o cache comum do HTTP.** Um navegador ou uma
  [CDN](https://pt.wikipedia.org/wiki/Rede_de_fornecimento_de_conte%C3%BAdo) consegue guardar a resposta de um endereço
  `GET` por um minuto sem ajuda nenhuma. A vitrine envia as suas queries como requisições `POST` para um único endereço,
  que esses caches ignoram.
- **Você está mudando dados.** "Crie esta promoção" tem um formato só e precisa de um sucesso ou de uma falha claros.
  Por isso este projeto grava com REST.

O GraphQL começa a compensar quando várias telas ou aplicativos leem os mesmos dados em formatos diferentes, ou quando
uma tela precisaria de três requisições. Aqui ele atende dois tipos de tela, o que basta para mostrar a ideia. Uma loja
tão pequena viveria bem sem ele.

<div class="deeper">

**Para ir mais fundo:** [O lado GraphQL](/pt-BR/services/api/graphql) passa por todas as classes desta API, e o
[Schema GraphQL](/pt-BR/reference/graphql-schema) lista todos os campos. Para digitar a sua própria query num navegador,
veja [Experimente](/pt-BR/run/try-it).

</div>

## Para saber mais {#learn-more}

- GraphQL Foundation, [Introduction to GraphQL](https://graphql.org/learn/)
- ChilliCream, [Documentação do HotChocolate](https://chillicream.com/docs/hotchocolate)
- OWASP, [GraphQL cheat sheet](https://cheatsheetseries.owasp.org/cheatsheets/GraphQL_Cheat_Sheet.html)
