# Product worker

::: tip Em resumo
O Product worker é o único programa que coloca e tira um preço de oferta. Ele espera duas mensagens. Com "uma promoção
começou", põe o preço de oferta no produto e guarda o preço normal ao lado. Com "uma promoção terminou", põe o preço
normal de volta. A maior parte do código trata de recusar: uma oferta em cima de outra, uma oferta que custa mais e um
encerramento que pertence a outra oferta.
:::

## A pessoa com a impressora de etiquetas {#the-person-with-the-label-printer}

Um colega na loja de música ouve "as cordas estão em oferta por 9 dólares". Ele imprime uma nova etiqueta de preço:
$9.00 em números grandes e $12.00 em números pequenos, riscado. No verso, anota um número: a linha do calendário de
ofertas de onde veio essa etiqueta.

Mais tarde ele ouve "a oferta da linha 7 acabou". Ele vira a etiqueta. Se diz 7, o preço riscado volta a ser o preço. Se
diz 8, ele não mexe, porque a essa altura há outra oferta no ar, e a etiqueta dela precisa ficar.

Essas três partes são três campos de um produto:

| Campo | Fora de oferta | Em oferta |
|---|---|---|
| `Price` | O preço normal | O preço de oferta |
| `WasPrice` | vazio | O preço normal |
| `PromotionId` | vazio | A promoção que definiu este preço |

`Price` é sempre o que o cliente paga. Um produto está em oferta exatamente quando `WasPrice` está preenchido.

## Como ele inicia {#how-it-starts}

O worker não tem um laço próprio nem endereço web. O seu
[`Program.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Worker/Program.cs) liga dois
tipos de mensagem ao código que roda para cada um. Este é o de um encerramento:

```csharp
.Subscribe<ProductPromotionExpiredMessage>(async (services, message) =>
{
    var mediator = services.GetRequiredService<IMediator>();
    await mediator.Send(new ExpirePromotionPriceCommand(message.PromotionId, message.Stockcode));
    await services.GetRequiredService<IBusPublisher>().Publish(new ProductChangedMessage(message.Stockcode));
});
```

O de um início é igual e envia um `AddPromotionPriceCommand`. Então cada handler faz duas coisas: altera o produto e
depois anuncia que ele mudou. O anúncio vai para a
[Product API](/pt-BR/services/api/live-updates), que diz às vitrines abertas para carregar os produtos de novo.

Cada tipo de mensagem tem a sua própria fila:

| Mensagem | Fila |
|---|---|
| `ProductPromotionMessage` | `productdetails-worker/promotion.product_promotion_message` |
| `ProductPromotionExpiredMessage` | `productdetails-worker/promotion.product_promotion_expired_message` |

O [Tagging worker](/pt-BR/services/tagging-worker) tem duas filas próprias para as mesmas mensagens, então cada worker
recebe todas elas. [Um evento, vários consumidores](/pt-BR/concepts/fan-out) explica a ideia.

## Uma oferta começa {#a-sale-begins}

```mermaid
flowchart TB
  M["ProductPromotionMessage"] --> A{"O produto existe?"}
  A -- "não" --> X["Erro no log, mensagem descartada"]
  A -- "sim" --> B{"Já está em oferta?"}
  B -- "sim" --> X
  B -- "não" --> C{"O preço de oferta é menor que o atual?"}
  C -- "não" --> X
  C -- "sim" --> D["Troca os preços e grava"]
  D --> E["Publica ProductChangedMessage"]
```

O handler carrega o produto, chama um método nele e o grava. As regras estão nesse método:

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

Fonte: [`Product.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Products/Product.cs)

A primeira verificação protege o preço normal. Digamos que as cordas custem $12 e estejam em oferta por $9. Uma
segunda oferta a $8 guardaria $9 como preço anterior. Quando ela terminasse, as cordas custariam $9 para sempre,
e ninguém saberia dizer quanto custavam antes.

Ela também torna inofensiva uma mensagem repetida. O Promotion worker marca uma promoção depois que o RabbitMQ está com
a mensagem. Se essa marca falha, a passada seguinte pode publicar a promoção de novo. A segunda mensagem encontra o
produto em oferta e é recusada.

