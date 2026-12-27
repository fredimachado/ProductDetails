# Tagging worker

::: tip Em resumo
O Tagging worker coloca as etiquetas **Save** e **Flash Deal** nos produtos e as desliga quando a oferta termina. Ele
ouve as mesmas duas mensagens que o Product worker e não sabe nada sobre ele. Esta página mostra como ele calcula a
economia, como decide que uma oferta é relâmpago e por que nunca apaga uma etiqueta.
:::

## A pessoa com os adesivos {#the-person-with-the-stickers}

Outro colega da loja de música tem o rolo de adesivos amarelos e vermelhos. Quando chega o aviso "as cordas estão em
oferta", ele escreve **Save $3.00** em um amarelo e o cola. Se a oferta é curta, cola também um vermelho, **Flash Deal**.

Todo adesivo tem o número da oferta no verso. Quando chega o aviso "aquela oferta acabou", ele procura os adesivos com
esse número e os vira, com o lado em branco para fora. O adesivo **Best Seller** ele não toca, porque não foi uma oferta
que o colocou ali.

Ele não conversa com a pessoa da impressora de etiquetas. Em um dia movimentado, o adesivo pode aparecer alguns segundos
antes do preço novo, ou depois.

## O registro de etiquetas {#the-tag-record}

As etiquetas não fazem parte do produto. Cada produto tem no máximo um documento na coleção `ProductTags`, e todas as
etiquetas dele ficam em uma lista ali:

```json
{
  "Stockcode": "MG-002",
  "Tags": [
    {
      "Kind": "Promotion",
      "Category": "Save",
      "PromotionId": "665f1c2ab7e4d90c1f3a7b21",
      "IsEnabled": true,
      "Value": 3
    }
  ]
}
```

| Etiqueta | `Kind` | Quem coloca | `Value` |
|---|---|---|---|
| `Save` | `Promotion` | Este worker | A economia |
| `FlashDeal` | `Promotion` | Este worker | vazio |
| `New`, `BestSeller`, `Clearance` | `Information` | Um admin, pela [Product API](/pt-BR/services/api/products-and-tags) | vazio |

`PromotionId` é o número no verso do adesivo. A etiqueta de um admin tem um texto vazio ali.

## Como ele inicia {#how-it-starts}

O seu [`Program.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Tagging.Worker/Program.cs)
é o do [Product worker](/pt-BR/services/product-worker) com outros comandos dentro. Ele assina as mesmas duas mensagens
com o seu próprio prefixo, então o RabbitMQ lhe dá filas próprias:

| Mensagem | Fila | Comando |
|---|---|---|
| `ProductPromotionMessage` | `tagging-worker/promotion.product_promotion_message` | `AddPromotionTagsCommand` |
| `ProductPromotionExpiredMessage` | `tagging-worker/promotion.product_promotion_expired_message` | `ExpirePromotionTagsCommand` |

Depois de cada comando ele publica `ProductChangedMessage`, para que as vitrines abertas carreguem os produtos de novo.

## Uma oferta começa {#a-sale-begins}

```csharp
if (request.PromotionalPrice >= request.Price)
{
    throw new InvalidPromotionException(request.PromotionId, request.Price, request.PromotionalPrice);
}

var productTag = await _tagRepository.GetByStockcodeAsync(request.Stockcode, cancellationToken)
    ?? new ProductTag(request.Stockcode, []);

// The scheduler can publish the same promotion twice.
if (productTag.Tags.Any(tag => tag.PromotionId == request.PromotionId))
{
    return;
}

productTag.AddSaveTag(request.PromotionId, request.Price, request.PromotionalPrice);

if (request.EndDate.Subtract(DateTimeOffset.UtcNow).Days <= FlashDealDurationInDays)
{
    productTag.AddFlashDealTag(request.PromotionId);
}

await _tagRepository.SaveAsync(productTag, cancellationToken);
```

Fonte: [`AddPromotionTagsCommand.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Tags/Commands/AddPromotionTagsCommand.cs)

1. **Confere os preços.** Uma "oferta" que não é mais barata é recusada. O Product worker recusa a mesma promoção com a
   verificação dele, então nem o preço nem as etiquetas mudam.
2. **Carrega as etiquetas** ou começa uma lista vazia.
3. **Para aqui se as etiquetas já estão lá.** O Promotion worker pode publicar a mesma promoção de novo quando não
   conseguiu anotar que já a tinha publicado. A segunda mensagem não pode acrescentar um segundo adesivo.
4. **Acrescenta a economia**: preço normal menos preço de oferta, os dois vindos da mensagem. O worker nem lê o produto.
5. **Acrescenta Flash Deal** se a oferta é curta.
6. **Grava.**

### O que conta como oferta relâmpago {#what-counts-as-a-flash-deal}

