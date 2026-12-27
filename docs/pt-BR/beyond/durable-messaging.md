# Mensagens que sobrevivem

::: tip Em resumo
Hoje uma mensagem neste projeto só vive enquanto o programa que a escuta está no ar. Se o Product worker está parado
quando uma oferta começa, a mensagem se perde e ninguém a envia de novo. O RabbitMQ sabe guardar mensagens, oferecê-las
outra vez depois de um erro e separar as que não têm jeito. Ele também sabe avisar quem enviou que elas chegaram, e este
projeto já usa isso. Esta página mostra o que cada uma dessas coisas pede aqui, e os problemas novos que vêm junto.
:::

## Um recado para quem está no almoço {#a-note-for-someone-at-lunch}

Mia grita para o estoque: "As cordas estão em oferta, nove dólares!" Se a pessoa que cuida das etiquetas está lá, a
etiqueta muda. Se está no almoço, as palavras somem no ar. E Mia já anotou "avisado" no calendário, então ninguém chama
de novo.

Um bilhete pendurado num gancho ainda estaria lá depois do almoço. Dá um pouco mais de trabalho: um gancho que fica na
parede, uma tinta que não apaga e uma regra para os bilhetes que ninguém consegue cumprir. A mensageria tem as mesmas
três partes.

## O que acontece com uma mensagem hoje {#what-happens-to-a-message-today}

Um consumidor pede a sua fila ao RabbitMQ com um nome e mais nada:

```csharp
await RabbitMqHelper.DeclareExchangeAsync(channel, exchange, cancellationToken);
await channel.QueueDeclareAsync(queue, cancellationToken: cancellationToken);

await channel.QueueBindAsync(queue, exchange, routingKey, cancellationToken: cancellationToken);
```

Fonte: [`RabbitMqConsumerService.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqConsumerService.cs)

O resto vem dos padrões do [RabbitMQ.Client](https://www.rabbitmq.com/client-libraries/dotnet), a biblioteca .NET:

| Opção | Padrão | O que significa aqui |
|---|---|---|
| `durable` | `false` | A fila não é mantida quando o RabbitMQ reinicia |
| `exclusive` | `true` | Só esta conexão pode usar a fila, e ela é apagada quando a conexão fecha |
| `autoDelete` | `true` | A fila é apagada quando o último consumidor sai |

Então uma mensagem pode se perder de vários jeitos:

1. **O worker está parado.** A fila dele não existe. A exchange não tem onde pôr a cópia e a descarta. Quem publica
   passa `mandatory: false`, então o RabbitMQ não comenta nada.
2. **A conexão cai.** O cliente reconecta sozinho depois de uns 5 segundos e cria a fila de novo, vazia. O que estava
   nela, ou chegou nesse intervalo, se perdeu.
3. **O RabbitMQ reinicia.** As filas somem, e as mensagens também. Quem publica não as marca como persistentes.
4. **O handler falha.** Uma exceção basta. O consumidor responde com `BasicNackAsync` e `requeue: false`. Nenhum lugar
   foi definido para mensagens recusadas, então o RabbitMQ a apaga. O caminho até o RabbitMQ não está nesta lista. Quem
   publica espera um recibo, e o Promotion worker envia a mensagem de novo se ele não veio.
   [Saber que ela chegou](#knowing-that-it-arrived) mostra como.

Para uma demonstração, dá para conviver com isso. Tudo começa junto, e o
[script de dados de exemplo](/pt-BR/run/seed-data) põe a loja em ordem de novo.
[Mensagens perdidas](/pt-BR/operations/lost-messages) explica como perceber uma e consertar à mão.

## Uma fila que fica {#a-queue-that-stays}

Uma fila **durável** (durable) continua lá depois que o RabbitMQ reinicia. Ela também precisa deixar de ser exclusiva e
de se apagar sozinha, ou vai embora junto com o worker. Este é o gancho na parede, num esboço que não está no
repositório:

```csharp
// Not in the repository.
await channel.QueueDeclareAsync(
    queue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: new Dictionary<string, object?>
    {
        ["x-queue-type"] = "quorum",
        ["x-delivery-limit"] = 5,
        ["x-dead-letter-exchange"] = "dead-letters",
    },
    cancellationToken: cancellationToken);
```

Uma [quorum queue](https://www.rabbitmq.com/docs/quorum-queues) é a fila durável do RabbitMQ com cópias em vários
servidores. Num servidor só ela também funciona, com uma única cópia. O projeto ganha outra coisa com ela: ela conta
as entregas que falharam de cada mensagem. Os dois últimos argumentos são explicados
[mais abaixo](#try-again-then-set-aside).

O RabbitMQ se recusa a declarar uma fila que já existe com opções diferentes. Aqui isso não atrapalha. As filas de hoje
somem quando os workers param, então a versão nova encontra a parede vazia.

## Nem toda fila deve ficar {#not-every-queue-should-stay}

A Product API também tem uma fila, para `ProductChangedMessage`. Essa mensagem só quer dizer "peça a lista de produtos de
novo". Quando a API está fora do ar, nenhum navegador está conectado a ela. Quando um navegador reconecta, a vitrine
busca a lista sozinha. Uma pilha de avisos antigos de "algo mudou" não ajudaria ninguém.

Então a fila temporária é certa para a API e errada para os dois workers. A escolha pertence às configurações de cada
programa, ao lado de `queuePrefix`, e não a uma linha igual para todos.

## Uma mensagem que fica {#a-message-that-stays}

Uma fila durável não torna duráveis as mensagens dela. Numa fila clássica, uma mensagem que não está marcada como
**persistente** (persistent) é descartada quando o RabbitMQ reinicia. Quem publica cria as propriedades, então a mudança
é uma linha ali, a última:

```csharp
// Not in the repository: the last line.
var basicProperties = new BasicProperties
{
    MessageId = Guid.NewGuid().ToString("N"),
    CorrelationId = Guid.NewGuid().ToString("N"),
    Timestamp = new AmqpTimestamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds()),
    Persistent = true,
};
```

Uma quorum queue guarda toda mensagem em disco, marcada ou não. Definir `Persistent` ainda diz qual é a sua intenção, e
continua valendo se alguém trocar o tipo da fila.

## Saber que ela chegou {#knowing-that-it-arrived}

Os [publisher confirms](https://www.rabbitmq.com/docs/confirms#publisher-confirms) são o recibo do RabbitMQ. Com eles
ligados, `BasicPublishAsync` espera a resposta e lança uma `PublishException` quando o RabbitMQ recusa a mensagem. O
código que publica neste projeto os liga:

```csharp
await using var channel = await _connection.CreateChannelAsync(
    new CreateChannelOptions(
        publisherConfirmationsEnabled: true,
        publisherConfirmationTrackingEnabled: true));
