# Domínio e infraestrutura

::: tip Em resumo
As regras da loja ficam num projeto, `ProductDetails.Domain`, que nunca ouviu falar de MongoDB nem de RabbitMQ. O
código que conversa com eles fica em outro, `ProductDetails.Infrastructure`. As regras dizem do que precisam, e a
infraestrutura fornece. Esta página acompanha uma regra, "um produto está em uma oferta por vez", por todas as camadas.
:::

## A regra e o arquivo de aço {#the-rule-and-the-filing-cabinet}

A loja de música tem uma regra sobre adesivos de oferta: nunca cole um em cima do outro. Um cabo custa $20.50. O
primeiro adesivo diz $18.90, e o preço antigo continua legível ao lado. Cole um segundo por cima dos dois, e ninguém
mais sabe quanto o cabo custa normalmente. Quando a oferta terminar, não haverá preço para onde voltar.

Agora pense em onde a loja guarda os preços. Pode ser um arquivo de aço, uma planilha ou um banco de dados. Seja qual
for, a regra do adesivo é a mesma. Se a loja comprar um arquivo novo, ninguém reescreve a regra.

O código pode ser organizado do mesmo jeito. O **domínio** é a parte que valeria em qualquer loja: produtos, promoções,
etiquetas e o que pode acontecer com eles. A **infraestrutura** é a parte que depende das ferramentas de hoje: como um
produto é salvo, como uma mensagem é enviada.

## As dependências apontam para dentro {#dependencies-point-inwards}

A solução tem um projeto para cada parte, e um conjunto de programas em volta:

```mermaid
flowchart TB
  Programs["Os programas<br/>APIs, workers, job de migração"] --> Infra["ProductDetails.Infrastructure<br/>MongoDB, RabbitMQ, login"]
  Infra --> Domain["ProductDetails.Domain<br/>produtos, promoções, etiquetas, regras"]
```

Uma seta significa "faz referência a". Os programas fazem referência à Infrastructure, a Infrastructure faz referência
ao Domain, e o Domain não faz referência a nenhum outro projeto da solução. O compilador garante isso. O código do
Domain não consegue citar uma classe do MongoDB, porque o projeto que poderia fornecê-la não está lá.

Essa ordem tem um efeito prático. Você pode ler o `ProductDetails.Domain` do começo ao fim e aprender o que a loja faz
sem encontrar uma consulta. E uma mudança no código do banco não quebra uma regra por acidente, porque a regra é
compilada antes e não sabe nada sobre ele.

## Uma interface no meio {#an-interface-in-the-middle}

Resta uma pergunta. Para aplicar uma oferta, uma regra precisa do produto. Como o Domain carrega um produto se ele não
pode conhecer o banco de dados?

Ele escreve do que precisa como uma
[interface](https://learn.microsoft.com/dotnet/csharp/language-reference/keywords/interface), uma lista de métodos sem
código nenhum por trás. Esta fica no Domain:

```csharp
public interface IProductRepository
{
    Task<IEnumerable<Product>> GetAllAsync(CancellationToken cancellationToken);
    // ...
    Task<Product?> GetByStockcodeAsync(string stockcode, CancellationToken cancellationToken);
    Task InsertAsync(Product product, CancellationToken cancellationToken);
    Task UpdateAsync(Product product, CancellationToken cancellationToken);
}
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Products/IProductRepository.cs)

A Infrastructure tem uma classe que faz o trabalho, `ProductRepository`, com as consultas ao MongoDB dentro. Quando um
programa inicia, ele liga as duas:

```csharp
public static IServiceCollection AddRepositories(this IServiceCollection services)
{
    services.AddSingleton<IProductRepository, ProductRepository>();
    services.AddSingleton<ITagRepository, TagRepository>();

    services.AddSingleton<IPromotionRepository, PromotionRepository>();

    return services;
}
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/ServiceCollectionExtensions.cs)

