# Mais de uma instância

::: tip Em resumo
Quando você inicia uma segunda cópia de um programa, espera que ela divida o trabalho. Neste projeto, hoje, só a
Promotion API e a aplicação web fariam isso. Um segundo worker ou uma segunda Product API não consegue usar a fila do
primeiro e para ao iniciar. Um segundo Promotion worker roda, mas só repete o que o primeiro faz. Esta página passa por
cada programa, diz o que atrapalha e do que ele precisaria.
:::

## Um segundo ajudante na loja {#a-second-helper-in-the-shop}

Quando a loja enche, Mia contrata um segundo ajudante. Dá certo se os dois dividem uma lista de tarefas e cada um pega a
próxima. Não dá certo se a lista está no bolso do primeiro. E não se ganha nada se cada um recebe a sua própria cópia da
lista, porque aí o segundo encontra toda tarefa já feita.

Uma cópia em execução de um programa se chama **instância** ou **réplica**. Há dois motivos para querer uma segunda. O
primeiro é velocidade. O segundo, mais comum para uma loja deste tamanho, é que uma pode parar, por uma atualização ou uma
queda, enquanto a outra segue.

## O que uma segunda cópia faz hoje {#what-a-second-copy-does-today}

| Programa | Uma segunda cópia hoje | Do que precisa |
|---|---|---|
| Product worker, Tagging worker | Para ao iniciar | Uma fila que várias cópias possam dividir |
| Promotion worker | Publica as promoções duas vezes, o que não causa estrago | Um jeito de reservar uma promoção |
| Product API | Para ao iniciar | Uma fila para cada cópia, e um sinal que chegue a todos os navegadores |
| Promotion API | Funciona | Nada novo |
| Aplicação web | Funciona, são arquivos estáticos depois do build | Nada novo |

O job de migração é diferente. Ele deve rodar uma vez para cada versão nova, e não uma vez para cada cópia.

## Um segundo worker para ao iniciar {#a-second-worker-stops-at-startup}

As filas são [exclusivas](/pt-BR/beyond/durable-messaging), o que significa que só a conexão que as criou pode usá-las.
O RabbitMQ recusa o segundo worker com o erro `RESOURCE_LOCKED`. Nada captura esse erro, então o programa termina:

```csharp
foreach (var handler in _messageSubscriber.Handlers)
{
    // A failure stops the host: a service that runs without its messages looks healthy and does nothing.
    await SubscribeAsync(handler.Key, handler.Value, cancellationToken);
}
```

Fonte: [`RabbitMqConsumerService.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqConsumerService.cs)

Um programa que sumiu é fácil de notar, e uma ferramenta como o Kubernetes o inicia de novo. Mas o segundo worker não
consegue ficar de reserva. Ele só recebe a fila se iniciar depois que o primeiro saiu.

Com uma fila que não é exclusiva, as duas cópias leem da mesma, e o RabbitMQ dá cada mensagem a uma delas. São os
[consumidores concorrentes](https://www.enterpriseintegrationpatterns.com/patterns/messaging/CompetingConsumers.html)
(competing consumers). Eles trazem um risco: duas mensagens sobre o mesmo produto podem ser tratadas no mesmo momento, e
[a segunda gravação apaga a primeira](/pt-BR/beyond/duplicates-and-conflicts#the-lost-update).

O RabbitMQ tem uma opção para isso, o
[single active consumer](https://www.rabbitmq.com/docs/consumers#single-active-consumer), um único consumidor ativo por
vez. Todas as cópias conectam, uma recebe as mensagens, e outra assume quando ela sai:

```csharp
// Not in the repository: one more argument when the queue is declared.
["x-single-active-consumer"] = true,
```

Para este projeto essa é a melhor escolha. O trabalho é minúsculo, então não se ganha nada dividindo. E uma cópia de
reserva é o que mantém as ofertas andando durante uma atualização.

::: details A opção vale para cada fila separadamente
Cada worker tem duas filas, uma para os inícios e outra para os fins. O RabbitMQ escolhe o consumidor ativo de cada uma em
separado, então uma cópia poderia cuidar dos inícios enquanto a outra cuida dos fins. Até um worker sozinho escuta as suas
duas filas lado a lado hoje. Isso faz pouco mal enquanto as duas mensagens de uma oferta são publicadas com horas de
distância. Para tratar tudo sobre um produto estritamente em ordem, um worker precisa de uma fila para os dois tipos, como
sugere [Mensagens que sobrevivem](/pt-BR/beyond/durable-messaging#what-gets-harder).
:::

## Um segundo Promotion worker repete tudo {#a-second-promotion-worker-repeats-everything}

As duas cópias acordam a cada poucos segundos e perguntam ao MongoDB quais promoções estão na hora. Digamos que as duas
leiam a promoção das cordas antes que uma delas a tenha marcado. Então as duas publicam e as duas marcam. O Product
worker recusa a segunda mensagem com um erro no log, e o Tagging worker
[a ignora](/pt-BR/beyond/duplicates-and-conflicts). A loja fica certa, e a segunda cópia não fez nada de útil. Com um
destinatário que não consegue desfazer o que fez, como um que manda um e-mail, a história seria outra.

Nada impede a segunda cópia, porque a marca não tem condição:

```csharp
await Db.Update<PromotionEntity>()
    .MatchID(promotionId)
    .Modify(p => p.PublishedDateUtc, DateTimeOffset.UtcNow)
    .ExecuteAsync(cancellationToken);
```

Fonte: [`PromotionRepository.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Promotions/PromotionRepository.cs)

Uma **reserva** (claim) deixa exatamente uma cópia ganhar. É uma atualização com uma condição, como "e ninguém a
reservou ainda", feita antes de publicar. O MongoDB muda o registro para uma das duas, e só essa publica. O exercício de
[Acrescente um endpoint](/pt-BR/contributing/add-an-endpoint) usa uma mudança com condição do mesmo tipo.

