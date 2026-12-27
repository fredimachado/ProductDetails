# Observabilidade

::: tip Em resumo
Uma oferta que não aparece pode ter parado em qualquer um de cinco programas. Logs, métricas e traces ajudam a descobrir
onde, sem adivinhar. Esta página explica os três, mostra como todo programa daqui os coleta com uma linha de código e segue
um trace através do RabbitMQ. Ela também diz onde o trace se interrompe e quais falhas ele não mostra.
:::

## Achar a etiqueta perdida {#finding-the-lost-label}

"O cabo deveria estar em oferta, e o preço ainda é o antigo." Na loja de música você sairia perguntando. Alguém escreveu no
caderno? Alguém avisou em voz alta? Quem devia trocar a etiqueta?

É mais rápido se as pessoas deixam anotações. Há três tipos úteis:

- **Um diário.** "14:03, troquei a etiqueta do MG-001." Ele conta o que aconteceu, em palavras.
- **Uma folha de contagem.** Quantas etiquetas foram trocadas hoje, quanto tempo levou em média. Ela conta se hoje é um dia
  normal.
- **Um bilhete que viaja com a tarefa.** Todos que trabalham nela anotam quando começaram e terminaram. Ele conta onde uma
  tarefa específica empacou.

Em software são os **logs**, as **métricas** e os **traces**. Conseguir responder de fora a perguntas sobre um sistema em
execução, inclusive perguntas em que você não pensou antes, se chama **observabilidade**.

## Uma linha em cada programa {#one-line-in-every-program}

Cada programa chama `AddServiceDefaults()` como primeiro passo. O método está num pequeno projeto compartilhado e configura
os três com o [OpenTelemetry](https://opentelemetry.io/docs/what-is-opentelemetry/), um padrão aberto que muitas
ferramentas entendem. Esta é a parte das métricas e dos traces:

```csharp
builder.Services.AddOpenTelemetry()
    .WithMetrics(metrics =>
    {
        metrics.AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddRuntimeInstrumentation();
    })
    .WithTracing(tracing =>
    {
        tracing.AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddHotChocolateInstrumentation()
            .AddSource("ProductDetails.Messaging.Consumer");
    });
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.ServiceDefaults/Extensions.cs)

Quase tudo já vem pronto. O ASP.NET Core informa as requisições web, o HotChocolate informa as consultas GraphQL, e o
runtime do .NET informa memória e threads. Mais duas fontes são acrescentadas em outros lugares, para os comandos do
MongoDB e para o RabbitMQ. O nome na última linha é do próprio projeto.

Para onde vai tudo isso? Um programa envia os dados ao endereço que está na variável de ambiente
`OTEL_EXPORTER_OTLP_ENDPOINT`. O Aspire aponta essa variável para o seu
[painel](https://aspire.dev/dashboard/overview/). Se você inicia um programa sem o Aspire e não define nada, ele não envia
nada, e você só tem as linhas de log no console. Em produção, a mesma variável aponta para a ferramenta que você usar lá. O
código continua o mesmo.

## Logs com campos {#logs-with-fields}

Uma linha de log neste projeto é escrita assim:

```csharp
_logger.LogInformation("Subscribed to {MessageType} with routing key {RoutingKey} on exchange {Exchange}.",
    type.Name, routingKey, exchange);
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Messaging/RabbitMqConsumerService.cs)

Os nomes entre chaves não são enfeite. O logger guarda cada valor como um campo ao lado do texto. No painel você pode então
pedir todas as linhas cujo `Exchange` é `promotion`, em vez de procurar dentro de frases. Se você montasse o texto por conta
própria com `$"..."`, os campos se perderiam.

