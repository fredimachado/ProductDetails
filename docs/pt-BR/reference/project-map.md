# Mapa do projeto

::: tip Em resumo
Esta página diz o que há em cada pasta do repositório e em qual delas procurar cada coisa. O código está em `src/`: sete
programas, três bibliotecas compartilhadas e a aplicação web. Os testes estão em `tests/`, e este site está em `docs/`.
:::

Achar o caminho em um código novo é como o primeiro dia em uma loja grande: ajuda saber qual prateleira é qual antes de
procurar um item. Comece pela tabela do final se você já sabe o que quer mudar.

## A pasta principal {#the-top-folder}

| Caminho | O que guarda |
|---|---|
| [`src/`](https://github.com/fredimachado/ProductDetails/tree/main/src) | Todos os programas, as bibliotecas compartilhadas e a aplicação web |
| [`tests/`](https://github.com/fredimachado/ProductDetails/tree/main/tests) | Dois projetos de teste |
| [`scripts/`](https://github.com/fredimachado/ProductDetails/tree/main/scripts) | `Seed-MusicGear.ps1`, que [carrega os dados de exemplo](/pt-BR/run/seed-data) |
| `docs/` | Este site e os livros em PDF |
| `.github/` | Workflows que o GitHub roda para montar o site e os livros |
| [`ProductDetails.slnx`](https://github.com/fredimachado/ProductDetails/blob/main/ProductDetails.slnx) | A solution: a lista de todos os projetos .NET, para o editor e para o `dotnet` |
| [`aspire.config.json`](https://github.com/fredimachado/ProductDetails/blob/main/aspire.config.json) | Diz à linha de comando do Aspire qual projeto é o AppHost |
| [`README.md`](https://github.com/fredimachado/ProductDetails/blob/main/README.md) | Uma introdução curta |

## Como os projetos dependem uns dos outros {#how-the-projects-depend-on-each-other}

Uma seta significa "usa o código de".

```mermaid
flowchart TB
  P["Duas APIs, três workers, job de migração"] --> I["ProductDetails.Infrastructure"]
  P --> S["ProductDetails.ServiceDefaults"]
  I --> D["ProductDetails.Domain"]
  AT["ProductDetails.Api.Tests"] -- "só a Product API" --> P
  DT["ProductDetails.Domain.Tests"] --> D
  H["ProductDetails.AppHost"] -. "inicia" .-> P
  H -. "inicia" .-> W["productdetails-web"]
```

`ProductDetails.Domain` não depende de nenhum outro projeto. Isso é proposital, e
[Domínio e infraestrutura](/pt-BR/concepts/layers) explica por quê. O AppHost inicia os programas pelo caminho dos arquivos
de projeto deles e não usa nada do código deles.

## Programas {#programs}

| Projeto em `src/` | O que é | Guia |
|---|---|---|
| `ProductDetails.Api` | Product API | [Product API](/pt-BR/services/api/) |
| `ProductDetails.Promotion.Api` | Promotion API | [Promotion API](/pt-BR/services/promotion-api) |
| `ProductDetails.Promotion.Worker` | Começa e encerra promoções na hora certa | [Promotion worker](/pt-BR/services/promotion-worker) |
| `ProductDetails.Worker` | Muda os preços | [Product worker](/pt-BR/services/product-worker) |
| `ProductDetails.Tagging.Worker` | Liga e desliga as etiquetas de uma promoção | [Tagging worker](/pt-BR/services/tagging-worker) |
| `ProductDetails.DbMigration` | Prepara o banco de dados e termina | [Migração do banco de dados](/pt-BR/services/db-migration) |
| `ProductDetails.AppHost` | Inicia tudo na sua máquina | [AppHost e service defaults](/pt-BR/services/apphost) |

Cada um tem um `Program.cs`, onde ele começa, e a maioria tem um `appsettings.json` com suas
[configurações](/pt-BR/reference/configuration) e um `Properties/launchSettings.json` com a porta ou o ambiente. O Product
worker e o Tagging worker têm pouco além disso, porque o trabalho deles está no projeto Domain.

### Dentro de ProductDetails.Api {#inside-productdetails-api}

| Pasta ou arquivo | O que guarda |
|---|---|
| `Auth/Login` | O endpoint de login e o limite de tentativas dele |
| `GraphQL/Products` | As consultas, o tipo do produto e o DataLoader dele |
| `GraphQL/ProductTags` | O tipo da etiqueta, o DataLoader dela e as palavras dos adesivos |
| `GraphQL/ServiceCollectionExtensions.cs` | Registra o servidor GraphQL e os tipos dele |
| `Products/Insert`, `Products/Update` | Um endpoint cada |
| `Products/Tags` | O que os dois endpoints de etiquetas compartilham, com `Assign` e `Remove` abaixo |
| `Realtime` | O hub SignalR e a classe que envia o sinal |

A pasta de um endpoint costuma ter os mesmos arquivos: `Endpoint.cs` faz o trabalho, `Request.cs` descreve o corpo,
`Validator.cs` guarda as regras e `Summary.cs` o texto da página do Swagger.

### Dentro dos outros programas {#inside-the-other-programs}

| Pasta ou arquivo | O que guarda |
|---|---|
| `ProductDetails.Promotion.Api/Promotions/Create` | `POST /promotions` |
| `ProductDetails.Promotion.Api/Promotions/Stop` | `POST /promotions/stop` |
| `ProductDetails.Promotion.Worker/Worker.cs` | O laço que procura promoções na hora de começar ou terminar |
| `ProductDetails.DbMigration/Migrations` | Uma classe por migração, numerada |
| `ProductDetails.AppHost/Hosting` | Um pequeno auxiliar que junta "passe o endereço" e "espere por ele" |

## Bibliotecas compartilhadas {#shared-libraries}

### ProductDetails.Domain {#productdetails-domain}

As regras da loja. Ele não conhece HTTP, MongoDB nem RabbitMQ.

| Pasta | O que guarda |
|---|---|
| `Products` | O produto com suas regras de preço e a interface do repositório dele |
| `Products/Commands` | Pôr um produto em oferta e encerrar a oferta |
| `Promotions` | A promoção, a interface do repositório dela e `PromotionScheduler.cs`, que escolhe as que estão na hora |
| `Promotions/Commands` | Criar e parar uma promoção |
| `Tags` | As etiquetas de um produto, os tipos e as categorias |
| `Tags/Commands` | Acrescentar e remover etiquetas, à mão ou por uma promoção |
| `Messages` | As três [mensagens](/pt-BR/reference/messages) |
| `Messaging` | A interface para enviar uma mensagem |
| `Exceptions` | Uma classe por regra que pode ser quebrada, com o texto dela |

### ProductDetails.Infrastructure {#productdetails-infrastructure}

A ligação entre essas regras e o mundo externo.

| Pasta ou arquivo | O que guarda |
|---|---|
| `Auth` | Senha de admin, tokens e a policy Admin |
| `Behaviors` | Uma linha de log em volta de cada comando |
| `Data` | As entidades guardadas no MongoDB e os repositórios que as leem e gravam |
| `Messaging` | [Enviar e receber com o RabbitMQ](/pt-BR/services/messaging-library) |
| `CorsExtensions.cs` | Deixa qualquer site chamar as APIs de um navegador |
| `ExceptionHandlerExtensions.cs` | Transforma uma exceção em uma [resposta de erro](/pt-BR/reference/rest-endpoints#when-the-shop-says-no) |
| `ServiceCollectionExtensions.cs` | Registra tudo isso, para o `Program.cs` chamar |

### ProductDetails.ServiceDefaults {#productdetails-servicedefaults}

Um arquivo, `Extensions.cs`, com os logs, as métricas, os traces e os health checks que todos os programas compartilham.

## A aplicação web {#the-web-app}

`src/productdetails-web` guarda a vitrine e a Admin area, que são uma única aplicação React.

| Caminho | O que guarda |
|---|---|
| `index.html`, `src/main.jsx` | Onde a aplicação começa: a página vazia e o código que desenha a aplicação nela |
| `src/App.jsx` | Escolhe entre a vitrine e a Admin area pelo endereço |
| `src/components` | A [vitrine](/pt-BR/services/web/storefront) |
| `src/admin` | A [Admin area](/pt-BR/services/web/admin) |
| `src/config.js` | Os endereços das duas APIs |
| `src/index.css` | Os estilos, com Tailwind CSS |
| `public/images/products` | As imagens dos produtos. Cada uma tem um arquivo pequeno e um grande, e a aplicação usa os pequenos. |
| `vite.config.js`, `eslint.config.js`, `tailwind.config.js` | Configurações da ferramenta de build, do verificador de código e do Tailwind CSS |

## Testes {#tests}

| Projeto em `tests/` | O que verifica |
|---|---|
| `ProductDetails.Domain.Tests` | Regras de preço, criar e parar promoções, o agendador, etiquetas |
| `ProductDetails.Api.Tests` | Login e tokens, quem pode chamar os endpoints de etiquetas, validação, textos das etiquetas, o sinal ao vivo |

Eles não usam nem o MongoDB nem o RabbitMQ. [Testar sem o mundo externo](/pt-BR/concepts/testing) mostra como isso
funciona, e [Rode as verificações](/pt-BR/contributing/checks) como iniciá-los.

Parte do código do projeto Domain é `internal`, ou seja, outros projetos não a enxergam. O arquivo de projeto dele abre uma
exceção para os testes do Domain. As entidades e os repositórios do Infrastructure também são `internal`, com uma exceção
para o job de migração.

## Documentação {#documentation}

| Caminho em `docs/` | O que guarda |
|---|---|
| `guide`, `run`, `concepts`, `services`, `reference`, `operations`, `beyond`, `contributing` | As páginas em inglês |
| `index.md` | A página inicial |
| `pt-BR` | As mesmas páginas em português do Brasil |
| `images` | Imagens e capturas de tela, também usadas pelo README |
| `public` | O logo e as bandeiras do menu de idiomas |
| `scripts` | Um script que copia `images` para onde o site consegue mostrá-las |
| `.vitepress` | As configurações do site, o menu, a verificação das traduções e o tema |
| `book` | O que transforma as páginas em livros PDF |

## Nomes que podem enganar {#names-that-can-mislead}

- `Promotions/IProductRepository.cs` no projeto Domain contém `IPromotionRepository`. O nome do arquivo é uma sobra. A
  interface do repositório de produtos está em `Products/IProductRepository.cs`.
- As classes em `Promotions/Create` da Promotion API têm o namespace `Promotions.Insert`.
- `GraphQL/ProductTags/ProductExtensions.cs` na Product API contém `ProductTagsExtensions`, a classe que acrescenta
  `tags` a um produto.
- O `launchSettings.json` do Tagging worker chama o perfil dele de `ProductDetails.Consumer`.
- O `README.md` em `src/productdetails-web` é o do template de projeto do Vite. Ele não diz nada sobre esta aplicação.
- `ProductDetails.Worker` é o **Product worker**. Os outros dois workers têm o assunto no nome do projeto, `Promotion` e
  `Tagging`. Este não.
- Há duas classes chamadas `Tag`: uma no projeto Domain, com as regras, e uma no Infrastructure, como ela é guardada.

## Onde mudar cada coisa {#where-to-change-what}

| Para mudar | Vá para |
|---|---|
| Uma regra de preço | `ProductDetails.Domain/Products/Product.cs` |
| Quando uma promoção começa ou termina | `ProductDetails.Domain/Promotions/PromotionScheduler.cs` |
| O que conta como flash deal | `ProductDetails.Domain/Tags/Commands/AddPromotionTagsCommand.cs` |
| As palavras de um adesivo | `ProductDetails.Api/GraphQL/ProductTags/TagText.cs` |
| Quais etiquetas aparecem, e onde | `productdetails-web/src/components/productTags.js` |
| Cores | `productdetails-web/src/index.css` |
| Uma regra de validação | O `Validator.cs` ao lado do endpoint |
| O que um programa faz com uma mensagem | As chamadas a `Subscribe` no `Program.cs` dele |
| Um campo guardado | A entidade em `ProductDetails.Infrastructure/Data` |
| Portas, senhas e o que inicia | `ProductDetails.AppHost/Program.cs` |
