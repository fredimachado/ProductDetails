# Schema GraphQL

::: tip Em resumo
A Product API responde a consultas GraphQL em `/graphql`. O schema é pequeno: um tipo de consulta com dois campos e dois
tipos, para produtos e etiquetas. Esta página lista tudo, com um exemplo para cada pergunta. Não há mutations nem
subscriptions. As mudanças passam pelos [endpoints REST](/pt-BR/reference/rest-endpoints).
:::

[GraphQL](https://graphql.org/learn/) é uma linguagem em que quem chama diz os nomes dos campos que quer. O **schema** é a
lista de tudo o que se pode pedir. Para entender a ideia, leia [GraphQL](/pt-BR/concepts/graphql). Para ver como este
schema é montado, leia [O lado GraphQL](/pt-BR/services/api/graphql).

## O schema inteiro {#the-whole-schema}

```graphql
schema {
  query: ProductQueries
}

type ProductQueries {
  product(stockcode: String!): ProductModel
  products: [ProductModel!]!
}

type ProductModel {
  stockcode: String!
  name: String!
  description: String!
  image: String!
  price: Decimal!
  wasPrice: Decimal
  tags: [TagModel!]!
}

type TagModel {
  kind: String!
  category: String!
  text: String!
  value: Decimal
}

scalar Decimal
```

Um ponto de exclamação significa que o valor nunca é `null`. `[TagModel!]!` é uma lista que sempre existe, talvez vazia, e
nunca contém `null`. `Decimal` é um número que mantém os centavos exatos, o que combina com dinheiro.

Ninguém escreve esse texto à mão. O [HotChocolate](https://chillicream.com/docs/hotchocolate), a biblioteca de GraphQL, o
deriva das classes C#, e os nomes dos tipos são os nomes das classes. O arquivo exato de uma API em execução está em
`http://localhost:5076/graphql?sdl`.

Esse arquivo tem algumas linhas a mais que o bloco acima, todas da biblioteca:

- `product`, `products` e `tags` terminam com `@cost(weight: "10")`. O peso conta para o
  [limite de custo](#errors-and-limits). Uma linha que começa com `directive @cost` explica o peso.
- `Decimal` tem uma descrição e um link para as regras dele.
- Um enum chamado `ApplyPolicy` faz parte das regras de login da biblioteca. Nenhum campo aqui o usa.

## Consultas {#queries}

### products {#products}

Devolve todos os produtos. Não recebe argumentos: não há filtro, ordenação nem paginação, e a ordem é a que o MongoDB
devolver.

```graphql
{
  products {
    stockcode
    name
    price
    wasPrice
    tags {
      category
      text
    }
  }
}
```

```json
{
  "data": {
    "products": [
      {
        "stockcode": "MG-001",
        "name": "Instrument Cable 3m",
        "price": 18.9,
        "wasPrice": 20.5,
        "tags": [
          { "category": "Save", "text": "Save $1.60" },
          { "category": "FlashDeal", "text": "Flash Deal" }
        ]
      },
      {
        "stockcode": "MG-002",
        "name": "Electric Guitar Strings",
        "price": 12,
        "wasPrice": null,
        "tags": []
      }
    ]
  }
}
```

### product {#product}

Devolve um produto, ou `null`.

| Argumento | Tipo | Regra |
|---|---|---|
| `stockcode` | `String!` | Obrigatório. A comparação é exata, então maiúsculas e minúsculas fazem diferença. |

Um código desconhecido e um em branco devolvem `null`, sem erro.

```graphql
query OneProduct($code: String!) {
  product(stockcode: $code) {
    name
    description
    price
  }
}
```

Com as variáveis `{ "code": "MG-006" }`:

```json
{
  "data": {
    "product": {
      "name": "Ukulele",
      "description": "Soprano ukulele with a mahogany body, nylon strings and geared tuners.",
      "price": 46
    }
  }
}
```

## Tipos {#types}

### ProductModel {#productmodel}

| Campo | Tipo | O que é |
|---|---|---|
| `stockcode` | `String!` | O código do produto, único, por exemplo `MG-001` |
| `name` | `String!` | O nome no quadro do produto |
| `description` | `String!` | Um texto mais longo. A vitrine o pede e não o mostra. |
| `image` | `String!` | O começo de um nome de arquivo. `cable` corresponde a `cable-sm.png` na aplicação web. |
| `price` | `Decimal!` | O que um visitante paga agora. Durante uma oferta, o preço de oferta. |
| `wasPrice` | `Decimal` | O preço normal durante uma oferta, `null` fora dela |
| `tags` | `[TagModel!]!` | As etiquetas ativas do produto. Só são carregadas se a consulta as pedir. |

Fonte: [`ProductModel.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/GraphQL/Products/ProductModel.cs)

O registro do produto no banco também tem um `PromotionId`. O schema o deixa de fora.

### TagModel {#tagmodel}

| Campo | Tipo | O que é |
|---|---|---|
| `kind` | `String!` | De onde vem a etiqueta: `Promotion` ou `Information` |
| `category` | `String!` | Qual etiqueta é. Veja a tabela abaixo. |
| `text` | `String!` | As palavras do adesivo |
| `value` | `Decimal` | Em `Save`, o valor economizado. `null` em todas as outras. |

Fonte: [`TagModel.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/GraphQL/ProductTags/TagModel.cs)

| `category` | `kind` | `text` | Quem define |
|---|---|---|---|
| `New` | `Information` | `New` | Admin |
| `BestSeller` | `Information` | `Best Seller` | Admin |
| `Clearance` | `Information` | `Clearance` | Admin |
| `Save` | `Promotion` | `Save` e o valor | Tagging worker |
| `FlashDeal` | `Promotion` | `Flash Deal` | Tagging worker |

`kind` e `category` são textos simples no schema, e não enums do GraphQL, então uma ferramenta não consegue listar para
você os valores permitidos. No código C#, os dois também têm um valor `Unknown`, e `TagKind` tem `Stock`. Nada no projeto
cria etiquetas com eles.

::: details Como o valor de Save é calculado
Enquanto o produto tem um `wasPrice`, a API ignora o valor salvo e calcula `wasPrice` menos `price` a cada resposta. Se um
admin aumenta o preço normal durante uma oferta, o adesivo fica certo na hora. Se a etiqueta chega antes de o preço ter
mudado, `wasPrice` ainda é `null` e o valor salvo é usado.

`text` sempre tem um cifrão de dólar, uma vírgula entre os milhares e um ponto antes dos centavos, como em
`Save $1,234.50`. As configurações de idioma da máquina em que a API roda não mudam isso.
:::

## Enviar uma consulta {#sending-a-query}

Uma consulta é um `POST` HTTP com JSON. Não precisa de login.

```sh
curl http://localhost:5076/graphql \
  -H "Content-Type: application/json" \
  -d '{"query":"{ product(stockcode: \"MG-001\") { name price } }"}'
```

Um `GET` com a consulta no endereço também funciona. Em um navegador, o mesmo endereço abre o
[Nitro](https://chillicream.com/docs/nitro), um editor que conhece o schema e completa os nomes dos campos.
A página [Experimente](/pt-BR/run/try-it) o usa.

## Erros e limites {#errors-and-limits}

Uma consulta que pede um campo que não existe é recusada antes de qualquer código rodar. A resposta tem uma lista chamada
`errors` e nenhum `data`.

Se uma exceção interrompe o código por trás de um campo, a mensagem é só "Unexpected Execution Error", a menos que haja um
depurador ligado à API. O HotChocolate não escreve o motivo no log. O [trace](/pt-BR/concepts/observability) da requisição
diz o tipo da exceção.

Um banco que não responde tem outro resultado, porque o limite de tempo abaixo encerra a consulta antes. Depois de 30
segundos, a resposta tem o status 500, o código `HC0045` e a mensagem "The request exceeded the configured timeout of
`00:00:30`."

O projeto não define limites próprios. Estes vêm do HotChocolate 16.7.8:

| Limite | Valor |
|---|---|
| Tempo de uma consulta | 30 segundos |
| Custo de uma consulta | 1.000 para campos e 10.000 para tipos, contados pelas regras do próprio HotChocolate |
| Tamanho de uma requisição | 20.480.000 bytes |
| Consultas rodando ao mesmo tempo | 64 |
| Pedir o próprio schema por uma consulta | Permitido só no ambiente Development |

O último limite não vale para o endereço `/graphql?sdl`. Ele entrega o schema a qualquer pessoa, em todos os ambientes.

::: details Salvar o schema em um arquivo
O `Program.cs` termina com `RunWithGraphQLCommands`, que acrescenta comandos ao programa. Este grava o schema em um
arquivo sem iniciar o servidor web:

```sh
dotnet run --project src/ProductDetails.Api -- schema export
```

Ele cria dois arquivos em `src/ProductDetails.Api`: `schema.graphqls`, com o schema, e `schema-settings.json`, com
configurações para outras ferramentas de GraphQL. O programa ainda lê as próprias configurações antes, então
`ADMIN_JWT_SIGNING_KEY` precisa ter um texto de pelo menos 32 caracteres, ou ele para com um erro.
:::

<div class="deeper">

**Para ir mais fundo:** [DataLoaders e o problema N+1](/pt-BR/concepts/dataloaders) mostra por que pedir `tags` de doze
produtos custa uma chamada ao banco, e não doze.

</div>
