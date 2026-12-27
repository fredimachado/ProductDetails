# Trabalho com hora marcada

::: tip Em resumo
Ninguém clica num botão quando uma oferta termina no domingo à meia-noite. Um programa em segundo plano olha as
promoções guardadas a cada poucos segundos e age sobre aquelas cuja hora chegou. Esta página mostra esse laço, por que
as decisões ficam separadas do relógio, por que uma promoção é anunciada primeiro e marcada depois, e por que só uma
cópia deste programa deve rodar.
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
        try
        {
            await scheduler.RunAsync(timeProvider.GetUtcNow(), stoppingToken);
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            // ...
        }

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
todas e decide na memória. Para uma perdida, ele carrega também o produto, porque a oferta pode já estar nele. Com
algumas centenas de registros você não notaria. Um sistema maior poria as datas na consulta, ou marcaria as promoções
perdidas como fechadas.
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

## Anunciar primeiro, marcar depois {#announce-first-then-mark}

Para cada promoção cuja hora chegou, o scheduler faz duas coisas nesta ordem:

```csharp
await publisher.Publish(new ProductPromotionExpiredMessage(promotion.PromotionId!, promotion.Stockcode));
await promotionRepository.SetPublishedExpiryAsync(promotion.PromotionId!, cancellationToken);
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Promotions/PromotionScheduler.cs)

Ele envia a mensagem ao RabbitMQ e então põe a marca no MongoDB. São dois sistemas, e o programa pode parar entre um e
outro. Qual ordem é melhor?

| Ordem | Se parar no meio | Resultado |
|---|---|---|
| Enviar, depois marcar (este projeto) | Enviada, não marcada | A próxima passada pega a promoção de novo |
| Marcar, depois enviar | Marcada, nunca enviada | A oferta nunca começa, ou nunca termina |

Com a segunda ordem uma promoção pode ficar presa. Ela conta como anunciada, então nenhuma passada seguinte a pega. Com
a primeira nada fica preso. Se o RabbitMQ está fora do ar, o envio falha, nenhuma marca é gravada, e a próxima passada
tenta de novo.

O preço é que os consumidores podem receber a mesma mensagem duas vezes, e precisam lidar com isso. O Product worker se
recusa a começar uma oferta em um produto que já está em oferta. O Tagging worker não acrescenta nada se o produto já
tem etiquetas daquela promoção. O scheduler também ajuda: quando encontra no produto a oferta da própria promoção, ele
só grava a marca que falta.

A marca diz que o RabbitMQ está com a mensagem. Ela não diz que um worker a recebeu. Um worker parado naquele momento
perde a mensagem, e [Mensagens perdidas](/pt-BR/operations/lost-messages) mostra como encontrar e consertar isso. Outro
jeito de anotar o que ainda precisa ser enviado, para qualquer tipo de mudança, é
[o outbox](/pt-BR/beyond/outbox).

## Quando uma passada falha {#when-a-pass-fails}

Se o MongoDB não pode ser alcançado, o driver espera até 30 segundos e então lança uma exceção. Se o RabbitMQ está fora
do ar, o envio lança uma, mas só quando uma promoção precisa começar ou terminar. Nos dois casos a exceção sai do
scheduler, e o `catch` do laço a escreve no log:

```text
Promotion pass failed. The next one starts in 10s.
```

Depois da pausa, a próxima passada parte das marcas gravadas, então ela faz o que a que falhou não conseguiu fazer. Toda
a memória do worker está no banco de dados. Por isso uma queda curta faz uma oferta começar ou terminar atrasada, e por
isso ninguém precisa intervir.

Sem o `catch`, a exceção sairia de `ExecuteAsync`. Por padrão,
[o .NET para o programa inteiro](https://learn.microsoft.com/dotnet/core/compatibility/core-libraries/6.0/hosting-exception-handling)
quando um serviço em segundo plano acaba assim, e alguém teria de iniciá-lo de novo.

Capturar tudo tem um custo. Um programa que sumiu é fácil de notar. Um que roda e falha a cada dez segundos não é, a
menos que alguém olhe o log dele. [O que vigiar em produção](/pt-BR/beyond/monitoring) sugere que linhas procurar.

## Só um deve rodar {#only-one-should-run}

Suponha que você inicie dois Promotion workers. Os dois leem a lista, os dois veem que chegou a hora da oferta do
`MG-001`, e os dois enviam a mensagem e gravam a marca. A marca não impede isso, porque o segundo worker leu a lista
antes de o primeiro gravar nela. A loja continua certa, porque os consumidores lidam com a repetição. Mas toda oferta
começa com um erro no log do Product worker, e a segunda cópia não faz nenhum trabalho útil.

Então este programa roda uma vez só. Dois jeitos comuns de permitir mais:

- **Reivindicar antes de agir.** Um comando no banco diz "esta é minha, se ainda não for de ninguém" e informa se mudou
  alguma coisa. Só o worker que fez a mudança envia a mensagem. A reivindicação precisa de um prazo, para que outra
  cópia assuma quando a vencedora para antes de enviar.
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
