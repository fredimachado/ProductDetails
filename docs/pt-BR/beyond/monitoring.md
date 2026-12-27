# O que vigiar em produção

::: tip Em resumo
Quando este projeto falha, em geral falha em silêncio. Uma oferta não começa, falta um adesivo, e nenhuma página mostra um
erro. Esta página lista as poucas perguntas que vale a pena fazer o tempo todo, onde estão as respostas hoje, e quais delas
deveriam acordar alguém. A melhor é sobre a própria loja: toda oferta que deveria estar valendo está mesmo valendo?
:::

## Uma volta pela loja {#walking-through-the-shop}

Mia não confere se as lâmpadas usam a voltagem certa. Mia dá uma volta pela loja e olha: há um adesivo em tudo o que está
em oferta? A lista de preços é desta semana? Tem alguém no balcão?

Vigiar um software funciona do mesmo jeito. Comece pelo que um visitante notaria, que é um **sintoma**. Olhe as máquinas só
para achar a **causa**. Um processador ocupado não é um problema se toda oferta começa na hora. Um sistema calmo em que
nenhuma oferta começa desde terça-feira é.

## O que o projeto informa hoje {#what-the-project-reports-today}

Todo programa .NET envia logs, medições e traces pelo
[OpenTelemetry](https://opentelemetry.io/docs/what-is-opentelemetry/) se `OTEL_EXPORTER_OTLP_ENDPOINT` está definido. No
seu computador o Aspire define, e o painel dele mostra tudo. [Observabilidade](/pt-BR/concepts/observability) explica os
três tipos.

O painel é uma ferramenta de desenvolvimento. Ele guarda na memória o que recebe e não envia alertas. Em produção você
apontaria a mesma configuração para um sistema que guarda os dados e consegue chamar você.

As medições são as gerais: requisições web, requisições de saída e o runtime do .NET. Nada mede ofertas, mensagens ou
logins em si. As duas APIs respondem a `/healthz` com um `Ok` fixo, e aos workers não dá para perguntar nada.

## Quatro perguntas que valem a pena {#four-questions-worth-asking}

### Toda oferta começou na hora? {#did-every-sale-start-on-time}

Esta é a pergunta mais útil daqui, porque pega quase todas as falhas do caminho: um Promotion worker parado, um RabbitMQ
fora do ar, uma mensagem perdida. A resposta está no MongoDB. Primeiro, as promoções que estão na hora e não foram
publicadas em dois minutos:

```js
db.Promotions.find({
  PublishedDateUtc: null,
  StartDateUtc: { $lt: new Date(Date.now() - 2 * 60 * 1000) },
  EndDateUtc: { $gt: new Date() },
});
```

O Promotion worker olha a cada poucos segundos, então dois minutos é bastante folga. Um caso inofensivo também aparece: uma
promoção que espera porque o produto ainda está em oferta por causa de uma anterior.

Depois, as promoções que contam como publicadas mas cujo produto não sabe nada delas. Isso é uma mensagem de início
perdida, ou uma oferta que o Product worker recusou, por exemplo porque o preço normal foi baixado nesse meio-tempo:

```js
db.Promotions.aggregate([
  { $match: {
      PublishedDateUtc: { $lt: new Date(Date.now() - 2 * 60 * 1000) },
      EndDateUtc: { $gt: new Date() } } },
  { $lookup: {
      from: "Products", localField: "_id", foreignField: "PromotionId", as: "product" } },
  { $match: { product: { $size: 0 } } },
]);
```

### Toda oferta acabou? {#did-every-sale-end}

Uma oferta que continua custa dinheiro à loja, então esta importa mais para Mia. Procure produtos que estão em oferta por
causa de uma promoção que já acabou:

```js
db.Products.aggregate([
  { $match: { PromotionId: { $ne: null } } },
  { $lookup: {
      from: "Promotions", localField: "PromotionId", foreignField: "_id", as: "promotion" } },
  { $match: {
      "promotion.EndDateUtc": { $lt: new Date(Date.now() - 2 * 60 * 1000) } } },
]);
```

As três rodam no [mongosh](https://www.mongodb.com/docs/mongodb-shell/), no banco de dados `ProductDetails`. Elas só leem.
Para uma loja deste tamanho, rodá-las uma vez por minuto não custa quase nada.

### Os workers estão escutando? {#are-the-workers-listening}

O RabbitMQ sabe, e é o único que sabe. Enquanto tudo roda, há cinco filas com um consumidor cada:

| A fila começa com | Quantas |
|---|---|
| `productdetails-worker/` | 2 |
| `tagging-worker/` | 2 |
| `productdetails-api/` | 1 |

Como as filas somem junto com o programa, o sinal de alarme hoje é uma fila que **falta**, e não uma fila comprida. Um
worker que não consegue criar as suas filas para ao iniciar, então esse você nota de qualquer jeito. Um worker que
perdeu a conexão e continua tentando recuperá-la parece bem visto de fora, e só é descoberto assim. Depois da mudança
para [filas duráveis](/pt-BR/beyond/durable-messaging) é o contrário. A fila sempre existe, e você procura filas sem
consumidor, mensagens à espera e qualquer coisa numa fila de dead letters.

O [plugin do Prometheus](https://www.rabbitmq.com/docs/prometheus) do RabbitMQ oferece esses números para coleta. O caminho
`/metrics/detailed` os dá para cada fila, desde que você diga no endereço quais grupos de números quer.

### Alguém está tentando adivinhar a senha? {#is-someone-guessing-the-password}

A Product API já mede toda requisição, com a rota e o código de status, em
[`http.server.request.duration`](https://learn.microsoft.com/aspnet/core/metrics/http). Para `/auth/login`:

- **401** é uma senha errada. Algumas por dia são normais, algumas centenas não são.
- **429** significa que alguém gastou as cinco tentativas de um minuto. Uma pessoa raramente faz isso. Um script faz o
  tempo todo.
- **503** significa que nenhuma senha do admin está definida, então ninguém consegue entrar.

O log não registra o endereço de quem chamou. Para isso você precisa do log do proxy que fica na frente.

## Duas linhas de log para procurar {#two-log-lines-to-look-for}

| Mensagem no log | O que significa |
|---|---|
| `Promotion pass failed. The next one starts in 10s.` | Uma olhada no calendário falhou. Uma só é inofensiva. Uma atrás da outra significa que nenhuma oferta começa nem acaba |
| `Error while handling message.` | Uma mensagem foi jogada fora, e uma oferta ou um adesivo agora está errado |

As duas são registradas como erros, com a exceção. A primeira vem do Promotion worker. A segunda não diz qual é o
produto. A linha "Received ... Message" logo antes dela diz.

Vigie os reinícios também. A Product API, o Product worker e o Tagging worker param ao iniciar se o RabbitMQ lhes recusa
uma fila. Se a plataforma inicia um deles de novo e de novo, procure `RESOURCE_LOCKED` no log. Significa que outra cópia
ainda está com a fila.

## O que merece um alerta {#what-deserves-an-alert}

Um alerta só deve chegar a uma pessoa se houver algo para essa pessoa fazer. Todo o resto pertence a uma página que você
olha de manhã.

| Alerta | Quando | Primeiro passo |
|---|---|---|
| Uma oferta não acabou | Algum resultado por 5 minutos | Conserte como mostra [Mensagens perdidas](/pt-BR/operations/lost-messages) |
| Uma oferta não começou | Algum resultado por 5 minutos | O Promotion worker está rodando, e as passadas dele dão certo? |
| Falta a fila de um worker | Por 2 minutos | Reinicie esse worker |
| Muitos logins com erro | Mais de 100 em 10 minutos | Olhe o log do proxy, bloqueie o endereço |

Os números são um ponto de partida, não uma medição. Aumente-os se eles chamarem você à toa.

## Uma medição própria {#a-measurement-of-its-own}

As consultas perguntam ao MongoDB de fora. O Promotion worker também poderia dizer quanto está atrasado, cada vez que
publica:

```csharp
// Not in the repository.
private static readonly Meter Meter = new("ProductDetails.Promotions");
private static readonly Histogram<double> StartDelay =
    Meter.CreateHistogram<double>("productdetails.promotion.start_delay", unit: "s");

// ... in PublishStartedPromotions, after the message is published:
StartDelay.Record((nowUtc - promotion.StartDateUtc).TotalSeconds);
```

`AddMeter("ProductDetails.Promotions")` nos [service defaults](/pt-BR/services/apphost) enviaria essa medição junto com as
outras.

Um número assim tem um ponto cego. Um worker que parou não informa nada, e nada se parece muito com "nenhum atraso". Então
as consultas continuam sendo o melhor alarme. A medição ajuda na pergunta que vem depois, "desde quando?".

## O que este projeto acrescentaria primeiro {#what-this-project-would-add-first}

1. **As duas verificações das ofertas,** num job pequeno que roda a cada minuto e registra um erro para cada resultado.
   Não pede nenhum servidor novo e acha a maioria das falhas.
2. **Um health check para os workers** que falha quando um worker está sem conexão com o RabbitMQ ou quando várias
   passadas seguidas falharam.
3. **Um lugar para onde enviar logs e medições,** com os quatro alertas acima.

<div class="deeper">

**Para ir mais fundo:** [O que acontece quando uma parte falha](/pt-BR/operations/failures) diz como cada falha aparece
vista de fora. A página do NCafe sobre
[monitoramento](https://fredimachado.github.io/NCafe/pt-BR/beyond/monitoring) cobre o método geral.

</div>
