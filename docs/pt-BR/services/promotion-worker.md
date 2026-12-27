# Promotion worker

::: tip Em resumo
O Promotion worker é o relógio da loja. A cada dez segundos ele lê as promoções gravadas, anuncia as que terminaram e
depois as que começaram. Ele mesmo não muda nenhum preço nem etiqueta. Esta página percorre uma passada e olha de perto
uma decisão dela: o worker envia o anúncio primeiro e só depois marca a promoção como anunciada.
:::

## A pessoa que confere o calendário {#the-person-who-checks-the-calendar}

Na loja de música, alguém passa pelo calendário de ofertas a cada dez segundos com um lápis na mão. Duas perguntas,
sempre na mesma ordem. Alguma oferta terminou? Então avisa "a oferta do cabo acabou" e risca a linha. Alguma oferta
começou? Então avisa "o cabo está em oferta" e marca como iniciada.

Essa pessoa nunca toca em uma prateleira. Os colegas com a impressora de etiquetas e com os adesivos ouvem o aviso e
fazem a parte deles. São o [Product worker](/pt-BR/services/product-worker) e o
[Tagging worker](/pt-BR/services/tagging-worker).

Ninguém clica em um botão quando uma oferta termina à meia-noite, então alguma parte do sistema precisa olhar as horas.
[Trabalho com hora marcada](/pt-BR/concepts/scheduled-work) explica a ideia e as alternativas.

## O laço {#the-loop}

