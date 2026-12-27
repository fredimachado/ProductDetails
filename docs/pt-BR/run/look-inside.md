# Olhe por dentro

::: tip Em resumo
A aplicação web só mostra o resultado final. Esta página abre as partes que ficam atrás dela: o painel do Aspire para
logs e traces, a página de gerenciamento do RabbitMQ para as mensagens, o MongoDB para os registros guardados e as
páginas onde você pode enviar requisições às APIs à mão. Cada seção diz aonde ir e o que procurar.
:::

## Por que olhar por dentro {#why-look-inside}

Quando você começa uma oferta, a vitrine muda alguns segundos depois. Se não mudar, a página não sabe dizer por quê. A
resposta está nos fundos da loja: a lista de promoções, os recados que os workers passam adiante e o diário que cada
programa mantém.

| Ferramenta | Endereço | O que você vê |
|---|---|---|
| [Painel do Aspire](#the-aspire-dashboard) | O link do terminal | Todos os programas, com logs e traces |
| [Gerenciamento do RabbitMQ](#rabbitmq-exchanges-and-queues) | `http://localhost:45672` | Exchanges, filas e conexões |
| [MongoDB](#mongodb-the-stored-records) | `localhost:57017`, ou um shell no contêiner | Produtos, etiquetas e promoções |
| [Nitro](#the-graphql-page-and-swagger) | `http://localhost:5076/graphql` | O schema GraphQL e um lugar para rodar consultas |
| [Swagger](#the-graphql-page-and-swagger) | `/swagger` em cada API | Todos os endpoints REST |

## O painel do Aspire {#the-aspire-dashboard}

[Rode com o Aspire](/pt-BR/run/aspire#the-dashboard) diz como abri-lo. As páginas dele:

- **A primeira página**, atrás do ícone de casa, lista todas as peças com estado e endereço. Selecione uma para ver os
  detalhes e as variáveis de ambiente. Aqui você pode parar e iniciar uma peça só, o que [Quebre você mesmo](/pt-BR/run/break-it) aproveita.
- **Console logs** mostra o que cada programa imprime, como num terminal.
- **Structured logs** mostra as mesmas entradas como registros com campos, de todos os programas juntos. Você pode
  filtrar.
- **Traces** mostra trabalhos que passaram por vários programas.
- **Metrics** mostra números ao longo do tempo, como quantas requisições uma API respondeu.

Comece uma oferta e observe **Structured logs**. Estas entradas contam a história em ordem:

| Programa | A entrada começa com | O que quer dizer |
|---|---|---|
| `productdetails-promotion-api` | `Started processing CreatePromotionCommand` | A promoção está sendo conferida e salva |
| `productdetails-promotion-worker` | `Publishing promotion:` | Uma olhada achou a promoção, e ela já começou |
| `productdetails-worker` | `Received ProductPromotionMessage Message:` | O Product worker recebeu a sua cópia |
| `productdetails-tagging-worker` | `Received ProductPromotionMessage Message:` | O Tagging worker recebeu a cópia dele |
| os dois workers | `Published ProductChangedMessage message` | O trabalho está feito e anunciado |
| `productdetails-api` | `Received ProductChangedMessage Message:` | A Product API está prestes a avisar as vitrines |

Quando um preço ou uma etiqueta não mudou, procure uma entrada que diz `Error while handling message.` Ela traz o motivo e
quer dizer que a mensagem foi jogada fora.

## Acompanhe uma oferta num trace {#follow-a-sale-in-a-trace}

Um **trace** é o registro de um trabalho enquanto ele passa pelo sistema. Cada passo dele é um **span**, com nome, começo
e duração. [Observabilidade](/pt-BR/concepts/observability) explica os dois do zero.

Na página **Traces**, procure um trace chamado `productdetails-promotion-worker: publish product_promotion_message`.
Abra o trace. Cada linha é um span. Uma linha mais à direita pertence à que está acima dela, e `MSG` marca um span que
trata de uma mensagem. É isto que as linhas querem dizer:

| Linha | Programa ao lado | O que aconteceu |
|---|---|---|
| `MSG rabbitmq promotion` | `productdetails-promotion-worker` | Ele enviou a mensagem de que a oferta começou |
| `MSG rabbitmq promotion`, duas vezes | `productdetails-worker` e `productdetails-tagging-worker` | Cada um recebeu a sua cópia |
| `find` e `update`, com `Products` ou `ProductTags` | Os mesmos dois workers | A seta aponta para o MongoDB. O Product worker leu e salvou o produto, e o Tagging worker, as etiquetas |
| `MSG rabbitmq product`, duas vezes | Os mesmos dois workers | Cada um enviou a mensagem de que o produto mudou |
| `MSG rabbitmq product`, duas vezes | `productdetails-api` | Ela recebeu essas duas mensagens |

![O trace de uma oferta no painel do Aspire: 16 linhas com barras numa linha do tempo. Abaixo da mensagem do Promotion worker, as barras do Tagging worker e do Product worker se sobrepõem, e cada uma termina com uma mensagem para a Product API](/images/aspire-trace.png)

Os dois workers receberam a mesma mensagem e trabalharam nela ao mesmo tempo. É
[um evento com vários consumidores](/pt-BR/concepts/fan-out), desenhado numa linha do tempo.

Abaixo de cada linha de mensagem recebida há mais uma, que diz só `MSG rabbitmq`. A de cima vem da biblioteca do
RabbitMQ, que entrega a mensagem. A de baixo vem do código do próprio projeto e dura o tempo do trabalho. Esses nomes
são curtos. Clique numa linha para ver o nome completo do span, como `product_promotion_message receive`, e os detalhes
dele.

Repare no que falta: o clique em **Create promotion**. Aquela requisição tem um trace próprio, que termina quando a
promoção é salva. O Promotion worker encontra o registro mais tarde, e nada nele diz qual requisição o criou. Por isso,
uma oferta deixa dois traces, com a espera no MongoDB entre eles.

::: details Como o trace atravessa o RabbitMQ
A biblioteca cliente do RabbitMQ põe o id do span atual nos cabeçalhos de cada mensagem que envia. Do outro lado, a
mesma biblioteca lê o cabeçalho e faz do span de quem enviou o pai do seu próprio span. O pacote do Aspire para RabbitMQ
liga isso. Os spans cujo nome completo termina em `receive` vêm do código do próprio projeto, em
[`RabbitMqConsumerService`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqConsumerService.cs).
:::

## RabbitMQ: exchanges e filas {#rabbitmq-exchanges-and-queues}

A página de gerenciamento do RabbitMQ fica em `http://localhost:45672`. O usuário é `guest`. A senha está no painel:
selecione `rabbitmq` e procure `RABBITMQ_DEFAULT_PASS`.

**Exchanges.** Uma exchange é o balcão onde as mensagens são entregues. O RabbitMQ cria algumas por conta própria:
`(AMQP default)` e outras com nomes que começam com `amq.`. O projeto acrescenta duas:

| Exchange | Quem envia para ela | Mensagens |
|---|---|---|
| `promotion` | Promotion worker | "Uma oferta começou", "uma oferta terminou" |
| `product` | Product worker, Tagging worker | "Um produto mudou" |

**Filas (Queues).** Uma fila guarda mensagens para um ouvinte até ele pegar cada uma. São cinco:

| Fila | Quem lê |
|---|---|
| `productdetails-worker/promotion.product_promotion_message` | Product worker |
| `productdetails-worker/promotion.product_promotion_expired_message` | Product worker |
| `tagging-worker/promotion.product_promotion_message` | Tagging worker |
| `tagging-worker/promotion.product_promotion_expired_message` | Tagging worker |
| `productdetails-api/product.product_changed_message` | Product API |

![A página Queues do site de gerenciamento do RabbitMQ: cinco filas com as marcas AD e Excl, todas rodando e sem mensagens à espera](/images/rabbitmq-queues.png)

O nome diz tudo: quem lê, depois a exchange, depois o tipo de mensagem. Abra uma e olhe **Bindings**. Um binding é a
regra que diz "ponha nesta fila uma cópia das mensagens com este rótulo".

As filas estão quase sempre vazias, porque cada programa pega a mensagem assim que ela chega. Cada fila é **exclusiva**:
pertence à conexão do programa que a criou e desaparece quando esse programa para. É por isso que a página se recusa a
mostrar mensagens com **Get messages**, e é também por isso que um worker parado perde anúncios.

**Experimente: envie você uma mensagem.** Abra a exchange `product` e encontre **Publish message**. Digite
`product_changed_message` como routing key e isto como payload:

```json
{ "Stockcode": "MG-001" }
```

A Product API recebe essa mensagem como qualquer outra e avisa todas as vitrines abertas. Para ver isso, abra a vitrine,
abra as ferramentas de desenvolvedor do navegador na aba **Network** e publique a mensagem de novo. Aparece uma
requisição para `graphql`. Nada muda na página, porque nenhum produto mudou.

## MongoDB: os registros guardados {#mongodb-the-stored-records}

O jeito mais simples de entrar é pelo shell dentro do contêiner. Descubra o nome do contêiner:

```sh
docker ps --filter "name=mongodb-" --format "{{.Names}}"
```

Depois abra o `mongosh`, o shell do MongoDB, no banco da loja. O comando lê o usuário e a senha do próprio contêiner, e
por isso você não precisa digitá-los. Rode no PowerShell 7.3 ou mais novo, ou no Bash:

```sh
docker exec -it <container> sh -c 'mongosh ProductDetails -u "$MONGO_INITDB_ROOT_USERNAME" -p "$MONGO_INITDB_ROOT_PASSWORD" --authenticationDatabase admin --tls --tlsAllowInvalidCertificates --tlsAllowInvalidHostnames'
```

As três opções que começam com `--tls` são para a conexão criptografada, que o Aspire configura quando a sua máquina tem
um [certificado de desenvolvimento](/pt-BR/run/prerequisites#trust-the-development-certificate). Sem ele, tire as três.

Agora você pode pedir registros:

```js
show collections
db.Products.find({ Stockcode: "MG-001" })
db.ProductTags.find({ Stockcode: "MG-001" })
db.Promotions.find({ Stockcode: "MG-001" })
```

| Coleção | O que olhar |
|---|---|
| `Products` | Durante uma oferta, `Price` é o preço de oferta, `WasPrice` é o normal, e `PromotionId` diz qual promoção fez isso |
| `ProductTags` | Um documento para cada produto que já teve uma etiqueta. Uma etiqueta retirada continua lá, com `IsEnabled: false` |
| `Promotions` | `PublishedDateUtc` é preenchido quando o começo é anunciado, e `PublishedExpiry`, quando o fim é |
| `_migration_history_` | As migrações que já rodaram |

Comece uma oferta e rode a consulta de `Promotions` duas vezes, na hora e dez segundos depois. `PublishedDateUtc` não tem
valor na primeira vez e tem uma data na segunda. É por esse campo que o Promotion worker sabe o que falta fazer.

Digite `exit` para sair. [Modelo de dados](/pt-BR/reference/data-model) lista todos os campos.

::: warning Olhe, mas cuidado ao mudar
Nada confere o que você escreve aqui, e nenhum programa é avisado. Uma vitrine aberta não percebe a mudança até outra
coisa fazer com que ela pergunte de novo.
:::

## A página do GraphQL e o Swagger {#the-graphql-page-and-swagger}

O **Nitro**, em `http://localhost:5076/graphql`, é uma página para explorar o lado GraphQL da Product API. Além de rodar
consultas, ela mostra o schema: todos os tipos e campos que você pode pedir.
[Experimente](/pt-BR/run/try-it#_8-ask-with-graphql) tem uma consulta para começar.

O **Swagger** lista os endpoints REST e deixa você chamar cada um, com um botão **Authorize** para o token:

- Product API: `http://localhost:5076/swagger`
- Promotion API: `http://localhost:5110/swagger`

## Endpoints de saúde {#health-endpoints}

As duas APIs também respondem a requisições pequenas que só perguntam "você está aí?". Um endereço assim se chama
[health check](https://learn.microsoft.com/pt-br/aspnet/core/host-and-deploy/health-checks).

| Caminho | Quando responde | O que diz |
|---|---|---|
| `/alive` | Só em desenvolvimento | O programa responde |
| `/health` | Só em desenvolvimento | Todas as verificações de saúde passaram |
| `/healthz` | Sempre | `Ok`, sem conferir nada |

Nenhum deles consulta o MongoDB, então uma API que ficou sem o banco de dados ainda diz que está saudável. Os workers
não têm servidor web, então não têm um endereço assim.

<div class="deeper">

**Para ir mais fundo:** [Observabilidade](/pt-BR/concepts/observability) explica logs, métricas e traces.
[O que acontece quando uma parte falha](/pt-BR/operations/failures) usa estas ferramentas para descobrir o que deu errado.

</div>

## Saiba mais {#learn-more}

- Aspire, [Explore the dashboard](https://aspire.dev/dashboard/explore/) (em inglês)
- RabbitMQ, [Management plugin](https://www.rabbitmq.com/docs/management) (em inglês)
- MongoDB, [mongosh](https://www.mongodb.com/docs/mongodb-shell/) (em inglês)
