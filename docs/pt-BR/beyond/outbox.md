# O outbox

::: tip Em resumo
Vários programas daqui fazem duas coisas em sequência: salvam algo no MongoDB e depois contam ao RabbitMQ. Uma queda
entre as duas deixa uma mudança salva de que ninguém fica sabendo. Um outbox fecha essa brecha: ele salva a mensagem
junto com a mudança e a envia depois. Este projeto não tem um outbox separado, mas o Promotion worker já trata a coleção
de promoções como um.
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
await publisher.Publish(new ProductPromotionMessage(
    promotion.PromotionId!,
    promotion.Stockcode,
    product.Price,
    promotion.PromotionalPrice,
    promotion.EndDateUtc));
await promotionRepository.SetPublishedDateAsync(promotion.PromotionId!, cancellationToken);
```

Fonte: [`PromotionScheduler.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Promotions/PromotionScheduler.cs)

Ele publica primeiro e marca depois. A brecha entre as duas linhas continua lá, mas com essa ordem nada cai nela para
sempre:

| O que falha | O que sobra |
|---|---|
| Publicar | Nada foi enviado nem marcado. A próxima passada tenta de novo. |
| Marcar um início | A mensagem saiu. A próxima passada a publica de novo, ou só grava a marca se a oferta já está no produto. |
| Marcar um fim | A mensagem saiu. A próxima passada a publica de novo, e os handlers não encontram mais nada para desfazer. |

Um erro em qualquer um dos passos encerra a passada, não o programa. O
[loop do worker](/pt-BR/services/promotion-worker) o escreve no log e começa a próxima passada alguns segundos depois.

Assim, uma mensagem é enviada uma vez ou mais de uma. Marcar primeiro significaria uma vez ou nenhuma, e o "nenhuma" é
difícil de consertar pela área Admin:

- **Um início perdido.** Mia cria a promoção de novo e recebe um erro, porque a perdida ainda cobre aqueles dias. **Stop**
  também não ajuda: o produto não está em oferta.
- **Um fim perdido.** O produto continua a $9.00. **Stop** responde OK mas não muda nada, porque o fim já está no passado.
  Toda promoção seguinte para as cordas fica esperando, porque o scheduler nunca começa uma oferta num produto que ainda
  está em oferta.

Os dois ainda podem acontecer quando um worker está fora do ar na hora em que a mensagem dele passa. A ordem no
scheduler só garante que quem envia não acrescente perdas próprias.
- **Um fim perdido.** O produto continua a $9.00. **Stop** responde OK mas não muda nada, porque o fim já está no
  passado. Toda promoção seguinte para as cordas fica esperando, porque o scheduler nunca começa uma oferta num produto
  que ainda está em oferta.

## A brecha nos dois workers {#the-gap-in-the-two-workers}

O Product worker e o Tagging worker salvam a sua parte e depois publicam `ProductChangedMessage`, que faz a vitrine se
atualizar. Se essa publicação falha, o preço novo está salvo e certo, mas os navegadores abertos não o mostram até que
outra coisa provoque uma atualização ou o visitante recarregue a página. Inverter os dois passos não resolve aqui. Os
navegadores receberiam a ordem de atualizar antes de o preço novo estar salvo.

Uma mensagem perdida custa uma oferta inteira num lugar e uma atualização de tela no outro. Essa diferença decide quanto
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

## A coleção de promoções funciona como um outbox {#the-promotions-collection-works-like-an-outbox}

Olhe de novo para o Promotion worker. A Promotion API salva uma promoção com `PublishedDateUtc` vazio. Um programa em
segundo plano acha as que estão na hora, publica uma mensagem e preenche a data. Isso é um relay lendo um outbox. A
própria promoção é a mensagem que espera, e a data dela é a marca de "enviada".

Dois detalhes fazem isso funcionar. O primeiro é o recibo. Quem publica pede
[confirms](/pt-BR/beyond/durable-messaging#knowing-that-it-arrived) ao RabbitMQ, então o `Publish` só retorna quando o
RabbitMQ está com a mensagem. Sem eles, a marca prometeria algo que ninguém sabe.

O segundo é uma verificação da própria oferta. Depois de uma queda entre publicar e marcar, a oferta já está valendo, e
a regra "espere enquanto o produto está em oferta" faria a promoção esperar por ela mesma. Então o scheduler procura
antes a própria oferta:

```csharp
// An earlier pass published it and failed to mark it. Without the mark, the sale would never expire.
if (product.PromotionId == promotion.PromotionId)
{
    await promotionRepository.SetPublishedDateAsync(promotion.PromotionId!, cancellationToken);
    continue;
}
```

Essa verificação vem antes da que olha o fim do período. Suponha que o worker caia entre os dois passos e só volte
depois do fim da promoção. A primeira passada encontra a oferta no produto e grava a marca. A passada seguinte vê uma
promoção marcada cujo tempo acabou, e encerra a oferta.

O que um outbox não consegue é enxergar além do RabbitMQ. A marca diz que o RabbitMQ está com a mensagem, não que um
worker a recebeu. As filas daqui somem quando o worker delas para, então esse último trecho precisa de
[mensagens que sobrevivem](/pt-BR/beyond/durable-messaging).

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

1. **Filas que sobrevivem ao worker,** para as duas mensagens de promoção. O scheduler já repete o que o RabbitMQ não
   recebeu. O que um worker parado perde é a perda que sobra, e
   [Mensagens que sobrevivem](/pt-BR/beyond/durable-messaging) percorre essa mudança.
2. **Uma comparação como a de cima,** se uma mensagem perdida deve se consertar sem ninguém por perto.

`ProductChangedMessage` não precisa de outbox. Perder uma custa uma atualização de tela, e a próxima mudança ou o
próximo carregamento da página traz o preço certo. Um outbox valeria a pena com a primeira mensagem que não tem um
registro à espera por trás dela e cuja perda custa alguma coisa, como um pedido.

<div class="deeper">

**Para ir mais fundo:** [Duplicatas e conflitos](/pt-BR/beyond/duplicates-and-conflicts) mostra o que cada handler faz
com uma repetição. [Promotion worker](/pt-BR/services/promotion-worker) percorre o scheduler inteiro.

</div>
