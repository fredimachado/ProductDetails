# Mensagens perdidas

::: tip Em resumo
Uma oferta começa ou termina quando dois workers recebem, cada um, uma mensagem. Neste projeto uma mensagem pode se
perder, e nada a envia de novo. Aí uma oferta nunca aparece, ou nunca vai embora. Esta página mostra as quatro formas de
isso acontecer, como ver qual worker perdeu o quê e como consertar à mão.
:::

## Um aviso em uma sala vazia {#a-call-into-an-empty-room}

Na loja de música, alguém avisa em voz alta: "A oferta das cordas acabou!" O colega da impressora de etiquetas está
no depósito e não ouve nada. Quem avisou já riscou a linha no calendário, então não vai avisar de novo. As cordas
continuam a $9.00, hoje e no mês que vem.

Ninguém cometeu um erro que você possa apontar. O aviso foi dado, e o calendário confirma. Você só descobre olhando a
prateleira.

## Quatro formas de perder uma {#four-ways-to-lose-one}

| Como | O que se perde |
|---|---|
| **O worker não estava lá.** Uma fila só vive enquanto o worker dela está conectado. O RabbitMQ descarta uma mensagem que não encontra fila, e não conta a quem a enviou | Toda mensagem enviada enquanto o worker está fora |
| **A fila sumiu com mensagens dentro.** O worker parou, a conexão dele caiu ou o RabbitMQ reiniciou | O que estava esperando, e a mensagem que estava sendo tratada |
| **O handler falhou.** O worker diz ao RabbitMQ para descartar a mensagem, e não há uma [fila de dead letter](https://www.rabbitmq.com/docs/dlx), um lugar para mensagens que falharam | Essa mensagem, para esse worker |
| **Ela nunca foi enviada.** O Promotion worker primeiro marca a promoção e depois publica. O RabbitMQ estava fora do ar, ou o programa parou no meio | Essa mensagem, para os dois workers |

Cada worker tem as suas próprias filas, então nos três primeiros casos um deles pode perder uma mensagem que o outro
recebeu.

Isso se chama entrega **no máximo uma vez** (at most once): uma mensagem chega uma vez ou não chega. Os padrões da
biblioteca para uma fila declarada só com o nome levam a isso, e
[O código de mensageria](/pt-BR/services/messaging-library) passa por eles.

::: details A única mensagem que pode se perder
`ProductChangedMessage` diz à Product API para avisar as vitrines. Se ela se perde, os dados continuam certos, e uma
página aberta fica desatualizada até o próximo sinal ou até ser recarregada. Não precisa de conserto.
:::

## Como a loja fica {#what-the-shop-looks-like}

| Quem perdeu | Um início perdido | Um fim perdido |
|---|---|---|
| Os dois | Nada acontece. Preço normal, sem selo | A oferta continua, preço e selo |
| Só o Product worker | Um selo **Save** com o preço normal | Sem selo, mas **ainda com o preço de oferta** |
| Só o Tagging worker | O preço de oferta sem selo | O preço normal com um selo antigo |

Um início perdido acaba quando chega o fim planejado: a mensagem sobre o fim desliga qualquer selo e desfaz qualquer
preço de oferta. Um fim perdido fica. Nenhum temporizador olha para ele de novo.

## Como perceber {#how-to-notice}

Muitas vezes uma pessoa vê primeiro. Para ter certeza, olhe os três registros do produto.
[Olhe por dentro](/pt-BR/run/look-inside) mostra como abrir um shell do MongoDB. Depois:

```js
db.Promotions.find({ Stockcode: "MG-002" }).sort({ StartDateUtc: -1 })
db.Products.findOne({ Stockcode: "MG-002" })
db.ProductTags.findOne({ Stockcode: "MG-002" })
```

Pegue o `_id` da promoção que você está investigando e compare. Se a oferta acabou de começar ou de terminar, espere
alguns segundos antes.

| A promoção | O produto ou as etiquetas | Conclusão |
|---|---|---|
| `PublishedDateUtc` é `null` | Qualquer | Ainda não anunciada. Confira se o Promotion worker está rodando |
| `PublishedDateUtc` preenchido, `PublishedExpiry` é `null`, fim no futuro | O produto tem outro `PromotionId`, ou `null` | O Product worker perdeu o início |
| O mesmo | Nenhuma etiqueta `Save` com este `PromotionId` | O Tagging worker perdeu o início |
| `PublishedExpiry` é `true` | O produto ainda tem este `PromotionId` | O Product worker perdeu o fim |
| `PublishedExpiry` é `true` | Uma etiqueta com este `PromotionId` tem `IsEnabled: true` | O Tagging worker perdeu o fim |

Os logs dizem por quê. No worker que perdeu a mensagem, procure "Error while handling message." por volta daquela hora. Se
há um erro, o worker recebeu a mensagem e a descartou, e o motivo está na entrada. Se o motivo é uma regra violada, como
um preço de oferta acima do normal, enviar a mensagem de novo dá o mesmo erro. Se não há nenhuma entrada, a mensagem nunca
chegou.

[O que vigiar em produção](/pt-BR/beyond/monitoring) tem consultas que procuram em todos os produtos de uma vez.

## O que não ajuda {#what-does-not-help}

Estas são as coisas que você tentaria primeiro quando um preço não acompanhou:

| Você tenta | O preço perdeu o início | O preço perdeu o fim |
|---|---|---|
| Criar a promoção de novo | Recusado. A perdida ainda cobre esse período | Recusado. O produto ainda está em oferta |
| Clicar em **Stop** | Recusado. O produto não está em oferta | "Promotion stopped", e nada acontece |
| Editar o preço na área Admin | Funciona, mas não cria uma oferta | Muda o preço normal. O preço de oferta continua |
| Reiniciar os workers | Nada muda | Nada muda |

O **Stop** é o que engana. Ele traz o fim de uma promoção para agora, mas só se o fim ainda está por vir. Aqui ele já
passou, então não há nada para trazer, e a resposta continua sendo 200.

## Conserte {#repair-it}

O conserto certo depende do que se perdeu:

| Perdido | Por quem | Conserto |
|---|---|---|
| O fim | Um dos workers, ou os dois | [Limpe a marca do fim](#a-lost-end-the-sale-stays) |
| O início | Os dois workers | [Limpe a marca do início](#a-lost-start-the-sale-never-appears) |
| O início | Só um worker | [Envie a mensagem para esse worker](#only-one-worker-missed-the-start) |

Antes de começar, confira se os três workers estão rodando e se as cinco filas existem na página de gerenciamento do
RabbitMQ. Do contrário, a mensagem repetida também se perde.

### Um fim perdido: a oferta continua {#a-lost-end-the-sale-stays}

Tire a marca que diz que o fim foi anunciado:

```js
db.Promotions.updateOne({ _id: "<promotion id>" }, { $set: { PublishedExpiry: null } })
```

O id é texto simples, então não o coloque em `ObjectId(...)`. Na próxima passada, em até cerca de dez segundos, o
Promotion worker encontra uma promoção que terminou e não foi anunciada, e a anuncia para os dois workers.

Isso é seguro, não importa qual worker perdeu a mensagem. Uma etiqueta que já está desligada continua desligada. Se o
preço já voltou, o Product worker registra uma `InvalidWasPriceException` e não muda nada. Se outra oferta já está no ar,
ele registra um aviso e não mexe nessa oferta.

### Um início perdido: a oferta nunca aparece {#a-lost-start-the-sale-never-appears}

Se **os dois** workers perderam o início, limpe a outra marca:

```js
db.Promotions.updateOne({ _id: "<promotion id>" }, { $set: { PublishedDateUtc: null } })
```

A próxima passada anuncia a oferta, desde que o fim dela ainda esteja por vir.

::: warning Só faça isso se o produto não estiver em oferta
Suponha que só o Tagging worker perdeu o início e que o produto já tem o preço de oferta. Se você limpar
`PublishedDateUtc` agora, o Promotion worker vê uma promoção não anunciada e um produto em oferta, então espera. Além
disso, ele só anuncia o fim de promoções que têm a marca. Então essa oferta nunca terminaria. Se isso já aconteceu, volte
a colocar uma data em `PublishedDateUtc`, por exemplo `new Date()`.
:::

### Só um worker perdeu o início {#only-one-worker-missed-the-start}

Envie a mensagem de novo, só para esse worker. Anunciá-la aos dois daria um segundo selo a um produto que já tem um selo
**Save**.

1. Abra a página de gerenciamento do RabbitMQ em `http://localhost:45672` e faça login como descreve
   [Olhe por dentro](/pt-BR/run/look-inside).
2. Em **Queues and Streams**, abra a fila do worker que perdeu a mensagem:
   `productdetails-worker/promotion.product_promotion_message` para o preço, ou
   `tagging-worker/promotion.product_promotion_message` para as etiquetas.
3. Em **Publish message**, coloque isto em **Payload**, com os valores da sua promoção, e publique:

```json
{
  "PromotionId": "<promotion id>",
  "Stockcode": "MG-002",
  "Price": 12.00,
  "PromotionalPrice": 9.00,
  "EndDate": "2026-12-31T18:00:00Z"
}
```

`Price` é o preço **normal**, então use o `WasPrice` se o produto já está em oferta. Os nomes precisam ser escritos
exatamente assim. Faça isso só enquanto o fim estiver por vir. A promoção ainda tem a marca, então o fim será anunciado
normalmente.

Se só falta o selo, há um caminho sem nada disso: clique em **Stop**, espere o preço normal voltar e crie a promoção de
novo.

### Comece do zero {#start-over}

Na sua própria máquina, o [script de dados de exemplo](/pt-BR/run/seed-data) é o conserto mais rápido. Ele apaga
**todos** os produtos, promoções e etiquetas, inclusive os seus, e cria os dados de exemplo de novo. As novas ofertas
fazem o mesmo caminho de qualquer outra, então os workers precisam estar rodando.

## Como evitar {#preventing-it}

Consertar à mão serve para uma oferta em uma máquina. Uma loja de verdade mudaria três coisas: filas que ficam quando um
worker está fora, uma segunda tentativa quando um handler falha, e uma marca que só é gravada depois que a mensagem saiu
com segurança.
[Mensagens que sobrevivem](/pt-BR/beyond/durable-messaging) cobre as duas primeiras, e
[O outbox](/pt-BR/beyond/outbox), a terceira.

<div class="deeper">

**Para ir mais fundo:** [O que acontece quando uma parte falha](/pt-BR/operations/failures) mostra quais falhas levam até
aqui. [Mensagens](/pt-BR/reference/messages) lista todos os campos e nomes de fila.

</div>
