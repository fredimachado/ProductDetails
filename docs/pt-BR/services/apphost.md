# AppHost e service defaults

::: tip Em resumo
Dois projetos da solução não têm nada a ver com vender cordas de guitarra. O AppHost é um pequeno programa que inicia
todo o resto, em ordem, e entrega a cada programa seus endereços e senhas. O ServiceDefaults é uma biblioteca
compartilhada que dá a todos os programas .NET os mesmos logs, traces e health checks. Esta página percorre os dois.
:::

## Abrir a loja de manhã {#opening-the-shop-in-the-morning}

Alguém abre a loja de música todos os dias. Destranca primeiro o depósito, porque ninguém trabalha sem ele. Depois deixa
a equipe entrar e dá a cada pessoa a chave de que ela precisa, e só essa. A porta da frente abre por último.

O **AppHost** é essa pessoa. Ele é um programa C# comum que usa o [Aspire](https://aspire.dev/), e o
[`Program.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.AppHost/Program.cs) dele se lê
como uma lista de quem trabalha aqui. O Aspire chama cada item de **recurso**. [Rode com o Aspire](/pt-BR/run/aspire)
mostra como iniciar tudo. Esta página é sobre o que a lista diz.

## Os dois armazenamentos vêm primeiro {#the-two-stores-come-first}

```csharp
var mongoDb = builder.AddMongoDB("mongodb", port: 57017)
    .WithDataVolume();

var rabbitMq = builder.AddRabbitMQ("rabbitmq", port: 55672)
    .WithDataVolume()
    .WithManagementPlugin(port: 45672);
```

Cada linha inicia um [contêiner](https://docs.docker.com/get-started/docker-concepts/the-basics/what-is-a-container/), um
programa empacotado que o Docker roda isolado. O Aspire 17.0.0 escolhe as imagens `mongo:9.0` e
`rabbitmq:4.4-management`.

- **As portas são fixas**, e incomuns para não atrapalhar: `57017` em vez da `27017` do próprio MongoDB, e `55672` em vez
  da `5672` do RabbitMQ. Um banco que já roda na sua máquina não é afetado.
- **`WithDataVolume`** guarda os dados em um [volume](https://docs.docker.com/engine/storage/volumes/) do Docker, que
  continua existindo depois do contêiner. Amanhã seus produtos ainda estão lá.
- **`WithManagementPlugin`** acrescenta a página web do RabbitMQ, onde você pode ver exchanges e filas.

## Senhas e chaves {#passwords-and-keys}

Um **parâmetro** é um valor que o AppHost precisa receber de fora. Há dois no código:

```csharp
// Optional: unset => both APIs start read-only (login 503, admin tokens rejected). Set it locally with
// aspire secret set Parameters:admin-password <pw>
var adminPassword = builder.AddParameter("admin-password", secret: true)
    .AsOptional();

// Generated on the first run and kept in Aspire's secret store for this AppHost, so tokens survive restarts.
var adminJwtSigningKey = builder.AddParameter("admin-jwt-signing-key",
    new GenerateParameterDefault { MinLength = 32, Special = false }, secret: true, persist: true);
```

- **`admin-password`** é você quem escolhe. `AsOptional` significa que o AppHost não para para perguntar. Sem ele, as
  duas APIs iniciam em modo somente leitura: o login responde 503 e nenhum token de admin é aceito.
- **`admin-jwt-signing-key`** é o segredo que assina os tokens de login. Ninguém precisa conhecê-lo, então o Aspire
  inventa um. `persist: true` o salva, e um token emitido antes de um reinício continua valendo depois. Veja
  [Login e tokens](/pt-BR/concepts/authentication).

Os valores salvos vão para o [armazém de segredos do Aspire](https://aspire.dev/reference/cli/commands/aspire-secret/),
um arquivo na sua pasta de usuário, fora do repositório. Para pôr a senha lá, rode isto na raiz do repositório e depois
pare e inicie o AppHost:

```sh
aspire secret set Parameters:admin-password "<admin password>"
```

Se você já usou o `dotnet user-secrets`, o armazém do próprio .NET, neste projeto: o Aspire copia esses valores uma vez,
no primeiro início, e dali em diante usa só o seu próprio arquivo. Depois disso, `dotnet user-secrets` não tem efeito
aqui.

`secret: true` esconde o valor no painel.

::: details As senhas do MongoDB e do RabbitMQ
O Aspire acrescenta um parâmetro para cada um: `mongodb-password` e `rabbitmq-password`. Um volume se lembra da senha do
primeiro início, então o valor precisa ser o mesmo de uma execução para outra.

- Para o MongoDB, o Aspire gera uma e a salva no seu armazém de segredos.
- Para o RabbitMQ, o repositório define `Parameters:rabbitmq-password` no
  [`appsettings.Development.json`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.AppHost/appsettings.Development.json)
  do AppHost. Ela protege só um contêiner na sua própria máquina. Mesmo assim, senha em repositório é um hábito a evitar,
  e o Aspire também geraria esta se a linha fosse removida. Quem já tem o volume precisaria então apagá-lo.
:::

## Os programas {#the-programs}

Cada programa .NET é um item da lista. Este é a Product API:

```csharp
var api = builder.AddDotnetProject("productdetails-api", "../ProductDetails.Api/ProductDetails.Api.csproj")
    .WithExternalHttpEndpoints()
    .WithReferenceWait(mongoDb)
    .WaitForCompletion(dbMigration)
    .WithReferenceWait(rabbitMq)
    .WithEnvironment("ADMIN_PASSWORD", adminPassword)
    .WithEnvironment("ADMIN_JWT_SIGNING_KEY", adminJwtSigningKey);
```

`WithReferenceWait` não faz parte do Aspire. É um método de extensão curto deste projeto, porque as duas chamadas dentro
dele sempre andam juntas:

```csharp
return builder.WithReference(source, connectionName, optional)
              .WaitFor(source);
```

Fonte: [`ResourceBuilderExtensions.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.AppHost/Hosting/ResourceBuilderExtensions.cs)