Uma boa pergunta para cada linha de log é quem vai lê-la, e quando. Este projeto escreve uma antes e uma depois de cada
[comando](/pt-BR/concepts/commands), e uma para cada mensagem enviada ou recebida, com o conteúdo. É bastante, e numa
demonstração é bem-vindo. Com clientes de verdade, pense duas vezes antes de escrever mensagens inteiras num log. Elas podem
ter dados pessoais, e logs ficam guardados por muito tempo e são lidos por muita gente.

## Seguir uma oferta através do RabbitMQ {#following-one-sale-through-rabbitmq}

Um **trace** é o bilhete que viaja junto. Ele tem um id e é feito de **spans**, cada um com um nome, um começo e um fim.
Entre dois programas, o id precisa viajar com a requisição. Para HTTP existe um
[cabeçalho padrão](https://www.w3.org/TR/trace-context/) chamado `traceparent`, e o .NET o acrescenta sozinho.

E as mensagens? O código do próprio projeto não põe um id de trace nelas. A biblioteca cliente do RabbitMQ põe, desde a
versão 7. Ela escreve `traceparent` nos cabeçalhos de cada mensagem ao enviar e o lê ao entregar. Isso não daria em nada se
ninguém coletasse os spans da biblioteca. O pacote do Aspire para o RabbitMQ cuida dessa parte.

Então um trace cobre tudo o que resulta de uma mensagem:

```mermaid
flowchart TB
  P["Promotion worker<br/>publish product_promotion_message"] --> D1["Product worker<br/>deliver"]
  P --> D2["Tagging worker<br/>deliver"]
  D1 --> R1["product_promotion_message receive"]
  D2 --> R2["product_promotion_message receive"]
  R1 --> M1["Comandos do MongoDB"]
  R1 --> C1["publish product_changed_message"]
  R2 --> M2["Comandos do MongoDB"]
  R2 --> C2["publish product_changed_message"]
  C1 --> A["Product API<br/>deliver, receive"]
  C2 --> A
```

O painel do Aspire encurta esses nomes. A linha de um "publish" ou de um "deliver" diz `MSG rabbitmq promotion`, com o
nome da exchange no fim, e a linha do "receive" dentro dela diz só `MSG rabbitmq`. Clique numa linha para ver o nome
completo do span.

Por que são dois, um dentro do outro? A biblioteca cria o primeiro. O segundo é o span do próprio projeto, da fonte
`ProductDetails.Messaging.Consumer`. Ele estava ali para tornar os consumidores visíveis, e com a versão 7 da biblioteca
acrescenta pouco.

## Onde o trace se interrompe {#where-the-trace-breaks-off}

Um trace só vai até onde vai a corrente que passa o id adiante. Neste projeto há dois buracos.

**Entre o admin e a oferta.** A requisição do admin é um trace. Ele termina quando a promoção está no MongoDB. Segundos
ou dias depois o Promotion worker a encontra, e nada na promoção guardada diz qual requisição a criou. A mensagem do
worker começa um trace novo. De certo modo isso está certo, porque uma oferta planejada com uma semana de antecedência
dificilmente é uma operação só. Os logs também não ligam os dois. As linhas do worker mostram o id da promoção, mas as
da requisição do admin só dizem o nome do comando, `CreatePromotionCommand`. Mais uma linha de log quando uma promoção é
salva, com o id e o código do produto, fecharia o buraco.

**Entre a Product API e o navegador.** O navegador não participa do tracing aqui. O
[sinal](/pt-BR/concepts/real-time) e a requisição que vem depois dele não estão ligados à mensagem que os causou.

::: details Um id de correlação que não correlaciona nada
Cada mensagem tem também um `CorrelationId`. A ideia usual é que todas as mensagens da mesma tarefa levem o mesmo valor. O
remetente cria um novo, aleatório, para cada mensagem, e o consumidor o lê e não usa. Antes de os ids de trace serem comuns,
era assim que as pessoas ligavam linhas de log. Aqui o id do trace faz esse trabalho.
:::

## O que um trace não conta {#what-a-trace-does-not-tell-you}

Uma mensagem que falhou parece saudável no trace. O consumidor captura a exceção, escreve "Error while handling
message." no log e rejeita a mensagem. Ele não marca o próprio span como falho. Quando uma regra da loja recusa a
mensagem, nada na lista de traces fica vermelho. Só um comando do MongoDB que falha marca o seu próprio span. Então
procure erros nos logs. A linha de log leva junto o id do trace, então dali você chega ao trace. Marcar o span custa uma
linha no bloco `catch`:

```csharp
// Sketch, not in the repository.
activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
```

Uma mensagem perdida deixa ainda menos para trás. Se não havia fila para recebê-la, o trace tem um "publish" e nada depois.
Nenhum erro surgiu em lugar nenhum. Você só o encontra se souber que deveria vir um "deliver". Para casos assim, um número é
a ferramenta melhor. Por exemplo, conte as promoções que já começaram e cujo produto não tem preço de oferta. O projeto
ainda não tem nenhuma métrica própria. [O que vigiar em produção](/pt-BR/beyond/monitoring) sugere algumas.

::: details Os detalhes de um span são sobrescritos
O remetente escreve algumas tags no span que estiver ativo, como a exchange e a routing key. Dentro de um handler, o span
ativo é o "receive" do consumidor. O Product worker recebe uma `ProductPromotionMessage` e depois publica uma
`ProductChangedMessage`, então o span "receive" dele acaba com as tags da segunda mensagem. O nome do span continua certo.
Confie no nome.
:::

## Está vivo? {#is-it-alive}

Um **health check** é uma pergunta curta a um programa: "está tudo bem com você?" Ferramentas que rodam programas a fazem a
cada poucos segundos e reiniciam os que não respondem. As duas APIs têm dois endereços para isso, no ambiente Development:

| Endereço | Diz sim quando |
|---|---|
| `/alive` | O programa consegue responder |
| `/health` | O de cima, e na Product API a conexão com o RabbitMQ também está boa |

Um terceiro endereço, `/healthz`, existe em todos os ambientes. Ele não confere nada e responde "Ok" enquanto o
programa roda.

Nenhum deles pergunta ao MongoDB, então uma API cujo banco sumiu ainda informa que está saudável. Os três workers não
têm endereços, já que não são servidores web. O único sinal de vida é o processo estar rodando. Isso já diz um pouco. Um
worker que não consegue assinar as suas filas termina ao iniciar, então um que está rodando está escutando. Não diz que
o trabalho dá certo. Quando uma passada do [Promotion worker](/pt-BR/concepts/scheduled-work) falha, ou um handler em um
dos outros dois, o programa escreve um erro no log e segue em frente. Nos workers, vigie os erros além do processo.

Separar as duas perguntas é útil em geral. "Ele consegue responder?" decide se um programa deve ser reiniciado. "Ele
consegue fazer o trabalho dele?" decide se deve receber visitantes. Reiniciar uma API porque o banco dela caiu não ajuda
ninguém.

<div class="deeper">

**Para ir mais fundo:** [Olhe por dentro](/pt-BR/run/look-inside) mostra onde achar logs e traces no painel do Aspire.
[AppHost e service defaults](/pt-BR/services/apphost) passa pelo projeto compartilhado, e
[Solução de problemas](/pt-BR/operations/troubleshooting) vai de um sintoma à linha de log certa.

</div>

## Para saber mais {#learn-more}

- OpenTelemetry, [Observability primer](https://opentelemetry.io/docs/concepts/observability-primer/)
- OpenTelemetry, [Context propagation](https://opentelemetry.io/docs/concepts/context-propagation/)
- Microsoft, [.NET observability with OpenTelemetry](https://learn.microsoft.com/dotnet/core/diagnostics/observability-with-otel)
- Microsoft, [Health checks in ASP.NET Core](https://learn.microsoft.com/aspnet/core/host-and-deploy/health-checks)
