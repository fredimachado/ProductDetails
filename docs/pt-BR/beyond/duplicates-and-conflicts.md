# Duplicatas e conflitos

::: tip Em resumo
Dois problemas diferentes terminam com o mesmo sintoma, um produto no estado errado. Uma duplicata é uma mensagem tratada
duas vezes. Um conflito são dois programas mudando o mesmo produto no mesmo instante: quem grava por último ganha, e a
outra mudança some. A primeira pede handlers que percebam uma repetição. O segundo pede um número de versão ou uma
atualização com condição.
:::

## Uma etiqueta de preço, duas pessoas {#one-shelf-label-two-people}

Mia leva a etiqueta das cordas para a mesa, para corrigir um erro no nome. Enquanto isso, um ajudante põe uma etiqueta
nova na prateleira: $9.00, antes $12.00. Aí Mia volta e põe a etiqueta corrigida no lugar. O erro sumiu, e a oferta
também. Ninguém fez nada de errado. Mia trabalhou com uma etiqueta de um minuto atrás.

O outro problema é um ajudante que encontra o mesmo bilhete duas vezes, "cole um adesivo Save nas cordas", e cola dois.

## A mesma mensagem duas vezes {#the-same-message-twice}

Isto é o que cada handler faz hoje se a sua mensagem chega uma segunda vez:

| Mensagem | Handler | Na segunda vez |
|---|---|---|
| Início | Product worker | Lança `ProductAlreadyOnSaleException`. O preço está certo. |
| Início | Tagging worker | Vê etiquetas desta promoção e retorna. Nada muda. |
| Fim | Product worker | Lança `InvalidWasPriceException`. O preço está certo. |
| Fim | Tagging worker | Não acha nada para desligar e salva as mesmas etiquetas. |

Nenhuma linha termina com um preço errado ou um adesivo em dobro. O Product worker chega lá com um erro, porque
`SetPromotionalPrice` recusa um produto que já está em oferta. O Tagging worker olha antes:

```csharp
// The scheduler can publish the same promotion twice.
if (productTag.Tags.Any(tag => tag.PromotionId == request.PromotionId))
{
    return;
}
```