A partir daí, qualquer classe que pede um `IProductRepository` no construtor recebe um `ProductRepository`. Isso é
[injeção de dependência](https://learn.microsoft.com/dotnet/core/extensions/dependency-injection/overview). Com o
programa rodando, a regra chama o código do banco. No código-fonte, o código do banco depende da interface da regra. A
seta no código-fonte aponta para o lado contrário da chamada, e por isso a ideia se chama
[inversão de dependência](https://learn.microsoft.com/dotnet/architecture/modern-web-apps-azure/architectural-principles#dependency-inversion).

O `IBusPublisher`, que envia mensagens, funciona do mesmo jeito. A interface fica no Domain, e o código do RabbitMQ
fica na Infrastructure.

O `ProductRepository` é [`internal`](https://learn.microsoft.com/dotnet/csharp/language-reference/keywords/internal), o
que significa que só o próprio projeto pode citá-lo. Um programa não consegue criar um nem chamar um método que não
esteja na interface. O job de migração é a única exceção. A Infrastructure abre as suas partes internas para ele,
porque ele precisa das classes guardadas para criar índices.

## Uma regra, camada por camada {#one-rule-layer-by-layer}

De volta à regra do adesivo. Um produto só pode estar em uma oferta por vez. Estes são todos os lugares que têm algo a
dizer sobre isso, de fora para dentro:

| Onde | O que confere |
|---|---|
| Promotion API, validador | A requisição faz sentido sozinha: preço acima de zero, fim no futuro |
| `CreatePromotionCommandHandler` | Nenhuma outra promoção do produto cobre o mesmo período, e ele não está em oferta agora se a promoção começa agora |
| `PromotionScheduler` | O produto não está em oferta no momento do anúncio, ou a promoção espera |
| `Product.SetPromotionalPrice` | O produto não está em oferta no momento da mudança |
| `ProductRepository` | Nada. Ele salva o que recebe |

A verificação mais interna é a que protege o preço:

```csharp
internal void SetPromotionalPrice(decimal promotionalPrice, string promotionId)
{
    // Applying a second sale would overwrite WasPrice with the sale price and lose the regular price.
    if (WasPrice is { } wasPrice)
    {
        throw new ProductAlreadyOnSaleException(Stockcode, Price, wasPrice);
    }

    if (promotionalPrice >= Price)
    {
        throw new InvalidPromotionException(promotionId, Price, promotionalPrice);
    }

    WasPrice = Price;
    Price = promotionalPrice;
    PromotionId = promotionId;
}
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Products/Product.cs)

`WasPrice` guarda o preço normal enquanto uma oferta está valendo, e nada no resto do tempo. Então "tem um was price" é
como o código diz "está em oferta".

Três verificações para uma regra parecem duas a mais. Elas rodam em momentos diferentes. O handler olha quando o admin
clica, então pode responder na hora com uma mensagem clara. O scheduler olha até vários dias depois, quando a promoção
começa. O `SetPromotionalPrice` olha por último, em outro programa, logo antes da mudança. As coisas podem mudar entre
esses momentos, e só a última verificação está perto o bastante da gravação para merecer confiança.

Mesmo a última deixa uma pequena brecha. O worker carrega o produto, confere e salva em três passos, e outro programa
pode salvar o mesmo produto no meio. [Duplicatas e conflitos](/pt-BR/beyond/duplicates-and-conflicts) fecha essa brecha.

### O compilador guarda a porta {#the-compiler-guards-the-door}

`Price` tem um setter privado, então nenhum código fora de `Product` consegue atribuir um valor. `SetPromotionalPrice` e
o seu oposto, `DisablePromotionalPrice`, são `internal`. Só o código do Domain pode chamá-los, e também os testes do
Domain, que ele autoriza pelo nome. No Domain cada um tem um único chamador, um
[handler de comando](/pt-BR/concepts/commands). Um endpoint da Product API que chamasse `SetPromotionalPrice` não
compilaria. Uma porta lateral continua aberta. O construtor de `Product` aceita um was price, porque o repositório
precisa dele para remontar um produto que está em oferta.

`Revise` é público. O endpoint de atualização da Product API o chama para mudar o nome, a imagem ou o preço normal, e
ele tem a sua própria verificação. Enquanto uma oferta está valendo, o preço normal novo precisa ficar acima do preço
da oferta.

## Onde as camadas vazam {#where-the-layers-leak}

As camadas aqui são um guia, e o código as dobra em quatro lugares:

- **Uma regra que mora no navegador.** O formulário do Admin recusa um preço de oferta que não seja menor que o preço
  atual. A Promotion API não confere isso. Uma requisição enviada direto à API com um preço maior é guardada e recebe
  200. Mais tarde o scheduler a anuncia, e os dois workers a recusam com uma `InvalidPromotionException`. O preço
  continua certo, graças ao `SetPromotionalPrice`. Quem enviou nunca fica sabendo que a promoção falhou. Uma verificação
  na camada de fora ajuda quem age de boa-fé, e só a de dentro é uma regra.
- **Endpoints que pulam os handlers.** Incluir e editar um produto chamam o repositório direto do endpoint.
  [Comandos e handlers](/pt-BR/concepts/commands) diz o que isso custa.
- **O Domain usa uma biblioteca.** Os comandos implementam interfaces do [MediatR](https://github.com/jbogard/MediatR),
  e algumas classes escrevem logs. Um desenho mais rígido deixaria até isso de fora. Poucos projetos acham que o código
  a mais compensa.
- **O Domain faz referência ao ASP.NET Core inteiro.** O arquivo do projeto cita o framework web todo, e o código usa
  dele só a interface de log. O pequeno pacote `Microsoft.Extensions.Logging.Abstractions` bastaria, e assim o
  compilador também impediria que código web entrasse nas regras.

::: details Procurando o IPromotionRepository?
Ele está em `Promotions/IProductRepository.cs`. O arquivo tem o nome de outra interface, que tem o seu próprio arquivo
em `Products/`. Procure pelo nome do tipo, e não pelo arquivo.
:::

## O que se ganha e o que custa {#what-it-buys-and-what-it-costs}

A recompensa mais clara está nos testes. As regras só conhecem interfaces, então um teste pode entregar a elas um
repositório que guarda os produtos num dicionário. Os testes do scheduler e das regras de etiquetas rodam sem MongoDB,
RabbitMQ ou Docker. [Testar sem o mundo externo](/pt-BR/concepts/testing) mostra esses testes.

O custo é a tradução. Um produto existe duas vezes, como `Product` no Domain e como `ProductEntity` na Infrastructure, e
o repositório copia um no outro nos dois sentidos. Acrescente um campo a um produto, e você muda as duas classes e todo
lugar que faz a cópia. Para um programa que só guarda e mostra formulários, é cerimônia demais. Compensa quando há
regras que vale a pena proteger, e uma oferta que nunca pode perder o preço normal é uma delas.

<div class="deeper">

**Para ir mais fundo:** [Guardar dados no MongoDB](/pt-BR/concepts/documents) abre o lado da infraestrutura de um
produto. O [Mapa do projeto](/pt-BR/reference/project-map) lista todos os projetos e pastas, e
[Acrescente um endpoint](/pt-BR/contributing/add-an-endpoint) mostra em que camada vai cada peça de uma funcionalidade
nova.

</div>

## Para saber mais {#learn-more}

- Microsoft, [Common web application architectures](https://learn.microsoft.com/dotnet/architecture/modern-web-apps-azure/common-web-application-architectures)
- Robert C. Martin, [The Clean Architecture](https://blog.cleancoder.com/uncle-bob/2012/08/13/the-clean-architecture.html)
- Alistair Cockburn, [Hexagonal architecture](https://alistair.cockburn.us/hexagonal-architecture/)
