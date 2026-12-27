# DataLoaders e o problema N+1

::: tip Em resumo
Uma lista de doze produtos, cada um com as suas etiquetas, pode custar treze consultas ao banco se cada produto buscar
as próprias etiquetas. Um DataLoader junta todas essas pequenas consultas e as transforma em uma. Esta página mostra o
problema em números, a classe que o resolve aqui e o que essa classe lembra e não lembra.
:::

## Doze idas ao estoque {#twelve-trips-to-the-stockroom}

Um cliente pede o catálogo com os adesivos de cada produto. O vendedor tem a lista de produtos no balcão, mas os
adesivos estão anotados num livro no estoque. O vendedor lê o primeiro produto, vai até o estoque, procura e volta.
Depois o segundo produto, e outra caminhada. Doze produtos, doze caminhadas.

Um vendedor melhor lê a lista inteira primeiro, escreve os doze códigos num papel e caminha uma vez.

O primeiro jeito é conhecido como **problema N+1**. Uma consulta busca a lista, e depois mais N buscam algo para cada um
dos N itens. Procurar é rápido. O que pesa é a caminhada, porque toda consulta a um banco de dados é uma ida e volta
pela rede.

| Produtos na lista | Sem DataLoader | Com um |
|---|---|---|
| 12 | 13 consultas | 2 consultas |
| 100 | 101 consultas | 2 consultas |
| 1.000 | 1.001 consultas | 2 consultas |

O problema se esconde bem. Com dois produtos num banco de teste, ninguém repara em três consultas.

## Por que o GraphQL cai nele {#why-graphql-runs-into-it}

No [GraphQL](/pt-BR/concepts/graphql), cada campo que exige trabalho tem a sua própria função pequena, um resolver. O
resolver de `tags` recebe um produto e devolve as etiquetas dele. Ele não sabe que outros onze produtos estão sendo
preenchidos ao mesmo tempo. Isso o mantém simples, e é o que faz do N+1 o resultado natural.

Um **DataLoader** deixa o resolver continuar simples assim. O resolver pede uma chave a ele e espera. O DataLoader ainda
não vai ao banco. Ele espera os outros resolvers pedirem também e então busca todas as chaves juntas. O padrão vem da
[biblioteca DataLoader do Facebook](https://github.com/graphql/dataloader). O HotChocolate, o servidor GraphQL usado
aqui, traz a sua própria versão para .NET, chamada GreenDonut.

```mermaid
sequenceDiagram
  participant R as Resolvers de tags
  participant L as ProductTagDataLoader
  participant M as MongoDB
  R->>L: MG-001
  R->>L: MG-002
  R->>L: ... até MG-012
  Note over L: nenhuma chave nova por um momento
  L->>M: etiquetas destes 12 códigos
  M-->>L: os registros que encontrou
  L-->>R: cada resolver recebe as suas etiquetas
```

## A classe neste projeto {#the-class-in-this-project}

Um DataLoader tem um método para escrever. Ele recebe uma lista de chaves e devolve o que encontrou para elas:

```csharp
protected override async Task<IReadOnlyDictionary<string, TagModel[]>> LoadBatchAsync(
    IReadOnlyList<string> keys,
    CancellationToken cancellationToken)
{
    var productTags = await _tagRepository.GetByStockcodeAsync([.. keys], cancellationToken);

    return productTags.ToDictionary(p => p.Stockcode, p =>
        // ...
}
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/GraphQL/ProductTags/ProductTagDataLoader.cs)

A classe herda de `BatchDataLoader<string, TagModel[]>`: a chave é o código de um produto, e o valor são as etiquetas
dele. A parte deixada de fora transforma cada etiqueta guardada na forma que a API devolve. A classe base junta e
distribui. O método do repositório pede ao MongoDB todos os registros cujo código está na lista, o que o índice único em
`Stockcode` responde rápido.

O resolver só chama `LoadAsync` com o código do seu próprio produto:

```csharp
var productTags = await productTagDataLoader.LoadAsync(product.Stockcode, cancellationToken);

return TagText.WithCurrentSaving(product, productTags ?? []);
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/GraphQL/ProductTags/ProductExtensions.cs)

