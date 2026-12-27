# Rode com o Aspire

::: tip Em resumo
Escolha uma senha do admin e rode um comando. Ele inicia o MongoDB e o RabbitMQ em contêineres, cria os índices do banco
e inicia as duas APIs, os três workers e a aplicação web. Um painel mostra todas as peças, e é nele que você encontra o
link da loja.
:::

## O que o Aspire faz {#what-aspire-does}

A loja é feita de nove peças. Iniciar tudo à mão pede nove terminais, vários endereços e senhas para copiar de um para
outro, e a ordem certa. O [Aspire](https://aspire.dev/) faz isso por você.

Pense em quem abre a loja de manhã. Essa pessoa destranca o estoque antes de a equipe chegar e diz a cada um onde
encontrar os outros. Neste projeto, essa pessoa é o **AppHost**, um pequeno programa em C#,
[`ProductDetails.AppHost`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.AppHost/Program.cs),
que lista todas as peças e o que cada uma precisa. O Aspire chama cada peça de **recurso** (resource).

É assim que ele descreve a aplicação web:

```csharp
builder.AddViteApp("productdetails-web", "../productdetails-web")
    .WithReference(api)
    .WaitFor(api)
    .WithReference(promotionApi)
    .WaitFor(promotionApi)
    .WithEnvironment("VITE_API_URL", api.GetEndpoint("http"))
    .WithEnvironment("VITE_PROMOTION_API_URL", promotionApi.GetEndpoint("http"));
```

`WaitFor` segura a aplicação web até as duas APIs estarem rodando. `WithEnvironment` passa os endereços delas, e por isso
nenhum endereço precisa ser escrito nas configurações da própria aplicação web.

## Defina a senha do admin {#set-the-admin-password}

A área Admin precisa de uma senha, e o repositório não contém nenhuma. Escolha a sua e guarde no
[armazém de segredos](https://aspire.dev/reference/cli/commands/aspire-secret/) do Aspire, um arquivo na sua pasta de
usuário, fora do repositório. Na raiz do repositório:

```sh
aspire secret set Parameters:admin-password "<admin password>"
```

Faça isso antes de iniciar. Se já estiver tudo rodando, pare e inicie de novo, porque as duas APIs só leem a senha quando
iniciam.

::: details Se você já definiu a senha com `dotnet user-secrets`
Versões mais antigas do Aspire liam os user secrets do .NET. O Aspire 17 os copia para o seu próprio armazém na primeira vez
que roda o projeto e nunca mais olha para eles. Dali em diante, só `aspire secret` muda alguma coisa.
:::

Você pode pular este passo. A vitrine funciona, mas ninguém consegue fazer login e nada pode ser mudado. O script que
carrega os dados de exemplo também precisa da senha, então na primeira vez vale a pena definir uma.

## Inicie {#start-it}

Confira se o Docker está rodando. Depois, na raiz do repositório, use um destes comandos:

::: code-group
```sh [Sem o Aspire CLI]
dotnet run --project src/ProductDetails.AppHost
```
```sh [Aspire CLI]
aspire run
```
```sh [Aspire CLI, em segundo plano]
aspire start
```
:::

A primeira vez demora mais, porque o Docker baixa o MongoDB e o RabbitMQ, o .NET compila os projetos e o `npm` baixa os
pacotes da aplicação web.

Os dois primeiros comandos ficam em primeiro plano e mostram um link para o painel. O `aspire start` devolve o terminal
quando o AppHost está rodando, e `aspire ps` mostra o endereço do painel a qualquer momento. Num editor como o Visual
Studio, você pode definir `ProductDetails.AppHost` como projeto de inicialização e rodar.

## O que inicia, e em que ordem {#what-starts-and-in-what-order}

As setas vão do que precisa estar pronto para quem espera por ele.

```mermaid
flowchart TB
  M[("mongodb")]
  R[["rabbitmq"]]
  MIG["productdetails-<br/>dbmigration"]
  API["productdetails-api"]
  PAPI["productdetails-<br/>promotion-api"]
  WK["os três workers"]
  WEB["productdetails-web"]

  M --> MIG & API & PAPI & WK
  R --> API & PAPI & WK
  API --> WEB
  PAPI --> WEB
```

1. O Aspire inicia os contêineres `mongodb` e `rabbitmq` e espera os dois informarem que estão saudáveis.
2. Ele inicia o job de migração, as duas APIs e os três workers. O job só espera pelo MongoDB.
3. Quando as duas APIs estão rodando, ele inicia a aplicação web.

O `productdetails-dbmigration` cria as coleções e os índices e termina. No painel ele aparece como finalizado enquanto o
resto continua rodando. Isso é normal.

::: details Ninguém espera pelo job de migração
As APIs e os workers iniciam ao mesmo tempo que o job de migração, então na primeiríssima vez eles podem estar rodando
antes de os índices existirem. O MongoDB cria uma coleção que falta quando algo é escrito nela pela primeira vez, e por
isso eles funcionam mesmo assim. O índice que impede dois produtos de terem o mesmo código pode aparecer um instante
depois da API que insere produtos. [Migração do banco de dados](/pt-BR/services/db-migration) olha isso mais de perto.
:::

## O painel {#the-dashboard}

O painel (dashboard) é uma página web que o Aspire serve enquanto a loja roda. Abra pelo link que aparece no terminal. O
link contém um token de login, então você entra direto.

O endereço sem o token é `https://localhost:17141`. A primeira página lista cada recurso com o estado, um ponto colorido, e
os endereços:

| Recurso | O que é |
|---|---|
| `mongodb`, `rabbitmq` | Os dois contêineres |
| `productdetails-dbmigration` | O job de migração |
| `productdetails-api` | Product API, em `http://localhost:5076` |
| `productdetails-promotion-api` | Promotion API, em `http://localhost:5110` |
| `productdetails-promotion-worker` | Promotion worker |
| `productdetails-worker` | Product worker |
| `productdetails-tagging-worker` | Tagging worker |
| `productdetails-web` | A aplicação web |

Talvez você veja também um recurso auxiliar que instala os pacotes da aplicação web antes de ela iniciar.

## Abra a loja {#open-the-shop}

Clique no endereço de `productdetails-web` no painel. É o Aspire que escolhe a porta, então ela pode mudar de uma vez
para outra. Você vê o título **Music gear** e nada embaixo, porque a loja está vazia. Acrescente `/admin` ao endereço
para abrir a área Admin.

[Carregue os dados de exemplo](/pt-BR/run/seed-data) enche as prateleiras.

## Dados e senhas {#data-and-passwords}

Os dois contêineres guardam os dados em [volumes](https://docs.docker.com/engine/storage/volumes/) do Docker, um
armazenamento que dura mais que o contêiner. Seus produtos e promoções continuam lá na próxima vez que você iniciar.

| O quê | Usuário | De onde vem a senha |
|---|---|---|
| Área Admin | nenhum | Você define, como acima |
| MongoDB | `admin` | O Aspire cria na primeira vez |
| RabbitMQ | `guest` | Um valor fixo para desenvolvimento, no `appsettings.Development.json` do AppHost |

O AppHost também cria `admin-jwt-signing-key`, a chave que assina os passes que a Product API entrega no login. O Aspire
guarda os valores que cria no mesmo lugar da sua senha, e por isso eles não mudam de uma vez para outra.

Para ler o login de um contêiner, selecione `mongodb` ou `rabbitmq` na lista e veja as variáveis de
ambiente dele. As do RabbitMQ são `RABBITMQ_DEFAULT_USER` e `RABBITMQ_DEFAULT_PASS`.

::: warning A senha do RabbitMQ é pública
Ela está no repositório, então qualquer pessoa pode ler. Isso é aceitável para um broker que só roda na sua própria
máquina, com dados de brinquedo. Nunca use essa senha em outro lugar.
[Segurança num sistema de verdade](/pt-BR/beyond/security) diz onde um valor assim deve ficar.
:::

## Pare {#stop-it}

- Depois de `dotnet run` ou `aspire run`, aperte **Ctrl+C**.
- Depois de `aspire start`, rode `aspire stop`.

Os programas param, e os contêineres também. Os volumes, e os seus dados, ficam. Para recomeçar com tudo vazio, veja
[Apague os dados](/pt-BR/operations/reset).

<div class="deeper">

**Para ir mais fundo:** [AppHost e service defaults](/pt-BR/services/apphost) percorre o código do AppHost linha por
linha, e [Olhe por dentro](/pt-BR/run/look-inside) mostra o que o painel pode contar.

</div>

## Saiba mais {#learn-more}

- Aspire, [What is Aspire?](https://aspire.dev/get-started/what-is-aspire/) (em inglês)
- Aspire, [Explore the dashboard](https://aspire.dev/dashboard/explore/) (em inglês)
- Aspire, [Install the CLI](https://aspire.dev/get-started/install-cli/) (em inglês)
