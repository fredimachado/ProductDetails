# Tech stack

::: tip In short
Every tool and library in the project, with its version, where it is used and the job it does. The versions are those in
the project files. The end of the page says how to look them up and how to move to newer ones.
:::

A **library** is code that somebody else wrote and that a project uses, the way a shop buys its shelves instead of
building them. Together, a project's languages, tools and libraries are its **tech stack**.

## At a glance

| Job | Tool | Version |
|---|---|---|
| Language and runtime of the services | [C#](https://learn.microsoft.com/dotnet/csharp/) on [.NET](https://dotnet.microsoft.com/) | 11 |
| Starting everything locally | [Aspire](https://aspire.dev/) | 17.0.0 |
| Database | [MongoDB](https://www.mongodb.com/docs/manual/introduction/) | 9.0 |
| Messages between programs | [RabbitMQ](https://www.rabbitmq.com/) | 4.4 |
| Reading data over HTTP | [HotChocolate](https://chillicream.com/docs/hotchocolate), a GraphQL server | 16.7.8 |
| Changing data over HTTP | [FastEndpoints](https://fast-endpoints.com/) | 9.0.0 |
| Web app | [React](https://react.dev/) | 19.3.1 |
| Building the web app | [Vite](https://vite.dev/) | 8.4.0 |

MongoDB and RabbitMQ run as containers, from the images `mongo:9.0` and `rabbitmq:4.4-management`. The project does not
choose those versions. They come with Aspire 17.0.0, so a newer Aspire can bring newer ones.

## Libraries of the services

### Web and GraphQL

| Package | Version | Used in | Why |
|---|---|---|---|
| `FastEndpoints` | 9.0.0 | Both APIs | One class per REST endpoint, with validation |
| `FastEndpoints.Swagger` | 9.0.0 | Both APIs | The page at `/swagger` |
| `HotChocolate.AspNetCore` | 16.7.8 | Product API | The GraphQL server and its editor |
| `HotChocolate.AspNetCore.Authorization` | 16.7.8 | Product API | Login rules for GraphQL. Registered, but no field uses it. |
| `HotChocolate.AspNetCore.CommandLine` | 16.7.8 | Product API | The command that [saves the schema to a file](/reference/graphql-schema#errors-and-limits) |
| `HotChocolate.Types.Analyzers` | 16.7.8 | Product API | Writes code while compiling. Here that is a method to register the GraphQL types, which nothing calls. |
| `HotChocolate.Diagnostics` | 16.7.8 | ServiceDefaults | Traces for GraphQL queries |
| `Microsoft.AspNetCore.Authentication.JwtBearer` | 11.0.0 | Infrastructure | Checks the admin token |

Two more packages are in the project files only for a security fix. Other packages bring them along in a version with a
known vulnerability, and naming the fixed version replaces it:

| Package | Version | Used in | Comes with | Fixes |
|---|---|---|---|---|
| `YamlDotNet` | 18.1.2 | Both APIs, AppHost | `FastEndpoints.Swagger` and Aspire | [CVE-2026-142212](https://github.com/advisories/GHSA-r5w3-c3gf-w53h) |
| `Microsoft.Bcl.Cryptography` | 10.0.16 | Infrastructure | `JwtBearer` and `MediatR` | [CVE-2026-128145](https://github.com/advisories/GHSA-jhxf-6qff-p2jg) |

They can go when those packages ask for a fixed version themselves.

[SignalR](https://learn.microsoft.com/aspnet/core/signalr/introduction), which sends the live updates, is part of
ASP.NET Core and needs no package on the server.

### Domain, data and messages

| Package | Version | Used in | Why |
|---|---|---|---|
| `MediatR` | 15.0.0 | Domain | Finds the handler for a command |
| `MongoDB.Entities` | 26.0.0 | Infrastructure, migration job | Queries, updates and migrations in C# |
| `Aspire.MongoDB.Driver` | 17.0.0 | Infrastructure | Brings MongoDB's official driver and its tracing |
| `Aspire.RabbitMQ.Client` | 17.0.0 | Infrastructure | The RabbitMQ connection, with retries, a health check and tracing |
| `Microsoft.Extensions.Hosting` | 11.0.0 | Workers, migration job | Runs a program without a web server |

### Watching and resilience

| Package | Version | Why |
|---|---|---|
| `OpenTelemetry.Extensions.Hosting` | 1.21.0 | Collects logs, metrics and traces |
| `OpenTelemetry.Exporter.OpenTelemetryProtocol` | 1.21.0 | Sends them to the Aspire dashboard or another tool |
| `OpenTelemetry.Instrumentation.AspNetCore` | 1.21.0 | Measures requests that arrive |
| `OpenTelemetry.Instrumentation.Http` | 1.21.0 | Measures calls to other addresses |
| `OpenTelemetry.Instrumentation.Runtime` | 1.21.0 | Measures .NET itself, such as memory |
| `Microsoft.Extensions.Http.Resilience` | 11.0.1 | Retries and timeouts for HTTP calls |
| `Microsoft.Extensions.ServiceDiscovery` | 11.0.1 | Finds other services by name |

All of them are in ServiceDefaults. The last two are prepared for programs that call each other over HTTP. None does so
today, because the services talk through RabbitMQ.

### AppHost

| Package | Version | Why |
|---|---|---|
| `Aspire.Hosting.AppHost` | 17.0.0 | The AppHost itself |
| `Aspire.Hosting.Dotnet` | 17.0.0 | Starts .NET projects |
| `Aspire.Hosting.JavaScript` | 17.0.0 | Starts the web app |
| `Aspire.Hosting.MongoDB` | 17.0.0 | Starts MongoDB |
| `Aspire.Hosting.RabbitMQ` | 17.0.0 | Starts RabbitMQ |
| `AspNetCore.HealthChecks.Rabbitmq` | 9.0.0 | Checks whether RabbitMQ answers |
| `Microsoft.Extensions.Configuration.UserSecrets` | 11.0.0 | Keeps passwords outside the repository |

::: details Libraries that come along with others
A package can bring packages of its own. These are not in the project files, but the code uses them or this site
mentions them:

| Package | Version | Comes with |
|---|---|---|
| `RabbitMQ.Client` | 7.2.2 | `Aspire.RabbitMQ.Client` |
| `MongoDB.Driver` | 3.12.0 | `Aspire.MongoDB.Driver` and `MongoDB.Entities` |
| `MongoDB.Driver.Core.Extensions.DiagnosticSources` | 3.0.0 | `Aspire.MongoDB.Driver` |
| `FluentValidation` | 12.2.0 | `FastEndpoints` |
| `NSwag` | 14.7.1 | `FastEndpoints.Swagger` |
| `GreenDonut` | 16.7.8 | `HotChocolate.AspNetCore`, for its DataLoaders |
:::

## Libraries of the web app

| Package | Version | Why |
|---|---|---|
| `react`, `react-dom` | 19.3.1 | Builds the page from components |
| `@apollo/client` | 4.3.8 | Sends GraphQL queries and keeps the answers |
| `graphql` | 17.1.0 | Reads the query text, for Apollo Client |
| `rxjs` | 7.8.2 | Needed by Apollo Client |
| `@microsoft/signalr` | 11.0.0 | The live connection to the Product API |

And the tools that are used only while developing and building:

| Package | Version | Why |
|---|---|---|
| `vite`, `@vitejs/plugin-react` | 8.4.0, 6.3.0 | Development server and build |
| `tailwindcss`, `@tailwindcss/vite` | 4.3.5 | Styles through class names in the markup |
| `eslint`, `@eslint/js` | 9.39.5 | Looks for mistakes in the code |
| `eslint-plugin-react` | 7.37.5 | Rules for React |
| `eslint-plugin-react-hooks` | 7.1.1 | Rules for React's hooks |
| `eslint-plugin-react-refresh` | 0.5.8 | Rules that keep live reloading working |
| `globals` | 17.15.0 | The names a browser provides, for ESLint |
| `@types/react`, `@types/react-dom` | 19.3.3, 19.3.0 | Type hints in the editor |

`package.json` gives the lowest version it accepts. `package-lock.json` fixes the exact ones. You need Node.js 22.12
or later for them. [What to install](/run/prerequisites) has the details.

## Libraries of the tests

| Package | Version | Why |
|---|---|---|
| `xunit`, `xunit.runner.visualstudio` | 2.9.3, 4.0.1 | Writes and finds the tests |
| `Microsoft.NET.Test.Sdk` | 18.12.0 | Lets `dotnet test` run them |
| `FluentAssertions` | 6.12.0 | Checks that read like sentences |
| `FluentAssertions.Analyzers` | 0.33.0 | Hints for writing those checks |
| `Microsoft.AspNetCore.TestHost` | 11.0.0 | Runs an API in memory. Only in the API tests. |
| `coverlet.collector` | 10.1.1 | Measures which code the tests reach |

## Tools of the documentation

| Package | Version | Why |
|---|---|---|
| `vitepress` | 1.6.4 | Turns the Markdown pages into this site |
| `mermaid`, `vitepress-plugin-mermaid` | 11.17.2, 2.0.17 | Draws the diagrams |
| `playwright` | 1.65.2 | Drives a browser that prints the books |
| `pagedjs` | 0.4.3 | Splits the text into book pages |
| `pdf-lib` | 1.17.1 | Finishes the PDF files |
| `@fontsource-variable/...` | 5.3.1 | Three fonts: Source Sans, Source Serif and Source Code Pro |

## Look up and update versions

These commands list what is used and what has a newer version:

```sh
dotnet list package
dotnet list package --outdated
npm outdated --prefix src/productdetails-web
```

Each `.csproj` file names its own versions, so a package used in several projects has to be changed in each of them.
Some packages belong together. All `HotChocolate` packages must have the same version, and it is wise to keep all
`Aspire` packages on one too.

::: warning Licenses can change with a version
MediatR from version 13 and FluentAssertions from version 8 are no longer free for every use. This project uses MediatR
15.0.0 and stays on FluentAssertions 6.12.0. Read the terms before you copy these choices:
[MediatR](https://mediatr.io/) and [FluentAssertions](https://github.com/fluentassertions/fluentassertions).
:::
