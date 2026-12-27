# Stack de tecnologia

::: tip Em resumo
Todas as ferramentas e bibliotecas do projeto, com a versão, onde cada uma é usada e o trabalho que faz. As versões são as
dos arquivos de projeto. O fim da página diz como consultá-las e como passar para versões mais novas.
:::

Uma **biblioteca** é código que outra pessoa escreveu e que um projeto usa, do jeito que uma loja compra as prateleiras em
vez de construí-las. As linguagens, ferramentas e bibliotecas de um projeto formam a **stack de tecnologia** dele.

## De relance {#at-a-glance}

| Trabalho | Ferramenta | Versão |
|---|---|---|
| Linguagem e plataforma dos serviços | [C#](https://learn.microsoft.com/dotnet/csharp/) em [.NET](https://dotnet.microsoft.com/) | 11 |
| Iniciar tudo na sua máquina | [Aspire](https://aspire.dev/) | 17.0.0 |
| Banco de dados | [MongoDB](https://www.mongodb.com/docs/manual/introduction/) | 9.0 |
| Mensagens entre programas | [RabbitMQ](https://www.rabbitmq.com/) | 4.4 |
| Ler dados por HTTP | [HotChocolate](https://chillicream.com/docs/hotchocolate), um servidor GraphQL | 16.7.8 |
| Mudar dados por HTTP | [FastEndpoints](https://fast-endpoints.com/) | 9.0.0 |
| Aplicação web | [React](https://react.dev/) | 19.3.1 |
| Build da aplicação web | [Vite](https://vite.dev/) | 8.4.0 |

O MongoDB e o RabbitMQ rodam como contêineres, das imagens `mongo:9.0` e `rabbitmq:4.4-management`. O projeto não escolhe
essas versões. Elas vêm com o Aspire 17.0.0, então um Aspire mais novo pode trazer outras mais novas.

## Bibliotecas dos serviços {#libraries-of-the-services}

### Web e GraphQL {#web-and-graphql}

| Pacote | Versão | Usado em | Por quê |
|---|---|---|---|
| `FastEndpoints` | 9.0.0 | As duas APIs | Uma classe por endpoint REST, com validação |
| `FastEndpoints.Swagger` | 9.0.0 | As duas APIs | A página em `/swagger` |
| `HotChocolate.AspNetCore` | 16.7.8 | Product API | O servidor GraphQL e o editor dele |
| `HotChocolate.AspNetCore.Authorization` | 16.7.8 | Product API | Regras de login para o GraphQL. Registrado, mas nenhum campo o usa. |
| `HotChocolate.AspNetCore.CommandLine` | 16.7.8 | Product API | O comando que [salva o schema em um arquivo](/pt-BR/reference/graphql-schema#errors-and-limits) |
| `HotChocolate.Types.Analyzers` | 16.7.8 | Product API | Escreve código durante a compilação. Aqui é um método para registrar os tipos do GraphQL, que o projeto não chama. |
| `HotChocolate.Diagnostics` | 16.7.8 | ServiceDefaults | Traces das consultas GraphQL |
| `Microsoft.AspNetCore.Authentication.JwtBearer` | 11.0.0 | Infrastructure | Confere o token de admin |

Mais dois pacotes estão nos arquivos de projeto só por uma correção de segurança. Outros pacotes os trazem numa versão
com uma vulnerabilidade conhecida, e citar a versão corrigida a substitui:

| Pacote | Versão | Usado em | Vem com | Corrige |
|---|---|---|---|---|
| `YamlDotNet` | 18.1.2 | As duas APIs, AppHost | `FastEndpoints.Swagger` e Aspire | [CVE-2026-142212](https://github.com/advisories/GHSA-r5w3-c3gf-w53h) |
| `Microsoft.Bcl.Cryptography` | 10.0.16 | Infrastructure | `JwtBearer` e `MediatR` | [CVE-2026-128145](https://github.com/advisories/GHSA-jhxf-6qff-p2jg) |

Eles podem sair quando aqueles pacotes pedirem uma versão corrigida por conta própria.

O [SignalR](https://learn.microsoft.com/aspnet/core/signalr/introduction), que envia as atualizações ao vivo, faz parte do
ASP.NET Core e não precisa de pacote no servidor.

### Domínio, dados e mensagens {#domain-data-and-messages}

| Pacote | Versão | Usado em | Por quê |
|---|---|---|---|
| `MediatR` | 15.0.0 | Domain | Encontra o handler de um comando |
| `MongoDB.Entities` | 26.0.0 | Infrastructure, job de migração | Consultas, atualizações e migrações em C# |
| `Aspire.MongoDB.Driver` | 17.0.0 | Infrastructure | Traz o driver oficial do MongoDB e o tracing dele |
| `Aspire.RabbitMQ.Client` | 17.0.0 | Infrastructure | A conexão com o RabbitMQ, com novas tentativas, um health check e tracing |
| `Microsoft.Extensions.Hosting` | 11.0.0 | Workers, job de migração | Roda um programa sem servidor web |

### Observação e resiliência {#watching-and-resilience}

| Pacote | Versão | Por quê |
|---|---|---|
| `OpenTelemetry.Extensions.Hosting` | 1.21.0 | Coleta logs, métricas e traces |
| `OpenTelemetry.Exporter.OpenTelemetryProtocol` | 1.21.0 | Envia tudo ao painel do Aspire ou a outra ferramenta |
| `OpenTelemetry.Instrumentation.AspNetCore` | 1.21.0 | Mede as requisições que chegam |
| `OpenTelemetry.Instrumentation.Http` | 1.21.0 | Mede as chamadas a outros endereços |
| `OpenTelemetry.Instrumentation.Runtime` | 1.21.0 | Mede o próprio .NET, como o uso de memória |
| `Microsoft.Extensions.Http.Resilience` | 11.0.1 | Novas tentativas e tempos limite em chamadas HTTP |
| `Microsoft.Extensions.ServiceDiscovery` | 11.0.1 | Encontra outros serviços pelo nome |

Todos estão no ServiceDefaults. Os dois últimos servem a programas que se chamam por HTTP. Nenhum faz isso hoje, porque os
serviços conversam pelo RabbitMQ.

### AppHost {#apphost}

| Pacote | Versão | Por quê |
|---|---|---|
| `Aspire.Hosting.AppHost` | 17.0.0 | O próprio AppHost |
| `Aspire.Hosting.Dotnet` | 17.0.0 | Inicia projetos .NET |
| `Aspire.Hosting.JavaScript` | 17.0.0 | Inicia a aplicação web |
| `Aspire.Hosting.MongoDB` | 17.0.0 | Inicia o MongoDB |
| `Aspire.Hosting.RabbitMQ` | 17.0.0 | Inicia o RabbitMQ |
| `AspNetCore.HealthChecks.Rabbitmq` | 9.0.0 | Confere se o RabbitMQ responde |
| `Microsoft.Extensions.Configuration.UserSecrets` | 11.0.0 | Mantém senhas fora do repositório |

::: details Bibliotecas que vêm junto com outras
Um pacote pode trazer outros. Estes não estão nos arquivos de projeto, mas o código os usa ou este site os menciona:

| Pacote | Versão | Vem com |
|---|---|---|
| `RabbitMQ.Client` | 7.2.2 | `Aspire.RabbitMQ.Client` |
| `MongoDB.Driver` | 3.12.0 | `Aspire.MongoDB.Driver` e `MongoDB.Entities` |
| `MongoDB.Driver.Core.Extensions.DiagnosticSources` | 3.0.0 | `Aspire.MongoDB.Driver` |
| `FluentValidation` | 12.2.0 | `FastEndpoints` |
| `NSwag` | 14.7.1 | `FastEndpoints.Swagger` |
| `GreenDonut` | 16.7.8 | `HotChocolate.AspNetCore`, para os DataLoaders |
:::

## Bibliotecas da aplicação web {#libraries-of-the-web-app}

| Pacote | Versão | Por quê |
|---|---|---|
| `react`, `react-dom` | 19.3.1 | Monta a página a partir de componentes |
| `@apollo/client` | 4.3.8 | Envia consultas GraphQL e guarda as respostas |
| `graphql` | 17.1.0 | Lê o texto da consulta, para o Apollo Client |
| `rxjs` | 7.8.2 | O Apollo Client precisa dele |
| `@microsoft/signalr` | 11.0.0 | A conexão ao vivo com a Product API |

E as ferramentas usadas só no desenvolvimento e no build:

| Pacote | Versão | Por quê |
|---|---|---|
| `vite`, `@vitejs/plugin-react` | 8.4.0, 6.3.0 | Servidor de desenvolvimento e build |
| `tailwindcss`, `@tailwindcss/vite` | 4.3.5 | Estilos por nomes de classe na marcação |
| `eslint`, `@eslint/js` | 9.39.5 | Procura erros no código |
| `eslint-plugin-react` | 7.37.5 | Regras para o React |
| `eslint-plugin-react-hooks` | 7.1.1 | Regras para os hooks do React |
| `eslint-plugin-react-refresh` | 0.5.8 | Regras que mantêm a recarga ao vivo funcionando |
| `globals` | 17.15.0 | Os nomes que um navegador oferece, para o ESLint |
| `@types/react`, `@types/react-dom` | 19.3.3, 19.3.0 | Dicas de tipos no editor |

O `package.json` dá a versão mais baixa que ele aceita. O `package-lock.json` fixa as exatas. Você precisa do Node.js 22.12
ou mais recente para elas. [O que instalar](/pt-BR/run/prerequisites) traz os detalhes.

## Bibliotecas dos testes {#libraries-of-the-tests}

| Pacote | Versão | Por quê |
|---|---|---|
| `xunit`, `xunit.runner.visualstudio` | 2.9.3, 4.0.1 | Escreve e encontra os testes |
| `Microsoft.NET.Test.Sdk` | 18.12.0 | Permite que `dotnet test` os rode |
| `FluentAssertions` | 6.12.0 | Verificações que se leem como frases |
| `FluentAssertions.Analyzers` | 0.33.0 | Dicas para escrever essas verificações |
| `Microsoft.AspNetCore.TestHost` | 11.0.0 | Roda uma API na memória. Só nos testes das APIs. |
| `coverlet.collector` | 10.1.1 | Mede qual código os testes alcançam |

## Ferramentas da documentação {#tools-of-the-documentation}

| Pacote | Versão | Por quê |
|---|---|---|
| `vitepress` | 1.6.4 | Transforma as páginas Markdown neste site |
| `mermaid`, `vitepress-plugin-mermaid` | 11.17.2, 2.0.17 | Desenha os diagramas |
| `playwright` | 1.65.2 | Controla um navegador que imprime os livros |
| `pagedjs` | 0.4.3 | Divide o texto em páginas de livro |
| `pdf-lib` | 1.17.1 | Dá o acabamento nos arquivos PDF |
| `@fontsource-variable/...` | 5.3.1 | Três fontes: Source Sans, Source Serif e Source Code Pro |

## Consultar e atualizar versões {#look-up-and-update-versions}

Estes comandos listam o que é usado e o que tem uma versão mais nova:

```sh
dotnet list package
dotnet list package --outdated
npm outdated --prefix src/productdetails-web
```

Cada arquivo `.csproj` traz suas próprias versões, então um pacote usado em vários projetos precisa ser mudado em cada um
deles. Alguns pacotes andam juntos. Todos os pacotes `HotChocolate` precisam ter a mesma versão, e é prudente manter também
todos os pacotes `Aspire` em uma só.

::: warning Atenção: licenças podem mudar com uma versão
O MediatR a partir da versão 13 e o FluentAssertions a partir da versão 8 não são mais gratuitos para todo uso. Este projeto
usa o MediatR 15.0.0 e fica no FluentAssertions 6.12.0. Leia os termos antes de copiar essas escolhas:
[MediatR](https://mediatr.io/) e [FluentAssertions](https://github.com/fluentassertions/fluentassertions).
:::