```

Fonte: [`RabbitMqPublisher.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqPublisher.cs)

O que o recibo promete depende da fila. Para uma mensagem persistente numa fila durável, ele vem depois que a mensagem
está segura em disco. Numa quorum queue, ele vem depois que a maioria das cópias a tem. As filas de hoje não são nem uma
coisa nem outra, então ele só diz que o RabbitMQ aceitou a mensagem.

::: details Um recibo não quer dizer que todo worker recebeu uma cópia
Se nenhuma fila está ligada para a mensagem, o RabbitMQ a confirma mesmo assim. Com `mandatory: true` ele devolve a
mensagem, e o cliente lança uma `PublishReturnException`. Isso só ajuda quando não existe fila nenhuma. Uma mensagem de
início vai para duas filas. Se uma existe e a outra não, o RabbitMQ fica satisfeito.

Filas duráveis resolvem isso pelo outro lado: depois do primeiro início, as duas filas existem, com os workers rodando ou
não. Num broker novo em folha, inicie os workers antes que alguém publique.
:::

Um recibo só é útil se quem envia faz algo quando ele não vem. O Promotion worker faz. Ele só marca uma promoção como
publicada depois do recibo, então uma promoção sem recibo é publicada de novo na próxima passada.
[O outbox](/pt-BR/beyond/outbox) explica essa ordem.

## Tentar de novo, depois separar {#try-again-then-set-aside}

Algumas falhas passam. O MongoDB reinicia, e um minuto depois a mesma mensagem funcionaria. Outras nunca vão funcionar:
uma promoção para um produto que não existe falha hoje e amanhã. As do primeiro tipo merecem uma **nova tentativa**
(retry). As do segundo pertencem a uma **fila de dead letters**, uma fila separada onde as mensagens que falharam esperam
por uma pessoa.

O consumidor consegue distinguir as duas, porque as regras do próprio projeto lançam um tipo próprio:

```csharp
// Not in the repository.
catch (Exception ex)
{
    _logger.LogError(ex, "Error while handling message.");

    var worthRetrying = ex is not (DomainException or JsonException);
    await channel.BasicRejectAsync(args.DeliveryTag, requeue: worthRetrying);
}
```

Com `requeue: true` a mensagem volta para a fila, e uma quorum queue conta a tentativa que falhou. Depois de mais
tentativas do que `x-delivery-limit` permite (20 se você não definir), a fila para de oferecê-la. Com `requeue: false`
ela para na hora. Nos dois casos a mensagem vai para a exchange indicada em `x-dead-letter-exchange`.

