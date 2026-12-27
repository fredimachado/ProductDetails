# Um banco, vários serviços

::: tip Em resumo
Todos os serviços daqui leem e gravam num único banco de dados MongoDB, por meio de uma biblioteca compartilhada. É
simples, e os números sempre combinam. Também significa que nenhum serviço pode mudar os seus dados sem perguntar o que os
outros fazem com eles. Esta página mostra quem usa o quê hoje, como deixar claro quem é dono de cada parte sem mudar nada
de lugar, e o que cada serviço teria de ser avisado se o banco fosse dividido.
:::

## Um estoque, cinco chaves {#one-stockroom-five-keys}

Na loja de Mia, todo mundo tem a chave do estoque. Quem planeja as ofertas entra e olha a lista de preços. Quem tem a
etiquetadora corrige a lista. Ninguém precisa perguntar nada a ninguém. Um dia Mia quer reorganizar as prateleiras e
descobre que cinco pessoas decoraram onde tudo fica.

O outro jeito é um balcão. Só a equipe do estoque entra, e os outros pedem ou são avisados. Demora mais, e as prateleiras
podem mudar sem que ninguém repare.

## Quem usa o quê hoje {#who-uses-what-today}

Há três coleções, que é o nome que o MongoDB dá a um grupo de registros parecidos:

| Coleção | Quem grava | Quem lê |
|---|---|---|
| `Products` | Product API, Product worker | Product API, Product worker, Promotion API, Promotion worker |
| `ProductTags` | Product API, Tagging worker | Product API, Tagging worker |
| `Promotions` | Promotion API, Promotion worker | Promotion API, Promotion worker |

O job de migração cria as três. [Modelo de dados](/pt-BR/reference/data-model) lista os campos.

Nada no código garante essa tabela. As duas APIs e os três workers registram todos os repositórios, com uma linha só:

```csharp
public static IServiceCollection AddRepositories(this IServiceCollection services)
{
    services.AddSingleton<IProductRepository, ProductRepository>();
    services.AddSingleton<ITagRepository, TagRepository>();

    services.AddSingleton<IPromotionRepository, PromotionRepository>();

    return services;
}
```

