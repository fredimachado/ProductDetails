# What to install

::: tip In short
You need the .NET 11 SDK, Docker, Node.js and Git. PowerShell 7 runs the script that loads the sample data, and the
Aspire CLI stores the admin password. This page says what each one is for, how to install it and how to check that
it works. You do not install MongoDB or RabbitMQ: Docker runs them for you.
:::

## The tools at a glance

| Tool | Version | What the project uses it for |
|---|---|---|
| [.NET SDK](#net-sdk) | 11 | Builds and runs the two APIs, the three workers, the migration job and the Aspire program |
| [Docker](#docker) | Docker Desktop or another Docker engine | Runs MongoDB and RabbitMQ in containers |
| [Node.js](#node-js) | 22.12 or later | Installs the web app's packages and runs its development server |
| [PowerShell](#powershell) | 7.3 or later | Runs the script that loads the sample data |
| [Git](#git) | Any recent version | Downloads the code |
| [Aspire CLI](#aspire-cli) | 17 | Stores the admin password, starts and stops everything |

An editor is optional. Visual Studio, Visual Studio Code and JetBrains Rider all open the solution file
`ProductDetails.slnx`.

## .NET SDK

The [.NET SDK](https://learn.microsoft.com/dotnet/core/sdk) is the set of tools that compiles and runs C# code. Every
project in the repository targets .NET 11.

Install it from the [.NET 11 download page](https://dotnet.microsoft.com/download/dotnet/11.0). Then check it:

```sh
dotnet --list-sdks
```

You should see a line that starts with `11.0.`.

## Docker

A [container](https://docs.docker.com/get-started/docker-overview/) is a packaged program that runs apart from the rest
of your machine, with everything it needs inside. [Docker](https://www.docker.com/) runs containers. Aspire asks it for
two: MongoDB, the database, and RabbitMQ, the message broker.

On Windows and macOS, install [Docker Desktop](https://docs.docker.com/desktop/). On Linux you can install
[Docker Engine](https://docs.docker.com/engine/install/) instead. Then check that it is installed and running:

```sh
docker info
```

It prints details about the engine. If it prints an error, start Docker Desktop or the Docker service and try again.

## Node.js

[Node.js](https://nodejs.org/) runs JavaScript outside a browser. The storefront and the Admin area are one
[React](https://react.dev/) app, and [Vite](https://vite.dev/), the tool that serves it while you develop, runs on
Node.js. It comes with [npm](https://docs.npmjs.com/about-npm), which downloads the app's packages. Aspire runs `npm`
for you.

Install the LTS (long-term support) version from the [download page](https://nodejs.org/en/download). Then check it:

```sh
node --version
```

You need 22.12 or later, because the version of Vite in the web app asks for it.

## PowerShell

[PowerShell](https://learn.microsoft.com/powershell/scripting/overview) is a command line and scripting language that
runs on Windows, macOS and Linux. The project has one script,
[`Seed-MusicGear.ps1`](https://github.com/fredimachado/ProductDetails/blob/main/scripts/Seed-MusicGear.ps1), which
fills the empty shop with products and sales.

[Install PowerShell 7](https://learn.microsoft.com/powershell/scripting/install/installing-powershell), then check it:

```sh
pwsh --version
```

::: warning Windows PowerShell 5.1 is not enough
Windows comes with an older program called Windows PowerShell, version 5.1, which you start with `powershell`. The
script sends Docker a command with double quotes in it. Versions before 7.3 drop such quotes when they start another
program, so the command arrives broken. Start PowerShell 7 with `pwsh`.
:::

## Git

[Git](https://git-scm.com/) keeps the history of the code and downloads it from GitHub. Install it from the
[Git download page](https://git-scm.com/downloads), then download the project:

```sh
git clone https://github.com/fredimachado/ProductDetails.git
cd ProductDetails
```

Run every command on the next pages from this `ProductDetails` folder, the repository root.

## Aspire CLI

[Aspire](https://aspire.dev/) is a set of tools for running a system made of many programs on your own machine. The
part that does the work comes with the project's packages, so `dotnet run` is enough to start the shop. The Aspire CLI
is a separate command-line tool. You need it to set the admin password, and it has short commands to start the shop in
the background, stop it, and stop or start one program.

Install it with the official script:

::: code-group
```powershell [PowerShell]
irm https://aspire.dev/install.ps1 | iex
```
```sh [Bash]
curl -sSL https://aspire.dev/install.sh | bash
```
:::

Then open a new terminal and check it:

```sh
aspire --version
```

## Trust the development certificate

Your browser and the services use encrypted connections on your own machine too, and those need a
[certificate](https://developer.mozilla.org/docs/Glossary/Digital_certificate), a file that proves who a server is. The
.NET SDK creates one for development. Tell your machine to trust it, once:

```sh
dotnet dev-certs https --trust
```

Two things depend on it. The Aspire dashboard opens on an `https` address. And when this certificate exists, Aspire 17
starts MongoDB so that it accepts only encrypted connections, which is also how the sample data script connects.

<div class="deeper">

**Go deeper:** Aspire's guide to
[certificate configuration](https://aspire.dev/app-host/certificate-configuration/) explains which programs use the
certificate and how to renew it.

</div>

## Ports that must be free

A [port](https://developer.mozilla.org/docs/Glossary/Port) is a numbered door on your machine, and only one program can
listen at each. Close anything that uses one of these:

| Port | Used by |
|---|---|
| 5076 | Product API |
| 5110 | Promotion API |
| 57017 | MongoDB |
| 55672 and 45672 | RabbitMQ, and its management page |
| 17141 or 15244 | The Aspire dashboard, over `https` or `http` |

The web app has no fixed port. [Ports and URLs](/reference/ports) lists every address.

<div class="deeper">

**Go deeper:** [Run with Aspire](/run/aspire) sets the admin password and starts everything.

</div>
