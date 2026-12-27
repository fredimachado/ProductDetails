# Endpoints REST

::: tip Em resumo
Esta página lista todos os endereços HTTP das duas APIs: o que enviar, quais regras valem, o que volta e o texto exato de
cada recusa. Ela termina com a conexão ao vivo das páginas da vitrine. Ler produtos não está aqui, porque isso passa pelo
[GraphQL](/pt-BR/reference/graphql-schema).
:::

Um **endpoint** é um endereço de um serviço web que faz um trabalho só. Todos os endpoints que mudam algo usam o método
HTTP `POST` e recebem [JSON](https://developer.mozilla.org/docs/Glossary/JSON). Para as ideias por trás deles, leia
[Endpoints REST e validação](/pt-BR/concepts/rest-apis).

| Endpoint | O que faz | Login |
|---|---|---|
| [`POST /auth/login`](#post-auth-login) | Troca a senha do admin por um token | Não |
| [`POST /products/insert`](#post-products-insert) | Cadastra um produto | Admin |
| [`POST /products/update`](#post-products-update) | Substitui os dados de um produto | Admin |
| [`POST /products/tags/assign`](#post-products-tags-assign) | Acrescenta uma etiqueta manual | Admin |
| [`POST /products/tags/remove`](#post-products-tags-remove) | Remove uma etiqueta manual | Admin |
| [`POST /promotions`](#post-promotions) | Cria uma promoção | Admin |
| [`POST /promotions/stop`](#post-promotions-stop) | Encerra a promoção em andamento de um produto | Admin |

Os cinco primeiros pertencem à Product API, em `http://localhost:5076`, e os dois últimos à Promotion API, em
`http://localhost:5110`. Cada API tem uma página em `/swagger`, em todos os ambientes, onde você pode ler e experimentar os
endpoints dela.

## Regras para todos os endpoints {#rules-for-every-endpoint}

### Nomes e tipos {#names-and-types}

Os nomes no JSON são em camel case: `promotionalPrice`. Ao ler, as APIs ignoram maiúsculas e minúsculas. Preços são
números. Datas são textos [ISO 8601](https://pt.wikipedia.org/wiki/ISO_8601) com fuso horário, como
`2026-12-31T18:00:00Z`.

### O token {#the-token}

Os endpoints marcados com **Admin** precisam do token do login em um header:

```http
Authorization: Bearer eyJhbGciOiJIUzI1NiIs...
```

O mesmo token funciona nas duas APIs por uma hora. Sem um token bom, a resposta não tem corpo:

| Status | Quando |
|---|---|
| 401 | Nenhum token, ou um danificado, vencido ou assinado com outra chave |
| 403 | O token é bom, mas este servidor foi iniciado sem `ADMIN_PASSWORD`, então o acesso de admin está desligado |

O token é conferido antes de o corpo ser lido, então uma requisição com token ruim e corpo ruim recebe 401.

### Quando um campo quebra uma regra {#when-a-field-breaks-a-rule}

A resposta é 400 com todos os problemas de uma vez, agrupados por campo:

```json
{
  "statusCode": 400,
  "message": "One or more errors occurred!",
  "errors": {
    "stockcode": [
      "'stockcode' must not be empty.",
      "The length of 'stockcode' must be at least 2 characters. You entered 0 characters."
    ],
    "price": ["'price' must be greater than '0'."]
  }
}
```

O content type é `application/problem+json`, embora o formato seja o do [FastEndpoints](https://fast-endpoints.com/), a
biblioteca por trás dos endpoints, e não o do padrão [Problem Details](https://www.rfc-editor.org/rfc/rfc9457). Os textos
são estes:

| Regra | Texto |
|---|---|
| Não vazio | `'stockcode' must not be empty.` |
| Pelo menos 2 caracteres | `The length of 'stockcode' must be at least 2 characters. You entered 1 characters.` |
| No máximo 10 caracteres | `The length of 'stockcode' must be 10 characters or fewer. You entered 12 characters.` |
| Maior que 0 | `'price' must be greater than '0'.` |

Um nome mais longo é separado em palavras, como em `'promotional Price'`.

::: details Corpos que não são JSON válido, e outros idiomas
- Um JSON que não pode ser lido devolve o mesmo formato, com uma entrada chamada `serializerErrors`. Um valor do tipo
  errado, como `"price": "cheap"`, é informado sob o nome do campo.
- Um corpo com outro content type que não seja `application/json` é recusado com 415. Um corpo sem content type nenhum não
  é lido, então a resposta reclama de campos que faltam.
- O [FluentValidation](https://docs.fluentvalidation.net/en/latest/localization.html), que faz esses textos, os tem em
  muitos idiomas e escolhe pelas configurações de idioma do servidor. Os textos desta página são os em inglês. Os textos
  que o próprio projeto escreve, como "'End Date Utc' must be in the future.", estão sempre em inglês.
- Os endpoints também leem campos da query string, e um valor ali substitui o do corpo. Só a senha está protegida disso,
  porque endereços acabam em arquivos de log.
:::

### Quando a loja diz não {#when-the-shop-says-no}

Uma requisição pode estar bem formada e ainda assim quebrar uma regra da loja. Aí a resposta também é 400, com outro
formato:

```json
{
  "status": "Bad Request",
  "code": 400,
  "reason": "The product MG-099 was not found.",
  "note": "See application log for stack trace."
}
```

Toda recusa dessas é um 400, inclusive "não encontrado" e "já existe", para os quais muitas APIs usariam 404 e 409. Leia
`reason` para distingui-las. O content type é `application/problem+json`, mas os nomes dos campos não são os desse
padrão. Preços e datas dentro de `reason` são escritos nas configurações de idioma do servidor.

### Quando algo quebra {#when-something-breaks}

Qualquer outro erro devolve 500 com o mesmo formato. `status` é então `Internal Server Error!`, e `reason` traz o texto do
erro. No ambiente Production, `reason` é só "An unexpected error has occurred."

Fonte: [`ExceptionHandlerExtensions.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/ExceptionHandlerExtensions.cs)

## Product API {#product-api}

### POST /auth/login {#post-auth-login}

```json
{ "password": "your-admin-password" }
```

| Campo | Regras |
|---|---|
| `password` | Não vazio, no máximo 200 caracteres |

| Status | Corpo | Quando |
|---|---|---|
| 200 | `token` e `expiresAtUtc` | A senha está certa |
| 400 | Erros por campo | Uma regra foi quebrada |
| 401 | Nenhum | A senha está errada |
| 429 | Nenhum | Mais de 5 tentativas em um minuto do mesmo endereço |
| 503 | Problem Details | O servidor não tem senha do admin |

```json
{
  "token": "eyJhbGciOiJIUzI1NiIs...",
  "expiresAtUtc": "2026-12-27T15:30:00+00:00"
}
```

As verificações rodam nesta ordem: tentativas, regras dos campos, senha do admin definida, senha certa. Toda tentativa
conta para as cinco, inclusive uma bem-sucedida. O 503 é um Problem Details de verdade, com o título "Admin login is
disabled". Mais em [Login](/pt-BR/services/api/login).

### POST /products/insert {#post-products-insert}

```json
{
  "stockcode": "MG-013",
  "name": "Capo",
  "description": "Spring capo for acoustic and electric guitars.",
  "image": "picks",
  "price": 15.5
}
```

| Campo | Regras |
|---|---|
| `stockcode` | Não vazio, 2 a 10 caracteres |
| `name` | Não vazio, 2 a 50 caracteres |
| `description` | Não vazio, 2 a 2.000 caracteres |
| `image` | Não vazio. De resto, qualquer texto é aceito. |
| `price` | Maior que 0 |

| Status | `reason` |
|---|---|
| 200 | Sem corpo |
| 400 | `Product MG-013 already exists.` |

Depois disso, todas as páginas da vitrine abertas são avisadas para se atualizar.

::: details Por que uma imagem é obrigatória
O schema GraphQL promete que `image` nunca é `null`. Um único produto sem ela faria a lista inteira falhar em toda
consulta que pede imagens, e a da vitrine pede. A API não consegue conferir mais que isso. Se a aplicação web não tem
uma imagem com esse nome, o produto é salvo e a vitrine mostra uma imagem quebrada.
:::

### POST /products/update {#post-products-update}

O corpo e as regras dos campos são os mesmos de `insert`. O produto é encontrado pelo `stockcode`, e todos os outros campos
são substituídos. Não há como enviar só um deles.

Durante uma oferta, `price` significa o preço normal. O preço de oferta fica como está.

| Status | `reason` |
|---|---|
| 200 | Sem corpo |
| 400 | `The product MG-013 was not found.` |
| 400 | `The regular price 18 of product MG-001 must be higher than its current sale price 18.9.` |

Depois disso, todas as páginas da vitrine abertas são avisadas para se atualizar.

### POST /products/tags/assign {#post-products-tags-assign}

```json
{ "stockcode": "MG-002", "category": "Clearance" }
```

| Campo | Regras |
|---|---|
| `stockcode` | Não vazio |
| `category` | Exatamente `New`, `BestSeller` ou `Clearance`, com essas maiúsculas. Senão: `Category must be one of New, BestSeller, Clearance.` |

| Status | `reason` |
|---|---|
| 200 | Sem corpo |
| 400 | `The product MG-099 was not found.` |

Atribuir uma etiqueta que o produto já tem não muda nada e devolve 200. As páginas da vitrine são avisadas para se
atualizar de qualquer jeito.

### POST /products/tags/remove {#post-products-tags-remove}

O mesmo corpo, as mesmas regras e as mesmas respostas de `assign`. Se o produto não tem a etiqueta, nada muda e a resposta
continua sendo 200. `Save` e `FlashDeal` não podem ser removidas aqui, porque pertencem a uma promoção.

## Promotion API {#promotion-api}

### POST /promotions {#post-promotions}

```json
{
  "stockcode": "MG-002",
  "promotionalPrice": 9.9,
  "startDateUtc": "2026-12-28T09:00:00Z",
  "endDateUtc": "2026-12-31T18:00:00Z"
}
```

| Campo | Regras |
|---|---|
| `stockcode` | Não vazio, 2 a 10 caracteres |
| `promotionalPrice` | Maior que 0. E menor que o preço normal, o que as regras da loja conferem. |
| `startDateUtc` | Nenhuma. Uma hora no passado significa "comece agora". |
| `endDateUtc` | No futuro: `'End Date Utc' must be in the future.` E depois do início: `'end Date Utc' must be greater than '...'.` |

As regras da loja são conferidas nesta ordem:

| Status | `reason` |
|---|---|
| 400 | `Promotion {id} overlaps with new promotion for product MG-002 from {start} to {end}.` |
| 400 | `The product MG-099 was not found.` |
| 400 | `Product MG-001 is already on sale at 18.9 (regular price 20.5). Schedule the new promotion after the current sale ends.` |
| 400 | `The promotional price 21 of product MG-001 must be lower than its regular price 20.5.` |
| 200 | Sem corpo |

- `{id}` é a promoção que já existe. `{start}` e `{end}` são as datas da nova.
- Duas promoções se sobrepõem se têm qualquer momento em comum. Uma pode começar exatamente quando a outra termina.
  Promoções encerradas também contam, então um início muito no passado, ou ausente, pode bater em uma promoção antiga.
- A terceira recusa só vale para uma promoção que começaria na hora.
- Na última, o preço normal de um produto em oferta é o `wasPrice` dele.

Um 200 significa que a promoção foi salva. O preço muda depois, quando o
[Promotion worker](/pt-BR/services/promotion-worker) a encontra. Um admin pode baixar o preço normal antes disso. Se ele
então não for mais maior que o preço promocional, os workers recusam a promoção, e só os logs deles dizem isso.

### POST /promotions/stop {#post-promotions-stop}

```json
{ "stockcode": "MG-001" }
```

| Campo | Regras |
|---|---|
| `stockcode` | Não vazio, 2 a 10 caracteres |

| Status | `reason` |
|---|---|
| 200 | Sem corpo |
| 400 | `The product MG-099 was not found.` |
| 400 | `Product MG-002 is not on sale, so there is no promotion to stop.` |

Ele antecipa o fim da promoção em andamento para agora, e o preço normal volta na próxima passada do Promotion worker.
Chamar de novo antes disso devolve 200 e não muda nada. Uma promoção que ainda não começou não pode ser parada aqui, porque
o produto não está em oferta.

## Saúde e ferramentas {#health-and-tools}

| Endereço | API | O que devolve |
|---|---|---|
| `GET /healthz` | As duas | O texto `Ok`, sempre |
| `GET /health` | As duas, só em Development | `Healthy` ou `Unhealthy`, de todos os health checks |
| `GET /alive` | As duas, só em Development | O mesmo, só do check `self` |
| `/swagger` | As duas | Uma página para ler e experimentar os endpoints |
| `/swagger/v1/swagger.json` | As duas | A mesma descrição em um arquivo no formato OpenAPI, para ferramentas |
| `/graphql` | Product API | [Consultas GraphQL](/pt-BR/reference/graphql-schema) e um editor para elas |

[AppHost e service defaults](/pt-BR/services/apphost) diz o que os health checks olham.

## O hub de produtos {#the-products-hub}

As páginas da vitrine mantêm uma conexão [SignalR](https://learn.microsoft.com/aspnet/core/signalr/introduction) com
`/hubs/products` na Product API. Não precisa de login.

| Direção | Nome | Dados |
|---|---|---|
| Do servidor para a página | `ProductsChanged` | Nenhum |
| Da página para o servidor | Nenhum | |

`ProductsChanged` vai para todas as páginas conectadas depois que um produto ou uma etiqueta foi salvo pela Product API, e
depois que um worker anunciou uma mudança. Ele diz só que algo está diferente. A página então pede os produtos de novo.
Veja [O hub de produtos](/pt-BR/services/api/live-updates).

::: details Chamar os endpoints a partir de um arquivo
O repositório tem dois arquivos `.http`. O Visual Studio, o Rider e a extensão REST Client do Visual Studio Code
conseguem enviar as requisições que estão neles, com um clique para cada uma.

- [`ProductDetails.Api.http`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/ProductDetails.Api.http)
  pede os produtos com uma consulta GraphQL. Não precisa de token.
- [`ProductDetails.Promotion.Api.http`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Promotion.Api/ProductDetails.Promotion.Api.http)
  cria uma promoção para `MG-001`. Ponha o token do [`POST /auth/login`](#post-auth-login) na linha que começa com
  `@Token` e escolha datas que ainda não passaram. Não faça commit do arquivo com o seu token dentro.
:::
