# Run the checks

::: tip In short
Before you send a change, build the solution, run its tests, and lint and build the web app. None of that needs Docker or
a running service. This page gives the commands and says what the tests really cover. It also lists what nothing tests,
because that is where you have to look for yourself. No workflow on GitHub runs the .NET or web checks for you.
:::

## Closing time in the shop

Before Mia locks up, there is a short round: is the till closed, are the lights off, is the back door shut? It takes a
minute and catches most problems. It does not catch a price that is wrong on the label, because nobody on that round
reads labels.

Checks in a project are the same. They are quick, they catch what they look at, and it helps to know what they don't look
at.

## What you need

- The [.NET 11 SDK](https://dotnet.microsoft.com/download), for building and testing.
- [Node.js](https://nodejs.org/), for the web app and for this site.

[What to install](/run/prerequisites) has the versions. Run every command from the repository's folder unless the text
says otherwise.

## The .NET checks

```sh
dotnet build ProductDetails.slnx
dotnet test ProductDetails.slnx
```

The first command compiles everything, including the AppHost. The second one builds what has changed and runs both test
projects.

Look at the warnings as well as the errors. The projects have
[nullable reference types](https://learn.microsoft.com/dotnet/csharp/nullable-references) switched on, so the compiler
tells you where a value could be missing. Nothing turns warnings into errors here, so a build with new warnings still
succeeds.

### Run only part of the tests

While you work on one rule, run one project, or only the tests whose name contains a word:

```sh
dotnet test tests/ProductDetails.Domain.Tests
dotnet test tests/ProductDetails.Domain.Tests --filter "FullyQualifiedName~PromotionScheduler"
```

## The web checks

```sh
cd src/productdetails-web
npm ci
npm run lint
npm run build
```

`npm ci` installs the exact versions from `package-lock.json`. The [linter](https://en.wikipedia.org/wiki/Lint_(software))
is [ESLint](https://eslint.org/). It reads the code without running it and finds mistakes such as an unknown name or a
React hook inside a condition. `npm run build` makes the files for a server and fails if an import can't be found.

The web app has no tests. If you change it, open it: [Try it out](/run/try-it) is a good round to walk.

## What the tests cover

| Test project | What it checks |
|---|---|
| `ProductDetails.Domain.Tests` | The shop's rules: prices, starting and stopping promotions, the scheduler with RabbitMQ up and down, tags |
| `ProductDetails.Api.Tests` | Parts of the Product API: login, tokens, the admin policy, tag requests, the image rule, the "products changed" signal, the text on a tag |

The domain tests use fakes: a clock that the test sets, and repositories that keep their data in a list. So "what happens
when the sale ends?" needs no waiting and no database. The API tests start a small web server in memory, with the real
endpoints and a stand-in for the database. [Testing without the outside world](/concepts/testing) explains both.

## What nothing tests

A green run says nothing about the following. If you change one of them, run the project with
[Aspire](/run/aspire) and look.

- **The Promotion API's endpoints and validators.** The commands behind them are tested, but no test sends a request.
- **The overlap rule.** The tests for creating a promotion don't include two that overlap.
- **Most handlers behind the messages:** the two that change a price and the one that turns sale tags off. The one that
  adds them has a test for a message that comes twice, and none for a flash deal. The price rules inside `Product` are
  tested, the handlers around them are not.
- **MongoDB.** Every repository, query and migration.
- **RabbitMQ.** The publisher, the consumer, and which program listens to what.
- **Each `Program.cs`.** A missing registration shows up only when the program starts.
- **The GraphQL queries and the DataLoaders.**
- **The web app and the seed script.**

::: details How the largest gap could be closed
The most valuable missing test would send a real message through a real RabbitMQ and check the result in a real MongoDB.
[Testcontainers](https://dotnet.testcontainers.org/) starts both in Docker for the length of a test. The price is speed
and a new requirement, since everyone who runs the tests would need Docker. NCafe pays it for one of its test projects
and describes its
[kinds of tests](https://fredimachado.github.io/NCafe/contributing/checks#the-kinds-of-tests).

A first step without Docker is cheaper: more tests for the message handlers, with the fakes that exist. The exercise in
[Add a message and a consumer](/contributing/add-a-message) begins with two of them.
:::

## The documentation

This site is built by a third set of commands:

```sh
cd docs
npm ci
npm run build
```

The build fails on a link to a page or a heading that does not exist, and when a page or a heading is missing in one of
the two languages. If you changed a page, build the PDF books as well and look at your pages in them. That needs a
browser that you install once:

```sh
npx playwright install chromium
npm run book
```

[Edit this site](/contributing/docs) has the rules for writing a page.

## What runs on GitHub

The repository has two [workflows](https://github.com/fredimachado/ProductDetails/tree/main/.github/workflows), and both
are about this documentation. One builds the site when a pull request changes `docs/`. The other builds the books. Nothing
builds the .NET solution, runs its tests or checks the web app. So the commands on this page are the only thing between a
mistake and `main`.

A workflow for the .NET and web commands above would be a good first contribution. It needs no services, no secrets and
about as many lines as the one for the site.

<div class="deeper">

**Go deeper:** [Add an endpoint](/contributing/add-an-endpoint) puts these checks to use, starting with a test that
fails.

</div>
