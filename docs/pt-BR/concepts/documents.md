# Guardar dados no MongoDB

::: tip Em resumo
O MongoDB guarda cada registro como um documento, perto de como você o escreveria numa ficha de papel. O Product Details
tem três tipos de fichas: produtos, promoções e etiquetas. Pequenas classes chamadas repositórios traduzem entre essas
fichas e os objetos da loja. Esta página mostra um documento guardado, o código em volta dele, o que os índices protegem
e o que pode dar errado quando dois programas reescrevem a mesma ficha.
:::

## Fichas numa caixa {#cards-in-a-box}

Imagine os registros da loja de música como fichas numa caixa. Uma ficha para cada produto, com tudo sobre ele: código,
nome, descrição, imagem, preço. Uma segunda caixa guarda os adesivos, uma ficha por produto, e nessa ficha uma lista com
quantos adesivos houver.

Um [banco de dados relacional](https://pt.wikipedia.org/wiki/Banco_de_dados_relacional) guardaria os mesmos fatos como
linhas em tabelas. Uma linha não comporta uma lista, então cada adesivo teria a sua própria linha numa segunda tabela, com
o código do produto ao lado. Para mostrar um produto, você junta de novo as linhas que combinam.

Um [banco de dados de documentos](https://www.mongodb.com/resources/basics/databases/document-databases) mantém numa
ficha o que anda junto. Ler os adesivos de um produto é uma busca só. As fichas de uma caixa podem até ser diferentes
entre si. Isso ajuda quando o formato muda com o tempo, e também significa que o banco não reclama quando falta um campo.

O [MongoDB](https://www.mongodb.com/docs/manual/) chama uma ficha de **documento** e uma caixa de **coleção**.

## O que há no banco {#what-is-in-the-database}

| Coleção | Um documento é | Gravada por |
|---|---|---|
| `Products` | Um produto | Product API, Product worker |
| `Promotions` | Uma promoção, passada, atual ou futura | Promotion API, Promotion worker |
| `ProductTags` | Todas as etiquetas de um produto | Product API, Tagging worker |

Enquanto a oferta do cabo de instrumento está valendo, a ficha dele em `ProductTags` fica assim. O id da promoção e a
notação dos números estão encurtados, e o `_id` da própria ficha ficou de fora:

```json
{
  "Stockcode": "MG-001",
  "Tags": [
    {
      "Kind": "Promotion",
      "Category": "Save",
      "PromotionId": "66f1...",
      "IsEnabled": true,
      "Value": 1.60
    },
    {
      "Kind": "Promotion",
      "Category": "FlashDeal",
      "PromotionId": "66f1...",
      "IsEnabled": true,
      "Value": null
    }
  ]
}
```

Quando a oferta termina, as etiquetas não são apagadas. `IsEnabled` vira `false`, e as leituras deixam essas etiquetas de
fora. As antigas ficam na ficha até que uma nova etiqueta da mesma categoria tome o lugar.

Três detalhes importam para quem lê os dados na mão:

- Tipos e categorias são guardados como texto. O programa define uma regra para isso ao iniciar, então você vê
  `"FlashDeal"` e não o número 4.
- Preços são guardados como [`Decimal128`](https://www.mongodb.com/docs/manual/reference/bson-types/), que mantém 18.90
  exatamente 18.90. O tipo comum de número de ponto flutuante não consegue guardar com exatidão qualquer valor em
  centavos.
- Datas são guardadas como datas do MongoDB em
  [UTC](https://pt.wikipedia.org/wiki/Tempo_Universal_Coordenado), então ordenam e comparam corretamente.

## Duas classes para um produto {#two-classes-for-one-product}

As regras trabalham com `Product`, uma classe do [domínio](/pt-BR/concepts/layers) que sabe como uma oferta começa e
termina. O que vai para o banco é outra classe, `ProductEntity`:

```csharp
[Collection("Products")]
// ...
{
    public string Stockcode { get; init; } = stockcode;
    public string Name { get; init; } = name;
    // ...
    public decimal Price { get; init; } = price;
    public decimal? WasPrice { get; init; } = wasPrice;
    public string? PromotionId { get; init; } = promotionId;
}
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Products/ProductEntity.cs)

Ela tem campos e mais nada. A classe base `Entity` acrescenta um id. Ela vem do
[MongoDB.Entities](https://mongodb-entities.com/), uma biblioteca sobre o driver do próprio MongoDB que deixa mais curtas
as consultas comuns.

Com duas classes, as regras da loja não carregam atributos de banco de dados, e o formato guardado pode continuar o mesmo
enquanto as regras mudam. `PromotionEntity` mostra isso melhor. Ela tem dois campos que dizem se o início e o fim da
promoção foram anunciados. A `Promotion` do domínio não os tem, porque eles pertencem às anotações de um worker.

## Um repositório no meio {#a-repository-in-between}

Um **repositório** é uma classe que carrega e salva um tipo de objeto. O resto do código pede produtos a ele e nunca vê
uma consulta:

```csharp
public async Task<Product?> GetByStockcodeAsync(string stockcode, CancellationToken cancellationToken)
{
    return await Db.Find<ProductEntity, Product>()
        .Match(p => p.Stockcode == stockcode)
        // ...
        .ExecuteFirstAsync(cancellationToken);
}
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Products/ProductRepository.cs)

`Match` escolhe a ficha. A linha deixada de fora copia os campos para um `Product`. O resultado é `null` quando essa ficha
não existe.

## O índice que diz não {#the-index-that-says-no}

Um **índice** é uma lista ordenada que o banco mantém ao lado de uma coleção, como a do fim de um livro. Ele torna rápido
achar um produto pelo código. Um índice **único** faz mais um trabalho. Ele recusa um segundo documento com o mesmo
código.

`Products` e `ProductTags` têm cada uma um índice único em `Stockcode`, e a verificação de produto duplicado depende
dele. O repositório tenta inserir e escuta a recusa:

```csharp
try
{
    await Db.InsertAsync(entity, cancellation: cancellationToken);
}
catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
{
    throw new DuplicateProductException(product.Stockcode);
}
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Products/ProductRepository.cs)

Olhar primeiro e inserir depois pareceria mais natural. Mas dois admins poderiam os dois olhar, os dois não achar nada e
os dois inserir. O banco decide num passo só, então exatamente um deles vence.

`Promotions` não tem essa proteção. O código procura uma promoção que se sobreponha e depois insere, em dois passos.
Duas requisições no mesmo instante podem passar as duas, e um produto fica com duas promoções para o mesmo período. O
preço está a salvo, porque o Product worker se recusa a pôr uma segunda oferta em cima da primeira. O Tagging worker só
procura etiquetas da mesma promoção, então pode aparecer uma segunda etiqueta Save.

`Promotions` não tem índice nenhum em `Stockcode`. A terceira migração criou um único, e a quarta
[o removeu](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.DbMigration/Migrations/_004_delete_promotions_stockcode_index.cs).
Ele permitia uma promoção por produto na vida toda, e a loja quer fazer outra oferta no mês que vem. O resultado é que
cada passada do [Promotion worker](/pt-BR/services/promotion-worker) lê a coleção inteira, duas vezes. Com algumas dezenas
de promoções isso não é nada. Depois de anos de ofertas diárias, seria hora de um índice para o que o worker procura.

::: details Os índices vêm de um job que roda primeiro
O [job de migração](/pt-BR/services/db-migration) cria as coleções e os índices, anota quais passos já fez e termina. O
AppHost só inicia os outros programas .NET depois que o job terminou sem erro. Então, no primeiro início com um banco
vazio, nenhum produto é guardado antes de o índice único existir. Os programas em si não conferem isso. Onde eles rodam
sem o AppHost, alguém precisa rodar o job primeiro.
:::

## Uma ficha por vez {#one-card-at-a-time}

O MongoDB garante que uma gravação em um documento acontece por inteiro ou não acontece. Essa promessa acaba na borda do
documento. Quando uma oferta começa, o preço vai para `Products` e a etiqueta vai para `ProductTags`, e nada amarra os
dois.

O MongoDB tem, sim,
[transações](https://www.mongodb.com/docs/manual/core/transactions/) para vários documentos. Elas precisam de um
[replica set](https://www.mongodb.com/docs/manual/replication/), um grupo de servidores que mantêm os mesmos dados, ou de
um servidor único configurado como um. O AppHost inicia um servidor único comum. E aqui uma transação não ajudaria,
porque as duas gravações são feitas por dois programas diferentes.
[Consistência eventual](/pt-BR/concepts/consistency) descreve como o projeto convive com esse intervalo.

## Quando dois programas reescrevem a mesma ficha {#when-two-programs-rewrite-the-same-card}

Esta é a atualização do repositório:

```csharp
await Db.Update<ProductEntity>()
    .Match(p => p.Stockcode == product.Stockcode)
    .ModifyWith(entity)
    .ExecuteAsync(cancellationToken);
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Products/ProductRepository.cs)

`ModifyWith` define todos os campos do documento com o valor que está na memória, inclusive campos que ninguém queria
mudar. Quase sempre isso não faz mal. Agora um admin corrige um erro no nome do cabo no mesmo instante em que uma oferta
começa:

| Passo | Product API, salvando o nome | Product worker, começando a oferta |
|---|---|---|
| 1 | Lê o cabo: $20.50 | |
| 2 | | Lê o cabo: $20.50 |
| 3 | | Grava $18.90, antes $20.50 |
| 4 | Grava o nome novo e $20.50 | |

O nome está certo e a oferta sumiu. Isso se chama
[atualização perdida](https://en.wikipedia.org/wiki/Write%E2%80%93write_conflict) (lost update). E ninguém conserta. A
promoção já está marcada como anunciada, então o scheduler não a começa de novo. A etiqueta Save ainda pode aparecer, ao
lado do preço normal, até a promoção terminar.

A janela é o tempo entre uma leitura e a gravação que vem depois, em geral poucos milissegundos. Uma loja de demonstração
convive com isso. Numa loja de verdade há duas saídas comuns. Uma é gravar só os campos que mudaram, para que salvar o
nome não mexa no preço. A outra é um número de versão na ficha. Uma gravação diz "mude a versão 7", e se a ficha já está
na versão 8, quem grava precisa recomeçar a partir da ficha nova. Isso se chama
[concorrência otimista](https://en.wikipedia.org/wiki/Optimistic_concurrency_control).
[Duplicatas e conflitos](/pt-BR/beyond/duplicates-and-conflicts) mostra as duas.

As etiquetas têm a mesma fraqueza entre a Product API, onde um admin escolhe "Clearance", e o Tagging worker. `SaveAsync`
lê a ficha mais uma vez logo antes de gravar e junta as duas listas, o que deixa a janela pequena sem fechá-la.

<div class="deeper">

**Para ir mais fundo:** [Modelo de dados](/pt-BR/reference/data-model) lista todos os campos das três coleções.
[Migração do banco de dados](/pt-BR/services/db-migration) explica como os índices são criados, e
[Olhe por dentro](/pt-BR/run/look-inside) mostra como abrir o banco e ler as fichas você mesmo.

</div>

## Para saber mais {#learn-more}

- MongoDB, [Data modeling](https://www.mongodb.com/docs/manual/data-modeling/)
- MongoDB, [Unique indexes](https://www.mongodb.com/docs/manual/core/index-unique/)
- MongoDB.Entities, [Documentação](https://mongodb-entities.com/)
- Martin Fowler, [Repository](https://martinfowler.com/eaaCatalog/repository.html)
