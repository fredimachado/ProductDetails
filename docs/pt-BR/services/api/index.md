# Product API

::: tip Em resumo
A Product API é o programa com que a aplicação web mais conversa. Ela responde perguntas sobre produtos, deixa um
admin alterá-los, confere a senha do admin e avisa as vitrines abertas quando algo mudou. Esta página mostra o que há
dentro dela, como ela inicia e por onde uma requisição passa ao entrar. As quatro páginas seguintes tratam de uma
parte cada.
:::

## Um balcão com quatro guichês {#one-counter-with-four-windows}

Imagine o balcão da loja de música. No primeiro guichê, qualquer pessoa pode perguntar o que está à venda e
quanto custa. O segundo é só para funcionários: ali eles cadastram um produto, corrigem um preço ou colam um adesivo
**Best Seller** em alguma coisa. No terceiro, os funcionários dizem a senha e recebem um crachá para o segundo. O
quarto é um sino. Quando ele toca, todo mundo na loja olha para as prateleiras de novo.

A Product API tem as mesmas quatro partes, todas no projeto
[`ProductDetails.Api`](https://github.com/fredimachado/ProductDetails/tree/main/src/ProductDetails.Api):

| Parte | Endereço | Quem pode usar | Página |
|---|---|---|---|
| Perguntas sobre produtos, em GraphQL | `/graphql` | Todo mundo | [O lado GraphQL](/pt-BR/services/api/graphql) |
| Mudanças em produtos e etiquetas, em REST | `/products/...` | Um admin com token | [Produtos e tags](/pt-BR/services/api/products-and-tags) |
| O login do admin | `POST /auth/login` | Todo mundo, 5 tentativas por minuto | [Login](/pt-BR/services/api/login) |
| O sinal ao vivo | `/hubs/products` | Todo mundo | [O hub de produtos](/pt-BR/services/api/live-updates) |

[GraphQL](/pt-BR/concepts/graphql) é uma linguagem em que a página diz quais campos quer.
[REST](/pt-BR/concepts/rest-apis) dá a cada ação o seu próprio endereço web. O projeto usa GraphQL para todas as
leituras e REST para todas as gravações.

As promoções não ficam aqui. Criar e parar uma promoção é trabalho da [Promotion API](/pt-BR/services/promotion-api), e
as duas APIs nunca chamam uma à outra.

## Com o que ela se conecta {#what-it-is-connected-to}

```mermaid
flowchart TB
  WEB["Aplicação web: vitrine e área Admin"] -- "GraphQL, REST, login" --> API[Product API]
  API -- "os produtos mudaram" --> WEB
  API -- "lê e grava produtos e etiquetas" --> DB[(MongoDB)]
  PW[Product worker] -- "ProductChangedMessage" --> MQ[["RabbitMQ: exchange product"]]
  TW[Tagging worker] -- "ProductChangedMessage" --> MQ
  MQ --> API
```

A API só escuta o RabbitMQ, o programa que leva mensagens entre os serviços. Ela mesma nunca envia uma mensagem. O que
ela ouve serve para uma única coisa: avisar as vitrines abertas.

## Como ela inicia {#how-it-starts}

O [`Program.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/Program.cs) é a
configuração inteira, em cerca de setenta linhas. A primeira metade diz quais partes o programa tem:

```csharp
builder.AddServiceDefaults();

builder.Services.AddProductDetailsGraphQL()
                .AddInfrastructure(builder.Configuration)
                .AddRepositories()
                .AddMediatR<AssignProductTagCommand>();

builder.Services.AddAdminAuth(builder.Configuration)
                .AddLoginRateLimit()
                .AddAllowAllCors();
// ...
builder.AddRabbitMQClient("rabbitmq");
builder.Services.AddRabbitMqConsumerService(builder.Configuration);
```

Cada linha acrescenta um bloco:

- `AddServiceDefaults` liga os logs, as métricas, os traces e os health checks, do mesmo jeito em todos os serviços.
  Veja [AppHost e service defaults](/pt-BR/services/apphost).
- `AddInfrastructure` e `AddRepositories` preparam o MongoDB e as classes que carregam e gravam dados. Veja
  [Guardar dados no MongoDB](/pt-BR/concepts/documents).
- `AddMediatR` registra os handlers de comandos. Esta API usa comandos só para as etiquetas. Veja
  [Comandos e handlers](/pt-BR/concepts/commands).
- `AddAdminAuth` lê a senha do admin e a chave que assina os tokens. A Promotion API chama o mesmo método, e por isso
  um token emitido aqui vale lá.
- `AddRabbitMqConsumerService` acrescenta a parte em segundo plano que recebe mensagens. Veja
  [O código de mensageria](/pt-BR/services/messaging-library).

Ao rodar, o programa primeiro se conecta ao RabbitMQ, depois confere se o MongoDB responde, depois cria a sua fila, e só
então abre o servidor web que aceita requisições. Assim, ninguém consegue pedir produtos antes de o banco de dados ter
respondido uma vez.

Ele se recusa a iniciar quando não tem algo de que precisa:

| O problema | O que acontece |
|---|---|
| `ADMIN_JWT_SIGNING_KEY` não está definida ou tem menos de 32 bytes | Uma `InvalidOperationException` que cita a variável, antes de qualquer outra coisa rodar |
| O RabbitMQ não responde | Até cinco novas tentativas, com uma pausa maior antes de cada uma, e então o início falha |
| O MongoDB não responde | O início falha depois de cerca de 30 segundos, a espera padrão do driver do MongoDB |
| Outra cópia da API já está com a fila | O início falha com `RESOURCE_LOCKED`, a resposta do RabbitMQ para uma fila que pertence a outro |

A falta da senha do admin não está nessa lista. Sem `ADMIN_PASSWORD`, a API inicia e ninguém consegue fazer login. É o
modo somente leitura descrito em [Login](/pt-BR/services/api/login).

::: details Mais fundo: por que a API para quando não consegue escutar
Sem a fila, a API ainda conseguiria responder a todas as requisições. Só faltaria uma coisa: as vitrines deixariam de
saber das mudanças feitas pelos workers. Uma falha assim pode passar dias sem ninguém notar. Por isso o código deixa o
erro passar, e o programa para com o motivo no log.

Você encontra isso quando uma segunda cópia da API inicia ao lado da primeira. A fila pertence à conexão da primeira
cópia, e o RabbitMQ se recusa a compartilhá-la.
:::

## Por onde uma requisição passa ao entrar {#what-a-request-passes-on-its-way-in}

A segunda metade do `Program.cs` enfileira os **middlewares**, pequenos passos por onde toda requisição passa em ordem
([Microsoft Learn](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/)):

```csharp
app.UseAllowAllCors();
// ...
app.UseSwaggerGen()
   .UseRateLimiter()
   .UseAuthentication()
   .UseAuthorization()
   .UseExceptionHandler(useGenericReason: app.Environment.IsProduction())
   .UseFastEndpoints();
```

1. **CORS.** A aplicação web e a API têm endereços diferentes, e o navegador só deixa uma página ler a resposta de outro
   endereço se aquele servidor concordar ([MDN](https://developer.mozilla.org/docs/Web/HTTP/Guides/CORS)). Esta API
   concorda com qualquer endereço. O CORS vem primeiro para que a página também consiga ler um erro, como o 429.
2. **Swagger.** Serve a lista de endpoints REST em `/swagger`, onde você pode testá-los.
3. **Limite de requisições.** Conta as tentativas de login. Nenhum outro endpoint tem limite.
4. **Autenticação.** Confere o token, se a requisição tiver um.
5. **Autorização.** Recusa uma requisição a um endpoint protegido sem um token de admin válido.
6. **Tratamento de exceções.** Transforma um erro do código em uma resposta em JSON.
7. **O endpoint** em si.

A ordem importa em dois lugares. Uma tentativa de login acima do limite é recusada antes de a API olhar a senha. E uma
requisição sem token nunca chega ao código que confere os campos, então recebe 401 mesmo que o corpo também esteja
errado.

### Como erros viram respostas {#how-errors-become-answers}

As regras da loja lançam exceções que herdam de `DomainException`, por exemplo `DuplicateProductException`. O tratamento
de exceções separa essas das outras:

| O que foi lançado | Status | `reason` na resposta |
|---|---|---|
| Uma `DomainException` | 400 | A mensagem, por exemplo "Product MG-001 already exists." |
| Qualquer outra coisa, em desenvolvimento | 500 | A mensagem da exceção |
| Qualquer outra coisa, em produção | 500 | "An unexpected error has occurred." |

```json
{
  "status": "Bad Request",
  "code": 400,
  "reason": "Product MG-001 already exists.",
  "note": "See application log for stack trace."
}
```

O tipo da resposta é `application/problem+json`, o tipo próprio para erros. [Endpoints REST](/pt-BR/concepts/rest-apis)
fala mais sobre ele.

Uma regra violada sempre recebe 400, inclusive para um produto que não existe, caso em que muitas APIs responderiam
404. O código é compartilhado com a Promotion API:
[`ExceptionHandlerExtensions.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/ExceptionHandlerExtensions.cs).
O GraphQL não passa por ele, porque informa os erros dentro da própria resposta.

## Os outros endereços {#the-other-addresses}

- `/graphql`, aberto em um navegador, mostra o Nitro, uma página para escrever consultas. Ele vem com o
  [HotChocolate](https://chillicream.com/docs/hotchocolate), a biblioteca de GraphQL.
- `/healthz` sempre responde "Ok". Isso prova só que o servidor web está rodando.
- `/health` e `/alive` existem só em desenvolvimento. O `/health` também confere a conexão com o RabbitMQ. Nenhum
  health check olha para o MongoDB.

::: details Mais fundo: imprimir o schema GraphQL pela linha de comando
A última linha do `Program.cs` é `app.RunWithGraphQLCommands(args)` em vez de `app.Run()`. Sem argumentos, ela faz a
mesma coisa. Com argumentos, oferece os comandos do HotChocolate, como `schema print`, que escreve o schema GraphQL no
console. O código de configuração acima dessa linha roda antes do mesmo jeito, então a chave de assinatura precisa
estar definida aqui também.
:::

## Só uma cópia {#one-copy-only}

Rode uma única Product API. A fila dela no RabbitMQ é **exclusiva**: só a conexão que a criou pode usá-la, e ela some
quando essa conexão fecha. Então uma segunda cópia para ao iniciar. O sinal também só chega aos navegadores conectados à
cópia que o envia. Um sistema de verdade precisa resolver as duas coisas antes de acrescentar uma segunda cópia, e
[Mais de uma instância](/pt-BR/beyond/scaling) mostra como.

<div class="deeper">

**Para ir mais fundo:** [O lado GraphQL](/pt-BR/services/api/graphql) começa pela parte que todo visitante usa.
[O que acontece quando uma parte falha](/pt-BR/operations/failures) diz o que os visitantes veem enquanto esta API está
parada.

</div>
