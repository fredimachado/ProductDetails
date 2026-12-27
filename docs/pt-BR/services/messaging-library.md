# O código de mensageria

::: tip Em resumo
Quatro dos programas enviam ou recebem mensagens, e todos usam os mesmos poucos arquivos pequenos em
`ProductDetails.Infrastructure/Messaging`. Esta página lê esses arquivos em ordem: como uma mensagem é publicada, como um
programa diz o que quer ouvir e o que acontece com cada mensagem que chega. Ela também mostra o que o código deixa de
fora, porque ele é curto o bastante para isso ficar claro.
:::

## O mural na sala dos fundos {#the-notice-board-in-the-back-room}

Na loja de música, quem cuida das promoções não vai até a mesa de cada colega. A pessoa prende um bilhete no mural sob um
título, como "promoção começou". Cada colega tem uma bandeja, e um ajudante copia para essa bandeja todo bilhete com um
título que interessa àquele colega. O colega pega um bilhete de cada vez, faz o trabalho e joga o bilhete fora.

O [RabbitMQ](https://www.rabbitmq.com/tutorials/amqp-concepts) é o mural e o ajudante:

- A **exchange** é o mural, o lugar com nome para onde as mensagens são enviadas.
- A **routing key** é o título do bilhete.
- Uma **fila** é uma bandeja que guarda as mensagens até alguém pegá-las.
- Um **binding** é a instrução "copie os bilhetes com este título para aquela bandeja".
- Um **ack**, de acknowledgement (confirmação), é avisar ao RabbitMQ que uma mensagem está resolvida e pode sair.

[Mensageria com RabbitMQ](/pt-BR/concepts/messaging) explica a ideia com calma. Esta página é sobre o código.

## Os arquivos {#the-files}

| Arquivo | O que faz |
|---|---|
| [`RabbitMqPublisher`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqPublisher.cs) | Envia uma mensagem |
| [`RabbitMqMessageSubscriber`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqMessageSubscriber.cs) | Lembra quais tipos de mensagem um programa quer e o código a rodar para cada um. A interface dele é `IMessageSubscriber`. |
| [`RabbitMqConsumerService`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqConsumerService.cs) | Cria as filas e roda esse código quando chega uma mensagem |
| [`RabbitMqExchangeInitializer`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqExchangeInitializer.cs) | Cria a exchange do próprio programa quando ele inicia |
| [`RabbitMqHelper`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqHelper.cs) | As opções da exchange e as tags de trace, usadas pelos outros |
| [`ExchangeNameProvider`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/ExchangeNameProvider.cs) | O nome da exchange que está na configuração, ou o nome do programa quando não há nenhum |
| [`RabbitMqSettings`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqSettings.cs) | As duas configurações, `ExchangeName` e `QueuePrefix` |

O código que envia mensagens nunca cita o RabbitMQ. Ele pede um `IBusPublisher`, uma interface que fica em
[`ProductDetails.Domain`](https://github.com/fredimachado/ProductDetails/tree/main/src/ProductDetails.Domain/Messaging).
Veja em [Domínio e infraestrutura](/pt-BR/concepts/layers) por que a interface e a classe ficam separadas.

## Uma conexão por programa {#one-connection-per-program}

Cada programa que usa mensagens chama `builder.AddRabbitMQClient("rabbitmq")`. Esse método vem do
[pacote do Aspire para RabbitMQ](https://aspire.dev/integrations/messaging/rabbitmq/). Ele lê a connection string chamada
`rabbitmq` e compartilha uma só conexão dentro do programa. Se o RabbitMQ não responde, ele tenta de novo até cinco
vezes, esperando mais a cada tentativa, e depois o programa falha ao iniciar.

Dentro de uma conexão, o código abre **canais** (channels), conversas separadas e baratas sobre a mesma conexão.

## Publicar uma mensagem {#publishing-a-message}

Este é o caminho completo de uma mensagem que sai:

```csharp
public async Task Publish<T>(T message) where T : class, IBusMessage
{
    var routingKey = JsonNamingPolicy.SnakeCaseLower.ConvertName(typeof(T).Name);
    var exchange = ExchangeNameProvider.Get(_settings.ExchangeName);

    // ...
    await using var channel = await _connection.CreateChannelAsync(
        new CreateChannelOptions(
            publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true));

    // ...

    var body = JsonSerializer.SerializeToUtf8Bytes(message);

    // ...

    await channel.BasicPublishAsync(exchange,
                                    routingKey,
                                    mandatory: false,
                                    basicProperties,
                                    body);
    // ...
}
```

1. **A routing key é o nome da classe em snake case.** `ProductChangedMessage` vira `product_changed_message`. Ninguém
   escreve routing keys à mão, então os dois lados não discordam da grafia. Renomear a classe muda a chave.
2. **A exchange vem da configuração do programa.** O Promotion worker tem `promotion`. O Product worker e o Tagging
   worker têm `product`.
3. **Um canal novo é aberto para cada mensagem** e fechado em seguida. Isso custa uma ida e volta ao RabbitMQ a cada
   vez. Com algumas mensagens por minuto, ninguém percebe. As duas opções são explicadas abaixo.
4. **O corpo é JSON**, com os nomes das propriedades exatamente como no C#: `Stockcode`, e não `stockcode`.
5. **As propriedades** levam um id de mensagem aleatório, um id de correlação aleatório e a hora. O id de correlação
   serve para ligar mensagens relacionadas. Aqui cada mensagem recebe um novo, então ele não liga nada.

As duas opções pedem [publisher confirms](https://www.rabbitmq.com/docs/confirms), o recibo com que o RabbitMQ diz que
está com a mensagem. Com elas, o `BasicPublishAsync` só retorna quando o recibo chegou, e lança um erro se o RabbitMQ
recusa a mensagem. Então, quando o `Publish` retorna, a mensagem está no RabbitMQ. Quando ele lança um erro, quem chamou
sabe que precisa tentar de novo, e o [Promotion worker](/pt-BR/services/promotion-worker#publish-first-then-mark) tenta.

O recibo não diz que alguém vai ler a mensagem. Com `mandatory: false`, o RabbitMQ descarta em silêncio uma mensagem que
nenhuma fila quer, e a confirma do mesmo jeito.

## Dizer o que você quer ouvir {#saying-what-you-want-to-hear}

Um programa registra seus handlers no `Program.cs`, antes de começar. Este é o Product worker:

```csharp
host.UseMessageSubscriber()
   .Subscribe<ProductPromotionMessage>(async (services, message) =>
   {
       var mediator = services.GetRequiredService<IMediator>();
       await mediator.Send(new AddPromotionPriceCommand(
           message.PromotionId,
           message.Stockcode,
           message.Price,
           message.PromotionalPrice));
       await services.GetRequiredService<IBusPublisher>().Publish(new ProductChangedMessage(message.Stockcode));
   })
```

Fonte: [`Program.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Worker/Program.cs) do Product worker

`Subscribe` só anota o tipo da mensagem e a função em um dicionário. Nada fala com o RabbitMQ ainda. Um tipo pode ter um
handler: um segundo `Subscribe` para a mesma mensagem é ignorado sem aviso, porque o código usa `TryAdd` e não olha o
resultado.

Existe uma forma mais curta, `SubscribeAndSend`, para um handler que só envia um comando. Nenhum programa a usa hoje,
porque todo handler também tem algo para anunciar depois.

## Criar a fila {#creating-the-queue}

Quando o programa inicia, o `RabbitMqConsumerService` percorre o dicionário e prepara cada tipo de mensagem:

```csharp
var exchange = GeAttribute(type)?.ExchangeName ?? ExchangeNameProvider.Get(_settings.ExchangeName);
var routingKey = JsonNamingPolicy.SnakeCaseLower.ConvertName(type.Name);
var queue = $"{_settings.QueuePrefix}/{exchange}.{routingKey}";
```

Os nomes vêm de três lugares. A exchange está na classe da mensagem, como em `[Message("promotion")]`. A routing key é de
novo o nome da classe. O prefixo da fila é uma configuração, diferente em cada programa, então o Product worker escuta em
`productdetails-worker/promotion.product_promotion_message` e o Tagging worker tem sua própria fila para a mesma
mensagem. Depois o código cria tudo de que precisa:

```csharp
await RabbitMqHelper.DeclareExchangeAsync(channel, exchange, cancellationToken);
await channel.QueueDeclareAsync(queue, cancellationToken: cancellationToken);

await channel.QueueBindAsync(queue, exchange, routingKey, cancellationToken: cancellationToken);
await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancellationToken: cancellationToken);
```

- **Os dois lados declaram a exchange.** Declarar significa "crie, a não ser que já exista". Um consumidor pode iniciar
  antes de quem publica e ainda encontrar onde se ligar. Isso só funciona enquanto os dois lados usam as mesmas opções,
  então o `RabbitMqHelper` as guarda em um lugar só: uma exchange do tipo
  [topic](https://www.rabbitmq.com/tutorials/tutorial-five-dotnet) e durável, ou seja, que sobrevive a um reinício do
  RabbitMQ.
- **A fila é declarada só com um nome.** Todas as outras escolhas ficam com a biblioteca, e é aqui que se esconde a maior
  concessão do projeto.
- **Um prefetch de 1** significa que o RabbitMQ entrega uma mensagem e espera o ack dela antes de mandar a próxima.

Estes são os valores padrão que o `QueueDeclareAsync` do RabbitMQ.Client 7.2.2 preenche:

| Opção | Padrão | O que significa aqui |
|---|---|---|
| `durable` | `false` | A fila não sobrevive a um reinício do RabbitMQ |
| `exclusive` | `true` | Só a conexão que a criou pode usá-la, e ela some com essa conexão |
| `autoDelete` | `true` | Ela também é apagada quando o último consumidor sai |
| `arguments` | nenhum | Sem fila de dead letter, sem limite de tempo, sem tamanho máximo |

Ou seja, uma bandeja só existe enquanto o dono está trabalhando. Quando o Tagging worker para, as filas dele somem, e uma
mensagem enviada nesse meio-tempo não fica guardada para ele. Uma segunda cópia do mesmo worker também não consegue
ajudar: o RabbitMQ não deixa outra conexão usar uma fila exclusiva.

<div class="deeper">

**Para ir mais fundo:** [Mensagens perdidas](/pt-BR/operations/lost-messages) mostra como perceber e consertar o estrago,
e [Mensagens que sobrevivem](/pt-BR/beyond/durable-messaging) mostra as opções que o evitariam.

</div>

::: details O que acontece quando preparar uma fila falha
O `StartAsync` deixa o erro passar, então o programa para ao iniciar, com o motivo no log. Um programa que seguisse sem
as suas mensagens pareceria saudável e não faria nada, o que é mais difícil de notar do que um que sumiu.

É assim que uma segunda cópia de um worker termina. O log dela cita `RESOURCE_LOCKED`, a resposta do RabbitMQ quando uma
fila pertence a outra conexão.
:::

## Quando chega uma mensagem {#when-a-message-arrives}

```mermaid
flowchart TB
  A["Chega uma mensagem"] --> B["Cria um escopo, inicia uma atividade de trace"]
  B --> C{"Lê o JSON"}
  C -- "um objeto" --> D["Roda o handler"]
  C -- "null ou inválido" --> G
  D -- "terminou" --> F["Ack: o RabbitMQ apaga a mensagem"]
  D -- "lançou um erro" --> G["Registra o erro, nack: o RabbitMQ descarta"]
```

O código dessas caixas é um único bloco `try`:

```csharp
try
{
    // ...
    var message = JsonSerializer.Deserialize(args.Body.Span, type)
        ?? throw new JsonException("The message is empty.");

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

- **Cada mensagem tem seu próprio escopo**, um conjunto novo de serviços que é descartado depois, parecido com o que uma
  requisição web tem.
- **O ack vem por último.** Se o worker morre no meio de um handler, o RabbitMQ não soube que a mensagem estava
  resolvida. Com uma fila que durasse, ele entregaria a mensagem de novo. Aqui a fila some com a conexão, então a
  mensagem se perde.
- **Um erro acaba com a única chance.** Um **nack** é o contrário de um ack. Com `requeue: false`, o RabbitMQ não oferece
  a mensagem de novo. Uma fila pode indicar outro lugar para as mensagens recusadas, uma
  [exchange de dead letter](https://www.rabbitmq.com/docs/dlx). Estas filas não indicam, então a mensagem é descartada e
  só resta o registro no log. Se o MongoDB fica inacessível por mais tempo do que o driver espera, 30 segundos por
  padrão, aquela mudança de preço se perde.

O código lê o id da mensagem, o id de correlação e a hora, e depois não faz nada com eles. Em especial, ele não percebe
quando a mesma mensagem chega duas vezes. Os handlers têm de lidar com isso. Veja
[Duplicatas e conflitos](/pt-BR/beyond/duplicates-and-conflicts).

::: details Por que uma mensagem vazia é um erro
O corpo de uma mensagem pode ser a palavra JSON `null`. Isso é JSON válido, então a leitura não falha, mas não há nada
para tratar. O código transforma isso em um erro, "The message is empty.", e a mensagem segue o caminho de qualquer
outra falha: vai para o log, recebe um nack e é descartada.

A resposta importa. Com um prefetch de 1, o RabbitMQ não manda mais nada a um consumidor até ele responder à mensagem
atual. Uma única mensagem sem ack nem nack travaria a fila inteira. Nenhum código do projeto envia uma mensagem vazia,
mas qualquer pessoa pode enviar pela página de gerenciamento do RabbitMQ.
:::

## Seguir uma mensagem nos traces {#following-a-message-in-the-traces}

Um **trace** é o registro de um trabalho enquanto ele passa por vários programas. O RabbitMQ.Client escreve o id do trace
atual nos headers de cada mensagem e o recupera do outro lado, e o `AddRabbitMQClient` liga essas atividades. O consumidor
acrescenta uma sua, com o nome da routing key, por exemplo `product_promotion_message receive`, com a mensagem e o destino
dela como tags. É assim que publicar e tratar aparecem como um só trace no painel do Aspire.
[Observabilidade](/pt-BR/concepts/observability) explica os traces.

::: details Depois que o RabbitMQ reinicia
O RabbitMQ.Client se reconecta sozinho, tentando a cada cinco segundos, e depois declara de novo as exchanges, filas,
bindings e consumidores. As duas coisas vêm ligadas por padrão. As filas voltam vazias, porque as antigas não eram
duráveis.

Mensagens publicadas enquanto a conexão está fora falham com um erro em quem publica, então o Promotion worker as envia
em uma passada posterior. Resta uma brecha. Se quem publica volta antes de um destinatário ter a sua fila de novo, o
RabbitMQ confirma a mensagem e a descarta.
:::

## Dois lados, dois jeitos de achar a exchange {#two-sides-two-ways-to-find-the-exchange}

O consumidor pega o nome da exchange no atributo `[Message]` da classe. Quem publica ignora o atributo e usa a
configuração `ExchangeName` do próprio programa. Os dois só se encontram porque a configuração está certa: o Promotion
worker publica as duas mensagens marcadas com `promotion`, e a configuração dele diz `promotion`.

Se um dia o Product worker publicasse uma mensagem de promoção, ela iria para a exchange `product`, onde ninguém está
ligado a essa chave, e o RabbitMQ a descartaria sem dizer nada. Ler o atributo também em quem publica fecharia essa
brecha. Até lá, confira os dois lugares quando for [acrescentar uma mensagem](/pt-BR/contributing/add-a-message).

<div class="deeper">

**Para ir mais fundo:** [Mensagens](/pt-BR/reference/messages) lista cada mensagem com sua exchange, routing key, filas e
um exemplo em JSON.

</div>