`FlashDealDurationInDays` é 1, e a comparação é "menor ou igual". Você poderia esperar "até um dia", e não é isso que
significa. `Days`, em um intervalo de tempo do .NET, é o número de dias **inteiros**, com o resto cortado
([Microsoft Learn](https://learn.microsoft.com/dotnet/api/system.timespan.days)):

| Tempo restante quando a mensagem chega | `Days` | Oferta relâmpago? |
|---|---|---|
| 5 horas | 0 | Sim |
| 30 horas | 1 | Sim |
| 47 horas e 59 minutos | 1 | Sim |
| 48 horas | 2 | Não |

Então uma oferta relâmpago é uma oferta com **menos de dois dias** restantes. É por isso que os dados de exemplo usam 47
horas nas três ofertas relâmpago.

Duas consequências:

- **O que conta é o tempo restante, não a duração da oferta.** Uma oferta planejada para uma semana, cujo início foi
  anunciado com atraso porque o Promotion worker ficou seis dias parado, vira oferta relâmpago.
- **A decisão é tomada uma vez.** Uma oferta de uma semana não vira relâmpago no último dia. Nada olha para ela de novo
  até o fim.

## Uma oferta termina {#a-sale-ends}

O handler carrega as etiquetas do produto, desliga as que têm o número da promoção e grava:

```csharp
internal void DisableTags(string promotionId)
{
    foreach (var tag in Tags.Where(t => t.PromotionId == promotionId))
    {
        tag.IsEnabled = false;
    }
}
```

O encerramento de uma promoção que não deixou etiquetas não muda nada. Se o produto não tem nenhum registro de etiquetas,
o worker escreve "Product tag not found for stockcode" como aviso. Nos dois casos a mensagem conta como tratada.

## Desligada, não apagada {#switched-off-not-deleted}

Uma etiqueta com `IsEnabled: false` continua no banco de dados e fica de fora de toda leitura. O repositório faz isso em
um só lugar, então nem o worker nem a Product API conseguem mostrar uma etiqueta dessas por engano.

Mesmo assim, o registro não cresce para sempre. Gravar combina a lista antiga com a nova em
[`ProductTagEntity`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Tags/ProductTagEntity.cs):
uma etiqueta gravada dá lugar a uma que chega com o mesmo tipo e a mesma categoria.

```mermaid
stateDiagram-v2
  state "Ligada" as On
  state "Desligada" as Off
  [*] --> On: uma oferta começa
  On --> Off: a oferta termina
  Off --> On: a próxima oferta a substitui
```

Então, depois de uma oferta, a última etiqueta **Save** continua lá, com a promoção e o valor dela. Isso ajuda quando você
quer saber o que aconteceu. Não é um histórico, porque a próxima oferta a substitui. Para um histórico de verdade, você
gravaria cada mudança separadamente.
[Acrescente uma mensagem e um consumidor](/pt-BR/contributing/add-a-message) constrói um pequeno, para os preços.

::: details Mais fundo: quando um produto ganha dois selos Save
O worker procura etiquetas da **mesma** promoção antes de acrescentar alguma. Ele não procura uma etiqueta **Save** de
outra. Normalmente isso basta, porque só chega uma oferta por vez. Dois casos quebram essa regra:

- Duas promoções sobrepostas passaram no mesmo instante pela verificação da
  [Promotion API](/pt-BR/services/promotion-api).
- A mensagem de fim de uma oferta nunca chegou a este worker. A etiqueta **Save** antiga ainda está ligada quando a
  próxima oferta começa.

A lista fica com duas etiquetas **Save** ligadas, e a vitrine mostra os dois selos. A API calcula o valor a partir dos
preços atuais, então os dois mostram até o mesmo número. Quando a oferta atual termina, só a etiqueta com o número dela
é desligada. A outra continua ligada.
:::

::: details Mais fundo: ele não confere se o produto existe
O Product worker recusa uma mensagem sobre um produto que não existe. Este worker cria um registro de etiquetas para ele.
Isso não causa dano, já que ninguém pede as etiquetas de um produto que não está na lista. O Promotion worker também pula
promoções de produtos desconhecidos, então na prática a mensagem nunca é enviada.
:::

## Quando ele falha {#when-it-fails}

Como em todo consumidor daqui, um erro significa uma entrada no log e uma mensagem descartada, sem nova tentativa. O
resultado visível é mais leve que no Product worker: uma oferta com o preço certo e sem selo, ou um selo **Save** que
continua depois da oferta. [Mensagens perdidas](/pt-BR/operations/lost-messages) explica como consertar os dois.

<div class="deeper">

**Para ir mais fundo:** [O lado GraphQL](/pt-BR/services/api/graphql) mostra como uma etiqueta vira o texto de um selo.
[Um evento, vários consumidores](/pt-BR/concepts/fan-out) explica por que preço e etiquetas são dois programas.

</div>