Fonte: [`AddPromotionTagsCommand.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Tags/Commands/AddPromotionTagsCommand.cs)

Ele precisa olhar, porque acrescentar uma etiqueta nunca falha. A vitrine mostra até duas etiquetas **Save** embaixo de
um preço, então sem a verificação um visitante veria "Save $3.00" duas vezes.

Atrasada é pior que repetida. Uma cópia da mensagem de início que chega **depois** do fim da oferta encontra um produto
no preço normal, sem nenhuma etiqueta ligada daquela promoção. Os dois workers começam a oferta de novo, e nada vai
encerrá-la.

### De onde vem uma repetição {#where-a-repeat-comes-from}

O RabbitMQ entrega uma mensagem de novo quando um consumidor vai embora sem responder. Aqui a fila é apagada nesse mesmo
momento, então não há segunda entrega. As repetições vêm de quem envia. O Promotion worker publica uma promoção e depois
a marca. Se a marca falha, a próxima passada publica a mesma promoção de novo. E
[um segundo Promotion worker](/pt-BR/beyond/scaling) enviaria uma cópia de tudo.

Essas cópias não causam estrago, porque o scheduler nunca anuncia um início depois do fim da promoção. Cópias atrasadas
aparecem com filas que guardam as mensagens enquanto um worker está fora, como em
[Mensagens que sobrevivem](/pt-BR/beyond/durable-messaging). A verificação de uma oferta que já acabou precisa vir antes
dessa mudança.

### Handlers que aceitam uma repetição {#handlers-that-accept-a-repeat}

Um handler é **idempotente** quando rodá-lo duas vezes deixa o mesmo resultado que rodá-lo uma vez
([Wikipedia](https://en.wikipedia.org/wiki/Idempotence), em inglês). O jeito mais simples é olhar o estado guardado
antes de mudá-lo, como faz o Tagging worker. Para o preço, a mesma verificação e mais uma para cópias atrasadas ficariam
assim, num esboço que não está no repositório:

```csharp
// Not in the repository.
if (product.PromotionId == request.PromotionId)
{
    return; // This promotion is already applied.
}

if (request.EndDate <= timeProvider.GetUtcNow())
{
    return; // Too late: the sale is over.
}

product.SetPromotionalPrice(request.PromotionalPrice, request.PromotionId);
```

Com a primeira verificação, uma repetição não deixa mais um erro no log. Para a segunda, `EndDate` já está na mensagem.
O comando precisaria levá-la, e o handler precisaria do relógio. O Tagging worker também precisa da segunda verificação.
O comando dele já tem a data.

::: details O caso que essas duas verificações não pegam
Mia encerra uma oferta antes da hora, na terça em vez do domingo. O fim muda no banco de dados, mas a mensagem de início
ainda diz domingo. Uma cópia que chega na quarta passa nas duas verificações e começa a oferta de novo.

Para pegar esse caso, o produto precisa lembrar com quais promoções já terminou, por exemplo numa lista de IDs que o fim
da oferta vai preenchendo. A verificação vira "esta promoção está aplicada ou terminada?" e não depende mais do relógio.
:::

## A atualização perdida {#the-lost-update}

Agora a etiqueta na mesa. A Product API e o Product worker leem um produto, mudam na memória e gravam de volta. Quando os
dois se sobrepõem, isto pode acontecer:

```mermaid
sequenceDiagram
  participant A as Product API
  participant M as MongoDB
  participant W as Product worker
  A->>M: lê MG-002
  M-->>A: 12.00, sem oferta
  W->>M: lê MG-002
  M-->>W: 12.00, sem oferta
  W->>M: grava 9.00, antes 12.00, ID da promoção
  A->>M: grava nome novo, 12.00, sem preço anterior, sem ID da promoção
```

A gravação do fim leva tudo o que a API sabia, não só o nome:

```csharp
await Db.Update<ProductEntity>()
    .Match(p => p.Stockcode == product.Stockcode)
    .ModifyWith(entity)
    .ExecuteAsync(cancellationToken);
```

Fonte: [`ProductRepository.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Data/Products/ProductRepository.cs)

`ModifyWith` põe em cada campo do produto o valor que está em `entity`, inclusive nos vazios. Então a oferta é apagada, e
os rastros dela ficam:

- As cordas voltam a custar $12.00, mas a etiqueta **Save** continua lá até o fim da promoção.
- **Stop** responde que o produto não está em oferta.
- No fim, o Product worker não encontra oferta para encerrar e lança `InvalidWasPriceException`.

Na outra ordem, a gravação do worker apaga o nome novo de Mia. O intervalo entre ler e gravar dura só duas idas ao banco
de dados, então isso é raro. Problemas raros desse tipo são os mais difíceis de explicar depois.

::: details Um formulário antigo na tela de Mia não é o problema
O formulário de edição pode estar aberto há uma hora, e em geral tudo bem. A API lê o produto de novo quando Mia clica em
**Save product**, e `Revise` trata o preço do formulário como o preço normal. Se uma oferta começou nesse meio-tempo, ele
mantém o preço de oferta e muda só o preço "antes".

Dois admins com o mesmo formulário aberto sobrescrevem, sim, o nome e a descrição um do outro, porque o formulário envia
todos os campos. Nada avisa o segundo.
:::

## Dois jeitos de evitar {#two-ways-to-prevent-it}

### Grave só o que você muda, com uma condição {#write-only-what-you-change-with-a-condition}

O MongoDB muda um documento num passo só, e uma atualização pode levar uma condição. O worker poderia gravar os seus três
campos, e só se o produto ainda estivesse como a regra espera:

