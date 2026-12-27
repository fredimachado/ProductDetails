# O lado GraphQL

::: tip Em resumo
Tudo o que a vitrine mostra vem de uma única consulta GraphQL à Product API. Esta página segue essa consulta pelo
código: as duas perguntas que a API entende, como as etiquetas chegam a cada produto com uma só consulta ao banco, quem
escreve o texto de um selo e quem decide quais selos você vê.
:::

## Um cliente com uma lista {#a-customer-with-a-list}

Um cliente chega ao balcão e diz: "De cada produto, quero o nome, o preço e os adesivos." Ele recebe essas três coisas e
nada mais. Outro cliente diz: "Só o preço do `MG-001`." O mesmo balcão, uma resposta mais curta.

Isso é [GraphQL](https://graphql.org/learn/). A página envia a lista de campos que quer, e a resposta tem exatamente
esse formato. [GraphQL](/pt-BR/concepts/graphql) explica a ideia. Esta é a lista da vitrine:

```graphql
{
  products {
    description
    image
    name
    price
    wasPrice
    stockcode
    tags { category kind text value }
  }
}
```

## Duas perguntas {#two-questions}

O **schema** é a lista do que se pode perguntar. O [HotChocolate](https://chillicream.com/docs/hotchocolate), a
biblioteca por trás disso, monta o schema a partir de classes C#. O método `GetProductsAsync` vira o campo `products`, e
`GetProductAsync` vira `product`. Não há mais nada para manter em sincronia.

| Consulta | Resposta |
|---|---|
| `products` | Todos os produtos |
| `product(stockcode: "MG-001")` | Um produto, ou `null` se não houver nenhum com esse código |

As duas ficam em
[`ProductQueries.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/GraphQL/Products/ProductQueries.cs):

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

Um método que preenche um campo se chama **resolver**. Este copia cada `Product`, a classe com as regras da loja, para um
`ProductModel`, um registro simples feito para o mundo externo. A cópia deixa de fora o `PromotionId`, então quem
consulta vê que um produto está em oferta, mas não qual promoção causou isso.

`products` devolve o catálogo inteiro, sem páginas e sem filtro. O código também não pede nenhuma ordem, então os
produtos vêm na ordem em que o MongoDB os devolve. Com doze produtos, tudo bem. Com milhares, a primeira coisa a
acrescentar seria a paginação.

`product` é mais rigoroso do que parece. O código do produto precisa ser idêntico: `mg-001` não encontra nada. Um código
em branco dá `null` sem consultar o banco.

## De onde vêm as etiquetas {#where-the-tags-come-from}

`ProductModel` não tem etiquetas. Elas ficam em outra coleção, `ProductTags`, e outra classe as acrescenta:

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

`[ExtendObjectType<ProductModel>]` diz ao HotChocolate para acrescentar este método ao produto como um campo chamado
`tags`. `[Parent]` entrega a ele o produto a que o campo pertence. O método só roda se a consulta pedir `tags`. A aba
**Promotions** da área Admin não pede, então a consulta dela nunca toca em `ProductTags`.

### Uma consulta para todas as etiquetas {#one-query-for-all-the-tags}

A consulta da vitrine roda esse método uma vez por produto. Doze produtos significariam doze idas ao banco, além da que
carregou os produtos. O **DataLoader** evita isso. `LoadAsync` não vai ao banco na hora. Ele anota o código, espera os
outros produtos pedirem também e então faz uma chamada com a lista inteira:

```csharp
protected override async Task<IReadOnlyDictionary<string, TagModel[]>> LoadBatchAsync(
    IReadOnlyList<string> keys,
    CancellationToken cancellationToken)
{
    var productTags = await _tagRepository.GetByStockcodeAsync([.. keys], cancellationToken);

    return productTags.ToDictionary(p => p.Stockcode, p =>
        p.Tags.Select(t => new TagModel(/* ... */))
              .ToArray());
}
```

```mermaid
sequenceDiagram
  participant W as Aplicação web
  participant A as Product API
  participant D as DataLoader
  participant M as MongoDB
  W->>A: produtos com etiquetas
  A->>M: todos os produtos
  M-->>A: 12 produtos
  A->>D: etiquetas de MG-001, MG-002, ...
  D->>M: etiquetas destes 12 códigos
  M-->>D: registros de etiquetas
  D-->>A: etiquetas por produto
  A-->>W: uma resposta
```

Assim, a vitrine inteira custa duas consultas ao banco. Um produto sem registro de etiquetas não aparece no dicionário.
O DataLoader devolve `null` para ele, e `?? []` transforma isso em uma lista vazia.

::: details Por que o produto avulso também tem um DataLoader
`product` carrega por meio do `ProductDataLoader`. Para um produto, isso não economiza nada. Ajuda quando uma consulta
pede vários, cada um com o seu nome:

```graphql
{
  first: product(stockcode: "MG-001") { name price }
  second: product(stockcode: "MG-002") { name price }
}
```

Os dois códigos vão ao banco em uma única consulta. `products` não usa esse loader, porque já carrega tudo de uma vez.
[DataLoaders e o problema N+1](/pt-BR/concepts/dataloaders) explica como funciona a espera.
:::

## Quem escreve o texto de um selo {#who-writes-the-text-on-a-badge}

A API envia cada etiqueta com o texto pronto, então a aplicação web não precisa saber como se chama um `BestSeller`.
[`TagText`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/GraphQL/ProductTags/TagText.cs)
cuida das palavras:

```csharp
public static string For(TagCategory category, decimal? value) => category switch
{
    TagCategory.New => "New",
    TagCategory.Save => string.Create(CultureInfo.InvariantCulture, $"Save ${value:N2}"),
    TagCategory.BestSeller => "Best Seller",
    TagCategory.FlashDeal => "Flash Deal",
    TagCategory.Clearance => "Clearance",
    _ => ""
};
```

`N2` significa "escreva este número com duas casas decimais e uma vírgula entre os milhares", como em `Save $1,234.50`.
A aparência de um número depende da **cultura** (culture), o nome que o .NET dá às configurações de idioma e região da
máquina. Com a cultura do Brasil, o mesmo valor seria `1.234,50`. `CultureInfo.InvariantCulture` é uma cultura neutra,
igual em todo lugar, então o selo tem a mesma aparência em qualquer servidor.

O cifrão de dólar é texto comum no código. A aplicação web escreve os preços com o mesmo sinal, então os dois combinam.
Uma loja de verdade guardaria a moeda e formataria os dois a partir dela.

### A economia é calculada quando você pergunta {#the-saving-is-computed-when-you-ask}

O Tagging worker grava a economia quando uma oferta começa: preço normal $20.50, preço de oferta $18.90, economia
de $1.60. Aí um admin aumenta o preço normal para $22.00 com a oferta no ar. A economia gravada ficou
desatualizada, e ninguém a reescreve.

Por isso a API não confia nela. Enquanto um produto tem o "preço anterior" (`wasPrice`), `WithCurrentSaving` troca o
valor gravado pela diferença entre os dois preços que o produto tem naquele momento:

```csharp
var saving = wasPrice - product.Price;
return tags.Select(tag => tag.Category == nameof(TagCategory.Save)
    ? tag with { Value = saving, Text = For(TagCategory.Save, saving) }
    : tag).ToArray();
```

Agora o selo diz $3.10 e sempre concorda com os dois preços acima dele. Se o produto não tem `wasPrice` mas tem uma
etiqueta **Save**, aparece o valor gravado. Isso acontece por um instante quando o Tagging worker termina antes do
Product worker, e por mais tempo quando uma [mensagem se perdeu](/pt-BR/operations/lost-messages).

## Quais etiquetas aparecem, e em que ordem {#which-tags-are-shown-and-in-what-order}

Dois programas decidem, cada um sobre a sua parte.

**A API** devolve todas as etiquetas ligadas, na ordem em que estão gravadas. Quando uma oferta termina, as etiquetas
dela são desligadas, não apagadas, e o repositório as deixa de fora. Veja
[Tagging worker](/pt-BR/services/tagging-worker).

**A aplicação web** escolhe dessa lista, em
[`productTags.js`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/components/productTags.js):

| Lugar no quadro do produto | Quais etiquetas | Quantas |
|---|---|---|
| A faixa, no canto superior direito da imagem | A primeira que o produto tiver entre Flash Deal, Clearance, Best Seller, New | Uma |
| Embaixo do preço | Save | Até duas |

Então um mais vendido em oferta relâmpago mostra só "Flash Deal" como faixa. Quando a oferta termina, "Best Seller"
volta sozinha, porque estava na lista o tempo todo. A área Admin mostra todas as etiquetas que a API devolve.

Uma categoria que a aplicação web não conhece não mostra nada. Você pode acrescentar uma na API primeiro e ensinar a
aplicação web depois.

## Quando algo dá errado {#when-something-goes-wrong}

O GraphQL tem o seu próprio jeito de informar erros. A resposta traz uma lista `errors` ao lado de `data`, ou no lugar
dele. Se o MongoDB não responde, a vitrine mostra o texto desse erro em vez dos produtos.

Aqui não há login. O catálogo é público, e nenhum resolver altera nada. O GraphQL chama uma alteração de **mutation**, e
este schema não tem nenhuma. Toda mudança passa pelos [endpoints REST](/pt-BR/services/api/products-and-tags).

::: details Limites que o HotChocolate define sozinho
O projeto não define limites próprios, então valem os padrões da biblioteca. Na versão 16, são estes:

- Uma consulta pode rodar por 30 segundos. Com um depurador conectado, 30 minutos.
- Toda consulta recebe uma estimativa de custo antes de rodar, e uma cara demais é recusada.
- Fora do ambiente de desenvolvimento, consultas sobre o próprio schema (**introspecção**) são recusadas. O endereço
  `/graphql?sdl` ainda entrega o schema inteiro a qualquer pessoa, em todos os ambientes.
- Um erro só inclui os detalhes da exceção enquanto há um depurador conectado.

A [documentação do HotChocolate](https://chillicream.com/docs/hotchocolate) descreve como mudar cada um.
:::

<div class="deeper">

**Para ir mais fundo:** [Schema GraphQL](/pt-BR/reference/graphql-schema) lista todos os tipos e campos.
[A vitrine](/pt-BR/services/web/storefront) mostra a outra ponta da consulta, e
[Produtos e tags](/pt-BR/services/api/products-and-tags) mostra como os dados entram.

</div>