- **`WithReference`** dá o endereço ao programa. Ele define uma
  [variável de ambiente](https://pt.wikipedia.org/wiki/Vari%C3%A1vel_de_ambiente) chamada `ConnectionStrings__mongodb`,
  com a porta, o usuário e a senha dentro. O .NET lê dois underscores como dois-pontos e ignora maiúsculas e minúsculas,
  então o código a encontra como `ConnectionStrings:MongoDb`. Ela vence o valor que está no `appsettings.json` do
  próprio programa.
- **`WaitFor`** segura o programa até o armazenamento estar pronto. Os recursos do MongoDB e do RabbitMQ já vêm com
  health checks, então "pronto" significa que o servidor respondeu, e não só que o contêiner iniciou.
- **`WaitForCompletion`** faz parte do Aspire. Ele segura o programa até o
  [job de migração](/pt-BR/services/db-migration) terminar sem erro, para que ninguém use o banco antes de os índices
  existirem.

`WithExternalHttpEndpoints` marca as duas APIs como acessíveis de fora. Só faz diferença quando o AppHost é usado para
publicar o projeto, o que este repositório não faz.

### Quem recebe o quê {#who-gets-what}

| Recurso | Espera por | Também recebe |
|---|---|---|
| `productdetails-dbmigration` | MongoDB | |
| `productdetails-api` | MongoDB, o job de migração, RabbitMQ | Senha de admin, chave de assinatura |
| `productdetails-promotion-api` | MongoDB, o job de migração, RabbitMQ | Senha de admin, chave de assinatura |
| `productdetails-promotion-worker` | MongoDB, o job de migração, RabbitMQ | |
| `productdetails-worker` | MongoDB, o job de migração, RabbitMQ | |
| `productdetails-tagging-worker` | MongoDB, o job de migração, RabbitMQ | |
| `productdetails-web` | As duas APIs | Os endereços das duas APIs |

```mermaid
flowchart TB
  M[("mongodb")] --> J["Job de migração"]
  J --> A["Product API, Promotion API"]
  R[("rabbitmq")] --> A
  J --> W["Workers Promotion, Product e Tagging"]
  R --> W
  A --> V["Aplicação web"]
```

Duas coisas neste desenho passam despercebidas com facilidade.

**Quase tudo espera pelo job de migração.** Se ele falha, nem as APIs nem os workers iniciam. Isso é de propósito. Um
programa que encontra o banco preparado pela metade falharia mais tarde, e de um jeito menos claro.

**A Promotion API espera pelo RabbitMQ e nunca o usa.** Ela só grava no MongoDB, e quem anuncia é o Promotion worker. A
referência não faz mal, mas, se o RabbitMQ não sobe, a Promotion API também não inicia.

::: details O que essa espera não cobre
`WaitFor` trata do início. Se o MongoDB para depois, o Aspire não para os programas que o usam.

A aplicação web espera pelas duas APIs, mas o AppHost não dá a elas nenhum health check próprio, então para elas "pronto"
significa que o processo está rodando. Uma página aberta no primeiríssimo segundo pode encontrar uma API que ainda não
está escutando.
:::

## A aplicação web {#the-web-app}

```csharp
builder.AddViteApp("productdetails-web", "../productdetails-web")
    .WithReference(api)
    .WaitFor(api)
    .WithReference(promotionApi)
    .WaitFor(promotionApi)
    .WithEnvironment("VITE_API_URL", api.GetEndpoint("http"))
    .WithEnvironment("VITE_PROMOTION_API_URL", promotionApi.GetEndpoint("http"));
```

`AddViteApp` roda `npm install` e depois `npm run dev`. Ele escolhe uma porta livre a cada início e a passa na variável
`PORT`, então o endereço da vitrine muda. Pegue o atual no painel.

As duas variáveis `VITE_` existem porque a aplicação web roda em um navegador, que não consegue ler variáveis de ambiente.
O [Vite](https://vite.dev/guide/env-and-mode), a ferramenta que a serve, copia para dentro do JavaScript as variáveis cujo
nome começa com `VITE_`. Veja [Aplicação web](/pt-BR/services/web/).

## Service defaults {#service-defaults}

Todo programa .NET chama `builder.AddServiceDefaults()` nas primeiras linhas. O método está no
[`Extensions.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.ServiceDefaults/Extensions.cs)
de `ProductDetails.ServiceDefaults`. Ele começou como um template do Aspire e tem dois acréscimos deste projeto. Sem ele,
a mesma preparação seria copiada em seis programas e aos poucos cada cópia ficaria diferente.

| O que acrescenta | Em detalhe |
|---|---|
| Logs | Enviados pelo [OpenTelemetry](https://opentelemetry.io/docs/what-is-opentelemetry/), um formato comum para logs, métricas e traces, com o texto pronto e os escopos |
| Métricas | Requisições web, chamadas HTTP de saída e o runtime do .NET |
| Traces | Requisições web, chamadas HTTP de saída, GraphQL e as mensagens que um programa consome |
| Health check | Um chamado `self`, que sempre diz que está saudável, com a tag `live` |
| Clientes HTTP | Novas tentativas, timeouts e service discovery para todo `HttpClient` |

A linha do GraphQL e a fonte `ProductDetails.Messaging.Consumer` são os dois acréscimos. As chamadas ao banco também são
rastreadas, mas essa linha fica em `ProductDetails.Infrastructure`, junto do código do MongoDB.

Tudo isso só é enviado a algum lugar se a variável `OTEL_EXPORTER_OTLP_ENDPOINT` estiver definida. O Aspire a define com o
endereço do painel. Inicie um programa à mão e ele roda sem enviar nada.

A última linha não faz nada hoje, porque nenhum serviço deste projeto chama outro por HTTP.

### Endpoints de saúde {#health-endpoints}

`app.MapDefaultEndpoints()` acrescenta dois endereços a um programa web, e só no ambiente Development:

- `/health` responde 200 quando todos os health checks passam. Na Product API isso inclui a conexão com o RabbitMQ, que o
  pacote do Aspire para RabbitMQ registra. Na Promotion API é só o `self`.
- `/alive` roda só os checks com a tag `live`, então diz se o processo ao menos responde.

O MongoDB não está em nenhum dos dois. Uma API que perdeu o banco continua dizendo que está saudável. As duas APIs também
têm `/healthz`, um endereço simples que sempre responde `Ok` e existe em todos os ambientes.
[O que vigiar em produção](/pt-BR/beyond/monitoring) trata de verificações melhores.

<div class="deeper">

**Para ir mais fundo:** [Observabilidade](/pt-BR/concepts/observability) mostra o que esses logs e traces contam, e
[Faça o deploy](/pt-BR/beyond/deploying) trata do que o AppHost consegue ou não fazer fora da sua máquina.

</div>

## Mudar a lista {#changing-the-list}

Para acrescentar um programa, crie um item com o caminho do projeto, dê a ele as referências de que precisa e chame
`AddServiceDefaults` no `Program.cs` dele. Se ele usa o RabbitMQ, dê a ele um prefixo de fila só seu.
[Configuração](/pt-BR/reference/configuration) lista todas as configurações, e
[Portas e URLs](/pt-BR/reference/ports), todos os endereços.
