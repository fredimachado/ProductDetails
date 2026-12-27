# Comandos e handlers

::: tip Em resumo
Um comando é um pequeno objeto que diz o que deve acontecer. Um handler é a única classe que faz acontecer. Uma
requisição HTTP e uma mensagem do RabbitMQ acabam as duas como um comando aqui, então a regra para começar uma oferta
fica num lugar só, seja quem for que pediu. Esta página mostra um comando e o seu handler, o que fica entre os dois e
qual código passa por fora deles.
:::

## Um bilhete na bandeja {#a-slip-of-paper-in-the-tray}

Nos fundos da loja de música há uma bandeja. Quem quer mudar um preço escreve um bilhete: "Comece a oferta do `MG-001`,
$18.90, promoção 7." Põe na bandeja e segue com o seu dia.

O bilhete diz o que fazer. Não diz como, e não diz quem. A pessoa que cuida desse tipo de bilhete conhece os passos:
achar a etiqueta de preço, conferir que não há oferta nela, anotar o preço antigo, escrever o novo. Se esses passos
mudarem no mês que vem, o bilhete continua igual.

O bilhete é um **comando**. A pessoa é o **handler** dele. Em código, um comando é um objeto simples com um nome e alguns
valores, e um handler é uma classe com um método que o recebe.

## Um comando e o seu handler {#a-command-and-its-handler}

O comando que começa uma oferta se chama `AddPromotionPriceCommand`. É um record com quatro valores: a promoção, o código
do produto, o preço normal e o preço da oferta. O handler fica no mesmo arquivo, e isto é tudo o que ele faz:

```csharp
public async Task Handle(AddPromotionPriceCommand request, CancellationToken cancellationToken)
{
    var product = await _productRepository.GetByStockcodeAsync(request.Stockcode, cancellationToken)
        ?? throw new ProductNotFoundException(request.Stockcode);

    product.SetPromotionalPrice(request.PromotionalPrice, request.PromotionId);

    await _productRepository.UpdateAsync(product, cancellationToken);
}
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Products/Commands/AddPromotionPriceCommand.cs)

Carregar, mudar, salvar. A maioria dos handlers do projeto tem esses três passos. A decisão em si, se esta oferta é
permitida, fica um nível mais para dentro, em `Product.SetPromotionalPrice`. O handler busca o que a regra precisa e
guarda o que a regra decidiu.

O projeto tem oito comandos, e os nomes parecem uma lista do que a loja sabe fazer:

| Comando | Enviado por |
|---|---|
| `CreatePromotionCommand`, `StopPromotionCommand` | Promotion API |
| `AssignProductTagCommand`, `RemoveProductTagCommand` | Product API |
| `AddPromotionPriceCommand`, `ExpirePromotionPriceCommand` | Product worker |
| `AddPromotionTagsCommand`, `ExpirePromotionTagsCommand` | Tagging worker |

[Pasta com os comandos de promoção](https://github.com/fredimachado/ProductDetails/tree/main/src/ProductDetails.Domain/Promotions/Commands)

## O correio entre os dois {#the-post-office-between-them}

Quem envia nunca cria o handler. Entrega o comando ao [MediatR](https://github.com/jbogard/MediatR), uma biblioteca que
encontra o handler certo e o chama. Este é o Product worker, depois que chegou uma mensagem sobre uma oferta nova:

```csharp
var mediator = services.GetRequiredService<IMediator>();
await mediator.Send(new AddPromotionPriceCommand(
    message.PromotionId,
    message.Stockcode,
    message.Price,
    message.PromotionalPrice));
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Worker/Program.cs)

Um endpoint da Promotion API faz o mesmo com um `CreatePromotionCommand` montado a partir de uma requisição HTTP. Os
handlers não percebem a diferença. Eles não sabem nada de HTTP nem de RabbitMQ, e por isso um teste também pode chamar um
deles diretamente.

Um comando e uma mensagem se parecem, então aqui vai a diferença. Uma mensagem como `ProductPromotionMessage` afirma um
fato, "esta oferta começou", e qualquer número de programas pode escutar. Um comando é uma instrução com exatamente um
handler. O Product worker é o lugar onde um fato vira uma instrução.

`Send` espera. É uma chamada de método comum dentro de um programa, sem nada em fila nem guardado no caminho. Quando ela
volta, o handler terminou. Quando o handler lança uma exceção, ela sai pelo `Send`.

## Um lugar para acrescentar algo a todos {#one-place-to-add-something-for-all}