Antes de uma mensagem ser enviada, outros já olharam. A Promotion API confere se o produto existe, se não está em oferta
e se custa mais que o preço de oferta. O Promotion worker confere de novo as duas primeiras coisas. Este worker confere
as três mesmo assim, porque o tempo passa nesse meio. O que vale é o produto que está no banco quando a mensagem chega,
não o produto como era quando alguém preencheu um formulário.

::: details O preço normal da mensagem não é usado
A mensagem leva `Price`, o preço normal no momento do anúncio. O comando o copia, e o handler nunca o lê. Ele usa o preço
gravado no produto naquele instante. Se um admin mudar o preço normal no segundo entre os dois, é o mais novo que vai
parar em `WasPrice`, e é isso que você quer. O Tagging worker, sim, usa o `Price` da mensagem.
:::

## Uma oferta termina {#a-sale-ends}

```csharp
internal bool DisablePromotionalPrice(string promotionId)
{
    // PromotionId is null for sales applied before products recorded it; those revert as before.
    if (PromotionId is not null && PromotionId != promotionId)
    {
        return false;
    }

    if (WasPrice is null || WasPrice.Value <= 0)
    {
        throw new InvalidWasPriceException(Stockcode, WasPrice);
    }

    Price = WasPrice.Value;
    WasPrice = null;
    PromotionId = null;
    return true;
}
```

Os três resultados possíveis:

| O produto está | Resultado |
|---|---|
| Nesta promoção | O preço normal volta |
| Em outra promoção | Nada muda, e um aviso vai para o log |
| Fora de oferta | Uma `InvalidWasPriceException` no log. Nada muda |

A segunda linha é a razão do número no verso da etiqueta. Sem ele, uma mensagem de fim atrasada, de uma oferta antiga,
encerraria a oferta que está no ar agora.

Um admin pode ter mudado o preço normal durante a oferta. Nesse caso `WasPrice` guarda o novo, e é para ele que o produto
volta. [Produtos e tags](/pt-BR/services/api/products-and-tags) mostra esse lado.

Mesmo quando nada mudou porque há outra oferta no ar, o worker ainda publica `ProductChangedMessage`. As vitrines buscam
a lista mais uma vez e a encontram igual.

## Quando uma mensagem é recusada {#when-a-message-is-refused}

Toda recusa acima é uma exceção. O código de mensageria a captura, escreve "Error while handling message." no log com o
motivo e diz ao RabbitMQ para descartar a mensagem. Não há nova tentativa.

Para uma regra violada, isso está certo. Um preço de oferta acima do preço normal estará igualmente errado daqui a um
minuto. Para um problema passageiro, é uma perda. Se o MongoDB não responde quando a mensagem chega, a oferta nunca
recebe o seu preço, embora uma segunda tentativa um minuto depois tivesse funcionado. O código trata os dois casos do
mesmo jeito.

O outro worker não percebe. Se este falha e o Tagging worker dá certo, o produto ganha um selo **Save** com o preço
normal. [Mensagens perdidas](/pt-BR/operations/lost-messages) mostra como ver e consertar isso, e
[Mensagens que sobrevivem](/pt-BR/beyond/durable-messaging), como separar os dois tipos de falha.

::: details Mais fundo: gravado, mas não anunciado
Gravar e anunciar também são dois passos aqui. Se o worker grava o produto e o RabbitMQ falha antes de
`ProductChangedMessage` sair, o preço está certo no banco e as vitrines abertas não são avisadas. Elas mostram o preço
antigo até o próximo sinal, ou até alguém recarregar a página. A mensagem conta como falha e é descartada, o que não
causa mais nenhum dano, porque o trabalho dela já estava feito.
:::

::: details Mais fundo: dois programas gravam o mesmo produto
Este worker e a Product API alteram produtos do mesmo jeito: leem o registro inteiro e gravam todos os campos de volta.
Se um admin salva um produto no mesmo instante, vale a última gravação, e a outra mudança some. O worker trata uma
mensagem de cada tipo por vez, mas nada o coordena com a API.
[Duplicatas e conflitos](/pt-BR/beyond/duplicates-and-conflicts) mostra a correção.
:::

<div class="deeper">

**Para ir mais fundo:** o [Tagging worker](/pt-BR/services/tagging-worker) faz a outra metade do mesmo evento.
[Acompanhe uma promoção](/pt-BR/guide/follow-a-promotion) mostra como as metades se juntam na tela.

</div>
