# Serviços e workers

::: tip Em resumo
O Product Details é formado por vários programas pequenos em vez de um grande. Dois respondem a requisições, três
trabalham em segundo plano e um prepara o banco de dados e termina. Esta página explica a diferença entre os dois
tipos, o que se ganha com a divisão e o que os programas pagam por dividir um só banco de dados.
:::

## O balcão e os fundos da loja {#the-counter-and-the-back-room}

Imagine uma pequena loja de música. No balcão, alguém responde aos clientes: "Quanto custa este cabo?" No escritório, o
gerente anota num caderno: "Cabo de instrumento, $18.90 de hoje até sexta." Mais três pessoas trabalham nos fundos. Uma
lê o caderno a cada poucos segundos e avisa em voz alta quando uma oferta deve começar ou terminar. Outra vai até a
prateleira e troca o preço da etiqueta. Outra cola um adesivo "Save $1.60" ao lado.

A pessoa do balcão espera alguém perguntar. As pessoas dos fundos nunca falam com um cliente. Elas reagem ao relógio ou
a alguém que avisa. Se quem cuida dos adesivos sai para almoçar, o balcão continua aberto.

Programas podem ser divididos do mesmo jeito. Um **serviço** é um programa que roda sozinho, faz um trabalho e colabora
com outros. Este projeto tem dois tipos:

- Uma **API** ([interface de programação de aplicações](https://pt.wikipedia.org/wiki/Interface_de_programa%C3%A7%C3%A3o_de_aplica%C3%A7%C3%B5es))
  é o balcão. Ela espera uma requisição, responde e volta a esperar.
- Um **worker** é alguém dos fundos. Ninguém manda uma requisição para ele. Outra coisa inicia o trabalho dele, como um
  temporizador ou uma mensagem.

## Os programas deste projeto {#the-programs-in-this-project}

| Programa | O que inicia o trabalho | O que ele grava |
|---|---|---|
| Product API | Uma requisição ou uma mensagem de "produto mudou" | Produtos e as etiquetas que um admin escolhe |
| Promotion API | Uma requisição | Promoções |
| Promotion worker | Um temporizador | Marcas nas promoções |
| Product worker | Uma mensagem de promoção | Preços |
| Tagging worker | Uma mensagem de promoção | As etiquetas de uma oferta |
| Job de migração | O próprio início, uma vez | Coleções e índices |

A aplicação web é o sétimo programa. Ela roda no navegador do visitante e não guarda nenhum dado da loja. Ela pergunta
às duas APIs.

```mermaid
flowchart TB
  Web["Aplicação web"] --> Api["Product API"]
  Web --> PromoApi["Promotion API"]
  Api <--> Mongo[("MongoDB")]
  PromoApi <--> Mongo
  Mongo <--> Sched["Promotion worker"]
  Sched -- "uma oferta começou ou terminou" --> Rabbit{{"RabbitMQ"}}
  Rabbit --> Price["Product worker"]
  Rabbit --> Tag["Tagging worker"]
  Price -- "preço novo" --> Mongo
  Tag -- "etiquetas novas" --> Mongo
```

Nenhum programa chama outro diretamente, a não ser a aplicação web, que chama as APIs. Os demais conversam de dois
jeitos. Eles deixam dados no [MongoDB](https://www.mongodb.com/docs/manual/), o banco de dados, e mandam mensagens pelo
[RabbitMQ](https://www.rabbitmq.com/), um programa que repassa mensagens. O desenho deixa uma seta de fora. Depois do
trabalho, cada um dos dois últimos workers manda uma mensagem de "produto mudou", e a Product API a recebe.

## O mesmo início, com ou sem servidor web {#the-same-start-with-or-without-a-web-server}

Os dois tipos são programas de console .NET com um `Program.cs` que monta um
[host](https://learn.microsoft.com/dotnet/core/extensions/generic-host), o objeto que guarda os serviços do programa e o
mantém rodando. Uma API começa com `WebApplication.CreateBuilder(args)`, que inclui um servidor web. Um worker começa
com `Host.CreateApplicationBuilder(args)`, que não inclui. Este é o início completo do Promotion worker:

```csharp
var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddInfrastructure(builder.Configuration)
                .AddRepositories();

builder.AddRabbitMQClient("rabbitmq");

builder.Services.AddRabbitMqPublisher(builder.Configuration);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<PromotionScheduler>();
builder.Services.AddHostedService<Worker>();

var host = builder.Build();

host.Run();
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Promotion.Worker/Program.cs)

`AddHostedService` registra uma classe que o host inicia junto com o programa. Neste worker, ela é um laço com
temporizador. Nos outros dois, é a classe que escuta o RabbitMQ.

Um worker não abre porta nenhuma, então nada consegue chamá-lo. Isso é menos para proteger, e também menos para olhar.
Você não pode abrir um worker no navegador para ver se ele está bem. Você descobre o que ele faz pelos logs e
[traces](/pt-BR/concepts/observability) e pelos dados que ele muda.

Cada programa pega só as partes de que precisa. A Promotion API nunca usa o RabbitMQ. O Promotion worker envia mensagens
e não recebe nenhuma. Os dois usam os mesmos dois projetos compartilhados, `ProductDetails.Domain` e
`ProductDetails.Infrastructure`, que o compilador coloca em todos os programas.
[Domínio e infraestrutura](/pt-BR/concepts/layers) explica o que vai em cada um.

## O que se ganha com a divisão {#what-the-split-buys}

**As partes podem parar sozinhas.** A vitrine precisa da Product API e do MongoDB. Se todos os workers pararem, os
visitantes ainda veem o catálogo, com os preços como estavam. A área Admin ainda consegue criar promoções, e elas
esperam no MongoDB. Quando o Promotion worker volta, ele começa aquelas cuja hora chegou e ainda não passou.

Os outros dois workers perdoam menos. Uma mensagem enviada enquanto o Product worker está parado não espera por ele, e
aquela oferta nunca chega ao preço. O motivo está em como as filas são declaradas, o que
[Mensageria com RabbitMQ](/pt-BR/concepts/messaging) explica.

**Um evento pode iniciar vários trabalhos.** O Promotion worker diz uma vez que uma oferta começou. Mudar o preço e pôr
a etiqueta são dois programas que não sabem nada um do outro. O README do projeto diz que essa divisão é proposital,
para mostrar a ideia. [Um evento, vários consumidores](/pt-BR/concepts/fan-out) trata disso.

**Cada parte pode mudar no seu ritmo.** Você pode parar, mudar e reiniciar o Tagging worker sem mexer nos outros, desde
que as mensagens e os dados guardados mantenham o formato.

Muitas vezes uma divisão traz mais uma vantagem, rodar mais cópias da parte mais ocupada. Este código ainda não consegue
fazer isso, por motivos que [Mais de uma instância](/pt-BR/beyond/scaling) lista.

## O que custa dividir um só banco {#what-sharing-one-database-costs}

Todos os programas usam um só banco de dados MongoDB, chamado `ProductDetails`. Esta tabela mostra quem usa qual
coleção. Coleção é a palavra do MongoDB para um grupo de registros parecidos.

| Coleção | Gravada por | Também lida por |
|---|---|---|
| `Products` | Product API, Product worker | Promotion API, Promotion worker |
| `Promotions` | Promotion API, Promotion worker | |
| `ProductTags` | Product API, Tagging worker | |

Uma regra comum neste estilo de sistema é que cada serviço é dono dos seus dados e ninguém mais abre o banco dele. A
Microsoft a descreve como
[soberania de dados por microsserviço](https://learn.microsoft.com/dotnet/architecture/microservices/architect-microservice-container-applications/data-sovereignty-per-microservice).
O Product Details quebra essa regra, e a recompensa é real. A Promotion API confere se um produto existe procurando por
ele. O Promotion worker lê o preço atual no momento em que anuncia uma oferta. Ninguém mantém uma segunda cópia dos
produtos que possa ficar para trás.

A conta vem em três partes:

- **O formato guardado é um contrato.** Renomeie um campo de um produto, e quatro programas precisam concordar com o
  nome novo. Você não pode mais publicar um de cada vez. Todos compilam a mesma classe `ProductEntity`, então a mudança
  é fácil de fazer no código. Difícil é colocá-la no ar enquanto versões antigas e novas rodam lado a lado.
- **Dois programas gravam o mesmo registro.** A Product API e o Product worker salvam produtos, e cada gravação escreve
  o produto inteiro. Uma gravação pode desfazer outra que chegou um instante antes.
  [Guardar dados no MongoDB](/pt-BR/concepts/documents) mostra como.
- **Um banco é uma só coisa a perder.** Enquanto o MongoDB está fora do ar, nenhum dos programas consegue fazer o seu
  trabalho, não importa quantos existam.

Olhando pelos dados, isto é uma aplicação cortada em vários programas. É um desenho justo para um sistema deste tamanho.
Chame pelo nome certo e não espere a independência que bancos separados dariam.

## Um programa só bastaria? {#would-one-program-do}

Para uma loja com doze produtos, sim. Uma aplicação web poderia responder às requisições e rodar o temporizador como
serviço em segundo plano. Quando uma oferta começa, ela chamaria um método para o preço e outro para as etiquetas. Não
precisaria do RabbitMQ, porque uma chamada de método dentro de um programa não se perde no caminho. O sinal para os
navegadores seria mais uma chamada de método.

| | Um programa | Este projeto |
|---|---|---|
| Começar uma oferta | Uma chamada de método | Uma mensagem para dois workers |
| Preço e etiquetas | Podem ser salvos um depois do outro | Salvos por dois programas, em qualquer ordem |
| Uma queda | Para tudo | Para um trabalho |
| Achar um problema | Um log | Seis logs, ligados por traces |
| Rodar | Um programa e um banco de dados | Sete programas, um banco de dados e o RabbitMQ |

Se você está começando algo novo, comece pela coluna da esquerda. Mantenha as partes separadas dentro do programa único,
em projetos ou pastas com interfaces claras, um estilo conhecido como monólito modular. Separe uma parte quando você
souber dizer o motivo: ela precisa de mais cópias que o resto, outro time cuida dela, ou ela precisa continuar rodando
enquanto o resto está fora do ar.

Este projeto é dividido porque existe para mostrar como as peças conversam. Leia-o para ver como a divisão funciona, e
não como conselho para dividir.

<div class="deeper">

**Para ir mais fundo:** [Um banco, vários serviços](/pt-BR/beyond/shared-database) mostra como dar a cada serviço os
seus próprios dados. [O que acontece quando uma parte falha](/pt-BR/operations/failures) passa pelos programas um a um,
e [AppHost e service defaults](/pt-BR/services/apphost) mostra como um comando inicia todos.

</div>

## Para saber mais {#learn-more}

- Microsoft, [Worker services in .NET](https://learn.microsoft.com/dotnet/core/extensions/workers)
- Martin Fowler, [Monolith first](https://martinfowler.com/bliki/MonolithFirst.html)
- Chris Richardson, [Database per service](https://microservices.io/patterns/data/database-per-service.html) e
  [Shared database](https://microservices.io/patterns/data/shared-database.html)