Como todo comando passa pelo MediatR, dá para pôr código em volta de todos eles. O MediatR chama isso de
[pipeline behavior](https://github.com/jbogard/MediatR/wiki/Behaviors). O projeto tem um, que escreve no log:

```csharp
var requestName = request.GetType().Name;

_logger.LogInformation("Started processing {RequestName} request.", requestName);
var response = await next();
_logger.LogInformation("Finished processing {RequestName} command.", requestName);

return response;
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Behaviors/RequestHandlerLoggingBehavior.cs)

`next()` roda o handler. Tudo o que vem antes acontece primeiro, tudo o que vem depois acontece por último. Nenhum
handler tem uma linha sobre isso, e um handler novo ganha isso de graça.

Se o handler lança uma exceção, a segunda linha nunca aparece. Então "Started" sem "Finished" no log significa que um
comando falhou. O motivo vem numa linha separada, escrita pelo código que captura a exceção. Num worker é o consumidor do
RabbitMQ, e numa API é o tratador de exceções.

Outros sistemas penduram mais coisas nesse gancho: uma medição de tempo, uma transação de banco, uma segunda tentativa
depois de uma falha. Nada disso existe aqui. Um comando que falha não é tentado de novo.

## Código que passa por fora dos handlers {#code-that-goes-around-the-handlers}

**Leituras.** As consultas [GraphQL](/pt-BR/concepts/graphql) vão direto aos repositórios. Uma leitura não muda nada e não
tem regra para proteger, então um comando só acrescentaria um arquivo. Você também não vai achar uma linha "Started
processing" para elas.

**Incluir e editar um produto.** Estes dois mudam dados e, mesmo assim, pulam o MediatR. Os endpoints chamam o repositório
por conta própria:

```csharp
var existing = await _productRepository.GetByStockcodeAsync(request.Stockcode, cancellationToken)
    ?? throw new ProductNotFoundException(request.Stockcode);
var revised = existing.Revise(request.Name, request.Description, request.Image, request.Price);

await _productRepository.UpdateAsync(revised, cancellationToken);
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/Products/Update/Endpoint.cs)

Isso é um handler em tudo, menos no nome: carregar, mudar, salvar. A regra continua segura, porque fica em
`Product.Revise`. O que você perde é a linha no log e a possibilidade de rodar a mesma ação a partir de outro lugar. Se um
dia uma importação noturna precisasse atualizar produtos, este código teria de mudar de lugar antes. Com um só chamador,
deixá-lo no endpoint é uma escolha razoável. Misturar os dois estilos num projeto tem o seu próprio custo, porque quem
chega precisa procurar em dois lugares.

## Quanto custa o intermediário {#what-the-indirection-costs}

Uma chamada direta a uma classe de handler também funcionaria e seria mais curta. Com o MediatR, "ir para a definição" em
`Send` leva à biblioteca, e não ao seu handler. Você procura pelo nome do comando. Por isso este projeto mantém um
comando e o seu handler no mesmo arquivo.

A biblioteca também tem uma licença. A versão 15 é gratuita para desenvolvimento e testes, e escreve um aviso no log de
que o uso em produção precisa de uma [chave de licença](https://mediatr.io/). O projeto não define nenhuma chave, então
espere esse aviso.

O que você ganha em troca? Quem envia não depende dos handlers, e há um só gancho em volta de todos os comandos. Num
projeto com oito comandos, você poderia ter os dois com menos, por exemplo com uma pequena interface sua. A biblioteca
está aqui porque você vai encontrar esse padrão em muitos códigos .NET.

::: details Todo programa conhece todos os handlers
`AddMediatR<AddPromotionPriceCommand>()` parece registrar um comando. Ele registra todos os handlers do projeto que
contém essa classe, que é o Domain inteiro. Então o Product worker também sabe tratar `CreatePromotionCommand`, embora
nada nele envie um.

Isso tem um efeito colateral. No ambiente Development, o .NET confere ao iniciar se conseguiria montar todas as classes
registradas. `CreatePromotionCommandHandler` precisa de um `TimeProvider`, o relógio, e o Product worker não registra
nenhum. Ele inicia mesmo assim, porque a descoberta de serviços que todo programa configura por meio dos
[service defaults](/pt-BR/services/apphost) por acaso registra um. Se um dia um worker falhar ao iniciar por causa de um
handler que ele não usa, é aqui que você deve olhar.
:::

<div class="deeper">

**Para ir mais fundo:** [Domínio e infraestrutura](/pt-BR/concepts/layers) mostra onde ficam as regras por trás dos
handlers. [Product worker](/pt-BR/services/product-worker) e [Tagging worker](/pt-BR/services/tagging-worker) passam
pelos seus comandos linha por linha, e [Duplicatas e conflitos](/pt-BR/beyond/duplicates-and-conflicts) pergunta o que
acontece quando um comando roda duas vezes.

</div>

## Para saber mais {#learn-more}

- MediatR, [Wiki](https://github.com/jbogard/MediatR/wiki)
- Refactoring Guru, [Command](https://refactoring.guru/pt-br/design-patterns/command) e
  [Mediator](https://refactoring.guru/pt-br/design-patterns/mediator), os dois padrões em si
- Martin Fowler, [CQRS](https://martinfowler.com/bliki/CQRS.html), a ideia de tratar leituras e mudanças de formas
  diferentes
