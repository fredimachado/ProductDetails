# Configuração

::: tip Em resumo
Com o Aspire você escolhe uma única configuração, a senha do admin. Todo o resto já tem um valor ou recebe um do AppHost.
Esta página lista todas as configurações, onde cada uma é lida e o que acontece sem ela. A última parte lista os valores
fixos no código.
:::

Uma **configuração** é um valor que um programa lê quando começa, para que o mesmo programa possa rodar em lugares
diferentes sem ser alterado. Pense em um vendedor que recebe um cartão no primeiro dia, com o endereço do estoque e a
chave dele. O trabalho é o mesmo em todas as filiais. Só o cartão muda.

## De onde vem uma configuração {#where-a-setting-comes-from}

Os programas .NET leem suas configurações de vários lugares. Quando dois lugares têm a mesma configuração, vale o que vem
depois nesta lista:

1. `appsettings.json`, ao lado do código do programa
2. `appsettings.Development.json`, só no ambiente Development
3. [User secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets), um arquivo na sua pasta de usuário, só no
   ambiente Development
4. Variáveis de ambiente
5. Argumentos na linha de comando

As configurações podem ser aninhadas. `RabbitMq:ExchangeName` é o campo `ExchangeName` dentro de `RabbitMq`. Em uma
variável de ambiente, dois sublinhados substituem os dois-pontos: `RabbitMq__ExchangeName`. O .NET não diferencia
maiúsculas de minúsculas nesses nomes.

O AppHost entrega os valores dele como variáveis de ambiente, então eles vencem os arquivos.

## Parâmetros do AppHost {#apphost-parameters}

Um **parâmetro** é um valor que o AppHost precisa receber de fora. Os quatro são secretos, então o painel os esconde.

| Parâmetro | De onde vem o valor | Usado para |
|---|---|---|
| `admin-password` | De você. Opcional. | O login da Admin area |
| `admin-jwt-signing-key` | Criado na primeira execução, guardado no armazém de segredos do Aspire | Assinar e conferir tokens |
| `mongodb-password` | Criado na primeira execução, guardado no armazém de segredos do Aspire | O usuário `admin` do MongoDB |
| `rabbitmq-password` | `appsettings.Development.json` do AppHost | O usuário `guest` do RabbitMQ |

Defina a senha do admin uma vez e reinicie o AppHost:

```sh
aspire secret set Parameters:admin-password "<admin password>"
```

