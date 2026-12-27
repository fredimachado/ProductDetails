# Modelo de dados

::: tip Em resumo
Todos os dados estão em um banco MongoDB chamado `ProductDetails`, em três coleções: os produtos, as etiquetas deles e as
promoções. Uma quarta registra quais migrações rodaram. Esta página lista todos os campos e índices, como os valores são
guardados e qual programa lê e grava o quê.
:::

Uma **coleção** é um grupo de registros parecidos, e cada registro é um **documento**, um conjunto de valores com nome que
pode conter listas e outros conjuntos de valores. [Guardar dados no MongoDB](/pt-BR/concepts/documents) explica como isso
difere de tabelas.

```mermaid
erDiagram
  Products ||--o| ProductTags : "mesmo Stockcode"
  Products ||--o{ Promotions : "mesmo Stockcode"
  Promotions |o--o| Products : "PromotionId<br/>numa oferta"
```

As linhas do diagrama existem só no código. O MongoDB não confere se o produto de uma promoção existe, e nenhum programa
apaga produtos, etiquetas ou promoções. Só o [script de dados de exemplo](/pt-BR/run/seed-data) esvazia as coleções.

Os exemplos abaixo usam [extended JSON](https://www.mongodb.com/docs/manual/reference/mongodb-extended-json/), o jeito do
MongoDB de escrever tipos que o JSON não tem, como `$numberDecimal` para um decimal exato.

## Products {#products}

Um documento por produto.

| Campo | Guardado como | O que é |
|---|---|---|
| `_id` | texto | O id do próprio documento. Nada no projeto o usa. |
| `Stockcode` | texto | O código do produto, a que todo o resto se refere |
| `Name` | texto | O nome |
| `Description` | texto | Um texto mais longo |
| `Image` | texto | O começo do nome do arquivo da imagem |
| `Price` | decimal | O preço atual, ou seja, o preço de oferta durante uma oferta |
| `WasPrice` | decimal ou `null` | O preço normal durante uma oferta. `null` significa "não está em oferta". |
| `PromotionId` | texto ou `null` | O `_id` da promoção que definiu o preço de oferta |

```json
{
  "_id": "6750a1e0c3d4e5f607182931",
  "Stockcode": "MG-001",
  "Name": "Instrument Cable 3m",
  "Description": "Shielded 3m instrument cable with straight 1/4 inch jacks ...",
  "Image": "cable",
  "Price": { "$numberDecimal": "18.9" },
  "WasPrice": { "$numberDecimal": "20.5" },
  "PromotionId": "6750a1f2c3d4e5f60718293a"
}
```

`WasPrice` faz dois trabalhos. Ele é o preço riscado no quadro do produto, e é por ele que todo programa vê que um produto
está em oferta.

Índices: `_id` e `Stockcode(Asc)`, que é único. É o índice único que recusa um segundo produto com o mesmo código.

Fonte: [`ProductEntity.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Products/ProductEntity.cs)

## ProductTags {#producttags}

No máximo um documento por produto, criado com a primeira etiqueta dele.

| Campo | Guardado como | O que é |
|---|---|---|
| `_id` | texto | O id do próprio documento |
| `Stockcode` | texto | O produto |
| `Tags` | lista | Uma entrada por tipo de etiqueta que o produto já teve |

Cada entrada em `Tags`:

| Campo | Guardado como | O que é |
|---|---|---|
| `Kind` | texto | `Promotion` ou `Information` |
| `Category` | texto | `New`, `Save`, `BestSeller`, `FlashDeal` ou `Clearance` |
| `PromotionId` | texto | A promoção a que a etiqueta pertence. Texto vazio em uma etiqueta posta à mão. |
| `IsEnabled` | true ou false | Se a etiqueta aparece |
| `Value` | decimal ou `null` | O valor economizado em `Save`, senão `null` |

```json
{
  "_id": "6750a1f9c3d4e5f607182950",
  "Stockcode": "MG-001",
  "Tags": [
    {
      "Kind": "Promotion",
      "Category": "Save",
      "PromotionId": "6750a1f2c3d4e5f60718293a",
      "IsEnabled": true,
      "Value": { "$numberDecimal": "1.6" }
    }
  ]
}
```

As etiquetas são desligadas, não removidas. Depois de uma oferta, a entrada `Save` dela fica na lista com `IsEnabled` em
`false`. A oferta seguinte a substitui, porque salvar uma etiqueta toma o lugar de qualquer entrada desligada com o mesmo
`Kind` e `Category`. Por isso a lista é curta e não serve de histórico das ofertas passadas. Se a mensagem que encerra uma
oferta se perde, a entrada `Save` antiga continua ligada. A oferta seguinte então acrescenta uma segunda ao lado dela, e as
duas aparecem.

Índices: `_id` e `Stockcode(Asc)`, que é único.

Fonte: [`ProductTagEntity.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Tags/ProductTagEntity.cs)
e [`Tag.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Tags/Tag.cs)

## Promotions {#promotions}

Um documento por promoção. Eles continuam lá depois que a promoção acaba.

| Campo | Guardado como | O que é |
|---|---|---|
| `_id` | texto | O id da promoção, chamado de `PromotionId` em todos os outros lugares |
| `Stockcode` | texto | O produto |
| `PromotionalPrice` | decimal | O preço de oferta |
| `StartDateUtc` | data | Quando ela pode começar |
| `EndDateUtc` | data | Quando ela termina. Parar uma promoção muda este campo para agora. |
| `PublishedDateUtc` | data ou `null` | Quando o Promotion worker anunciou o começo |
| `PublishedExpiry` | true ou `null` | `true` depois que o worker anunciou o fim |

```json
{
  "_id": "6750a1f2c3d4e5f60718293a",
  "Stockcode": "MG-001",
  "PromotionalPrice": { "$numberDecimal": "18.9" },
  "StartDateUtc": { "$date": "2026-12-27T15:00:00Z" },
  "EndDateUtc": { "$date": "2026-12-29T14:00:00Z" },
  "PublishedDateUtc": { "$date": "2026-12-27T15:00:06.214Z" },
  "PublishedExpiry": null
}
```

Não há um campo de status. Os dois últimos campos e o relógio dizem em que ponto uma promoção está:

| `PublishedDateUtc` | `PublishedExpiry` | Significado |
|---|---|---|
| `null` | `null` | Esperando o começo, ou perdida: terminou antes de ser anunciada |
| uma data | `null` | O começo foi anunciado. A oferta deveria estar valendo. |
| uma data | `true` | O fim foi anunciado. Acabou. |

"Anunciado" significa que o RabbitMQ já tinha confirmado a mensagem quando o campo foi gravado. Isso não prova que um
worker recebeu a mensagem nem que o preço mudou. [Mensagens perdidas](/pt-BR/operations/lost-messages) trata dessa
diferença. Se a mensagem saiu e o campo não pôde ser gravado, a passada seguinte resolve.

Índice: só `_id`. Uma migração já criou um índice único em `Stockcode`, e outra mais tarde o removeu. Veja
[Migração do banco de dados](/pt-BR/services/db-migration).

Fonte: [`PromotionEntity.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Promotions/PromotionEntity.cs)

## Histórico de migrações {#migration-history}

A coleção `_migration_history_` tem um documento por migração que rodou. Quem grava é a biblioteca MongoDB.Entities.

| Campo | O que é |
|---|---|
| `Number` | O número do nome da classe, de 1 a 4 |
| `Name` | O resto do nome da classe, com espaços |
| `TimeTakenSeconds` | Quanto tempo levou |

## Quem lê e quem grava {#who-reads-and-writes}

| Coleção | Gravada por | Lida por |
|---|---|---|
| `Products` | Product API, Product worker | Product API, Promotion API, Promotion worker, Product worker |
| `ProductTags` | Product API, Tagging worker, script de dados de exemplo | Product API, Tagging worker |
| `Promotions` | Promotion API, Promotion worker | Promotion API, Promotion worker |
| `_migration_history_` | Job de migração | Job de migração |

Dois programas gravam em `Products`, e os dois fazem do mesmo jeito: leem o documento, mudam na memória e gravam todos os
campos de volta. Se um admin salva um produto no momento em que o Product worker aplica uma oferta, a gravação mais tardia
vence e a anterior se perde. O mesmo vale para `ProductTags`. Não há um número de versão que perceba isso. Veja
[Duplicatas e conflitos](/pt-BR/beyond/duplicates-and-conflicts).

Nenhuma gravação cobre duas coleções de uma vez. Preço e etiquetas são salvos por dois programas em dois momentos.

## Como os valores são guardados {#how-values-are-stored}

| No C# | No MongoDB |
|---|---|
| `decimal` | `Decimal128`, que mantém os centavos exatos |
| `DateTimeOffset` | `Date`, em UTC com milissegundos. O fuso horário original não é guardado. |
| `enum` | O nome como texto, por exemplo `FlashDeal` |
| `null` | Guardado como `null`, não omitido |
| O `ID` da entidade | `_id`, um texto de 24 dígitos hexadecimais |

Os nomes dos campos são os nomes das propriedades em C#, com a primeira letra maiúscula. No `mongosh`, escreva
`db.Products.find({ Stockcode: "MG-001" })`, com essa maiúscula, porque o MongoDB diferencia maiúsculas de minúsculas.

::: details O que acontece quando a entidade e os dados diferem
Os programas leem documentos pedindo os campos de que precisam. Um campo do banco que a classe C# não conhece é ignorado.
Um campo que falta em um documento antigo volta como `null` ou um valor padrão. O `PromotionId` dos produtos é um caso
desses: ele foi acrescentado depois que as primeiras ofertas já estavam salvas, e o código ainda trata um produto em oferta
sem ele.
:::

<div class="deeper">

**Para ir mais fundo:** [Olhe por dentro](/pt-BR/run/look-inside) mostra como abrir este banco na sua máquina, e
[Um banco, vários serviços](/pt-BR/beyond/shared-database) pergunta o que mudaria se cada serviço tivesse o seu.

</div>
