# O que instalar

::: tip Em resumo
Você precisa do .NET 11 SDK, do Docker, do Node.js e do Git. O PowerShell 7 roda o script que carrega os dados de
exemplo, e o Aspire CLI guarda a senha do admin. Esta página diz para que serve cada um, como instalar e
como conferir se funciona. Você não instala o MongoDB nem o RabbitMQ: o Docker roda os dois para você.
:::

## As ferramentas num relance {#the-tools-at-a-glance}

| Ferramenta | Versão | Para que o projeto a usa |
|---|---|---|
| [.NET SDK](#net-sdk) | 11 | Compila e roda as duas APIs, os três workers, o job de migração e o programa do Aspire |
| [Docker](#docker) | Docker Desktop ou outro motor Docker | Roda o MongoDB e o RabbitMQ em contêineres |
| [Node.js](#node-js) | 22.12 ou mais nova | Instala os pacotes da aplicação web e roda o servidor de desenvolvimento dela |
| [PowerShell](#powershell) | 7.3 ou mais nova | Roda o script que carrega os dados de exemplo |
| [Git](#git) | Qualquer versão recente | Baixa o código |
| [Aspire CLI](#aspire-cli) | 17 | Guarda a senha do admin, inicia e para tudo |

Um editor também é opcional. O Visual Studio, o Visual Studio Code e o JetBrains Rider abrem o arquivo de solução
`ProductDetails.slnx`.

## .NET SDK {#net-sdk}

O [.NET SDK](https://learn.microsoft.com/pt-br/dotnet/core/sdk) é o conjunto de ferramentas que compila e roda código C#.
Todos os projetos do repositório são feitos para o .NET 11.

Instale pela [página de download do .NET 11](https://dotnet.microsoft.com/download/dotnet/11.0). Depois confira:

```sh
dotnet --list-sdks
```

Deve aparecer uma linha que começa com `11.0.`.

## Docker {#docker}

Um [contêiner](https://docs.docker.com/get-started/docker-overview/) é um programa empacotado que roda separado do resto
da sua máquina, com tudo de que precisa dentro dele. O [Docker](https://www.docker.com/) roda contêineres. O Aspire pede
dois a ele: o MongoDB, o banco de dados, e o RabbitMQ, o message broker.

No Windows e no macOS, instale o [Docker Desktop](https://docs.docker.com/desktop/). No Linux, você pode instalar o
[Docker Engine](https://docs.docker.com/engine/install/). Depois confira se está instalado e rodando:

```sh
docker info
```

O comando mostra detalhes do motor. Se mostrar um erro, inicie o Docker Desktop ou o serviço do Docker e tente de novo.

## Node.js {#node-js}

O [Node.js](https://nodejs.org/) roda JavaScript fora do navegador. A vitrine e a área Admin são uma única aplicação em
[React](https://pt-br.react.dev/), e o [Vite](https://vite.dev/), a ferramenta que a serve durante o desenvolvimento,
roda no Node.js. Ele vem com o [npm](https://docs.npmjs.com/about-npm), que baixa os pacotes da aplicação. O Aspire roda
o `npm` para você.

Instale a versão LTS (suporte de longo prazo) pela [página de download](https://nodejs.org/en/download). Depois confira:

```sh
node --version
```

Você precisa da versão 22.12 ou mais nova, porque a versão do Vite na aplicação web pede isso.

## PowerShell {#powershell}

O [PowerShell](https://learn.microsoft.com/pt-br/powershell/scripting/overview) é uma linha de comando e uma linguagem de
scripts que roda no Windows, no macOS e no Linux. O projeto tem um script,
[`Seed-MusicGear.ps1`](https://github.com/fredimachado/ProductDetails/blob/main/scripts/Seed-MusicGear.ps1), que enche a
loja vazia com produtos e ofertas.

[Instale o PowerShell 7](https://learn.microsoft.com/pt-br/powershell/scripting/install/installing-powershell) e confira:

```sh
pwsh --version
```

::: warning O Windows PowerShell 5.1 não basta
O Windows vem com um programa mais antigo chamado Windows PowerShell, versão 5.1, que você abre com `powershell`. O
script manda ao Docker um comando com aspas duplas. As versões anteriores à 7.3 descartam essas aspas quando iniciam
outro programa, e o comando chega quebrado. Abra o PowerShell 7 com `pwsh`.
:::

## Git {#git}

O [Git](https://git-scm.com/) guarda o histórico do código e o baixa do GitHub. Instale pela
[página de download do Git](https://git-scm.com/downloads) e baixe o projeto:

```sh
git clone https://github.com/fredimachado/ProductDetails.git
cd ProductDetails
```

Rode todos os comandos das próximas páginas nesta pasta `ProductDetails`, a raiz do repositório.

## Aspire CLI {#aspire-cli}

O [Aspire](https://aspire.dev/) é um conjunto de ferramentas para rodar na sua própria máquina um sistema feito de muitos
programas. A parte que faz o trabalho vem com os pacotes do projeto, então `dotnet run` basta para iniciar a loja. O
Aspire CLI é uma ferramenta de linha de comando separada. Você precisa dele para definir a senha do admin, e ele tem
comandos curtos para iniciar a loja em segundo plano, pará-la, e parar ou iniciar um programa só.

Instale com o script oficial:

::: code-group
```powershell [PowerShell]
irm https://aspire.dev/install.ps1 | iex
```
```sh [Bash]
curl -sSL https://aspire.dev/install.sh | bash
```
:::

Depois abra um terminal novo e confira:

```sh
aspire --version
```

## Confie no certificado de desenvolvimento {#trust-the-development-certificate}

Seu navegador e os serviços usam conexões criptografadas também na sua própria máquina, e elas precisam de um
[certificado](https://developer.mozilla.org/docs/Glossary/Digital_certificate), um arquivo que prova quem é um servidor.
O .NET SDK cria um para desenvolvimento. Diga à sua máquina para confiar nele, uma vez:

```sh
dotnet dev-certs https --trust
```

Duas coisas dependem dele. O painel do Aspire abre num endereço `https`. E, quando esse certificado existe, o Aspire 17
inicia o MongoDB de forma que ele só aceita conexões criptografadas, que é também como o script de dados de exemplo se
conecta.

<div class="deeper">

**Para ir mais fundo:** o guia do Aspire sobre
[configuração de certificados](https://aspire.dev/app-host/certificate-configuration/) (em inglês) explica quais
programas usam o certificado e como renová-lo.

</div>

## Portas que precisam estar livres {#ports-that-must-be-free}

Uma [porta](https://developer.mozilla.org/docs/Glossary/Port) é uma entrada numerada da sua máquina, e só um programa
pode escutar em cada uma. Feche o que estiver usando uma destas:

| Porta | Usada por |
|---|---|
| 5076 | Product API |
| 5110 | Promotion API |
| 57017 | MongoDB |
| 55672 e 45672 | RabbitMQ e a página de gerenciamento dele |
| 17141 ou 15244 | O painel do Aspire, por `https` ou `http` |

A aplicação web não tem porta fixa. [Portas e URLs](/pt-BR/reference/ports) lista todos os endereços.

<div class="deeper">

**Para ir mais fundo:** [Rode com o Aspire](/pt-BR/run/aspire) define a senha do admin e inicia tudo.

</div>