Isto mostra tudo o que está no [armazém de segredos](https://aspire.dev/reference/cli/commands/aspire-secret/), com as
senhas em texto aberto:

```sh
aspire secret list
```

::: warning Atenção: senhas e volumes andam juntos
O MongoDB grava a senha dele no volume de dados na primeira vez que inicia. Se você apagar os segredos e mantiver o
volume, o Aspire cria uma senha nova que os dados antigos não aceitam. [Apague os dados](/pt-BR/operations/reset) explica
como recomeçar.
:::

A senha do RabbitMQ está no repositório, onde qualquer pessoa pode ler. Isso é aceitável para um contêiner que só a sua
máquina alcança, e em nenhum outro lugar. Veja [Segurança num sistema de verdade](/pt-BR/beyond/security).

## Variáveis de ambiente {#environment-variables}

| Variável | Lida por | Sem ela |
|---|---|---|
| `ADMIN_PASSWORD` | As duas APIs | Somente leitura: o login responde 503, e nenhum token é aceito |
| `ADMIN_JWT_SIGNING_KEY` | As duas APIs | A API para ao iniciar |
| `ConnectionStrings__mongodb` | Todos os programas .NET | O valor em `appsettings.json`, se houver |
| `ConnectionStrings__rabbitmq` | Product API e os três workers | O valor em `appsettings.json`, se houver |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | Todos os programas .NET | Logs, métricas e traces não são enviados a lugar nenhum |
| `ASPNETCORE_ENVIRONMENT` | As duas APIs | Production |
| `DOTNET_ENVIRONMENT` | Os workers e o job de migração | Production |

- **A chave de assinatura** precisa ter pelo menos 32 bytes, ou seja, 32 letras sem acento ou dígitos. Senão o programa
  para com "ADMIN_JWT_SIGNING_KEY must be set to at least 32 UTF-8 bytes." As duas APIs precisam da mesma chave, porque uma
  confere tokens que a outra criou.
- **A Promotion API** também precisa de `ADMIN_PASSWORD`, embora ninguém faça login nela. Ela a usa só para saber se o
  acesso de admin está ligado.
- **O ambiente** é Development quando você inicia um projeto com `dotnet run` ou pelo Aspire, porque todo
  `launchSettings.json` diz isso. Em Development, as APIs também oferecem `/health` e `/alive`. Em Production, o texto de
  erros inesperados fica escondido.

Fonte: [`AdminAuthSettings.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Auth/AdminAuthSettings.cs)

## Arquivos de configuração {#settings-files}

Além das configurações abaixo, os arquivos das duas APIs têm `AllowedHosts`. É a lista do ASP.NET Core com os nomes de
host, como `localhost`, a que uma requisição pode ser dirigida. O valor `*` aceita qualquer nome.

### Connection strings {#connection-strings}

Uma **connection string** é um endereço com nome de usuário e senha em uma linha de texto só.

| Programa | `MongoDb` em `appsettings.json` | `RabbitMq` em `appsettings.json` |
|---|---|---|
| Product API | `mongodb://localhost:27017` | Falta |
| Promotion API | Falta | Não precisa |
| Promotion worker | Falta | Falta |
| Product worker | `mongodb://localhost:27017` | Porta 5672 em `localhost`, um usuário de exemplo |
| Tagging worker | `mongodb://localhost:27017` | Porta 5672 em `localhost`, um usuário de exemplo |
| Job de migração | `mongodb://localhost:27017` | Não precisa |

O Aspire fornece as duas strings, então estas só importam se você iniciar um programa sozinho. Os arquivos não são um
conjunto completo para isso: onde a tabela diz "Falta", você precisa passar o valor como variável de ambiente. Os endereços
nos arquivos também não são os dos contêineres do Aspire, que usam [outras portas](/pt-BR/reference/ports).

Um programa sem connection string do MongoDB para ao iniciar. Um worker sem a do RabbitMQ também, com "Invalid RabbitMq
configuration." A Product API não confere essa. Sem ela, a API procura o RabbitMQ em `localhost`, na porta 5672, que é o
padrão da biblioteca do RabbitMQ.

### RabbitMQ {#rabbitmq}

| Configuração | O que faz | Padrão |
|---|---|---|
| `RabbitMq:ExchangeName` | A exchange em que o programa publica | O nome do próprio programa |
| `RabbitMq:QueuePrefix` | A primeira parte dos nomes das filas dele | Vazio |
| `RabbitMq:InitializeExchange` | Se essa exchange deve ser criada ao iniciar | `false` |

| Programa | `ExchangeName` | `QueuePrefix` | `InitializeExchange` |
|---|---|---|---|
| Product API | | `productdetails-api` | |
| Promotion worker | `promotion` | | `true` |
| Product worker | `product` | `productdetails-worker` | `true` |
| Tagging worker | `product` | `tagging-worker` | `true` |

A exchange que um programa escuta não é uma configuração. Ela está escrita em cada classe de mensagem.
[Mensagens](/pt-BR/reference/messages) traz os nomes completos. Se você mudar `ExchangeName` em um worker, ele publica onde
ninguém escuta, e nada informa um erro.

A biblioteca de RabbitMQ do próprio Aspire lê uma seção chamada `Aspire:RabbitMQ:Client`. O projeto não a usa, então valem
os padrões dela. `MaxConnectRetryCount`, por exemplo, é 5: quantas vezes um programa tenta de novo quando o RabbitMQ não
responde ao iniciar.

### Promotion worker {#promotion-worker}

| Configuração | `appsettings.json` | `appsettings.Development.json` | Padrão |
|---|---|---|---|
| `FetchFrequencyInSeconds` | 5 | 10 | 10 |

É a pausa entre duas olhadas nas promoções. Com o Aspire o ambiente é Development, então são 10 segundos.

### Logs {#logging}

Todos os programas registram logs a partir do nível `Information`. As exceções:

| Programa | Categoria | Nível |
|---|---|---|
| As duas APIs, AppHost | `Microsoft.AspNetCore` | `Warning` |
| Promotion API | `Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware` | `None` |
| Job de migração | `Microsoft.Hosting.Lifetime` | `Warning` |
| AppHost | `Aspire.Hosting.Dcp` | `Warning` |

A segunda linha silencia o aviso de erro do próprio ASP.NET Core, porque o tratador de erros do projeto já registra cada
um. A Product API não tem essa linha, então lá um erro pode aparecer duas vezes.

## A aplicação web {#the-web-app}

| Variável | O que é | Padrão |
|---|---|---|
| `VITE_API_URL` | Endereço da Product API | `http://localhost:5076` |
| `VITE_PROMOTION_API_URL` | Endereço da Promotion API | `http://localhost:5110` |
| `PORT` | Porta do servidor de desenvolvimento | `3000` |

O [Vite](https://vite.dev/guide/env-and-mode), a ferramenta que compila a aplicação web, escreve os dois endereços nos
arquivos JavaScript. Mudá-los depois no ambiente de um build pronto não tem efeito, então compile de novo. Eles também
ficam visíveis para todo visitante. Nunca ponha um segredo em uma variável que começa com `VITE_`.

Fonte: [`config.js`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/config.js)
e [`vite.config.js`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/vite.config.js)

## O script de dados de exemplo {#the-seed-script}

| Parâmetro | O que é | Padrão |
|---|---|---|
| `-AdminPassword` | A senha do admin | A variável de ambiente `ADMIN_PASSWORD` |
| `-ApiUrl` | Endereço da Product API | `http://localhost:5076` |
| `-PromotionApiUrl` | Endereço da Promotion API | `http://localhost:5110` |
| `-TimeoutSeconds` | Quanto tempo ele espera as promoções serem aplicadas | 90 |

[Carregue os dados de exemplo](/pt-BR/run/seed-data) mostra o script em uso.

## Valores fixos no código {#values-fixed-in-the-code}

Estes exigem uma mudança no código:

| Valor | Onde | Definido como |
|---|---|---|
| Nome do banco | `MongoDbInitializer.cs` e o `Program.cs` do job de migração | `ProductDetails` |
| Validade de um token | `AdminAuthSettings.cs` | 1 hora |
| Tentativas de login | Product API, `Auth/Login` | 5 por minuto e endereço |
| Mensagens tratadas ao mesmo tempo | `RabbitMqConsumerService.cs` | 1 por tipo de mensagem e programa |
| O que conta como flash deal | `AddPromotionTagsCommand.cs` | Menos de 2 dias restantes |
| Pausa antes de a vitrine se atualizar | `useProductsChanged.js` | 300 milissegundos |
| Quem pode chamar as APIs de um navegador | `CorsExtensions.cs` | Qualquer site |
