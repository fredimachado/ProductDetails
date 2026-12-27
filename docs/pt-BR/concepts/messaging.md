# Mensageria com RabbitMQ

::: tip Em resumo
Os programas deste projeto contam uns aos outros o que aconteceu enviando pequenas mensagens pelo RabbitMQ. Esta página
explica exchanges, filas, routing keys e confirmações, e como o projeto dá nome a elas. Ela também explica um detalhe que
passa fácil despercebido no código. As filas só existem enquanto um programa está escutando, então uma mensagem que não
tem ninguém para recebê-la se perde.
:::

## Escaninhos nos fundos da loja {#pigeonholes-in-the-back-room}

A loja de música tem uma parede de escaninhos, aquelas caixinhas abertas que escritórios usam para o correio interno.
Alguém numa mesa de triagem recebe todos os bilhetes. Cada bilhete traz uma palavra-chave, como "oferta começa". Cada
escaninho tem uma etiqueta que diz quais palavras-chave vão nele. Quem faz a triagem põe uma cópia do bilhete em todo
escaninho cuja etiqueta combina. As pessoas esvaziam o próprio escaninho quando têm tempo.

Quem escreveu o bilhete não sabe quem o lê. Se três escaninhos têm a etiqueta "oferta começa", são feitas três cópias. Se
nenhum tem, o bilhete vai para o lixo, e ninguém avisa quem escreveu.