Fonte: [`ServiceCollectionExtensions.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/ServiceCollectionExtensions.cs)

Então o Tagging worker poderia mudar um preço, e nenhuma ferramenta reclamaria.

## O que compartilhar dá {#what-sharing-gives}

Dá muito, e um projeto pequeno não deveria abrir mão disso sem pensar:

- **Respostas atuais.** A Promotion API confere se um produto existe olhando o próprio produto, e não uma cópia.
- **Nenhuma mensagem a mais.** O Promotion worker lê o preço normal atual no momento em que precisa dele.
- **Um lugar só para olhar.** Um banco de dados mostra tudo quando algo está errado.

## O que compartilhar custa {#what-sharing-costs}

- **Uma mudança mexe em muitos programas.** Imagine que o preço precise virar um valor e uma moeda. Quatro programas leem
  ou gravam `Products`, e os quatro precisam do código novo no mesmo momento.
- **Dá para contornar as regras.** `Product` se protege: um preço de oferta tem de ser menor que o preço normal. Isso
  funciona porque todo programa usa o mesmo `ProductRepository`. Um programa novo, com código próprio, poderia pular a
  regra.
- **Quem grava atrapalha quem grava.** Dois programas gravam registros inteiros de produtos, então um pode apagar a
  mudança do outro. [Duplicatas e conflitos](/pt-BR/beyond/duplicates-and-conflicts) mostra como.
- **Eles falham juntos.** Se o MongoDB está lento por causa de um serviço, está lento para todos.

Quem mais sente isso são as equipes. Com cinco programas e uma pessoa, "pergunte aos outros" é rápido. Com cinco equipes,
é uma reunião. O conselho comum para esse caso é
[um banco por serviço](https://microservices.io/patterns/data/database-per-service.html) (database per service): cada
serviço é dono dos seus dados, e os outros só chegam a eles pela API ou pelas mensagens dele.

## Deixar claro quem é dono, sem mudar nada de lugar {#clear-ownership-without-moving-anything}

A maior parte do ganho vem de saber quem é dono de quê, e isso não pede um segundo banco de dados:

1. **Dê a cada programa só o que ele usa.** Divida `AddRepositories` em três métodos, um para cada coleção.
2. **Dê à leitura uma interface própria.** Os dois programas de promoção só leem produtos. Uma interface com um único
   método, `GetByStockcodeAsync`, diria isso, e o compilador manteria assim.
3. **Dê a cada programa o seu próprio usuário no MongoDB.** Hoje todos usam a mesma string de conexão. As
   [roles](https://www.mongodb.com/docs/manual/core/collection-level-access-control/) do MongoDB podem deixar um usuário
   ler uma coleção e gravar em outra. Aí a tabela acima é garantida, não importa o que o código diga.

::: details Por que o primeiro passo é mais do que três métodos
`AddMediatR` registra todos os handlers do projeto Domain, seja qual for o programa que o chama. O Tagging worker registra
o handler que muda preços, embora nunca o use. No ambiente Development, o .NET
[confere ao iniciar](https://learn.microsoft.com/dotnet/core/extensions/generic-host#host-builder-settings) se toda classe
registrada pode ser construída. Um Tagging worker só com o repositório de etiquetas falharia nessa conferência e não
iniciaria.

Então os handlers também precisam ser divididos, por exemplo num projeto para produtos, um para etiquetas e um para
promoções. Esse trabalho mostra onde as partes dependem mesmo umas das outras.
:::

## Dividir o banco {#splitting-it}

Se a loja crescesse e virasse várias equipes, as promoções seriam a primeira parte a separar. Elas têm os seus dois
programas, e ninguém mais mexe na coleção delas. O difícil é o que elas leem de `Products`:

| Quem precisa | O que lê hoje | Do que teria de ser avisado |
|---|---|---|
| Promotion API | O produto existe? | Um produto foi acrescentado |
| Promotion API | Ele está em oferta? | Uma oferta começou, uma oferta acabou |
| Promotion worker | O preço normal, para a mensagem | O preço normal mudou |
| Promotion worker | Outra oferta ainda está valendo? | Uma oferta começou, uma oferta acabou |

Os dois programas de promoção guardariam uma pequena cópia desses fatos no seu próprio banco e a atualizariam com
mensagens:

```mermaid
flowchart TB
  subgraph P["Produtos"]
    PA["Product API"] --> PD[("Produtos, etiquetas")]
    PW["Product worker"] --> PD
  end
  subgraph R["Promoções"]
    RA["Promotion API"] --> RD[("Promoções, cópia de fatos dos produtos")]
    RW["Promotion worker"] --> RD
  end
  P -- "acrescentado, preço mudou, oferta começou ou acabou" --> R
  R -- "comece uma oferta, encerre uma oferta" --> P
```

A `ProductChangedMessage` de hoje não basta para isso. Ela leva só o código do produto, o que significa "vá olhar", e olhar
é justamente o que não daria mais para fazer. As mensagens novas precisam conter os fatos.

O Tagging worker já está quase separado. Ele só mexe em `ProductTags`, e a mensagem de início traz os preços e a data do
fim de que ele precisa. Mas a Product API também grava nessa coleção, quando Mia acrescenta **Best Seller**, e lê as
etiquetas para toda página. Alguém precisa ser o dono delas.

## O que fica mais difícil depois de dividir {#what-gets-harder-after-a-split}

- **A cópia se atrasa.** Mia baixa um preço, e uma oferta do mesmo produto começa um segundo depois. A mensagem de
  início ainda pode levar o preço normal antigo. A verificação final tem de acontecer onde está o dono dos dados, no
  Product worker.
- **Uma recusa precisa de um caminho de volta.** A Promotion API compara os preços quando Mia cria uma promoção, mas o
  preço normal pode baixar antes de a oferta começar. Aí o Product worker lança uma exceção, e a mensagem é descartada.
  Depois de dividir, o lado das promoções acreditaria que a oferta está valendo. O
  Product worker teria de responder com uma mensagem como "oferta recusada".
- **Mensagens perdidas causam estrago duradouro.** Uma mensagem perdida é uma cópia que fica errada. Então
  [filas duráveis](/pt-BR/beyond/durable-messaging) e [um outbox](/pt-BR/beyond/outbox) vêm antes, e não depois.
- **A primeira cópia.** Um serviço novo começa com a cópia vazia e precisa de um jeito de carregar o que já existe.

## Este projeto deveria dividir? {#should-this-project-split}

Não. Uma pessoa consegue ter tudo na cabeça, e uma loja tem um catálogo. Os programas estão separados aqui para mostrar
como programas separados trabalham juntos, e não porque a loja precise. Para uma loja real deste tamanho, um programa só
com partes bem definidas por dentro, um
[monólito modular](https://fredimachado.github.io/NCafe/pt-BR/beyond/boundaries#start-with-a-modular-monolith), faria o
mesmo com muito menos coisa para manter no ar.

Se você quer ver a versão dividida, o NCafe funciona assim. Cada serviço dele guarda os seus próprios dados e fica sabendo
dos outros [só por mensagens](https://fredimachado.github.io/NCafe/pt-BR/concepts/microservices#the-integration-rule).

## O que este projeto acrescentaria primeiro {#what-this-project-would-add-first}

1. **Um método de registro por coleção,** com os handlers divididos do mesmo jeito, para que cada `Program.cs` diga o que
   o programa usa.
2. **Uma interface só de leitura para produtos** nos dois programas de promoção.
3. **Usuários separados no MongoDB,** quando ele rodar num lugar que importa.

<div class="deeper">

**Para ir mais fundo:** [Serviços e workers](/pt-BR/concepts/services-and-workers) explica por que existem vários
programas, para começo de conversa. [Domínio e infraestrutura](/pt-BR/concepts/layers) mostra onde os repositórios se
encaixam.

</div>
