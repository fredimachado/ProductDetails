# Trabalho com hora marcada

::: tip Em resumo
Ninguém clica num botão quando uma oferta termina no domingo à meia-noite. Um programa em segundo plano olha as promoções
guardadas a cada poucos segundos e age sobre aquelas cuja hora chegou. Esta página mostra esse laço, por que as decisões
ficam separadas do relógio, o que acontece entre marcar uma promoção e anunciá-la, e por que só uma cópia deste programa
pode rodar.
:::

## O calendário na parede {#the-calendar-on-the-wall}

Na loja de música, as promoções são escritas num calendário. Como a loja garante que cada uma comece e termine na hora?

Um jeito é um despertador para cada anotação. O gerente ajusta um para sexta às 9 e outro para domingo à meia-noite. Cada
um toca exatamente no momento certo. Mas, quando o gerente muda uma data de fim, alguém precisa achar o despertador certo
e ajustá-lo de novo. E, se faltar luz à noite, todos os alarmes se perdem.

O outro jeito é uma pessoa que passa pelo calendário a cada dez segundos e faz duas perguntas. Alguma coisa terminou?
Alguma coisa começou? A resposta pode chegar até dez segundos atrasada. Em troca, não há nada para ajustar e nada para
esquecer. Se a pessoa ficou fora por uma hora, a próxima olhada no calendário recupera o atraso.

Olhar de novo e de novo se chama [polling](https://en.wikipedia.org/wiki/Polling_(computer_science)) (consulta
periódica). O Promotion worker faz exatamente isso, com o MongoDB como calendário.

## O laço {#the-loop}

Este é o temporizador inteiro:

```csharp
protected override async Task ExecuteAsync(CancellationToken stoppingToken)
{
    var fetchFrequencyInSeconds = configuration.GetValue("FetchFrequencyInSeconds", 10);
    // ...
    while (!stoppingToken.IsCancellationRequested)
    {
        await scheduler.RunAsync(timeProvider.GetUtcNow(), stoppingToken);

        await Task.Delay(fetchFrequencyInSeconds * 1000, stoppingToken);
    }
}
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Promotion.Worker/Worker.cs)

A classe herda de
[`BackgroundService`](https://learn.microsoft.com/dotnet/core/extensions/timer-service), a classe base do .NET para
trabalho que roda enquanto o programa roda. O .NET a inicia junto com o programa e sinaliza `stoppingToken` quando o
programa deve parar.

A pausa vem depois do trabalho. Então o tempo de uma olhada até a próxima é a pausa mais o tempo que o trabalho levou. A
pausa é de 10 segundos no ambiente Development, que é o que você tem com o Aspire na sua máquina, e de 5 segundos nos
outros. Os dois números estão nos arquivos `appsettings` do worker.

Portanto uma oferta começa e termina com até uns dez segundos de atraso. Para um preço, tudo bem. Antes de escolher um
número para o seu próprio sistema, pergunte quanto custa atrasar e quanto custa olhar. Cada olhada aqui são duas
consultas, dia e noite, mesmo quando nada acontece há uma semana.

## A vida de uma promoção {#the-life-of-a-promotion}

Cada promoção guardada tem duas marcas, `PublishedDateUtc` e `PublishedExpiry`. Elas dizem se o começo e o fim foram
anunciados. Junto com as datas, elas dizem ao worker o que falta fazer:

```mermaid
stateDiagram-v2
  state "Esperando" as Waiting
  state "Anunciada" as Announced
  state "Encerrada" as Ended
  state "Perdida" as Missed
  [*] --> Waiting: um admin a salva
  Waiting --> Announced: a hora chegou e o produto está livre
  Announced --> Ended: o fim passou
  Waiting --> Missed: o fim passou antes