Um [message broker](https://en.wikipedia.org/wiki/Message_broker) (broker de mensagens) é um programa que faz isso entre
programas. Este projeto usa o [RabbitMQ](https://www.rabbitmq.com/), e as partes dele têm estes nomes:

- Uma **mensagem** é o bilhete: alguns campos que dizem o que aconteceu.
- Uma **exchange** é a mesa de triagem. Ela recebe mensagens e não guarda nenhuma.
- Uma **routing key** é a palavra-chave numa mensagem.
- Uma **fila** é um escaninho. Ela guarda as mensagens em ordem até o leitor pegá-las.
- Um **binding** é a etiqueta do escaninho: "esta fila quer mensagens com esta chave".
- Um **consumidor** é o leitor de uma fila.

```mermaid
flowchart TB
  P["Promotion worker"] -- "routing key<br/>product_promotion_message" --> X{{"exchange<br/>promotion"}}
  X --> Q1[("fila do<br/>Product worker")]
  X --> Q2[("fila do<br/>Tagging worker")]
  Q1 --> C1["Product worker"]
  Q2 --> C2["Tagging worker"]
```

## As três mensagens {#the-three-messages}

| Mensagem | Exchange | Enviada por | Recebida por |
|---|---|---|---|
| `ProductPromotionMessage` | `promotion` | Promotion worker | Product worker, Tagging worker |
| `ProductPromotionExpiredMessage` | `promotion` | Promotion worker | Product worker, Tagging worker |
| `ProductChangedMessage` | `product` | Product worker, Tagging worker | Product API |

A primeira diz que uma oferta começou, a segunda que ela terminou, e a terceira que algo num produto está diferente agora.
Cada uma é um pequeno record C#, enviado como texto [JSON](https://developer.mozilla.org/docs/Glossary/JSON).

As duas exchanges são [topic exchanges](https://www.rabbitmq.com/tutorials/tutorial-five-dotnet). Os bindings delas
podem ter curingas, que valem por palavras inteiras entre pontos. `product.#` pegaria toda chave cuja primeira palavra é
`product`. Este projeto não usa isso, e as chaves dele não têm pontos. Cada binding cita uma chave exata.

## Os nomes vêm da classe {#names-come-from-the-class}

Ninguém escreve o nome de uma fila à mão. O código que escuta monta os três nomes a partir da classe da mensagem e de uma
configuração:

```csharp
var exchange = GeAttribute(type)?.ExchangeName ?? ExchangeNameProvider.Get(_settings.ExchangeName);
var routingKey = JsonNamingPolicy.SnakeCaseLower.ConvertName(type.Name);
var queue = $"{_settings.QueuePrefix}/{exchange}.{routingKey}";
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqConsumerService.cs)

| Nome | Feito de | Exemplo |
|---|---|---|
| Exchange | A marca `[Message("promotion")]` na classe | `promotion` |
| Routing key | O nome da classe em snake case | `product_promotion_message` |
| Fila | O `QueuePrefix` do programa, a exchange e a chave | `tagging-worker/promotion.product_promotion_message` |

O prefixo da fila é o que dá a cada programa uma fila própria. Ele é uma configuração no `appsettings.json` do programa.

Há uma armadilha na primeira linha. `[Message]` diz a um consumidor onde escutar. Quem envia não o lê. Envia para a
exchange citada na sua própria configuração `RabbitMq:ExchangeName`, diga a classe o que disser. Hoje os dois concordam,
porque a configuração do Promotion worker é `promotion` e a dos outros dois workers é `product`. Se amanhã o Promotion
worker enviasse uma `ProductChangedMessage`, ela iria para `promotion`, onde ninguém a escuta, e nenhum erro avisaria.

## Escutando {#listening}

Um programa diz quais mensagens quer no seu `Program.cs`:

```csharp
host.UseMessageSubscriber()
   .Subscribe<ProductPromotionMessage>(async (services, message) =>
   {
       // ...
   })
   .Subscribe<ProductPromotionExpiredMessage>(async (services, message) =>
   {
       // ...
   });
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Tagging.Worker/Program.cs)

Quando o programa inicia, a classe `RabbitMqConsumerService` prepara cada uma, uma após a outra. Ela abre um canal, que é
uma conexão leve dentro da verdadeira. Declara a exchange e a fila, o que as cria se ainda não existirem. Liga a fila à
exchange e começa a consumir.

Quem envia e quem recebe declaram os dois a exchange, então não importa qual programa inicia primeiro. Se a fila está lá a
tempo é outra história, como você vai ver mais abaixo.

### Feito ou não feito {#done-or-not-done}

Um consumidor precisa dizer ao broker como foi cada mensagem. A resposta "feito" se chama **confirmação**, ou ack. Até ela
chegar, o RabbitMQ mantém a mensagem na lista como entregue e não terminada. A outra resposta é uma confirmação negativa,
ou **nack**. Este é o coração do consumidor:

```csharp
try
{
    // ...
    await handler(scope.ServiceProvider, message);

    await channel.BasicAckAsync(args.DeliveryTag, multiple: false);
    // ...
}
catch (Exception ex)
{
    _logger.LogError(ex, "Error while handling message.");

    await channel.BasicNackAsync(args.DeliveryTag, multiple: false, requeue: false);
}
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqConsumerService.cs)

O ack vem depois do trabalho, que é a ordem certa. Um ack antes do trabalho prometeria algo que ainda pode falhar.

O número de mensagens que o RabbitMQ entrega antes de querer uma resposta se chama
[prefetch](https://www.rabbitmq.com/docs/consumer-prefetch). Aqui ele é 1, então as mensagens de cada fila são tratadas
uma a uma, em ordem.

### Quando um handler falha {#when-a-handler-fails}

`requeue: false` quer dizer "não me entregue de novo". O RabbitMQ então procura na fila uma
[dead-letter exchange](https://www.rabbitmq.com/docs/dlx), um lugar para mensagens que não puderam ser tratadas. Se houver
uma, a mensagem vai para lá e alguém pode olhar depois. Se não houver,
[o RabbitMQ a descarta](https://www.rabbitmq.com/docs/confirms#consumer-nacks-requeue). Este projeto não configura
nenhuma. Então uma mensagem tem uma chance só, e depois de uma falha resta apenas a linha no log.

A outra opção, `requeue: true`, a devolveria à fila na hora. Se o motivo da falha é permanente, como um produto que não
existe, a mesma mensagem falharia de novo e de novo, tão rápido quanto o programa consegue. Um sistema de verdade fica
entre as duas: algumas tentativas com uma pausa entre elas, e depois a fila de dead letters.

## Quanto tempo uma fila vive {#how-long-a-queue-lives}

Esta é a linha que cria todas as filas do projeto:

```csharp
await channel.QueueDeclareAsync(queue, cancellationToken: cancellationToken);
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqConsumerService.cs)

Ela dá um nome e mais nada. A [biblioteca cliente](https://github.com/rabbitmq/rabbitmq-dotnet-client), versão 7.2.2,
preenche o resto:

| Opção | Valor | O que significa |
|---|---|---|
| `durable` | `false` | A fila não sobrevive a um reinício do RabbitMQ |
| `exclusive` | `true` | Só a conexão que a declarou pode usá-la, e ela é apagada quando essa conexão fecha |
| `autoDelete` | `true` | Ela é apagada quando o último consumidor para |

A fila se comporta como um escaninho que o dono traz de manhã e leva para casa à noite, com tudo o que está dentro. Isso
tem consequências:

- **Um worker que para perde a sua fila.** As mensagens que esperavam são apagadas junto, e também aquela em que ele
  estava trabalhando.
- **Enquanto ele está fora, as mensagens dele não vão a lugar nenhum.** A exchange não acha uma fila que combine e joga
  a mensagem fora. Quem envia poderia pedir para ser avisado, com uma opção chamada `mandatory`. Este código a define
  como `false`.
- **Uma segunda cópia do mesmo programa não consegue escutar.** Ela declararia uma fila com o mesmo nome, e o RabbitMQ
  recusa, porque a fila pertence a outra conexão. A segunda cópia então para ao iniciar, com a resposta do RabbitMQ,
  `RESOURCE_LOCKED`, no log.

A mesma linha cria todas as cinco filas, então o último ponto vale para a Product API e para os dois workers.

Para a Product API, as opções são uma escolha razoável. A única mensagem dela quer dizer "mande os navegadores
atualizarem", e uma antiga não vale nada. Para os workers o preço é maior. O Promotion worker envia a mensagem que
começa uma oferta, e o RabbitMQ confirma que está com ela. A confirmação chega mesmo que o Product worker esteja
reiniciando nesse momento e não tenha fila. A oferta então nunca chega ao preço, e nada tenta de novo.

Também pode acontecer no início. Todos os workers iniciam juntos. Se o Promotion worker faz a primeira passada antes de os
outros dois terem declarado as suas filas, as mensagens dessa passada são jogadas fora.

::: details O que acontece quando a conexão cai por um momento
A biblioteca cliente reconecta sozinha. Por padrão ela tenta a cada 5 segundos, e então declara de novo as filas e os
consumidores. O programa segue sem reiniciar. A fila que ele recebe de volta é nova e vazia, porque a antiga foi apagada
com a conexão antiga.
:::

::: details Por que toda mensagem precisa de uma resposta
O RabbitMQ espera um ack ou um nack, e com prefetch 1 não entrega mais nada daquela fila até receber um. Por isso o
consumidor responde em todos os casos, mesmo quando a mensagem não traz nada. Se o corpo é a palavra JSON `null`, o
código trata isso como um erro, "The message is empty.", e envia um nack. O remetente do próprio projeto nunca envia um
corpo assim, mas alguém pode publicar um à mão pela página de administração do RabbitMQ.
:::

## No máximo uma vez {#at-most-once}

Juntando tudo, cada worker trata uma mensagem uma vez ou nenhuma, desde que ela seja enviada uma vez. Essa promessa se
chama [entrega no máximo uma vez](https://www.rabbitmq.com/docs/reliability) (at-most-once). O lado desagradável dela é
que um trabalho pode nunca ser feito, e nenhum erro aparece para ninguém além do log.

A primeira parte do caminho é mais protegida. Quem envia espera até o RabbitMQ
[confirmar](https://www.rabbitmq.com/docs/confirms#publisher-confirms) que está com a mensagem. Se isso falha, o
Promotion worker a envia de novo na próxima passada. De vez em quando ele envia uma duas vezes, quando não conseguiu
anotar que a primeira saiu. Essa é a promessa contrária, **pelo menos uma vez** (at-least-once), e é por causa dela que
os workers precisam lidar com uma repetição. [Duplicatas e conflitos](/pt-BR/beyond/duplicates-and-conflicts) mostra
como eles fazem isso.

A maioria dos sistemas que mudam dados quer pelo menos uma vez no caminho inteiro. Aí nada se perde. Para isso também
são necessárias filas duráveis, mensagens marcadas como persistentes e uma fila de dead letters.
[Mensagens que sobrevivem](/pt-BR/beyond/durable-messaging) faz essas mudanças uma a uma.

Para uma loja de demonstração na sua própria máquina, a versão simples tem uma vantagem real. Todo início começa com filas
vazias, e nada do experimento de ontem atrapalha.

<div class="deeper">

**Para ir mais fundo:** [O código de mensageria](/pt-BR/services/messaging-library) passa por todas as classes.
[Mensagens perdidas](/pt-BR/operations/lost-messages) mostra como perceber uma perda e consertá-la à mão,
[Mensagens](/pt-BR/reference/messages) lista todos os campos, e
[Um evento, vários consumidores](/pt-BR/concepts/fan-out) olha para os dois leitores de uma mensagem.

</div>

## Para saber mais {#learn-more}

- RabbitMQ, [Queues](https://www.rabbitmq.com/docs/queues), sobre filas duráveis, exclusivas e que se apagam sozinhas
- RabbitMQ, [Consumer acknowledgements and publisher confirms](https://www.rabbitmq.com/docs/confirms)
- RabbitMQ, [Tutoriais para .NET](https://www.rabbitmq.com/tutorials/tutorial-one-dotnet)
- Gregor Hohpe e Bobby Woolf,
  [Publish-subscribe channel](https://www.enterpriseintegrationpatterns.com/patterns/messaging/PublishSubscribeChannel.html)
