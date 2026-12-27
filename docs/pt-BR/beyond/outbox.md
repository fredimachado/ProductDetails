# O outbox

::: tip Em resumo
Vários programas daqui fazem duas coisas em sequência: salvam algo no MongoDB e depois contam ao RabbitMQ. Uma queda
entre as duas deixa uma mudança salva de que ninguém fica sabendo, ou o anúncio de uma que nunca aconteceu. Um outbox
fecha essa brecha: ele salva a mensagem junto com a mudança e a envia depois. Este projeto não tem outbox, mas a coleção
de promoções já está perto de ser um.
:::

## Duas coisas que deveriam acontecer juntas {#two-things-that-should-happen-together}

Quando uma oferta começa, Mia escreve "avisado" no calendário da loja e depois liga para o estoque. Se o telefone morre
entre as duas coisas, o calendário diz "avisado" e o estoque não sabe de nada. Ligar primeiro não ajuda. Se Mia é
interrompida depois da ligação, o calendário ainda diz "não avisado", e alguém liga uma segunda vez.

Nenhuma ordem é segura, porque o calendário e o telefone são duas coisas separadas. Isso se chama
[problema da escrita dupla](https://www.confluent.io/blog/dual-write-problem/) (dual write problem). O MongoDB e o
RabbitMQ também não conseguem dividir um passo "tudo ou nada".

## A brecha no Promotion worker {#the-gap-in-the-promotion-worker}

Quando chega a hora de uma promoção começar, o `PromotionScheduler` faz isto:

```csharp
await promotionRepository.SetPublishedDateAsync(promotion.PromotionId!, cancellationToken);
await publisher.Publish(new ProductPromotionMessage(
    promotion.PromotionId!,
    promotion.Stockcode,
    product.Price,
    promotion.PromotionalPrice,
    promotion.EndDateUtc));
```

Fonte: [`PromotionScheduler.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Promotions/PromotionScheduler.cs)

Ele marca primeiro e publica depois. Com essa escolha, uma mensagem é enviada uma vez ou nenhuma, e nunca duas. O
"nenhuma" fica assim:

| O que falha | O que sobra |
|---|---|
| A marca | Nada foi salvo nem enviado. A próxima passada tenta de novo. |
| Publicar um início | A promoção conta como publicada, mas o preço nunca muda. |
| Publicar um fim | A promoção conta como encerrada, mas o produto continua em oferta. |

Um erro em qualquer um dos passos também encerra o programa, porque o
[loop do worker](/pt-BR/services/promotion-worker) não captura nada. Alguém precisa iniciá-lo de novo antes que exista
uma próxima passada.

Os dois casos de "nenhuma" são difíceis de consertar pela área Admin:

- **Um início perdido.** Mia cria a promoção de novo e recebe um erro, porque a perdida ainda cobre aqueles dias. **Stop**
  também não ajuda: o produto não está em oferta.
- **Um fim perdido.** O produto continua a $9.00. **Stop** responde OK mas não muda nada, porque o fim já está no passado.
  Toda promoção seguinte para as cordas fica esperando, porque o scheduler nunca começa uma oferta num produto que ainda
  está em oferta.

## A brecha nos dois workers {#the-gap-in-the-two-workers}

O Product worker e o Tagging worker salvam a sua parte e depois publicam `ProductChangedMessage`, que faz a vitrine se
atualizar. Se essa publicação falha, o preço novo está salvo e certo, mas os navegadores abertos não o mostram até que
outra coisa provoque uma atualização ou o visitante recarregue a página.

O mesmo tipo de brecha custa uma oferta inteira num lugar e uma atualização de tela no outro. Essa diferença decide quanto
esforço cada uma merece.

## A resposta de costume {#the-usual-answer}

O padrão [transactional outbox](https://microservices.io/patterns/data/transactional-outbox.html) troca "salvar, depois
enviar" por "salvar a mudança e a mensagem num passo só". Um segundo pedaço de código, o **relay**, lê as mensagens
salvas, envia cada uma e a marca como enviada.

```mermaid
flowchart TB
  A["Handler"] -- "uma escrita" --> B[("Mudança + mensagem, não enviada")]
  C["Relay"] -- "primeiro: lê o que<br/>não foi enviado" --> B
  C -- "segundo: publica, espera o recibo" --> D["RabbitMQ"]
  C -- "terceiro: marca<br/>como enviada" --> B
```

Se o relay cai depois de publicar, ele envia a mesma mensagem de novo mais tarde. Então um outbox transforma "uma vez ou
nenhuma" em "pelo menos uma vez". Essa troca só é melhor quando todo consumidor aceita uma repetição, como explica
[Duplicatas e conflitos](/pt-BR/beyond/duplicates-and-conflicts).

## A coleção de promoções é quase um outbox {#the-promotions-collection-is-almost-an-outbox}

Olhe de novo para o Promotion worker. A Promotion API salva uma promoção com `PublishedDateUtc` vazio. Um programa em
segundo plano acha as que estão na hora, preenche a data e publica uma mensagem. Isso é um relay lendo um outbox, com os
dois últimos passos na ordem errada.

Trocar os dois exige mais uma mudança. Depois de uma queda entre publicar e marcar, a oferta já está valendo, e a regra
do scheduler, "espere enquanto o produto está em oferta", faria a promoção esperar por ela mesma. Então a regra precisa
antes reconhecer a própria oferta. É um esboço, que não está no repositório e depende de publisher confirms e de handlers
que aceitam uma repetição:

```csharp
// Not in the repository. Needs publisher confirms and handlers that accept a repeat.
if (product.PromotionId == promotion.PromotionId)
{
    await promotionRepository.SetPublishedDateAsync(promotion.PromotionId!, cancellationToken);
    continue;
}

// ... the waiting rule, as it is today ...

await publisher.Publish(new ProductPromotionMessage(
    promotion.PromotionId!,
    promotion.Stockcode,
    product.Price,
    promotion.PromotionalPrice,
    promotion.EndDateUtc));
await promotionRepository.SetPublishedDateAsync(promotion.PromotionId!, cancellationToken);
```

A troca só funciona com [publisher confirms](/pt-BR/beyond/durable-messaging#knowing-that-it-arrived). Sem eles,
"publicar" retorna antes que alguém saiba se o RabbitMQ tem a mensagem, e a marca voltaria a prometer algo desconhecido.

Um caso continua em aberto. Se o worker cai entre os dois passos e ainda está fora do ar quando a promoção acaba, o
scheduler encontra uma promoção que já acabou e não tem marca. Ele a pula, como uma que nunca começou, e nada encerra a
oferta. Então a passada que encerra ofertas também precisa procurar produtos cujo `PromotionId` é de uma promoção assim.

::: details Outro caminho: comparar em vez de anunciar
O scheduler já lê as duas coleções. A cada passada, ele poderia fazer outra pergunta: "quais produtos deveriam estar em
oferta agora, e quais estão?" Para cada diferença ele publicaria uma mensagem outra vez, por quantas passadas fossem
necessárias. Uma mensagem perdida se consertaria sozinha em segundos, e nenhuma marca seria necessária.

Contadores chamam isso de [reconciliação](https://en.wikipedia.org/wiki/Reconciliation_(accounting)), e ela combina com
regras que dependem só do estado atual. O custo é comparar todas as promoções atuais a cada passada, e ela precisa de
handlers que aceitem muitas repetições.
:::

## Um outbox para outras mudanças {#an-outbox-for-other-changes}

Para uma mudança num produto, não existe um registro à espera como a promoção. Há três jeitos comuns de acrescentar um no
MongoDB:

| Onde a mensagem espera | Do que precisa | O porém |
|---|---|---|
| No documento do próprio produto | Nada novo: o MongoDB grava um documento [por inteiro ou não grava](https://www.mongodb.com/docs/manual/core/write-operations-atomicity/) | `UpdateAsync` regrava o produto inteiro, então poderia apagar uma mensagem à espera |
| Numa coleção `Outbox` | Uma [transação](https://www.mongodb.com/docs/manual/core/transactions/) sobre duas coleções | Transações precisam de um replica set |
| Em lugar nenhum: um relay escuta os [change streams](https://www.mongodb.com/docs/manual/changeStreams/) do MongoDB | Um lugar para lembrar até onde leu | Change streams também precisam de um replica set |

Um [replica set](https://www.mongodb.com/docs/manual/replication/) é um grupo de servidores MongoDB com os mesmos dados. O
AppHost inicia um servidor único e isolado, onde uma transação falha. O Aspire consegue iniciar um
[replica set de um membro só](https://aspire.dev/integrations/databases/mongodb/mongodb-host/) para desenvolvimento, com
`WithReplicaSet()`, que ele ainda chama de experimental.

O NCafe evita a pergunta. Ele guarda toda mudança como um evento num event store, e o
[event store é o outbox](https://fredimachado.github.io/NCafe/pt-BR/concepts/outbox). O relay dele
[publica e depois confirma](https://fredimachado.github.io/NCafe/pt-BR/concepts/outbox#publish-then-acknowledge), e tenta
de novo quando o RabbitMQ está fora do ar.

## O que este projeto acrescentaria primeiro {#what-this-project-would-add-first}

1. **Handlers que aceitam uma repetição.** Sem eles, o próximo passo troca ofertas perdidas por adesivos em dobro.
2. **Confirms em quem publica e depois a troca no `PromotionScheduler`,** para os inícios e para os fins.
3. **Um `try` em volta de cada passada do loop,** para que uma publicação que falhou vá para o log e seja tentada de novo
   alguns segundos depois, em vez de encerrar o programa.

E só. `ProductChangedMessage` não precisa de outbox. Perder uma custa uma atualização de tela, e a próxima mudança ou o
próximo carregamento da página traz o preço certo.

<div class="deeper">

**Para ir mais fundo:** [Duplicatas e conflitos](/pt-BR/beyond/duplicates-and-conflicts) prepara os handlers para essa
mudança. [Promotion worker](/pt-BR/services/promotion-worker) percorre o scheduler como ele é hoje.

</div>