```

Cada passada cuida primeiro das que terminaram e depois das que começam. Essa ordem ajuda quando uma oferta vem logo
depois de outra no mesmo produto, porque a antiga recebe ordem de sair antes de a nova ser considerada.

Uma promoção cuja hora chegou ainda pode ter de esperar. Se o produto está em oferta nesse momento, o worker a pula e olha
de novo na próxima passada. Isso é normal quando duas promoções se encostam, já que o Product worker precisa de um momento
para devolver o preço normal.

Uma promoção que terminou antes de o worker vê-la valendo nunca é aplicada. O worker podia estar desligado naquele fim de
semana. Começar a oferta depois, só para encerrá-la, não ajudaria ninguém.

::: details Uma promoção perdida é lida para sempre
A consulta das promoções a começar pede todas as que não têm a marca de início. Uma perdida nunca ganha a marca, então
volta em toda passada e é pulada toda vez. O mesmo vale para promoções planejadas para o ano que vem. O worker carrega
todas e decide na memória. Com algumas centenas de registros você não notaria. Um sistema maior poria as datas na
consulta, ou marcaria as promoções perdidas como fechadas.
:::

### Parar antes da hora usa o mesmo caminho {#stopping-early-uses-the-same-road}

Quando um admin clica em **Stop**, nada mexe no preço na hora. A Promotion API define o fim da promoção como agora, e
pronto. Na próxima passada, o worker vê uma promoção cujo fim passou e faz o que sempre faz. Há um só jeito de uma oferta
terminar, então há um só para acertar. O custo é que o Stop também leva até dez segundos.

## As decisões longe do relógio {#decisions-apart-from-the-clock}

O laço pergunta a hora e a repassa. Todas as decisões estão em outra classe, `PromotionScheduler`, que recebe a hora como
um valor:

```csharp
public async Task RunAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken)
{
    await PublishExpiredPromotions(nowUtc, cancellationToken);
    await PublishStartedPromotions(nowUtc, cancellationToken);
}
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Promotions/PromotionScheduler.cs)

O scheduler nunca olha um relógio e nunca espera. Por isso um teste pode dizer "agora é meio-dia", rodá-lo, dizer "agora
são cinco minutos depois" e rodá-lo de novo. O teste de uma oferta de dez minutos acaba num instante.
[Testar sem o mundo externo](/pt-BR/concepts/testing) mostra um.

