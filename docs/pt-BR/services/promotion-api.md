# Promotion API

::: tip Em resumo
A Promotion API tem dois endpoints: criar uma promoção e parar uma. Ela confere a requisição, grava um registro no
MongoDB e pronto. Ela nunca muda um preço e nunca envia uma mensagem. É por isso que uma oferta aparece alguns segundos
depois do clique, e por isso que "parar" faz algo menor do que o nome sugere.
:::

## O calendário de ofertas {#the-sale-calendar}

No escritório da loja de música há um calendário na parede. Quem planeja uma oferta escreve nele: "`MG-002`, 9
dólares, de agora até sexta". Escrever no calendário não muda nada nas prateleiras. A cada poucos segundos um colega
passa por ali, olha o que está na hora e avisa quem tem a impressora de etiquetas e quem tem os adesivos.

A Promotion API é a caneta e as regras para escrever. Ela recusa uma linha que não faz sentido, como duas ofertas das
mesmas cordas nos mesmos dias. O colega é o [Promotion worker](/pt-BR/services/promotion-worker).

Uma **promoção** é uma linha desse calendário, o registro gravado. Uma **oferta** é o que o visitante vê.

## Do que ela é feita {#what-it-is-made-of}

É o menor dos serviços. O
[`Program.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Promotion.Api/Program.cs)
prepara o MongoDB, os mesmos tokens de admin da [Product API](/pt-BR/services/api/) e os dois endpoints. Ela escuta na
porta 5110.

| Endpoint | Corpo | O que ele grava |
|---|---|---|
| `POST /promotions` | `stockcode`, `promotionalPrice`, `startDateUtc`, `endDateUtc` | Um registro novo em `Promotions` |
| `POST /promotions/stop` | `stockcode` | Um fim antecipado em um registro |

Os dois exigem um token de admin, que você obtém no [login](/pt-BR/services/api/login) da Product API. Os dois respondem
200 com corpo vazio. Não há endpoint que liste promoções. A área Admin descobre o que está em oferta a partir dos
próprios produtos.

O código não tem nada a ver com o RabbitMQ, embora o AppHost faça esta API esperar por ele no início. Dá para criar uma
promoção com o RabbitMQ parado.

## Criar uma promoção {#creating-a-promotion}

Primeiro o **validador** confere os campos sozinhos, sem o banco de dados:

| Campo | Regra |
|---|---|
| `stockcode` | 2 a 10 caracteres |
| `promotionalPrice` | Maior que 0 |
| `endDateUtc` | No futuro e depois de `startDateUtc` |

O início pode estar no passado. O formulário da área Admin envia a hora atual do navegador, que já é um instante atrás
quando chega, e o script de dados de exemplo usa "um minuto atrás" de propósito. Os dois significam "comece na próxima
oportunidade".

Depois o **handler** confere as regras da loja, que precisam do banco de dados:

```mermaid
flowchart TB
  A["Criar uma promoção"] --> B{"Outra promoção deste produto no mesmo período?"}
  B -- "sim" --> E1["400: há sobreposição"]
  B -- "não" --> C{"O produto existe?"}
  C -- "não" --> E2["400: não encontrado"]
  C -- "sim" --> D{"Está em oferta agora, e a nova começa agora?"}
  D -- "sim" --> E3["400: já está em oferta"]
  D -- "não" --> F["Grava a promoção"]
```

### Regra 1: sem sobreposição {#rule-1-no-overlap}

Dois períodos se sobrepõem quando cada um começa antes de o outro terminar. A consulta diz exatamente isso:

```csharp
.Match(p => p.Stockcode == stockcode && startDateUtc < p.EndDateUtc && endDateUtc > p.StartDateUtc)
```

Uma oferta que termina às 18:00 e outra que começa às 18:00 são permitidas, porque a comparação é "menor que", e não
"menor ou igual".

A consulta olha todas as promoções do produto, não importa o que aconteceu com elas. Isso tem um efeito colateral: uma
promoção que foi gravada mas nunca chegou às prateleiras continua bloqueando o seu período.
[Mensagens perdidas](/pt-BR/operations/lost-messages) mostra quando isso acontece e o que fazer.

### Regra 2: nenhuma oferta em cima de outra {#rule-2-no-sale-on-top-of-a-sale}

```csharp
if (product.WasPrice is { } wasPrice && request.StartDateUtc <= _timeProvider.GetUtcNow())
{
    throw new ProductAlreadyOnSaleException(request.Stockcode, product.Price, wasPrice);
}
```

Um produto em oferta tem o seu preço normal guardado em `WasPrice`. Uma segunda oferta por cima trocaria esse valor pelo
primeiro preço de oferta, e o preço normal se perderia.

A maioria dessas requisições já é barrada pela regra 1. Esta pega os momentos intermediários: uma oferta acabou de
terminar no calendário, e o preço ainda não voltou. Uma promoção que começa **mais tarde** é aceita, porque até lá a
oferta atual terá terminado.

::: details Mais fundo: o que essas verificações não pegam
**O preço não é comparado com o preço normal.** O formulário da área Admin recusa um preço de oferta que não seja menor.
A API não. Envie `"promotionalPrice": 500` para cordas que custam $12, e você recebe 200. Mais tarde o Promotion
worker publica a promoção, e tanto o Product worker quanto o Tagging worker a recusam com uma
`InvalidPromotionException` nos logs. A loja continua correta, e quem enviou a requisição nunca fica sabendo.

Uma verificação na criação ajudaria e não seria suficiente, porque um admin pode baixar o preço normal antes de a
promoção começar. Então a verificação dos workers precisa continuar de qualquer jeito.

**Duas requisições no mesmo instante podem passar as duas.** O handler procura uma sobreposição e grava depois. Se duas
requisições olham antes de qualquer uma gravar, as duas promoções são gravadas. O MongoDB não tem um índice que recuse
períodos sobrepostos. Se as duas começam na mesma passada, o Promotion worker pode publicar as duas, porque em geral a
primeira oferta ainda não está no produto quando ele olha a segunda. O Product worker se recusa a colocar uma segunda
oferta em um produto, então o preço continua certo. O Tagging worker não tem essa verificação, então o produto pode
mostrar dois selos **Save**.
[Duplicatas e conflitos](/pt-BR/beyond/duplicates-and-conflicts) trata desse tipo de brecha.
:::

## Parar uma promoção {#stopping-a-promotion}

Você envia um código de produto, não uma promoção. O handler descobre em qual promoção o produto está:

```csharp
var product = await _productRepository.GetByStockcodeAsync(request.Stockcode, cancellationToken)
    ?? throw new ProductNotFoundException(request.Stockcode);

if (product.PromotionId is not { } promotionId)
{
    throw new ProductNotOnSaleException(request.Stockcode);
}

// PromotionScheduler expires promotions whose end has passed.
await _promotionRepository.EndAsync(promotionId, _timeProvider.GetUtcNow(), cancellationToken);
```

Fonte: [`StopPromotionCommand.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Promotions/Commands/StopPromotionCommand.cs)