O esboço chama `BasicRejectAsync` onde o código de hoje chama `BasicNackAsync`. Desde o RabbitMQ 4.3, uma mensagem que
volta com um nack [não é contada](https://www.rabbitmq.com/docs/quorum-queues#when-is-delivery-count-incremented). O
limite nunca valeria, e a mensagem voltaria para sempre. O AppHost inicia o RabbitMQ 4.4.

```mermaid
flowchart TB
  A["Mensagem entregue"] --> B{"O handler conseguiu?"}
  B -- "sim" --> C["Ack: removida da fila"]
  B -- "não" --> D{"Poderia funcionar depois?"}
  D -- "sim, dentro do limite" --> A
  D -- "sim, acima do limite" --> E["Exchange de dead letters"]
  D -- "não" --> E
  E --> F["Fila de dead letters, uma pessoa olha"]
```

Três detalhes passam despercebidos com facilidade:

- Essa exchange precisa existir e ter uma fila ligada a ela. Se não tiver, o RabbitMQ descarta a mensagem em silêncio, e
  nada melhorou.
- Voltar direto para a fila significa tentar de novo na mesma hora. Cinco tentativas podem acabar antes de o MongoDB
  voltar. O RabbitMQ 4.3 acrescentou uma [espera entre tentativas](https://www.rabbitmq.com/docs/quorum-queues#delayed-retry) às quorum
  queues. O NCafe, outro projeto do mesmo autor, espera dentro do consumidor: ele tenta
  [até quatro vezes](https://fredimachado.github.io/NCafe/pt-BR/concepts/messaging#when-a-handler-fails), com uma pausa
  curta antes de cada nova tentativa.
- Uma fila de dead letters que ninguém lê é um jeito mais lento de perder mensagens. Ela precisa de um
  [alerta](/pt-BR/beyond/monitoring) e de uma forma de
  [mandar as mensagens de volta](https://fredimachado.github.io/NCafe/pt-BR/operations/dead-letters#move-messages-back).

## O que fica mais difícil {#what-gets-harder}

Quando as mensagens sobrevivem, duas coisas pedem mais cuidado do que hoje.

**Mensagens chegam duas vezes, e atrasadas.** Hoje uma repetição só vem do Promotion worker, e nunca depois do fim da
promoção. Com filas que ficam, o RabbitMQ também repete mensagens. Se um worker salva o preço novo e cai antes de
responder, a mensagem é entregue de novo, talvez horas depois. Então todo handler precisa aceitar uma repetição a
qualquer momento. [Duplicatas e conflitos](/pt-BR/beyond/duplicates-and-conflicts) passa por todos.

**Uma oferta pode acabar antes de começar.** Cada tipo de mensagem tem a sua própria fila. Digamos que o Product worker
fique fora do ar das 9h às 11h, e que uma promoção vá das 9h30 às 10h30. Às 11h o worker encontra uma mensagem em cada
uma das duas filas, e nada decide qual é tratada primeiro:

1. A mensagem de fim ganha. As cordas não estão em oferta, então `DisablePromotionalPrice` lança
   `InvalidWasPriceException`.
2. A mensagem de início vem depois. Ela funciona, e as cordas agora custam $9.00.
3. Nada encerra essa oferta. O Promotion worker já anotou que o fim foi publicado. **Stop**, na área Admin, responde OK e
   não muda nada, porque só mexe num fim que ainda está no futuro.

Com as filas de hoje as duas mensagens se perderiam, e o preço ficaria certo por acaso. Filas duráveis sozinhas
piorariam esse caso. Duas soluções funcionam bem juntas. A mensagem de início já leva `EndDate`, que o Product worker
ignora hoje, então ele poderia recusar uma oferta que já acabou. E uma fila só por worker, ligada às duas routing keys,
mantém as duas mensagens em ordem enquanto nenhuma precisar de nova tentativa.

## O que este projeto acrescentaria primeiro {#what-this-project-would-add-first}

A ordem importa, porque cada passo torna o próximo seguro:

1. **Handlers que aceitam uma mensagem atrasada.** Conferir `EndDate` nos dois handlers de início, e fazer o Product
   worker não fazer nada se a promoção já foi aplicada.
2. **Quorum queues duráveis para os dois workers,** e mensagens persistentes. A Product API fica com a fila temporária.
3. **Uma exchange de dead letters com uma fila por worker,** e a escolha entre tentar de novo e separar.

Os recibos para quem envia já estão no lugar, e a ordem que faz uso deles também.

<div class="deeper">

**Para ir mais fundo:** [O outbox](/pt-BR/beyond/outbox) trata do caminho antes de a mensagem chegar ao RabbitMQ.
Para ver a maior parte disto funcionando, leia como o NCafe usa
[quorum queues](https://fredimachado.github.io/NCafe/pt-BR/concepts/messaging#quorum-queues) e
[filas de dead letters](https://fredimachado.github.io/NCafe/pt-BR/concepts/messaging#dead-letter-queues).

</div>
