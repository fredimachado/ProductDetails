---
outline: 2
---

# Glossário

::: tip Em resumo
Todos os termos que este site usa, na ordem alfabética dos nomes em inglês, com uma definição simples, o que cada um
significa neste projeto e a página que vai mais fundo. Use a busca do navegador (Ctrl+F ou Cmd+F) ou a busca do site para
ir direto a uma palavra.
:::

## A {#a}

### Confirmação (Acknowledgement) {#acknowledgement}
A resposta de um consumidor ao broker que diz "terminei com esta mensagem, pode apagá-la". Muitas vezes abreviada como
**ack**. O contrário é um [nack](#nack). Neste projeto: um programa confirma uma mensagem depois que o handler termina sem
erro. [RabbitMQ: consumer acknowledgements](https://www.rabbitmq.com/docs/confirms). Veja
[Mensageria com RabbitMQ](/pt-BR/concepts/messaging).

### Área Admin (Admin area) {#admin-area}
A parte da aplicação web onde a loja é administrada, em `/admin`. Tem uma aba **Products** e uma aba **Promotions** e pede
a senha do admin. Veja [A área Admin](/pt-BR/services/web/admin).

### AMQP {#amqp}
Advanced Message Queuing Protocol, a linguagem que os programas e o RabbitMQ falam entre si pela rede.
[RabbitMQ: AMQP concepts](https://www.rabbitmq.com/tutorials/amqp-concepts). Veja
[Mensageria com RabbitMQ](/pt-BR/concepts/messaging).

### API {#api}
Sigla em inglês para interface de programação de aplicações: o conjunto de requisições a que um programa responde. Neste
projeto: dois programas se chamam API, a [Product API](/pt-BR/services/api/) e a
[Promotion API](/pt-BR/services/promotion-api).
[Wikipedia](https://pt.wikipedia.org/wiki/Interface_de_programa%C3%A7%C3%A3o_de_aplica%C3%A7%C3%B5es).

### Apollo Client {#apollo-client}
Uma biblioteca JavaScript que envia consultas GraphQL e guarda as respostas. Neste projeto: a aplicação web a usa para ler
os produtos. [Apollo Client](https://www.apollographql.com/docs/react). Veja [Aplicação web](/pt-BR/services/web/).

### AppHost {#apphost}
O programa do Aspire que descreve o sistema inteiro: cada peça, do que ela precisa e pelo que ela espera. Neste projeto:
`src/ProductDetails.AppHost`. Veja [AppHost e service defaults](/pt-BR/services/apphost).

### Aspire {#aspire}
Um conjunto de ferramentas que inicia na sua máquina um sistema feito de muitos programas, conecta uns aos outros e mostra
todos num [painel](#dashboard). [aspire.dev](https://aspire.dev/). Veja [Rode com o Aspire](/pt-BR/run/aspire).

### Entrega pelo menos uma vez (At-least-once delivery) {#at-least-once-delivery}
A promessa de que uma mensagem chega uma ou mais vezes, nunca zero. Pode haver duplicatas, então os handlers precisam
saber lidar com elas. Neste projeto: o Promotion worker envia assim, porque tenta de novo até o RabbitMQ estar com a
mensagem e a promoção estar marcada. Do RabbitMQ até um worker não existe essa promessa. Veja
[O outbox](/pt-BR/beyond/outbox).

### Entrega no máximo uma vez (At-most-once delivery) {#at-most-once-delivery}
Uma mensagem chega uma vez ou não chega. Neste projeto: o caminho do RabbitMQ até cada programa funciona assim, porque
uma mensagem que um programa perdeu ou não conseguiu tratar não é entregue de novo. Veja
[Mensagens perdidas](/pt-BR/operations/lost-messages).

### Autenticação e autorização (Authentication and authorization) {#authentication-and-authorization}
A autenticação descobre quem está pedindo. A autorização decide se essa pessoa pode fazer o que pede. Neste projeto: o
login faz a primeira, e a [policy de admin](#policy) faz a segunda.
[Microsoft Learn](https://learn.microsoft.com/pt-br/aspnet/core/security/). Veja
[Login e tokens](/pt-BR/concepts/authentication).

## B {#b}

### Backplane {#backplane}
Um canal compartilhado que permite a várias cópias de um servidor SignalR alcançar os clientes umas das outras. Neste
projeto: não existe, e só roda uma cópia da Product API.
[Microsoft Learn](https://learn.microsoft.com/pt-br/aspnet/core/signalr/scale). Veja
[Mais de uma instância](/pt-BR/beyond/scaling).

### BackgroundService {#backgroundservice}
Uma classe base do .NET para um trabalho que roda enquanto o programa estiver rodando. Neste projeto: o laço do Promotion
worker e o job de migração são feitos com ela.
[Microsoft Learn](https://learn.microsoft.com/pt-br/dotnet/core/extensions/workers). Veja
[Trabalho com hora marcada](/pt-BR/concepts/scheduled-work).

### Lote (Batch) {#batch}
Vários trabalhos pequenos feitos como um só. Um [DataLoader](#dataloader) transforma muitas buscas num lote. Veja
[DataLoaders e o problema N+1](/pt-BR/concepts/dataloaders).

### Mais vendido (Best Seller) {#best-seller}
Uma etiqueta que um admin dá a um produto à mão, como New e Clearance. Não tem nada a ver com números de vendas, porque a
loja não tem nenhum. Veja [Etiqueta manual](#manual-tag).

### Binding {#binding}
A regra do RabbitMQ que diz "as mensagens enviadas a esta exchange com esta routing key também vão para esta fila". Neste
projeto: cada consumidor cria o seu binding quando inicia. Veja [Mensageria com RabbitMQ](/pt-BR/concepts/messaging).

## C {#c}

### Claim {#claim}
Um fato dentro de um [token](#token), como "papel: Admin". O servidor que criou o token o assinou, então o fato não pode
ser mudado no caminho. Veja [Login e tokens](/pt-BR/concepts/authentication).

### Coleção (Collection) {#collection}
O nome que o MongoDB dá a um grupo de documentos parecidos, como uma gaveta de fichas. Neste projeto: `Products`,
`ProductTags` e `Promotions`, mais uma que registra as migrações. Veja [Modelo de dados](/pt-BR/reference/data-model).

### Comando (Command) {#command}
Um pequeno objeto que diz o que deve acontecer, com os dados para isso. Neste projeto: por exemplo, `StopPromotionCommand`,
que leva um código do produto. Veja [Comandos e handlers](/pt-BR/concepts/commands).

### Consumidores concorrentes (Competing consumers) {#competing-consumers}
Várias cópias de um programa que leem da **mesma** fila, de modo que cada mensagem vai para uma delas. Serve para dividir a
carga. O contrário é o [fan-out](#fan-out), em que cada programa tem a sua fila. Neste projeto: não é usado.
[Enterprise Integration Patterns](https://www.enterpriseintegrationpatterns.com/patterns/messaging/CompetingConsumers.html).
Veja [Um evento, vários consumidores](/pt-BR/concepts/fan-out).

### Connection string {#connection-string}
Uma linha de texto com tudo de que um programa precisa para chegar a um banco ou broker: endereço, usuário e senha. Neste
projeto: o Aspire a entrega a cada serviço em variáveis de ambiente. Veja
[Configuração](/pt-BR/reference/configuration).

### Comparação em tempo constante (Constant-time comparison) {#constant-time-comparison}
Comparar dois segredos de forma que o tempo gasto não dependa de quanto deles coincide. Sem isso, um atacante poderia medir
o tempo e adivinhar uma senha pedaço por pedaço. Neste projeto: o login compara hashes assim. Veja
[Login](/pt-BR/services/api/login).

### Consumidor (Consumer) {#consumer}
Um programa que recebe mensagens de uma fila. Neste projeto: o Product worker, o Tagging worker e a Product API. Veja
[Mensageria com RabbitMQ](/pt-BR/concepts/messaging).

### Contêiner (Container) {#container}
Um programa empacotado que roda separado do resto da máquina, com tudo de que precisa. Neste projeto: o MongoDB e o
RabbitMQ rodam em contêineres. [Docker](https://docs.docker.com/get-started/docker-overview/). Veja
[O que instalar](/pt-BR/run/prerequisites).

### Correlation id {#correlation-id}
Um id que liga mensagens e linhas de log da mesma história. Neste projeto: cada mensagem recebe um novo, aleatório, e nada
o aproveita. Quem faz esse trabalho são os [traces](#trace). Veja [Observabilidade](/pt-BR/concepts/observability).

### CORS {#cors}
Sigla em inglês para compartilhamento de recursos entre origens, as regras com que um navegador decide se uma página de um
endereço pode chamar um servidor em outro. Neste projeto: as duas APIs aceitam qualquer endereço.
[MDN](https://developer.mozilla.org/pt-BR/docs/Web/HTTP/Guides/CORS). Veja
[Segurança num sistema de verdade](/pt-BR/beyond/security).

## D {#d}

### Painel (Dashboard) {#dashboard}
A página web do Aspire que lista todas as peças em execução com logs, traces e métricas. Veja
[Olhe por dentro](/pt-BR/run/look-inside).

### DataLoader {#dataloader}
Um ajudante que junta as buscas pedidas durante uma requisição GraphQL e as faz de uma vez, cada chave uma vez só. Neste
projeto: `ProductDataLoader` e `ProductTagDataLoader`. Veja
[DataLoaders e o problema N+1](/pt-BR/concepts/dataloaders).

### Fila de dead letters (Dead-letter queue) {#dead-letter-queue}
Uma fila separada para mensagens que não puderam ser tratadas, para uma pessoa olhar mais tarde. Neste projeto: não existe,
e uma mensagem cujo handler falha é descartada. [RabbitMQ](https://www.rabbitmq.com/docs/dlx). Veja
[Mensagens que sobrevivem](/pt-BR/beyond/durable-messaging).

### Debounce {#debounce}
Esperar um pequeno silêncio antes de agir, para que uma rajada de sinais cause uma ação só. Neste projeto: a vitrine espera
300 milissegundos depois do último sinal antes de pedir os produtos.
[MDN](https://developer.mozilla.org/docs/Glossary/Debounce). Veja
[Atualizações ao vivo](/pt-BR/concepts/real-time).

### Injeção de dependência (Dependency injection) {#dependency-injection}
Uma classe diz no construtor do que precisa, e o framework entrega. Assim fica fácil passar um [fake](#fake) num teste.
[Microsoft Learn](https://learn.microsoft.com/pt-br/dotnet/core/extensions/dependency-injection). Veja
[Domínio e infraestrutura](/pt-BR/concepts/layers).

### Documento (Document) {#document}
Um registro no MongoDB: campos com nome e valor, e os valores podem ser listas ou outros documentos. Neste projeto: um
documento guarda todas as etiquetas de um produto. Veja [Guardar dados no MongoDB](/pt-BR/concepts/documents).

### Domínio (Domain) {#domain}
O assunto de que um programa trata, e as regras dele. Neste projeto: as regras da loja sobre produtos, etiquetas e
promoções, em `src/ProductDetails.Domain`. Veja [Domínio e infraestrutura](/pt-BR/concepts/layers).

### Exceção de domínio (Domain exception) {#domain-exception}
Um erro que quer dizer "as regras da loja não permitem isto", como um produto que já está em oferta. Neste projeto: as APIs
o transformam na resposta 400, com o motivo. Veja [Endpoints REST e validação](/pt-BR/concepts/rest-apis).

### Durável (Durable) {#durable}
Diz-se de uma exchange ou fila que continua existindo depois que o RabbitMQ reinicia. Neste projeto: as exchanges são
duráveis, e as filas não. [RabbitMQ](https://www.rabbitmq.com/docs/queues#durability). Veja
[Mensagens que sobrevivem](/pt-BR/beyond/durable-messaging).

## E {#e}

### Endpoint {#endpoint}
Um endereço num servidor que faz um trabalho, como `POST /promotions/stop`. Veja
[Endpoints REST](/pt-BR/reference/rest-endpoints).

### Variável de ambiente (Environment variable) {#environment-variable}
Um valor com nome que um programa recebe de quem o inicia. Neste projeto: o Aspire passa endereços, senhas e chaves assim.
[Wikipedia](https://pt.wikipedia.org/wiki/Vari%C3%A1vel_de_ambiente). Veja
[Configuração](/pt-BR/reference/configuration).

### Evento (Event) {#event}
Um fato sobre algo que aconteceu, como "a oferta do `MG-002` começou". Neste projeto: os eventos viajam como
[mensagens](#message), e as duas palavras muitas vezes querem dizer o mesmo. Veja
[Um evento, vários consumidores](/pt-BR/concepts/fan-out).

### Consistência eventual (Eventual consistency) {#eventual-consistency}
As partes de um sistema discordam por um instante depois de uma mudança e logo voltam a concordar. Neste projeto: um preço
pode mudar um instante antes da etiqueta Save. [Wikipedia](https://en.wikipedia.org/wiki/Eventual_consistency). Veja
[Consistência eventual](/pt-BR/concepts/consistency).

### Exchange {#exchange}
O lugar do RabbitMQ onde os programas entregam mensagens. Ela copia cada uma para as filas que a pediram e não guarda nada.
Neste projeto: `promotion` e `product`. Veja [Mensageria com RabbitMQ](/pt-BR/concepts/messaging).

### Fila exclusiva (Exclusive queue) {#exclusive-queue}
Uma fila que pertence a uma conexão e é apagada quando essa conexão fecha. Neste projeto: todas as filas são exclusivas,
e por isso um programa parado perde as mensagens enviadas enquanto está fora, e uma segunda cópia de um programa não
consegue iniciar. [RabbitMQ](https://www.rabbitmq.com/docs/queues#exclusive-queues). Veja
[Mensagens perdidas](/pt-BR/operations/lost-messages).

## F {#f}

### Fake {#fake}
Um substituto simples de algo real, usado em testes: um repositório que guarda os dados na memória, ou um relógio que você
acerta à mão. Veja [Testar sem o mundo externo](/pt-BR/concepts/testing).

### Fan-out {#fan-out}
Uma mensagem copiada para vários consumidores, cada um com a sua fila. Neste projeto: "uma oferta começou" vai para o
Product worker e para o Tagging worker. Veja [Um evento, vários consumidores](/pt-BR/concepts/fan-out).

### FastEndpoints {#fastendpoints}
Uma biblioteca .NET para escrever endpoints [REST](#rest) como uma classe pequena cada.
[FastEndpoints](https://fast-endpoints.com/). Veja [Endpoints REST e validação](/pt-BR/concepts/rest-apis).

### Oferta relâmpago (Flash Deal) {#flash-deal}
Uma etiqueta para uma oferta que tinha menos de dois dias pela frente quando o Tagging worker soube dela. Na vitrine é uma
faixa vermelha. Veja [Tagging worker](/pt-BR/services/tagging-worker).

### FluentValidation {#fluentvalidation}
Uma biblioteca .NET para escrever as verificações de uma requisição como regras fáceis de ler, por exemplo "o preço
precisa ser maior que zero". [FluentValidation](https://docs.fluentvalidation.net/). Veja
[Endpoints REST e validação](/pt-BR/concepts/rest-apis).

## G {#g}

### GraphQL {#graphql}
Uma linguagem para pedir dados a um servidor, em que quem pede lista os campos que quer. Neste projeto: toda leitura de
produtos passa por ela, e nenhuma escrita. [graphql.org](https://graphql.org/learn/). Veja
[GraphQL](/pt-BR/concepts/graphql).

## H {#h}

### Handler {#handler}
O código que faz o trabalho de um comando ou de uma mensagem. Veja [Comandos e handlers](/pt-BR/concepts/commands).

### Hash {#hash}
Uma impressão digital de tamanho fixo de um dado. A mesma entrada sempre dá a mesma impressão, e não dá para voltar dela à
entrada. Neste projeto: o login compara hashes SHA-256 das senhas.
[MDN](https://developer.mozilla.org/docs/Glossary/Hash_function). Veja [Login](/pt-BR/services/api/login).

### Health check {#health-check}
Uma pequena requisição que pergunta a um programa se ele está bem. Neste projeto: as APIs respondem em `/alive`,
`/health` e `/healthz`. [Microsoft Learn](https://learn.microsoft.com/pt-br/aspnet/core/host-and-deploy/health-checks).
Veja [Observabilidade](/pt-BR/concepts/observability).

### Hot Chocolate {#hot-chocolate}
A biblioteca .NET que cuida do lado GraphQL da Product API.
[Hot Chocolate](https://chillicream.com/docs/hotchocolate). Veja [O lado GraphQL](/pt-BR/services/api/graphql).

### Código de status HTTP (HTTP status code) {#http-status-code}
O número de três dígitos no começo da resposta de um servidor web. Neste projeto você encontra 200 (feito), 400 (sua
requisição está errada), 401 (faça login primeiro), 403 (você não pode), 429 (tentativas demais) e 503 (não disponível).
[MDN](https://developer.mozilla.org/pt-BR/docs/Web/HTTP/Reference/Status). Veja
[Endpoints REST](/pt-BR/reference/rest-endpoints).

### Hub {#hub}
O nome que o SignalR dá ao endereço em que os navegadores se conectam para receber
[atualizações ao vivo](#live-update). Neste projeto: `/hubs/products`, na Product API. Veja
[O hub de produtos](/pt-BR/services/api/live-updates).

## I {#i}

### Idempotente (Idempotent) {#idempotent}
Diz-se de um trabalho que dá o mesmo resultado feito duas vezes ou uma. Importa porque uma mensagem pode chegar duas
vezes. [Wikipedia](https://pt.wikipedia.org/wiki/Idempot%C3%AAncia). Veja
[Duplicatas e conflitos](/pt-BR/beyond/duplicates-and-conflicts).

### Índice (Index) {#index}
Uma lista ordenada que o banco mantém ao lado dos dados, para achar um registro sem ler todos. Neste projeto: produtos e
registros de etiquetas têm um pelo código do produto. Veja [Guardar dados no MongoDB](/pt-BR/concepts/documents).

### Infraestrutura (Infrastructure) {#infrastructure}
O código técnico que as regras não precisam conhecer: MongoDB, RabbitMQ e a conferência de tokens. Neste projeto:
`src/ProductDetails.Infrastructure`. Veja [Domínio e infraestrutura](/pt-BR/concepts/layers).

### Instância (Instance) {#instance}
Uma cópia em execução de um programa. Neste projeto: há uma de cada. Veja [Mais de uma instância](/pt-BR/beyond/scaling).

## J {#j}

### JSON {#json}
Um formato de texto para dados, com nomes e valores entre chaves. Neste projeto: requisições, respostas e mensagens usam
JSON. [MDN](https://developer.mozilla.org/docs/Glossary/JSON). Veja [Mensagens](/pt-BR/reference/messages).

### JWT {#jwt}
JSON Web Token, um formato comum para um [token](#token) assinado. Qualquer um pode ler o que há nele, mas só quem tem a
[chave de assinatura](#signing-key) consegue criar um válido. [jwt.io](https://jwt.io/introduction). Veja
[Login e tokens](/pt-BR/concepts/authentication).

## L {#l}

### Atualização ao vivo (Live update) {#live-update}
Uma mudança que aparece numa página aberta sem recarregar. Neste projeto: a vitrine tem, e a área Admin não. Veja
[Atualizações ao vivo](/pt-BR/concepts/real-time).

### Log {#log}
O diário de um programa: uma entrada para cada coisa que ele anotou, com a hora. Um **log estruturado** guarda os valores
em campos separados, e assim você pode buscar por eles. Veja [Olhe por dentro](/pt-BR/run/look-inside).

### Mensagem perdida (Lost message) {#lost-message}
Uma mensagem que não chegou ao consumidor, ou que foi descartada depois de um erro, de modo que o trabalho que ela pedia
nunca acontece. Veja [Mensagens perdidas](/pt-BR/operations/lost-messages).

## M {#m}

### Etiqueta manual (Manual tag) {#manual-tag}
Uma etiqueta que um admin põe e tira: New, Best Seller ou Clearance. O código chama esse tipo de `Information`. Veja
[Produtos e tags](/pt-BR/services/api/products-and-tags).

### MediatR {#mediatr}
Uma biblioteca .NET que recebe um [comando](#command) e encontra o [handler](#handler) dele.
[MediatR](https://github.com/LuckyPennySoftware/MediatR). Veja [Comandos e handlers](/pt-BR/concepts/commands).

### Mensagem (Message) {#message}
Um recado curto que um programa manda pelo broker a quem tiver interesse. Neste projeto são três:
`ProductPromotionMessage`, `ProductPromotionExpiredMessage` e `ProductChangedMessage`. Veja
[Mensagens](/pt-BR/reference/messages).

### Message broker {#message-broker}
Um programa que recebe mensagens, guarda em filas e entrega aos consumidores. Neste projeto: o [RabbitMQ](#rabbitmq).
[Wikipedia](https://en.wikipedia.org/wiki/Message_broker). Veja [Mensageria com RabbitMQ](/pt-BR/concepts/messaging).

### Métrica (Metric) {#metric}
Um número medido ao longo do tempo, como requisições por segundo. Veja [Observabilidade](/pt-BR/concepts/observability).

### Migração (Migration) {#migration}
Um passo numerado que prepara ou muda o banco, rodado uma vez. Neste projeto: são quatro, a cargo do job de migração, que
roda sempre que a loja inicia e pula as que já rodaram. Veja
[Migração do banco de dados](/pt-BR/services/db-migration).

### MongoDB {#mongodb}
Um banco de [documentos](#document). Neste projeto: ele guarda todos os dados.
[Manual do MongoDB](https://www.mongodb.com/docs/manual/). Veja
[Guardar dados no MongoDB](/pt-BR/concepts/documents).

### MongoDB.Entities {#mongodb-entities}
Uma biblioteca .NET que põe um conjunto de comandos mais simples em cima dos do próprio MongoDB.
[MongoDB.Entities](https://mongodb-entities.com/). Veja [Guardar dados no MongoDB](/pt-BR/concepts/documents).

## N {#n}

### Problema N+1 (N+1 problem) {#n-1-problem}
Uma consulta busca uma lista de N coisas, e depois mais N consultas buscam um detalhe de cada uma. Um
[DataLoader](#dataloader) transforma as N em uma. Veja [DataLoaders e o problema N+1](/pt-BR/concepts/dataloaders).

### Nack {#nack}
Abreviação de confirmação negativa (negative acknowledgement): um consumidor diz ao broker que não conseguiu tratar uma
mensagem. O broker pode então devolvê-la à fila ou descartá-la. Neste projeto: ela é descartada. Veja
[Mensagens perdidas](/pt-BR/operations/lost-messages).

### Nitro {#nitro}
A página para escrever e rodar consultas GraphQL que o Hot Chocolate serve em `/graphql`.
[Nitro](https://chillicream.com/docs/nitro/). Veja [Olhe por dentro](/pt-BR/run/look-inside).

## O {#o}

### Observabilidade (Observability) {#observability}
Conseguir dizer o que um sistema em execução está fazendo a partir do que ele informa: logs, métricas e traces. Veja
[Observabilidade](/pt-BR/concepts/observability).

### OpenTelemetry {#opentelemetry}
Um padrão aberto, com bibliotecas, para produzir logs, métricas e traces que muitas ferramentas sabem ler. Neste projeto:
os serviços o usam para mandar os seus ao painel do Aspire. [OpenTelemetry](https://opentelemetry.io/docs/). Veja
[Observabilidade](/pt-BR/concepts/observability).

### Concorrência otimista (Optimistic concurrency) {#optimistic-concurrency}
Deixar duas pessoas mudarem o mesmo registro e recusar a segunda mudança se o registro já não for o que essa pessoa leu.
Neste projeto: não é usada, então a última escrita vence.
[Wikipedia](https://en.wikipedia.org/wiki/Optimistic_concurrency_control). Veja
[Duplicatas e conflitos](/pt-BR/beyond/duplicates-and-conflicts).

### Outbox {#outbox}
Uma lista de mensagens ainda por enviar, salva junto com a mudança que elas anunciam. Assim, uma queda entre salvar e
enviar não perde nada. Neste projeto: não existe, embora as promoções com as suas marcas funcionem quase como um.
[microservices.io](https://microservices.io/patterns/data/transactional-outbox.html). Veja
[O outbox](/pt-BR/beyond/outbox).

### Sobreposição (Overlap) {#overlap}
Duas promoções do mesmo produto cujos períodos têm algum tempo em comum. Neste projeto: a Promotion API recusa a segunda.
Veja [Promotion API](/pt-BR/services/promotion-api).

## P {#p}

### Mensagem persistente (Persistent message) {#persistent-message}
Uma mensagem que o RabbitMQ também grava em disco, e que por isso sobrevive a um reinício quando a fila dela sobrevive.
Neste projeto: as mensagens não são persistentes. [RabbitMQ](https://www.rabbitmq.com/docs/persistence-conf). Veja
[Mensagens que sobrevivem](/pt-BR/beyond/durable-messaging).

### Pipeline behavior {#pipeline-behavior}
Código que o MediatR roda em volta de todos os handlers. Neste projeto: um, que registra quando um comando começa e quando
terminou. Veja [Comandos e handlers](/pt-BR/concepts/commands).

### Policy {#policy}
No ASP.NET Core, um conjunto de condições, com nome, que uma requisição precisa cumprir. Neste projeto: `AdminPolicy`
protege todos os endpoints que mudam alguma coisa, menos o próprio login.
[Microsoft Learn](https://learn.microsoft.com/pt-br/aspnet/core/security/authorization/policies). Veja
[Login e tokens](/pt-BR/concepts/authentication).

### Polling {#polling}
Perguntar várias vezes, em intervalos fixos, se algo mudou. Neste projeto: o Promotion worker consulta o MongoDB a cada 10
segundos. [Wikipedia](https://en.wikipedia.org/wiki/Polling_%28computer_science%29). Veja
[Trabalho com hora marcada](/pt-BR/concepts/scheduled-work).

### Porta (Port) {#port}
Uma entrada numerada de uma máquina, em que um programa escuta. Veja [Portas e URLs](/pt-BR/reference/ports).

### Prefetch {#prefetch}
Quantas mensagens o RabbitMQ entrega a um consumidor antes de ele confirmar as anteriores. Neste projeto: uma por vez, de
cada fila. [RabbitMQ](https://www.rabbitmq.com/docs/consumer-prefetch). Veja
[O código de mensageria](/pt-BR/services/messaging-library).

### Problem details {#problem-details}
Um formato padrão para respostas de erro de uma API web, com nomes de campos fixos. Neste projeto: só o login o segue,
quando o servidor não tem senha do admin. As outras respostas de erro usam nomes próprios, como `reason`.
[RFC 9457](https://www.rfc-editor.org/rfc/rfc9457). Veja [Endpoints REST e validação](/pt-BR/concepts/rest-apis).

### Promoção (Promotion) {#promotion}
O registro guardado da decisão de vender um produto por menos: código do produto, preço de oferta, começo e fim. O que o
visitante vê por causa dela é uma [oferta](#sale). Veja [Promotion API](/pt-BR/services/promotion-api).

### Etiqueta de promoção (Promotion tag) {#promotion-tag}
Uma etiqueta que pertence a uma oferta, Save ou Flash Deal. O Tagging worker a põe e depois a desativa. Veja
[Tagging worker](/pt-BR/services/tagging-worker).

### Publicador (Publisher) {#publisher}
Um programa que envia mensagens. Neste projeto: os três workers. Veja [Mensagens](/pt-BR/reference/messages).

### Confirmação ao publicador (Publisher confirm) {#publisher-confirm}
A resposta do broker a um publicador, dizendo que recebeu uma mensagem. Neste projeto: está ligada, então o envio falha
quando o RabbitMQ não aceita a mensagem. Uma mensagem que nenhuma fila quis também é confirmada.
[RabbitMQ](https://www.rabbitmq.com/docs/confirms#publisher-confirms). Veja
[O código de mensageria](/pt-BR/services/messaging-library).

## Q {#q}

### Consulta (Query) {#query}
Um pedido que lê e não muda nada. No GraphQL, Query é também o nome do tipo que lista o que você pode ler. Neste projeto:
`products` e `product`. Veja [Schema GraphQL](/pt-BR/reference/graphql-schema).

### Fila (Queue) {#queue}
Uma lista de mensagens em espera, lida por um consumidor. Neste projeto: cinco, com nomes formados por quem lê, a exchange
e o tipo de mensagem. Veja [Mensageria com RabbitMQ](/pt-BR/concepts/messaging).

## R {#r}

### RabbitMQ {#rabbitmq}
O [message broker](#message-broker) que este projeto usa. [RabbitMQ](https://www.rabbitmq.com/docs). Veja
[Mensageria com RabbitMQ](/pt-BR/concepts/messaging).

### Condição de corrida (Race condition) {#race-condition}
Um erro que só aparece quando duas coisas acontecem numa ordem infeliz. Por exemplo, dois programas leem o mesmo produto,
os dois mudam algo nele, e a segunda gravação apaga a primeira.
[Wikipedia](https://pt.wikipedia.org/wiki/Condi%C3%A7%C3%A3o_de_corrida). Veja
[Duplicatas e conflitos](/pt-BR/beyond/duplicates-and-conflicts).

### Limite de tentativas (Rate limiting) {#rate-limiting}
Permitir só uma certa quantidade de requisições num período. Neste projeto: cinco tentativas de login por minuto de um
mesmo endereço. [Microsoft Learn](https://learn.microsoft.com/pt-br/aspnet/core/performance/rate-limit). Veja
[Login](/pt-BR/services/api/login).

### React {#react}
Uma biblioteca JavaScript para montar páginas com partes pequenas chamadas componentes.
[react.dev](https://pt-br.react.dev/). Veja [Aplicação web](/pt-BR/services/web/).

### Modo somente leitura (Read-only mode) {#read-only-mode}
Como a loja roda quando nenhuma senha do admin foi definida: todos podem olhar, e ninguém consegue fazer login nem mudar
nada. Veja [Login e tokens](/pt-BR/concepts/authentication).

### Preço normal (Regular price) {#regular-price}
Quanto um produto custa quando não está em oferta. Durante uma oferta, ele fica guardado como o
[preço anterior](#was-price). Veja [Product worker](/pt-BR/services/product-worker).

### Repositório (Repository) {#repository}
Uma classe cujo único trabalho é carregar e salvar um tipo de coisa. (O Git usa a mesma palavra para uma pasta de código
com o seu histórico.) Neste projeto: um para produtos, um para etiquetas e um para promoções. Veja
[Guardar dados no MongoDB](/pt-BR/concepts/documents).

### Resolver {#resolver}
O código que produz o valor de um campo numa resposta GraphQL. Veja [GraphQL](/pt-BR/concepts/graphql).

### Recurso (Resource) {#resource}
O nome que o Aspire dá a uma peça do sistema: um programa, um contêiner ou uma configuração. Veja
[Rode com o Aspire](/pt-BR/run/aspire).

### REST {#rest}
Um estilo de API web em que cada endereço representa uma coisa ou uma ação e é chamado com HTTP simples. Neste projeto:
toda mudança feita por um admin passa por REST. [Wikipedia](https://pt.wikipedia.org/wiki/REST). Veja
[Endpoints REST e validação](/pt-BR/concepts/rest-apis).

### Nova tentativa (Retry) {#retry}
Tentar de novo depois de uma falha, em geral depois de uma pequena espera. Neste projeto: não há nova tentativa para uma
mensagem cujo handler falha. Veja [Mensagens que sobrevivem](/pt-BR/beyond/durable-messaging).

### Routing key {#routing-key}
O rótulo de uma mensagem, que a exchange compara com os seus [bindings](#binding). Neste projeto: o nome da classe da
mensagem em letras minúsculas com sublinhados, como `product_changed_message`. Veja
[Mensagens](/pt-BR/reference/messages).

## S {#s}

### Oferta (Sale) {#sale}
O que um visitante vê enquanto uma [promoção](#promotion) está valendo: um preço menor, o normal riscado e um selo. Veja
[Acompanhe uma promoção](/pt-BR/guide/follow-a-promotion).

### Etiqueta Save (Save tag) {#save-tag}
A etiqueta que diz quanto o visitante economiza. Na vitrine é o selo amarelo. Veja
[Tagging worker](/pt-BR/services/tagging-worker).

### Agendador (Scheduler) {#scheduler}
Código que decide o que precisa ser feito agora. Neste projeto: `PromotionScheduler`, que encontra as promoções que
começaram ou terminaram. A palavra também designa uma ferramenta pronta que inicia trabalhos em horas marcadas, que este
projeto não usa. Veja [Promotion worker](/pt-BR/services/promotion-worker).

### Schema {#schema}
A descrição completa do que um servidor GraphQL oferece: tipos, campos e consultas. Veja
[Schema GraphQL](/pt-BR/reference/graphql-schema).

### Armazém de segredos (Secret store) {#secret-store}
Um arquivo na sua pasta de usuário, fora do código, onde o Aspire guarda valores que não devem ser compartilhados. Neste
projeto: a senha do admin, a senha do MongoDB e a chave de assinatura.
[aspire secret](https://aspire.dev/reference/cli/commands/aspire-secret/). Veja [Rode com o Aspire](/pt-BR/run/aspire).

### Popular o banco (Seeding) {#seeding}
Encher um sistema vazio com dados de exemplo. Neste projeto: quem faz isso é `scripts/Seed-MusicGear.ps1`. Veja
[Carregue os dados de exemplo](/pt-BR/run/seed-data).

### Serviço (Service) {#service}
Um programa que faz um trabalho e roda sozinho. Neste projeto: duas APIs e três workers. Veja
[Serviços e workers](/pt-BR/concepts/services-and-workers).

### Service defaults {#service-defaults}
Um pequeno projeto compartilhado que dá a todos os serviços os mesmos logs, traces e health checks. Neste projeto:
`src/ProductDetails.ServiceDefaults`. Veja [AppHost e service defaults](/pt-BR/services/apphost).

### Descoberta de serviços (Service discovery) {#service-discovery}
Encontrar outro serviço pelo nome em vez de um endereço fixo. Neste projeto: os service defaults ligam isso, mas nenhum
serviço chama outro. [Microsoft Learn](https://learn.microsoft.com/pt-br/dotnet/core/extensions/service-discovery). Veja
[AppHost e service defaults](/pt-BR/services/apphost).

### Session storage {#session-storage}
Um pequeno armazenamento do navegador que pertence a uma aba e é esvaziado quando a aba fecha. Neste projeto: a área Admin
guarda o token ali. [MDN](https://developer.mozilla.org/pt-BR/docs/Web/API/Window/sessionStorage). Veja
[A área Admin](/pt-BR/services/web/admin).

### SignalR {#signalr}
Uma biblioteca .NET, com uma parte em JavaScript, para mandar sinais de um servidor a páginas abertas.
[Microsoft Learn](https://learn.microsoft.com/pt-br/aspnet/core/signalr/introduction). Veja
[Atualizações ao vivo](/pt-BR/concepts/real-time).

### Chave de assinatura (Signing key) {#signing-key}
O segredo com que um servidor assina tokens e depois confere a assinatura. Neste projeto: as duas APIs recebem a mesma
chave, então um token de uma funciona na outra. Veja [Login e tokens](/pt-BR/concepts/authentication).

### Span {#span}
Um passo dentro de um [trace](#trace), com nome, começo e duração. Veja
[Observabilidade](/pt-BR/concepts/observability).

### Código do produto (Stock code) {#stock-code}
O código curto que identifica um produto, como `MG-001`. O código-fonte e as telas usam `stockcode`, numa palavra só. Veja
[Modelo de dados](/pt-BR/reference/data-model).

### Vitrine (Storefront) {#storefront}
A página que os visitantes veem, com a lista de produtos. Veja [A vitrine](/pt-BR/services/web/storefront).

### Swagger {#swagger}
Uma página que lista os endpoints de uma API e deixa você chamar cada um pelo navegador.
[Swagger UI](https://swagger.io/tools/swagger-ui/). Veja [Experimente](/pt-BR/run/try-it).

## T {#t}

### Etiqueta (Tag) {#tag}
Uma marca num produto, como Save, Flash Deal ou Best Seller. Algumas vêm de uma oferta, e outras, de um admin. Veja
[Produtos e tags](/pt-BR/services/api/products-and-tags).

### TestHost {#testhost}
Uma biblioteca .NET que roda uma API web dentro de um teste, sem rede e sem porta.
[Microsoft Learn](https://learn.microsoft.com/pt-br/aspnet/core/test/middleware). Veja
[Testar sem o mundo externo](/pt-BR/concepts/testing).

### TimeProvider {#timeprovider}
A forma que o .NET oferece de perguntar "que horas são?" sem ler direto o relógio da máquina. Um código que pergunta a ele
pode ser testado com um relógio que você acerta à mão.
[Microsoft Learn](https://learn.microsoft.com/pt-br/dotnet/standard/datetime/timeprovider-overview). Veja
[Trabalho com hora marcada](/pt-BR/concepts/scheduled-work).

### Token {#token}
Um passe assinado que um cliente mostra a cada requisição no lugar de uma senha. Neste projeto: vale por uma hora, nas
duas APIs. Veja [Login e tokens](/pt-BR/concepts/authentication).

### Topic exchange {#topic-exchange}
Uma exchange que compara routing keys com padrões, em que `*` representa exatamente uma palavra e `#`, qualquer número
delas, até nenhuma. Neste projeto: as duas exchanges são desse tipo, e cada binding usa o nome completo de uma mensagem.
[RabbitMQ](https://www.rabbitmq.com/tutorials/tutorial-five-dotnet). Veja
[Mensageria com RabbitMQ](/pt-BR/concepts/messaging).

### Trace {#trace}
O registro de um trabalho enquanto ele passa por vários programas, feito de [spans](#span). Veja
[Olhe por dentro](/pt-BR/run/look-inside).

### Transação (Transaction) {#transaction}
Várias mudanças que um banco faz por inteiro ou não faz. Neste projeto: não são usadas, porque cada passo salva um
documento só. [Wikipedia](https://en.wikipedia.org/wiki/Database_transaction). Veja
[Guardar dados no MongoDB](/pt-BR/concepts/documents).

## U {#u}

### Índice único (Unique index) {#unique-index}
Um [índice](#index) que recusa um segundo registro com o mesmo valor. Neste projeto: ele impede dois produtos de terem o
mesmo código. Veja [Guardar dados no MongoDB](/pt-BR/concepts/documents).

## V {#v}

### Validador (Validator) {#validator}
Uma classe com as verificações por que uma requisição precisa passar antes de qualquer coisa acontecer. Veja
[Endpoints REST e validação](/pt-BR/concepts/rest-apis).

### Vite {#vite}
A ferramenta que serve a aplicação web durante o desenvolvimento e a empacota para publicar. [vite.dev](https://vite.dev/).
Veja [Aplicação web](/pt-BR/services/web/).

### Volume {#volume}
Um armazenamento que o Docker mantém separado do contêiner, para os dados durarem mais que ele. Neste projeto: o MongoDB e o
RabbitMQ têm um cada. [Docker](https://docs.docker.com/engine/storage/volumes/). Veja
[Apague os dados](/pt-BR/operations/reset).

## W {#w}

### Preço anterior (Was price) {#was-price}
O preço normal de um produto enquanto ele está em oferta, mostrado riscado. No código é `WasPrice`, e fica vazio quando não
há oferta. Veja [Product worker](/pt-BR/services/product-worker).

### WebSocket {#websocket}
Uma conexão entre um navegador e um servidor que fica aberta, para os dois poderem enviar a qualquer momento. O SignalR a
usa quando consegue. [MDN](https://developer.mozilla.org/pt-BR/docs/Web/API/WebSockets_API). Veja
[Atualizações ao vivo](/pt-BR/concepts/real-time).

### Worker {#worker}
Um programa que roda em segundo plano, sem página nem endereço, e age quando algo acontece. Neste projeto: o Promotion
worker, o Product worker e o Tagging worker. Veja [Serviços e workers](/pt-BR/concepts/services-and-workers).
