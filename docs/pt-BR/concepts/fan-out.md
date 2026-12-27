# Um evento, vários consumidores

::: tip Em resumo
Quando uma oferta começa, duas coisas precisam acontecer: o preço muda e uma etiqueta Save aparece. Dois programas
separados fazem isso, e uma mensagem inicia os dois. Esta página explica como um evento chega a vários consumidores, o que
cada um ganha e perde por trabalhar sozinho, e como você acrescentaria um terceiro sem mexer nos dois primeiros.
:::

## Um grito, dois ajudantes {#one-shout-two-helpers}

É sexta de manhã na loja de música. Alguém lê o caderno e grita: "A oferta das baquetas começa agora!" Um ajudante vai até
a prateleira e troca a etiqueta de preço. Outro pega um adesivo "Save $3.00" e cola. Nenhum espera pelo outro. Quem gritou
não sabe quem escutou.

O outro jeito de fazer isso é uma lista de nomes. "Diga à Anna para mudar o preço, depois diga ao Ben para pôr o
adesivo." Funciona, e quem tem a lista agora precisa conhecer o trabalho de todo mundo. Quando entra um terceiro ajudante
para atualizar o banner do site, alguém precisa mudar a lista.

O grito é um **evento**, um fato sobre algo que aconteceu. Os ajudantes são **consumidores**. Enviar um evento a vários
consumidores independentes se chama **fan-out**, ou
[publicar e assinar](https://en.wikipedia.org/wiki/Publish%E2%80%93subscribe_pattern) (publish/subscribe).

## Dois programas, uma mensagem {#two-programs-one-message}

O Promotion worker envia uma `ProductPromotionMessage`. O Product worker e o Tagging worker assinaram os dois essa
mensagem, com o mesmo código, mas com um trabalho diferente dentro:

```csharp
.Subscribe<ProductPromotionMessage>(async (services, message) =>
{
    var mediator = services.GetRequiredService<IMediator>();
    await mediator.Send(new AddPromotionTagsCommand(
        message.PromotionId,
        message.Stockcode,
        message.Price,
        message.PromotionalPrice,
        message.EndDate));
    // ...
})
```

[Código do Tagging worker](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Tagging.Worker/Program.cs)
e [o mesmo lugar no Product worker](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Worker/Program.cs)

A linha deixada de fora no fim envia uma `ProductChangedMessage`, que diz que o produto está diferente agora.

O que faz disso um fan-out é que cada programa tem a sua própria [fila](/pt-BR/concepts/messaging). O RabbitMQ põe uma
cópia da mensagem em toda fila que a pediu. Os nomes das filas começam com a configuração `QueuePrefix` do programa,
`productdetails-worker` para um e `tagging-worker` para o outro. É essa palavra por programa que os mantém separados.

```mermaid
flowchart TB
  S["Promotion worker"] -- "uma oferta começou" --> X{{"exchange promotion"}}
  X -- "cópia" --> A["Product worker<br/>define o preço da oferta"]
  X -- "cópia" --> B["Tagging worker<br/>põe Save, Flash Deal"]
  A -- "produto mudou" --> Y{{"exchange product"}}
  B -- "produto mudou" --> Y
  Y --> Api["Product API<br/>avisa os navegadores"]
```

A metade de baixo do desenho é o contrário de um fan-out. Dois remetentes usam o mesmo tipo de mensagem, e um consumidor
a lê. A Product API não sabe qual dos dois a escreveu, e não tem motivo para se importar.

## Dividir o trabalho é outra coisa {#sharing-work-is-something-else}

Dois consumidores também podem dividir uma fila. Aí cada mensagem vai para só um deles. Esse padrão se chama
[competing consumers](https://www.enterpriseintegrationpatterns.com/patterns/messaging/CompetingConsumers.html)
(consumidores concorrentes), e é fácil confundi-lo com fan-out:

| | Fan-out | Consumidores concorrentes |
|---|---|---|
| Filas | Uma para cada consumidor | Uma, compartilhada |
| Quem recebe uma mensagem | Todos os consumidores | Um deles |
| Serve para | Trabalhos diferentes para o mesmo evento | Mais mãos para o mesmo trabalho |
| Aqui | Product worker e Tagging worker | Ainda não é possível |

Um sistema de verdade costuma usar os dois. Cada trabalho tem a sua fila, e várias cópias do mesmo programa a dividem.
Neste projeto uma segunda cópia de um worker não consegue entrar. Cada fila pertence a uma única conexão, então a cópia
para ao iniciar.
[Mensageria com RabbitMQ](/pt-BR/concepts/messaging) explica as opções por trás disso, e
[Mais de uma instância](/pt-BR/beyond/scaling) as muda.

## O que cada worker ganha por trabalhar sozinho {#what-each-worker-gains-by-working-alone}

Cada worker tem a sua cópia da mensagem, o seu lugar na fila e a sua confirmação. Se o Tagging worker está lento, o preço
ainda muda na hora certa. Se ele está parado, o preço muda e nenhuma etiqueta aparece. O código dele pode ser lido,
testado e mudado sem o do outro.

A independência tem um preço:

- **Eles terminam em momentos diferentes.** Por um momento o preço da oferta está lá e a etiqueta não, ou o contrário.
  [Consistência eventual](/pt-BR/concepts/consistency) acompanha o que um visitante vê.
- **Um pode falhar e o outro dar certo.** Nada desfaz o trabalho do primeiro. Se o Product worker recusa uma oferta, o
  Tagging worker não fica sabendo.
- **Ninguém sabe quando "tudo" terminou.** Quem envia não tem como dizer, porque não sabe quantos consumidores existem. Se
  um dia você precisar dessa resposta, alguém terá de juntá-la.

Quando dois passos precisam sempre dar certo juntos, não os separe. Ponha os dois num consumidor e numa transação de
banco de dados.

## O que vai num evento compartilhado {#what-goes-into-a-shared-event}

Uma mensagem serve os dois consumidores, então ela leva o que qualquer um deles possa precisar.
[`ProductPromotionMessage`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Messages/ProductPromotionMessage.cs)
tem cinco campos: o id da promoção, o código do produto, o preço normal, o preço da oferta e a data de fim.

Só o Tagging worker olha a data de fim, para decidir se esta é uma Flash Deal. Ele também usa o preço normal da
mensagem, para calcular quanto o cliente economiza. O Product worker ignora esse campo. Ele lê o preço no produto no
momento em que aplica a oferta.

`ProductChangedMessage` vai ao outro extremo e leva só o código do produto. Quem a lê não faz nada com o conteúdo, porque
o trabalho dela é só dizer "pergunte de novo".

Os dois estilos são comuns. Uma mensagem cheia deixa um consumidor trabalhar sem perguntar a ninguém, e o conteúdo pode
estar um pouco velho quando chega. Uma magra nunca está velha, e o consumidor precisa buscar o resto. Seja qual for a sua
escolha, os campos são uma promessa a leitores que talvez você não conheça. Acrescente campos à vontade, mas só renomeie
ou remova um quando todos os leitores estiverem prontos.

## Acrescentar um terceiro consumidor {#adding-a-third-consumer}

Suponha que a loja queira enviar um e-mail quando uma oferta começa. Você escreveria um worker novo, daria a ele um
`QueuePrefix` próprio e assinaria a mensagem. Este esboço não está no repositório:

```csharp
// Sketch, not in the repository: the Program.cs of a new worker.
host.UseMessageSubscriber()
   .Subscribe<ProductPromotionMessage>(async (services, message) =>
   {
       await services.GetRequiredService<INewsletter>()
           .AnnounceSaleAsync(message.Stockcode, message.PromotionalPrice);
   });
```

O Promotion worker não muda, e os outros dois também não. Esse é o principal motivo para escolher este desenho. O custo da
próxima funcionalidade não cresce com o número das que já escutam.

Três coisas para saber antes de fazer isso. O worker novo só recebe o que é enviado enquanto ele está rodando, então não
vai ficar sabendo das ofertas que começaram antes. A mesma mensagem também pode chegar duas vezes, porque o Promotion
worker a envia de novo quando não conseguiu anotar que já a tinha enviado. Um preço só muda uma vez, mas um cliente
receberia dois e-mails, então o worker novo precisa lembrar sobre quais promoções já escreveu. E, com as filas como são
hoje, um reinício na hora errada significa um e-mail que nunca é enviado.
[Acrescente uma mensagem e um consumidor](/pt-BR/contributing/add-a-message) passa pelas etapas neste código.

::: details Um handler para cada mensagem num programa
Um programa pode assinar um tipo de mensagem uma vez. Um segundo `Subscribe` para o mesmo tipo é ignorado sem aviso,
porque a lista de handlers é um dicionário com o tipo como chave. Se um programa deve fazer duas coisas para um evento,
faça as duas num handler, ou transforme-as em dois programas.
:::

::: details O começo e o fim viajam em filas diferentes
Cada worker tem duas filas, uma para "começou" e uma para "terminou". O RabbitMQ mantém a ordem dentro de uma fila. Entre
duas filas não há ordem. O Promotion worker envia as duas mensagens de uma promoção em passadas separadas, com pelo menos
alguns segundos entre elas, então na prática a primeira já terminou faz tempo.

Suponha que um worker ficasse preso na primeira mensagem por mais tempo que isso. A mensagem "terminou" poderia então
ultrapassá-la. O Product worker não acharia oferta para encerrar, escreveria um erro no log e jogaria a mensagem fora.
Depois ele começaria a oferta, e não sobraria nada para encerrá-la. Um desenho que não pode ter esse problema envia os
dois tipos por uma fila só, ou confere a data de fim antes de começar uma oferta.
:::

## Vale a pena ter dois programas? {#is-it-worth-two-programs}

Para um preço e uma etiqueta, um worker com duas linhas no handler bastaria. As duas mudanças viriam então de um lugar só,
numa ordem conhecida. O README do projeto diz que a divisão é proposital, para mostrar um evento movendo consumidores
independentes.

No seu próprio sistema, divida quando os trabalhos têm donos diferentes, ritmos diferentes ou tolerâncias diferentes a
falhas. Mudar um preço e enviar dez mil e-mails são um par assim. Um preço e o adesivo dele em geral não são.

<div class="deeper">

**Para ir mais fundo:** [Product worker](/pt-BR/services/product-worker) e
[Tagging worker](/pt-BR/services/tagging-worker) mostram o que cada consumidor faz com a sua cópia.
[O que acontece quando uma parte falha](/pt-BR/operations/failures) para um deles e olha o resultado.

</div>

## Para saber mais {#learn-more}

- RabbitMQ, [Tutorial de publish/subscribe para .NET](https://www.rabbitmq.com/tutorials/tutorial-three-dotnet)
- Martin Fowler, [What do you mean by "event-driven"?](https://martinfowler.com/articles/201701-event-driven.html)
- Microsoft, [Publisher-subscriber pattern](https://learn.microsoft.com/azure/architecture/patterns/publisher-subscriber)
