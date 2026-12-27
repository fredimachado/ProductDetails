# A visão geral

::: tip Em resumo
O Product Details é uma aplicação web, duas APIs, três workers e um job curto que prepara o banco de dados. Eles
compartilham um banco, o MongoDB, e mandam anúncios uns aos outros por um message broker, o RabbitMQ. As duas APIs
respondem ao navegador. Os workers fazem o resto em segundo plano. Esta página dá nome a cada peça e mostra como elas se
conectam.
:::

## A loja inteira numa página {#the-whole-shop-on-one-page}

O diagrama mostra todos os programas e o caminho que uma promoção faz por eles. Os números são os passos:

1. Um admin cria uma promoção na página Admin, ou aperta **Stop** para encerrar uma agora.
2. A Promotion API salva a promoção no MongoDB. Nada mais acontece por enquanto.
3. O Promotion worker encontra promoções que começaram ou terminaram e as anuncia no RabbitMQ.
4. O Product worker e o Tagging worker recebem cada um a sua cópia. Um cuida dos preços, o outro das etiquetas.
5. Os dois anunciam que um produto mudou.
6. A Product API ouve isso.
7. Ela avisa todas as vitrines abertas, e cada uma pede os produtos de novo.

![A aplicação web, duas APIs, três workers, o job de migração, o MongoDB e o RabbitMQ, com os sete passos de uma promoção numerados nas setas entre eles](/images/service-flow.svg)

Leia da esquerda para a direita:

- **À esquerda:** a aplicação web, que roda no navegador. Os visitantes usam a vitrine, e o admin usa a área Admin.
- **Ao lado:** as duas APIs. São os únicos programas com que a aplicação web fala.
- **No meio:** o Promotion worker e, embaixo dele, o MongoDB, o banco de dados, onde ficam produtos, etiquetas e
  promoções.
- **À direita:** os outros dois workers. As duas formas laranja são os lugares do RabbitMQ por onde os anúncios passam.

O diagrama está em inglês e usa os nomes do código. `ProductDetails.Api` é a Product API, `Promotion.Worker` é o
Promotion worker, e `ProductDetails.Worker` é o Product worker.

## O que cada peça faz {#what-each-piece-does}