O laço em si não toma nenhuma decisão, então pouca coisa pode dar errado ali. O relógio dele vem do
[`TimeProvider`](https://learn.microsoft.com/dotnet/standard/datetime/timeprovider-overview), o relógio substituível do
.NET. Todos os horários estão em [UTC](https://pt.wikipedia.org/wiki/Tempo_Universal_Coordenado), a hora sem fusos nem
horário de verão, então uma oferta não termina uma hora antes quando o relógio muda. O formulário do Admin converte a
partir da hora local do admin.

## Marcar primeiro, anunciar depois {#mark-first-then-announce}

Para cada promoção cuja hora chegou, o scheduler faz duas coisas nesta ordem:

```csharp
await promotionRepository.SetPublishedExpiryAsync(promotion.PromotionId!, cancellationToken);
await publisher.Publish(new ProductPromotionExpiredMessage(promotion.PromotionId!, promotion.Stockcode));
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Promotions/PromotionScheduler.cs)

Ele põe a marca no MongoDB e então envia a mensagem ao RabbitMQ. São dois sistemas, e o programa pode parar entre um e
outro. Qual ordem é melhor?

| Ordem | Se parar no meio | Resultado |
|---|---|---|
| Marcar, depois enviar (este projeto) | Marcada, nunca enviada | A oferta nunca começa, ou nunca termina |
| Enviar, depois marcar | Enviada, não marcada | A próxima passada envia de novo |

A segunda ordem parece mais segura, e muitas vezes é. Nada se perde, mas os consumidores precisam lidar com a mesma
mensagem duas vezes, e o Tagging worker acrescentaria uma segunda etiqueta Save. Com a primeira ordem nada é enviado duas
vezes. O preço é que uma promoção pode ficar presa. Ela conta como anunciada, então nenhuma passada seguinte a pega.

Nenhuma das duas ordens é certa em todos os casos. A cura usual é gravar a mensagem no banco de dados junto com a marca e
enviá-la a partir de lá, como [O outbox](/pt-BR/beyond/outbox) explica.

## Quando uma passada falha {#when-a-pass-fails}

Não há `try` em volta da chamada no laço. Se o MongoDB não pode ser alcançado, o driver espera até 30 segundos e então
lança uma exceção, que sai de `ExecuteAsync`. Por padrão,
[o .NET para o programa inteiro](https://learn.microsoft.com/dotnet/core/compatibility/core-libraries/6.0/hosting-exception-handling)
quando um serviço em segundo plano acaba assim. O log recebe o motivo.

Um RabbitMQ parado também pode encerrar o programa, mas só quando uma promoção precisa começar ou terminar. Quando o
envio falha, o scheduler já pôs a marca. Depois de um reinício, esse começo ou fim conta como anunciado, embora ninguém
tenha ficado sabendo. [Mensagens perdidas](/pt-BR/operations/lost-messages) mostra como encontrar e consertar isso.

Para um worker pequeno, parar fazendo barulho não é uma resposta ruim. Um programa que sumiu é mais fácil de notar do que
um que roda e não faz nada. Mas alguém precisa iniciá-lo de novo. Neste projeto é você, pelo painel do Aspire. Quando ele
volta, lê as marcas e continua, porque toda a memória dele está no banco de dados. Em produção, uma ferramenta como o
Kubernetes o reinicia. Você também poderia capturar a exceção, escrevê-la no log e tentar de novo na próxima passada, para
que uma queda curta do banco nem pare o programa.

## Só um pode rodar {#only-one-may-run}

Suponha que você inicie dois Promotion workers. Os dois leem a lista, os dois veem que chegou a hora da oferta do
`MG-001`, e os dois a marcam e enviam a mensagem. A marca não impede isso, porque o segundo worker leu a lista antes de o
primeiro gravar nela. O Product worker recusa a segunda mensagem, já que a essa altura o produto está em oferta. O Tagging
worker não confere, e o produto pode acabar com duas etiquetas Save.

Então este programa roda uma vez só. Dois jeitos comuns de permitir mais:

- **Reivindicar antes de agir.** Um comando no banco diz "ponha a marca, se ela ainda não existir" e informa se mudou
  alguma coisa. Só o worker que fez a mudança envia a mensagem.
- **Eleger um líder.** As cópias combinam que uma delas trabalha e as outras ficam de prontidão, por exemplo com um
  registro no banco que precisa ser renovado a cada poucos segundos.

[Mais de uma instância](/pt-BR/beyond/scaling) vai mais longe nos dois.

## Polling ou um agendador {#polling-or-a-scheduler}

Agendadores prontos para .NET, como o [Quartz.NET](https://www.quartz-scheduler.net/) e o
[Hangfire](https://www.hangfire.io/), são os despertadores do começo da página, com os relógios guardados num banco. Eles
disparam perto da hora exata, sabem tentar de novo e sabem rodar em várias máquinas. Em troca, cada job é uma segunda
cópia de uma data que já está na promoção. Quando a data muda, o job precisa mudar também.

O polling precisa de uma fonte da verdade só e de umas vinte linhas. Ele serve quando atrasar alguns segundos não faz mal
e a pergunta "o que está na hora?" é barata. As duas coisas valem aqui. Escolha um agendador quando o momento exato
importa, quando há muitos jobs diferentes ou quando quase toda olhada no calendário não acharia nada.

<div class="deeper">

**Para ir mais fundo:** [Promotion worker](/pt-BR/services/promotion-worker) passa pelas duas metades de uma passada.
[Consistência eventual](/pt-BR/concepts/consistency) olha para esses segundos do lado de um visitante, e
[O que vigiar em produção](/pt-BR/beyond/monitoring) sugere como perceber que o worker parou.

</div>

## Para saber mais {#learn-more}

- Microsoft, [Create a timer-based background service](https://learn.microsoft.com/dotnet/core/extensions/timer-service)
- Microsoft, [What is TimeProvider?](https://learn.microsoft.com/dotnet/standard/datetime/timeprovider-overview)
- Microsoft, [Scheduler Agent Supervisor pattern](https://learn.microsoft.com/azure/architecture/patterns/scheduler-agent-supervisor)