`EndAsync` traz o fim da promoção para este momento, e nada mais acontece aqui. Nenhum preço muda e nenhuma etiqueta
some. Na próxima passada, o Promotion worker encontra uma promoção cujo fim já passou, como se a sexta-feira tivesse
chegado, e o encerramento normal começa. Isso leva até cerca de dez segundos.

Assim, só existe um caminho para encerrar uma oferta. O que estiver certo ou errado em um encerramento vale igual para
uma oferta parada e para uma que chegou ao fim.

Três detalhes decorrem do código:

- **Parar só encurta.** A atualização só vale para uma promoção cujo fim ainda está por vir. Clicar em **Stop** duas
  vezes mantém o primeiro horário, e parar nunca consegue alongar uma oferta.
- **Funciona com ofertas que já estão no produto.** Uma promoção que começa amanhã ainda não está no produto, então a
  resposta é 400: "Product MG-002 is not on sale, so there is no promotion to stop." O projeto não tem como cancelar uma
  promoção agendada. [Acrescente um endpoint](/pt-BR/contributing/add-an-endpoint) constrói isso como exercício.
- **200 nem sempre significa que algo vai acontecer.** Se o fim da promoção já passou, `EndAsync` não encontra nada para
  mudar, e a resposta ainda é 200. Normalmente isso está certo, porque o encerramento está a caminho. Se a mensagem do
  encerramento se perdeu, **Stop** diz OK todas as vezes e a oferta continua.
  [Mensagens perdidas](/pt-BR/operations/lost-messages#a-lost-end-the-sale-stays) tem o conserto.

## Como são os erros {#what-the-errors-look-like}

Um campo que não passa no validador dá 400 com um objeto `errors`, uma entrada por campo. Uma regra da loja violada dá
400 com um `reason`:

```json
{
  "status": "Bad Request",
  "code": 400,
  "reason": "Product MG-002 is not on sale, so there is no promotion to stop.",
  "note": "See application log for stack trace."
}
```

::: details O Swagger descreve outro formato
Os dois endpoints declaram o resultado como `Results<Ok, ProblemDetails>`, então a página do Swagger lista
`ProblemDetails`, um formato padrão de erro, para as falhas. Nenhum dos dois o devolve. Os dois formatos acima vêm da
biblioteca de validação e do tratamento de exceções compartilhado.
[Endpoints REST](/pt-BR/reference/rest-endpoints) lista as respostas reais.
:::

<div class="deeper">

**Para ir mais fundo:** o [Promotion worker](/pt-BR/services/promotion-worker) continua a partir do que esta API gravou.
[Trabalho com hora marcada](/pt-BR/concepts/scheduled-work) compara este desenho com as alternativas.

</div>