Uma reserva tem um preço. Se a vencedora cai antes de publicar, a perdedora não conserta. Publicar primeiro e marcar
depois, como explica [O outbox](/pt-BR/beyond/outbox), existe para evitar essa brecha. Então uma reserva precisa de um
prazo, depois do qual a outra cópia pode assumir. Enquanto uma repetição custa só uma linha no log, a reserva mal vale a
pena.

::: details Ou deixe só uma cópia trabalhar: um lease
Um **lease** é um registro que diz "a cópia A faz este trabalho até as 10h05". A cópia A o renova enquanto está viva. Se
ela para, a cópia B assume quando o prazo passa. No MongoDB ele pode ser um documento só, mudado com o mesmo tipo de
atualização com condição.

Um lease poupa trabalho, mas não é uma garantia. Uma cópia pode ficar congelada por mais tempo que o seu lease, acordar e
continuar antes de perceber. Os handlers ainda precisam aceitar uma repetição de vez em quando.
:::

## Uma segunda Product API não consegue iniciar {#a-second-product-api-can-t-start}

A API responde requisições GraphQL e REST a partir do MongoDB, então qualquer cópia conseguiria. Os tokens também
valeriam em todas, porque todas conferem a assinatura com a mesma chave. Três outras coisas vivem dentro de um processo
só:

**A fila.** A cópia B não consegue escutar, pelo mesmo motivo dos workers, então ela para ao iniciar. Com uma fila
própria ela iniciaria, e aí o próximo ponto importa.

**A conexão com cada navegador.** A vitrine mantém uma conexão [SignalR](/pt-BR/concepts/real-time) aberta com uma
cópia. "Avise todo mundo" quer dizer todo mundo conectado àquela cópia. Se Mia edita um produto e a requisição chega à
cópia A, os visitantes conectados à cópia B não veem nada até recarregar a página.

**O limite do login.** Ele conta cinco tentativas por minuto para cada endereço, na memória. Duas cópias permitiriam até
dez.

```mermaid
flowchart TB
  W["Product worker"] --> Q["Uma fila exclusiva"]
  Q --> A["Product API, cópia A"]
  Q -. "recusada" .-> B["A cópia B para ao iniciar"]
  A --> V["Todo visitante está conectado à cópia A"]
```

Há dois jeitos de rodar várias cópias e ainda chegar a todos os navegadores:

1. **Um backplane.** As cópias passam sinais umas às outras por um serviço compartilhado, em geral o Redis. O ASP.NET
   Core tem [`AddStackExchangeRedis`](https://learn.microsoft.com/aspnet/core/signalr/redis-backplane) para isso. As
   cópias dividem uma fila que não é exclusiva. Uma cópia recebe a mensagem, e todas avisam os seus navegadores. É pouco
   código e um servidor a mais para cuidar. O NCafe faz isso com as suas
   [duas cópias do Barista](https://fredimachado.github.io/NCafe/pt-BR/services/barista/replicas).
2. **Uma fila para cada cópia.** Se cada cópia acrescenta algo único ao nome da sua fila, cada uma recebe a sua própria
   cópia de toda mensagem. Aí a fila temporária e exclusiva é exatamente o certo. A API também teria de publicar
   `ProductChangedMessage` depois das edições de Mia, em vez de avisar só os próprios navegadores.

Os dois precisam de **sticky sessions**: o balanceador de carga (load balancer) precisa mandar todas as requisições de um
navegador para a mesma cópia, porque a primeira requisição do SignalR e a conexão que vem depois dela andam juntas
([Microsoft Learn](https://learn.microsoft.com/aspnet/core/signalr/scale)).

Para o limite do login, o lugar de contar é na frente de todas as cópias, no gateway ou no balanceador de carga.

## A Promotion API está pronta {#the-promotion-api-is-ready}

Ela não guarda nada na memória entre requisições e não tem fila, então uma segunda cópia funciona hoje. Um ponto fraco
fica um pouco mais provável: duas requisições que procuram uma sobreposição no mesmo momento podem ser aceitas as duas.
Uma cópia só também tem esse problema, como explica [Duplicatas e conflitos](/pt-BR/beyond/duplicates-and-conflicts).

## MongoDB e RabbitMQ {#mongodb-and-rabbitmq}

Duas cópias de cada programa ainda dependem de um MongoDB e de um RabbitMQ. Se o objetivo é continuar disponível, esses
dois vêm antes. O MongoDB usa um [replica set](https://www.mongodb.com/docs/manual/replication/), e o RabbitMQ um
[cluster](https://www.rabbitmq.com/docs/clustering) com quorum queues, cada um em geral com três servidores. Muitas
equipes preferem alugar os dois como serviço.

## O que este projeto acrescentaria primeiro {#what-this-project-would-add-first}

1. **Filas compartilhadas com single active consumer** para os dois workers, junto com
   [filas duráveis](/pt-BR/beyond/durable-messaging). Aí uma segunda cópia pode ficar de reserva em vez de parar.
2. **Uma fila para cada cópia da Product API,** e sticky sessions. Isso não pede nenhum servidor novo.
3. **Uma reserva com prazo, ou um lease, no Promotion worker,** assim que uma mensagem repetida custar alguma coisa.

Até lá, a regra é simples: rode uma cópia de cada.

<div class="deeper">

**Para ir mais fundo:** [Faça o deploy](/pt-BR/beyond/deploying) mostra por que até uma cópia única vira duas por um
momento durante uma atualização. [Trabalho com hora marcada](/pt-BR/concepts/scheduled-work) explica o loop do Promotion
worker.

</div>