O worker é um pequeno programa sem endereços web. A vida dele é este laço, de
[`Worker.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Promotion.Worker/Worker.cs):

```csharp
while (!stoppingToken.IsCancellationRequested)
{
    try
    {
        await scheduler.RunAsync(timeProvider.GetUtcNow(), stoppingToken);
    }
    catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
    {
        logger.LogError(exception, "Promotion pass failed. The next one starts in {Frequency}s.",
            fetchFrequencyInSeconds);
    }

    await Task.Delay(fetchFrequencyInSeconds * 1000, stoppingToken);
}
```

Uma passada, uma pausa, a próxima passada. A pausa começa quando a passada termina, então duas passadas nunca rodam ao
mesmo tempo em um mesmo worker. Uma passada que falha vai para o log, e o laço continua.

A duração da pausa é a configuração `FetchFrequencyInSeconds`:

| Onde | Valor |
|---|---|
| `appsettings.Development.json`, usado quando você inicia o projeto com o Aspire | 10 |
| `appsettings.json`, usado em qualquer outro lugar | 5 |
| O código, se a configuração faltar | 10 |

Uma promoção, portanto, espera até cerca de dez segundos depois do início ou do fim. Uma pausa menor significa menos
espera e mais consultas ao banco, e são pelo menos duas em cada passada, dia e noite.

## Uma passada {#one-pass}

As decisões ficam em uma classe separada,
[`PromotionScheduler`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Promotions/PromotionScheduler.cs).
Ela recebe a hora atual como argumento e nunca olha um relógio, então um teste pode rodar uma passada em qualquer
momento.

```mermaid
flowchart TB
  S["Começa uma passada"] --> E{"Uma promoção anunciada terminou?"}
  E -- "sim" --> E2["Publica ProductPromotionExpiredMessage, depois marca como encerrada"]
  E -- "não" --> U["Segue com as promoções ainda não anunciadas"]
  E2 --> U
```

### Primeiro, o que terminou {#first-what-has-ended}

```csharp
foreach (var promotion in applied.Where(p => p.HasEndedAt(nowUtc)))
{
    // ...
    await publisher.Publish(new ProductPromotionExpiredMessage(promotion.PromotionId!, promotion.Stockcode));
    await promotionRepository.SetPublishedExpiryAsync(promotion.PromotionId!, cancellationToken);
}
```

Uma oferta que chegou ao fim e uma que um admin parou são iguais aqui. Nas duas, a hora do fim já passou.

### Depois, o que começou {#then-what-has-begun}

Uma promoção está na hora quando o início dela já chegou: `StartDateUtc <= nowUtc`. Para cada uma, o worker carrega o
produto e faz quatro perguntas, nesta ordem.

```mermaid
flowchart TB
  A{"O produto existe?"} -- "sim" --> B{"A oferta dela já está no produto?"}
  A -- "não" --> W["Avisa e pula"]
  B -- "sim" --> M["Só marca como anunciada"]
  B -- "não" --> C{"O período acabou, ou há outra oferta?"}
  C -- "sim" --> N["Pula nesta passada"]
  C -- "não" --> P["Publica ProductPromotionMessage, depois marca como anunciada"]
```

**O produto existe?** Se não, ele escreve um aviso no log e segue em frente. Ele pergunta de novo a cada passada, então
o aviso se repete enquanto o produto não existir.

**A oferta desta promoção já está no produto?** Então uma passada anterior a anunciou e não conseguiu gravar a marca. O
worker grava a marca agora e não envia nada:

```csharp
// An earlier pass published it and failed to mark it. Without the mark, the sale would never expire.
if (product.PromotionId == promotion.PromotionId)
{
    await promotionRepository.SetPublishedDateAsync(promotion.PromotionId!, cancellationToken);
    continue;
}
```

**O período da promoção já acabou?** Então ela foi perdida, e o worker a pula. Esta pergunta vem depois da anterior de
propósito. Uma oferta que está no produto precisa da marca mesmo quando o tempo dela já passou, porque a primeira metade
de uma passada só olha promoções marcadas.

**Há outra oferta no produto?** Nesse caso a promoção espera:

```csharp
if (product.WasPrice is not null)
{
    logger.LogInformation("Promotion {PromotionId} waits: product {Stockcode} is still on sale (promotion {AppliedPromotionId})",
        promotion.PromotionId, promotion.Stockcode, product.PromotionId);
    continue;
}
```

Isso importa quando uma oferta vem logo depois de outra. A oferta A das cordas termina às 18:00, e a oferta B começa às
18:00. A primeira passada depois das 18:00 anuncia o fim da A. Quando chega à B, um instante depois, as cordas em geral
ainda têm o preço da A, porque o Product worker não terminou. Então a B espera, e a passada seguinte a anuncia. No
intervalo, os visitantes veem o preço normal por cerca de dez segundos.

Sem a espera, os dois anúncios estariam a caminho ao mesmo tempo. O Product worker recusaria a B, porque não empilha
ofertas, enquanto o Tagging worker acrescentaria o selo da B.

Se o produto está livre, o worker publica `ProductPromotionMessage` e depois marca a promoção. A mensagem leva o preço
normal que o worker acabou de ler, o preço de oferta e a hora do fim, então o Tagging worker consegue calcular a
economia sem ler o produto.

## Dois campos que lembram {#two-fields-that-remember}

O worker não guarda nada na memória entre as passadas. Tudo o que ele sabe está em dois campos da promoção gravada:

| `PublishedDateUtc` | `PublishedExpiry` | Significado |
|---|---|---|
| vazio | vazio | Não anunciada. Começa mais tarde, está esperando ou foi perdida |
| uma hora | vazio | O início foi anunciado. A oferta deveria estar no ar |
| uma hora | `true` | O fim foi anunciado. Encerrada |

É por isso que parar o worker não perde nada. Quando ele inicia de novo, lê os mesmos registros, anuncia primeiro os
encerramentos atrasados e depois os inícios que ainda estão dentro do período.

Um caso é deixado de lado de propósito. Se uma oferta foi planejada das 14:00 às 15:00 e o worker ficou parado das 13:00
às 16:00, a oferta nunca acontece. Anunciá-la às 16:00 colocaria na prateleira um preço que já deveria ter saído.

## Primeiro publica, depois marca {#publish-first-then-mark}

Olhe de novo a ordem das duas linhas: `Publish`, depois `SetPublishedDateAsync`. A mensagem vai para o RabbitMQ e a
marca vai para o MongoDB. São dois sistemas, e nada faz os dois passos darem certo ou errado juntos. Então a ordem
decide o que acontece quando só o primeiro funciona:

| Ordem | Se quebrar no meio | O que acontece depois |
|---|---|---|
| Publicar, depois marcar (este projeto) | A mensagem saiu, a marca falta | A próxima passada publica de novo, ou encontra a oferta no produto e só grava a marca |
| Marcar, depois publicar | A marca está gravada, ninguém foi avisado | Nada. A marca diz que o trabalho está feito, então a oferta não começa, ou não termina |

Se a própria publicação falha, porque o RabbitMQ está fora do ar, nenhuma marca é gravada. A próxima passada encontra a
promoção como estava e tenta de novo.

Isso se chama entrega **pelo menos uma vez** (at least once): uma mensagem é enviada uma vez, ou mais de uma, até quem
envia saber que ela saiu. O worker sabe porque o [`Publish`](/pt-BR/services/messaging-library#publishing-a-message) só
retorna quando o RabbitMQ confirmou a mensagem. O preço dessa escolha é que uma mensagem pode chegar duas vezes, então
os handlers precisam lidar com isso. Um fim repetido não encontra mais nada para desfazer. Um início repetido é recusado
pelo Product worker, e o Tagging worker vê que o produto já tem as etiquetas da promoção.

Há um limite. A confirmação vem do RabbitMQ, não dos workers. Se o Product worker está parado nesse momento, ele não tem
fila, e o RabbitMQ descarta a cópia dele de uma mensagem que acabou de confirmar. A promoção fica marcada, e nenhuma
passada posterior envia a mensagem de novo. [Mensagens perdidas](/pt-BR/operations/lost-messages) mostra como perceber e
consertar isso.

## Quando uma passada falha {#when-a-pass-fails}

Duas coisas podem fazer uma passada falhar: o MongoDB não responde, ou o RabbitMQ está fora do ar na hora de publicar. O
erro encerra aquela passada. O `catch` do laço o escreve no log, junto com esta linha:

```text
Promotion pass failed. The next one starts in 10s.
```

Tudo o que a passada tinha terminado está marcado. O resto continua sem marca, então a próxima passada retoma dali.
Ninguém precisa reiniciar o worker, e uma oferta que estava na hora começa ou termina um pouco mais tarde.

O `catch` faz diferença. No .NET, um erro que escapa de um serviço em segundo plano
[para o programa inteiro](https://learn.microsoft.com/dotnet/core/compatibility/core-libraries/6.0/hosting-exception-handling)
por padrão. Aí alguns segundos de reinício do RabbitMQ bastariam para que nenhuma oferta começasse nem terminasse mais.

Ele também tem um preço. Um worker em que toda passada falha continua rodando, e no painel ele parece igual a um que
funciona. Por isso, fique de olho nessa linha no log.
[O que acontece quando uma parte falha](/pt-BR/operations/failures) passa por cada caso.

::: details Mais fundo: rode só um
Duas cópias deste worker leriam a mesma promoção como "não anunciada" e as duas a anunciariam. Marcar é uma atualização
simples, que não confere se a marca já está lá. O RabbitMQ também não as impediria, porque este worker só envia e não
tem fila. Quem recebe lida com a repetição, então a segunda cópia não causa estrago visível nem faz trabalho útil.
[Mais de uma instância](/pt-BR/beyond/scaling) mostra como fazer exatamente uma cópia vencer.
:::

::: details Mais fundo: iniciar sem o Aspire
O Product worker e o Tagging worker têm, nos arquivos de configuração, endereços para um MongoDB e um RabbitMQ locais.
Este worker não tem nenhum. Iniciado sozinho, ele para na hora com uma `ArgumentNullException` que cita
`connectionString`, porque não sabe onde está o MongoDB. Para rodá-lo sozinho, passe `ConnectionStrings__MongoDb` e
`ConnectionStrings__RabbitMq` como variáveis de ambiente.
:::

<div class="deeper">

**Para ir mais fundo:** o [Product worker](/pt-BR/services/product-worker) recebe o anúncio e muda o preço.
[Testar sem o mundo externo](/pt-BR/concepts/testing) mostra como o agendador é testado sem esperar o tempo
passar de verdade.

</div>