`LoadAsync` devolve uma [task](https://learn.microsoft.com/dotnet/csharp/asynchronous-programming/), a promessa de um
valor que chega depois. Doze resolvers seguram doze delas. Quando a única consulta volta, as doze se completam.

Um produto sem nenhuma etiqueta não tem registro na coleção, então o código dele falta no dicionário. Isso é permitido.
O DataLoader dá `null` para ele, e `?? []` transforma isso numa lista vazia.

## Quando ele decide ir {#when-it-decides-to-go}

O DataLoader não tem como saber quantos resolvers ainda vão pedir. O HotChocolate observa a chegada das chaves. Na versão
16.7.8, a usada aqui, ele envia um lote quando nenhuma chave nova chegou por 250 microssegundos, um quarto de milésimo
de segundo. Se as chaves continuam pingando, ele envia o que tem depois de 50 milissegundos. Um lote leva até 1.024
chaves, e mais chaves significam mais um lote.

Então as "2 consultas" da tabela são o que você tem até 1.024 produtos. Depois disso é mais uma consulta a cada 1.024.
Os três números são padrões, e o projeto não muda nenhum.

## O que ele lembra {#what-it-remembers}

Um DataLoader também mantém um **cache**, uma memória das chaves que já tem. Se duas partes da mesma query precisam das
etiquetas de `MG-001`, a segunda recebe a resposta da primeira. A chave viaja até o banco uma vez.

A memória dura uma requisição GraphQL. A requisição seguinte começa com uma vazia. Isso é de propósito. Dentro de uma
resposta, tudo concorda, porque cada chave é lida uma vez. E nenhum visitante vê preços de uma requisição anterior, então
ninguém precisa calcular quando um valor lembrado ficou velho demais. Isso também significa que esse cache não faz nada
por um segundo visitante. Mil visitantes que abrem a vitrine causam duas mil consultas, duas cada um.

Uma falha também é compartilhada. Se a única consulta falha, todos os resolvers que esperam por ela falham junto. As
chaves que falharam não são lembradas.

## Onde o outro DataLoader trabalha {#where-the-other-dataloader-works}

O projeto tem um segundo, `ProductDataLoader`, e é fácil dar crédito demais a ele. O campo `products` não o usa. Esse
campo lê a coleção inteira pelo repositório, o que já é uma consulta só, então não há nada para juntar.

O `ProductDataLoader` serve o outro campo, `product(stockcode)`. Para um produto ele não economiza nada. Ele ajuda quando
uma query pede vários pelo nome:

```graphql
{
  cable: product(stockcode: "MG-001") { name price }
  strings: product(stockcode: "MG-002") { name price }
  again: product(stockcode: "MG-001") { wasPrice }
}
```

Três campos, dois códigos diferentes, uma consulta ao MongoDB.

Os dois campos não dividem memória. Uma query que pede `products` e também `product(stockcode: "MG-001")` lê esse produto
duas vezes, porque `products` não conta ao DataLoader o que encontrou.

::: details Nenhuma linha registra estas classes
O `Program.cs` e a configuração do GraphQL nunca citam os DataLoaders. O HotChocolate cria um quando um resolver tem um
parâmetro de um tipo DataLoader, e o mantém pelo resto daquela requisição. A documentação dele agora recomenda outro
estilo, em que você escreve um método estático marcado com `[DataLoader]` e um
[source generator](https://learn.microsoft.com/dotnet/csharp/roslyn-sdk/source-generators-overview) escreve a classe
durante a compilação do projeto. As classes escritas à mão aqui fazem o mesmo trabalho, com cada passo à vista.
:::

## Duas regras para escrever um {#two-rules-for-writing-one}

**Devolva pela chave, nunca pela posição.** O banco devolve os registros que encontrou em qualquer ordem e deixa de fora
os que não existem. Por isso `LoadBatchAsync` devolve um dicionário.

**Uma chave precisa ser única no resultado.** `ToDictionary` lança uma exceção quando dois registros têm o mesmo código, e
aí todos os produtos do lote ficam sem etiquetas. Um índice único em `ProductTags.Stockcode` garante que isso não
aconteça. O [job de migração](/pt-BR/services/db-migration) o cria.

## Existe outro jeito? {#is-there-another-way}

O MongoDB consegue combinar duas coleções numa consulta, com
[`$lookup`](https://www.mongodb.com/docs/manual/reference/operator/aggregation/lookup/). Isso pouparia a segunda ida. O
porém é que a consulta combinada rodaria para toda lista, mesmo quando ninguém pediu etiquetas. Você também poderia
guardar as etiquetas dentro do produto, e uma leitura traria os dois. Aqui dois programas passariam a gravar no mesmo
registro, o Product worker por causa do preço e o Tagging worker por causa das etiquetas, e
[cada gravação substitui o produto inteiro](/pt-BR/concepts/documents).

O DataLoader mantém as duas coleções separadas e custa uma consulta a mais, só quando alguém pede etiquetas. Para
qualquer lista que precisa de algo de um segundo lugar, é um bom ponto de partida. A ideia também funciona sem GraphQL.
Se um dia você escrever um laço com uma consulta dentro, junte as chaves primeiro e pergunte uma vez.

<div class="deeper">

**Para ir mais fundo:** [O lado GraphQL](/pt-BR/services/api/graphql) mostra os DataLoaders entre as outras classes, e
[Olhe por dentro](/pt-BR/run/look-inside) mostra onde ver as consultas de uma requisição.

</div>

## Para saber mais {#learn-more}

- ChilliCream, [DataLoader](https://chillicream.com/docs/hotchocolate/v16/resolvers-and-data/dataloader)
- GraphQL Foundation, [DataLoader para JavaScript](https://github.com/graphql/dataloader), o original
- Microsoft, [Efficient querying in EF Core](https://learn.microsoft.com/ef/core/performance/efficient-querying), o mesmo
  problema com um banco relacional