| Peça | O que é | O que faz |
|---|---|---|
| [Aplicação web](/pt-BR/services/web/) | Um programa em [React](https://pt-br.react.dev/) que roda no navegador | Mostra a vitrine e a área Admin |
| [Product API](/pt-BR/services/api/) | Um serviço web em .NET | Entrega a lista de produtos, salva mudanças em produtos e etiquetas, confere a senha do admin e avisa as páginas abertas quando algo muda |
| [Promotion API](/pt-BR/services/promotion-api) | Um serviço web em .NET | Salva uma promoção nova ou encerra antes da hora uma que está valendo |
| [Promotion worker](/pt-BR/services/promotion-worker) | Um programa .NET em segundo plano | Procura, a cada 10 segundos, promoções que começaram ou terminaram e anuncia cada uma |
| [Product worker](/pt-BR/services/product-worker) | Um programa .NET em segundo plano | Põe o preço de oferta e, depois, o preço normal de volta |
| [Tagging worker](/pt-BR/services/tagging-worker) | Um programa .NET em segundo plano | Põe as etiquetas Save e Flash Deal e, depois, as desativa |
| [Job de migração](/pt-BR/services/db-migration) | Um programa .NET que roda uma vez e termina | Cria as coleções e os índices do banco |
| [MongoDB](https://www.mongodb.com/docs/manual/introduction/) | Um [banco de documentos](https://pt.wikipedia.org/wiki/Banco_de_dados_orientado_a_documentos) | Guarda produtos, etiquetas e promoções |
| [RabbitMQ](https://www.rabbitmq.com/) | Um [message broker](https://en.wikipedia.org/wiki/Message_broker) | Recebe anúncios de um programa e entrega uma cópia a cada programa que pediu |

Uma **coleção** é o nome que o MongoDB dá a um grupo de registros parecidos, e um **índice** é o que permite achar um
deles depressa, como o índice no fim de um livro.

Você não inicia essas nove peças à mão. Uma ferramenta chamada [Aspire](/pt-BR/run/aspire) inicia todas com um comando e
mostra cada uma num painel.

## Quatro formas de conversar {#four-ways-the-pieces-talk}

As setas do diagrama têm quatro estilos, porque há quatro tipos de conversa.

**Uma pergunta que espera a resposta.** O navegador manda uma requisição por
[HTTP](https://developer.mozilla.org/pt-BR/docs/Web/HTTP), o protocolo da web, e espera a resposta. Ele pede a lista de
produtos com [GraphQL](/pt-BR/concepts/graphql), uma linguagem para dizer exatamente quais dados você quer. E manda as
mudanças, como "salve este produto", para [endpoints REST](/pt-BR/concepts/rest-apis), endereços web que fazem um
trabalho cada um.

**Um anúncio que não espera ninguém.** Um worker diz ao RabbitMQ "a oferta das cordas começou" e volta ao seu trabalho.
Ele não sabe quem está ouvindo. O RabbitMQ dá uma cópia a cada programa que pediu esse tipo de anúncio. Esses anúncios se
chamam **mensagens**.

**Um toque no ombro.** A Product API mantém uma conexão aberta com cada página da vitrine. Quando algo muda, ela manda o
sinal `ProductsChanged` por essa conexão, e a página pede os produtos de novo. Isso usa o
[SignalR](https://learn.microsoft.com/pt-br/aspnet/core/signalr/introduction), uma biblioteca .NET para
[atualizações ao vivo](/pt-BR/concepts/real-time).

**Ler e escrever nos registros compartilhados.** As APIs e os workers leem e escrevem direto no MongoDB.

## Três regras que moldam tudo {#three-rules-that-shape-everything}

### APIs respondem, workers reagem {#apis-answer-workers-react}

As duas APIs fazem um trabalho curto enquanto alguém espera. Elas conferem a requisição, salvam alguma coisa e
respondem. O que demora ou precisa acontecer mais tarde é de um worker. Por isso **Create promotion** responde na hora,
e o preço muda alguns segundos depois.

### Os programas nunca chamam uns aos outros {#the-programs-never-call-each-other}

Nenhuma API chama outra API, e nenhum worker chama uma API. Eles deixam dados no MongoDB e mensagens no RabbitMQ. Assim,
você pode parar o Tagging worker, e a loja continua vendendo pelo preço certo, só que sem adesivos novos. O outro lado
dessa regra é que um programa parado não ouve os anúncios feitos enquanto está fora. Neste projeto eles se perdem, e
[Mensagens perdidas](/pt-BR/operations/lost-messages) explica por quê.

### Todos veem a mudança, mas não no mesmo instante {#everyone-sees-the-change-but-not-at-the-same-moment}

Uma oferta passa por vários programas. Por isso, o preço, os adesivos e a tela do visitante mudam um depois do outro, em
geral dentro de uns dez segundos depois do clique. No meio do caminho, as peças discordam por um instante e depois
voltam a concordar. Isso se chama [consistência eventual](/pt-BR/concepts/consistency).

## Quem escreve o quê {#who-writes-what}

Todos os programas usam o mesmo banco. Esta tabela mostra quais deles mudam cada coleção:

| Coleção | Guarda | Quem muda |
|---|---|---|
| `Products` | Nome, descrição, imagem, preço e, durante uma oferta, o preço normal | Product API, Product worker |
| `ProductTags` | As etiquetas de cada produto | Product API, Tagging worker |
| `Promotions` | Cada promoção, e se o começo e o fim já foram anunciados | Promotion API, Promotion worker |

Compartilhar um banco mantém o projeto pequeno. Também amarra os programas: se o formato de um produto mudar, todos os
programas que leem produtos precisam concordar.
[Um banco, vários serviços](/pt-BR/beyond/shared-database) mostra como você faria a separação.

## Onde cada peça fica no código {#where-each-piece-lives-in-the-code}

Tudo fica em
[`src`](https://github.com/fredimachado/ProductDetails/tree/main/src). O
[mapa do projeto](/pt-BR/reference/project-map) lista todas as pastas. Em resumo:

| Pasta | O que contém |
|---|---|
| `ProductDetails.Domain` | As regras da loja: o que um produto, uma etiqueta e uma promoção podem fazer |
| `ProductDetails.Infrastructure` | O código que fala com o MongoDB e o RabbitMQ e confere logins |
| `ProductDetails.Api`, `ProductDetails.Promotion.Api` | As duas APIs |
| `ProductDetails.Promotion.Worker`, `ProductDetails.Worker`, `ProductDetails.Tagging.Worker` | Os três workers |
| `ProductDetails.DbMigration` | O job de migração |
| `productdetails-web` | A aplicação web |
| `ProductDetails.AppHost`, `ProductDetails.ServiceDefaults` | O programa do Aspire que inicia tudo e as configurações comuns a todos os serviços |

## Para onde ir agora {#where-to-go-next}

- [Acompanhe uma promoção](/pt-BR/guide/follow-a-promotion) mostra essas peças trabalhando juntas, passo a passo.
- [As ideias em palavras simples](/pt-BR/guide/key-ideas) explica cada ideia desta página em um parágrafo.
