# Mensagens

::: tip Em resumo
Três mensagens circulam entre os programas. Duas dizem que uma promoção começou ou terminou, e uma diz que um produto
mudou. Esta página lista os campos delas, os nomes exatos no RabbitMQ, quem envia e quem recebe cada uma e as opções das
filas.
:::

Uma **mensagem** é um pequeno bilhete que um programa deixa para outros no [RabbitMQ](https://www.rabbitmq.com/), sem
esperar resposta. [Mensageria com RabbitMQ](/pt-BR/concepts/messaging) explica os termos, e
[O código de mensageria](/pt-BR/services/messaging-library) mostra como os nomes abaixo são formados.

## As três de relance {#all-three-at-a-glance}

| Mensagem | Exchange | Enviada por | Recebida por |
|---|---|---|---|
| `ProductPromotionMessage` | `promotion` | Promotion worker | Product worker, Tagging worker |
| `ProductPromotionExpiredMessage` | `promotion` | Promotion worker | Product worker, Tagging worker |
| `ProductChangedMessage` | `product` | Product worker, Tagging worker | Product API |

```mermaid
flowchart TB
  PW["Promotion worker"] --> X1(["exchange promotion"])
  X1 --> W["Product worker"]
  X1 --> T["Tagging worker"]
  W --> X2(["exchange product"])
  T --> X2
  X2 --> A["Product API"]
```

## ProductPromotionMessage {#productpromotionmessage}

Uma promoção começou. O Product worker baixa o preço, e o Tagging worker acrescenta as etiquetas.

| Campo | Tipo | O que é |
|---|---|---|
| `PromotionId` | texto | O id do registro da promoção |
| `Stockcode` | texto | O produto |
| `Price` | número | O preço normal do produto, lido logo antes do envio |
| `PromotionalPrice` | número | O preço de oferta |
| `EndDate` | data e hora | Quando a promoção termina, em UTC |

```json
{
  "PromotionId": "6750a1f2c3d4e5f60718293a",
  "Stockcode": "MG-001",
  "Price": 20.5,
  "PromotionalPrice": 18.9,
  "EndDate": "2026-12-29T14:00:00+00:00"
}
```

- Routing key: `product_promotion_message`
- Fonte: [`ProductPromotionMessage.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Messages/ProductPromotionMessage.cs)

`EndDate` está ali por um motivo: o Tagging worker precisa dela para decidir se a oferta é uma flash deal. Ninguém usa
esta mensagem para encerrar a oferta. É para isso que serve a próxima.

## ProductPromotionExpiredMessage {#productpromotionexpiredmessage}

Uma promoção que tinha começado acabou, porque o tempo dela terminou ou porque alguém a parou. O Product worker devolve o
preço normal, e o Tagging worker desliga as etiquetas da promoção.

| Campo | Tipo | O que é |
|---|---|---|
| `PromotionId` | texto | O id do registro da promoção |
| `Stockcode` | texto | O produto |

```json
{
  "PromotionId": "6750a1f2c3d4e5f60718293a",
  "Stockcode": "MG-001"
}
```

- Routing key: `product_promotion_expired_message`
- Fonte: [`ProductPromotionExpiredMessage.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Messages/ProductPromotionExpiredMessage.cs)

O id é importante aqui. O Product worker só devolve o preço se foi esta promoção que o baixou.

## ProductChangedMessage {#productchangedmessage}

Um worker terminou de cuidar de um produto. A Product API repassa a notícia a todas as páginas abertas da vitrine.

| Campo | Tipo | O que é |
|---|---|---|
| `Stockcode` | texto | O produto |

```json
{ "Stockcode": "MG-001" }
```

- Routing key: `product_changed_message`
- Fonte: [`ProductChangedMessage.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Messages/ProductChangedMessage.cs)

Cada worker envia uma depois de cada mensagem de promoção que tratou sem erro, então uma oferta que começa causa duas. Ela
também é enviada quando o worker decidiu não mexer no produto. A Product API ignora o código do produto, porque o sinal
dela para as páginas não carrega dados. Mudanças feitas pela própria Product API não usam esta mensagem. A API avisa as
páginas diretamente.

## Exchanges {#exchanges}

| Exchange | Tipo | Sobrevive a um reinício do RabbitMQ | Declarada por |
|---|---|---|---|
| `promotion` | topic | Sim | Promotion worker, Product worker, Tagging worker |
| `product` | topic | Sim | Product worker, Tagging worker, Product API |

Quem envia e quem recebe declaram a exchange com as mesmas opções, então não importa quem começa primeiro.

## Filas {#queues}

Cada programa que recebe tem uma fila só sua para cada mensagem. O nome é o `queuePrefix` do programa, uma barra, a
exchange, um ponto e a routing key.

| Fila | Lida por |
|---|---|
| `productdetails-worker/promotion.product_promotion_message` | Product worker |
| `productdetails-worker/promotion.product_promotion_expired_message` | Product worker |
| `tagging-worker/promotion.product_promotion_message` | Tagging worker |
| `tagging-worker/promotion.product_promotion_expired_message` | Tagging worker |
| `productdetails-api/product.product_changed_message` | Product API |

O código dá só o nome, então as opções são os valores padrão do RabbitMQ.Client 7.2.2:

| Opção | Valor | Efeito |
|---|---|---|
| `durable` | `false` | A fila some depois de um reinício do RabbitMQ |
| `exclusive` | `true` | Ela pertence a uma conexão e desaparece com ela |
| `autoDelete` | `true` | Ela é apagada quando o último leitor sai |
| `arguments` | nenhum | Sem exchange de dead letter, sem validade, sem limite de tamanho |

Uma fila só existe enquanto o programa dela está rodando e conectado. Uma mensagem enviada enquanto o programa está fora
não é guardada. Veja [Mensagens perdidas](/pt-BR/operations/lost-messages).

Os programas que recebem pegam uma mensagem de cada vez de cada fila (um prefetch de 1) e a confirmam depois que o
handler termina. Se o handler falha, a mensagem é recusada sem voltar para a fila, e se perde.

## O que esperar ao receber {#what-to-expect-as-a-receiver}

- **O RabbitMQ está com toda mensagem enviada.** Quem envia espera até o RabbitMQ confirmar, e recebe uma exceção se
  isso não acontece. O RabbitMQ também confirma uma mensagem que nenhuma fila aceita.
- **As duas mensagens de promoção podem chegar duas vezes.** O Promotion worker marca uma promoção depois do envio. Se a
  marca falha, a passada seguinte pode enviar a mensagem de novo. Os dois que recebem deixam o produto como está quando
  isso acontece. Veja [Duplicatas e conflitos](/pt-BR/beyond/duplicates-and-conflicts).

## O que mais viaja com uma mensagem {#what-else-travels-with-a-message}

O RabbitMQ leva algumas **propriedades** junto do corpo:

| Propriedade | Valor |
|---|---|
| `message_id` | Um novo id aleatório, com 32 dígitos hexadecimais. Quem recebe não o confere. |
| `correlation_id` | Outro id aleatório novo. Ele não liga mensagens relacionadas. |
| `timestamp` | Quando foi enviada, em segundos inteiros |
| `traceparent`, um header | O id do trace atual, acrescentado pela biblioteca do RabbitMQ para a [Observabilidade](/pt-BR/concepts/observability) |

O código não define um modo de entrega, então o RabbitMQ mantém as mensagens na memória e não promete gravá-las em disco.
Também não define um content type. O corpo é JSON em UTF-8, com os nomes das propriedades escritos como no C#.

::: details Mudar uma mensagem
Os dois lados usam o mesmo record C#, então uma mudança chega a eles juntos quando tudo é recompilado. Durante uma
atualização gradual, programas antigos e novos rodam lado a lado. Um campo novo então não faz mal: o lado antigo o ignora,
e o lado novo vê um valor padrão nas mensagens antigas. Renomear um campo faz mal, porque o outro lado não encontra nada
com o nome que conhece. Renomear a classe muda também a routing key.
:::

<div class="deeper">

**Para ir mais fundo:** [Acrescente uma mensagem e um consumidor](/pt-BR/contributing/add-a-message) mostra passo a passo
como criar uma quarta mensagem, e [Mensagens que sobrevivem](/pt-BR/beyond/durable-messaging) mostra o que mudar para que
nenhuma se perca.

</div>
