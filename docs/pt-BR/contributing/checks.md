# Rode as verificações

::: tip Em resumo
Antes de enviar uma mudança, compile a solução, rode os testes dela, e rode o lint e o build da aplicação web. Nada
disso precisa de Docker nem de um serviço no ar. Esta página dá os comandos e diz o que os testes cobrem de verdade. Ela
também lista o que nada testa, porque é ali que você precisa olhar por conta própria. Nenhum workflow no GitHub roda as
verificações do .NET ou da aplicação web por você.
:::

## Hora de fechar a loja {#closing-time-in-the-shop}

Antes de trancar a porta, Mia dá uma volta rápida: o caixa está fechado, as luzes estão apagadas, a porta dos fundos está
trancada? Leva um minuto e pega a maioria dos problemas. Não pega um preço errado na etiqueta, porque ninguém lê etiquetas
nessa volta.

As verificações de um projeto são iguais. São rápidas, pegam aquilo que olham, e ajuda saber o que elas não olham.

## Do que você precisa {#what-you-need}

- O [SDK do .NET 11](https://dotnet.microsoft.com/download), para compilar e testar.
- O [Node.js](https://nodejs.org/), para a aplicação web e para este site.

[O que instalar](/pt-BR/run/prerequisites) tem as versões. Rode todos os comandos a partir da pasta do repositório, a menos
que o texto diga outra coisa.

## As verificações do .NET {#the-net-checks}

```sh
dotnet build ProductDetails.slnx
dotnet test ProductDetails.slnx
```

O primeiro comando compila tudo, inclusive o AppHost. O segundo compila o que mudou e roda os dois projetos de teste.

Olhe os avisos, não só os erros. Os projetos têm os
[tipos de referência anuláveis](https://learn.microsoft.com/dotnet/csharp/nullable-references) ligados, então o compilador
diz onde um valor pode faltar. Nada transforma avisos em erros aqui, então um build com avisos novos ainda passa.

### Rode só uma parte dos testes {#run-only-part-of-the-tests}

Enquanto você trabalha numa regra, rode um projeto só, ou apenas os testes cujo nome contém uma palavra:

```sh
dotnet test tests/ProductDetails.Domain.Tests
dotnet test tests/ProductDetails.Domain.Tests --filter "FullyQualifiedName~PromotionScheduler"
```

## As verificações da aplicação web {#the-web-checks}

```sh
cd src/productdetails-web
npm ci
npm run lint
npm run build
```

`npm ci` instala as versões exatas do `package-lock.json`. O
[linter](https://en.wikipedia.org/wiki/Lint_(software)) é o [ESLint](https://eslint.org/). Ele lê o código sem rodá-lo e
acha erros como um nome desconhecido ou um hook do React dentro de uma condição. `npm run build` gera os arquivos para um
servidor e falha se um import não é encontrado.

A aplicação web não tem testes. Se você mudá-la, abra-a: [Experimente](/pt-BR/run/try-it) é um bom roteiro para seguir.

## O que os testes cobrem {#what-the-tests-cover}

| Projeto de teste | O que confere |
|---|---|
| `ProductDetails.Domain.Tests` | As regras da loja: preços, começar e encerrar promoções, o scheduler com o RabbitMQ no ar e fora do ar, etiquetas |
| `ProductDetails.Api.Tests` | Partes da Product API: login, tokens, a política de admin, requisições de etiquetas, a regra da imagem, o sinal "os produtos mudaram", o texto de uma etiqueta |

Os testes do domínio usam fakes: um relógio que o teste acerta, e repositórios que guardam os dados numa lista. Então "o que
acontece quando a oferta acaba?" não precisa de espera nem de banco de dados. Os testes da API iniciam um pequeno servidor
web na memória, com os endpoints de verdade e um substituto para o banco de dados.
[Testar sem o mundo externo](/pt-BR/concepts/testing) explica os dois.

## O que nada testa {#what-nothing-tests}

Uma rodada verde não diz nada sobre os itens abaixo. Se você mudar um deles, rode o projeto com o
[Aspire](/pt-BR/run/aspire) e olhe.

- **Os endpoints e validadores da Promotion API.** Os comandos por trás deles são testados, mas nenhum teste envia uma
  requisição.
- **A regra da sobreposição.** Os testes de criar uma promoção não incluem duas que se sobrepõem.
- **A maioria dos handlers por trás das mensagens:** os dois que mudam um preço e o que desliga as etiquetas de oferta.
  O que põe as etiquetas tem um teste para uma mensagem que chega duas vezes, e nenhum para uma Flash Deal. As regras de
  preço dentro de `Product` são testadas, os handlers em volta delas não.
- **MongoDB.** Todo repositório, consulta e migração.
- **RabbitMQ.** Quem publica, quem consome, e qual programa escuta o quê.
- **Cada `Program.cs`.** Um registro que falta só aparece quando o programa inicia.
- **As consultas GraphQL e os DataLoaders.**
- **A aplicação web e o script de dados de exemplo.**

::: details Como a maior lacuna poderia ser fechada
O teste que falta e mais vale a pena enviaria uma mensagem de verdade por um RabbitMQ de verdade e conferiria o resultado
num MongoDB de verdade. O [Testcontainers](https://dotnet.testcontainers.org/) inicia os dois no Docker enquanto o teste
dura. O preço é a velocidade e um requisito novo, já que todos que rodam os testes precisariam do Docker. O NCafe paga esse
preço num dos seus projetos de teste e descreve os seus
[tipos de teste](https://fredimachado.github.io/NCafe/pt-BR/contributing/checks#the-kinds-of-tests).

Um primeiro passo sem Docker sai mais barato: mais testes para os handlers de mensagem, com os fakes que existem. O
exercício de [Acrescente uma mensagem e um consumidor](/pt-BR/contributing/add-a-message) começa com dois deles.
:::

## A documentação {#the-documentation}

Este site é gerado por um terceiro conjunto de comandos:

```sh
cd docs
npm ci
npm run build
```

O build falha com um link para uma página ou um título que não existe, e quando falta uma página ou um título em um dos
dois idiomas. Se você mudou uma página, gere também os livros em PDF e olhe as suas páginas neles. Isso precisa de um
navegador que você instala uma vez:

```sh
npx playwright install chromium
npm run book
```

[Edite este site](/pt-BR/contributing/docs) tem as regras para escrever uma página.

## O que roda no GitHub {#what-runs-on-github}

O repositório tem dois [workflows](https://github.com/fredimachado/ProductDetails/tree/main/.github/workflows), e os
dois são desta documentação. Um gera o site quando um pull request muda `docs/`. O outro gera os livros. Nada compila a
solução .NET, roda os testes dela ou verifica a aplicação web. Então os comandos desta página são a única coisa entre
um erro e o `main`.

Um workflow para os comandos do .NET e da aplicação web acima seria uma boa primeira contribuição. Ele não precisa de
serviços nem de segredos, e tem mais ou menos tantas linhas quanto o do site.

<div class="deeper">

**Para ir mais fundo:** [Acrescente um endpoint](/pt-BR/contributing/add-an-endpoint) põe essas verificações em uso, a
partir de um teste que falha.

</div>