```csharp
// Not in the repository.
var result = await Db.Update<ProductEntity>()
    .Match(p => p.Stockcode == stockcode && p.WasPrice == null && p.Price == regularPrice)
    .Modify(p => p.Price, salePrice)
    .Modify(p => p.WasPrice, regularPrice)
    .Modify(p => p.PromotionId, promotionId)
    .ExecuteAsync(cancellationToken);

var applied = result.ModifiedCount == 1;
```

O projeto já faz isso em um lugar. `EndAsync` só muda o fim de uma promoção se o novo fim for mais cedo, então encerrar
duas vezes mantém o primeiro horário.

Isso só ajuda se a API também parar de gravar o produto inteiro. Todos que gravam precisam seguir a regra, e cada tipo de
mudança precisa da sua própria atualização.

### Um número de versão {#a-version-number}

A resposta geral é a [concorrência otimista](https://en.wikipedia.org/wiki/Optimistic_concurrency_control). Cada produto
ganha uma versão. Toda gravação diz qual versão leu, e só passa se essa ainda for a atual:

```csharp
// Not in the repository. The entity carries product.Version + 1.
var result = await Db.Update<ProductEntity>()
    .Match(p => p.Stockcode == product.Stockcode && p.Version == product.Version)
    .ModifyWith(entity)
    .ExecuteAsync(cancellationToken);

if (result.MatchedCount == 0)
{
    throw new ProductConflictException(product.Stockcode);
}
```

Quem chega em segundo descobre que algo mudou. O worker pode ler o produto de novo e refazer o trabalho na hora. A API
pode fazer o mesmo, ou responder [409 Conflict](https://developer.mozilla.org/docs/Web/HTTP/Reference/Status/409) e deixar
Mia olhar. Se a versão também viaja até o formulário de edição e volta, dois admins não se sobrescrevem mais sem
perceber.

Os produtos que já estão guardados não têm o campo `Version`, e um campo ausente não é igual a 0. Uma
[migração](/pt-BR/services/db-migration) precisa acrescentá-lo antes.

## Mais duas disputas {#two-more-races}

**Etiquetas.** Salvar etiquetas também é ler, combinar e gravar. Se Mia acrescenta **Best Seller** enquanto o Tagging
worker encerra uma oferta, a requisição de Mia pode ter uma cópia das etiquetas em que **Save** ainda está ligada, e
gravá-la de volta. O produto fica então com uma etiqueta **Save** no preço normal. Uma versão em `ProductTags` também
resolve isso.

**Promoções sobrepostas.** A Promotion API procura uma sobreposição e depois insere. Duas requisições no mesmo instante
podem não encontrar nada. O MongoDB não ajuda com um índice, porque um índice único compara valores, não períodos. Se
a segunda começa mais tarde, ela espera a primeira oferta acabar, e aí pode começar quando Mia já não conta com ela. Se
as duas começam na mesma passada, o Promotion worker pode anunciar as duas. O Product worker recusa a segunda, mas o
produto mostra duas etiquetas **Save**. A solução de costume é dar às duas requisições algo em que colidir, como uma
versão num documento por produto.

## O que este projeto acrescentaria primeiro {#what-this-project-would-add-first}

1. **A verificação "já acabou"** nos dois handlers de início, e a "já aplicada" no Product worker. São poucas linhas
   cada uma, fáceis de testar com os fakes que existem. Filas que guardam as mensagens dependem delas.
2. **Um `Version` em `Products`,** com uma nova tentativa no Product worker.
3. **O mesmo em `ProductTags`.**

<div class="deeper">

**Para ir mais fundo:** o NCafe tem as duas metades funcionando: [handlers que aceitam uma
repetição](https://fredimachado.github.io/NCafe/pt-BR/concepts/idempotency#how-each-handler-does-it) e
[versões com uma resposta 409](https://fredimachado.github.io/NCafe/pt-BR/concepts/concurrency#optimistic-concurrency),
incluindo [conflitos dentro de handlers de
mensagem](https://fredimachado.github.io/NCafe/pt-BR/concepts/concurrency#conflicts-inside-message-handlers).

</div>
