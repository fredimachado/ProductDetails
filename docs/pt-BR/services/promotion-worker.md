# Promotion worker

::: tip Em resumo
O Promotion worker é o relógio da loja. A cada dez segundos ele lê as promoções gravadas, anuncia as que terminaram e
depois as que começaram. Ele mesmo não muda nenhum preço nem etiqueta. Esta página percorre uma passada e olha de perto
uma decisão dela: o worker marca uma promoção como anunciada antes de enviar o anúncio.
:::

## A pessoa que confere o calendário {#the-person-who-checks-the-calendar}

Na loja de música, alguém passa pelo calendário de ofertas a cada dez segundos com um lápis na mão. Duas perguntas,
sempre na mesma ordem. Alguma oferta terminou? Então risca a linha e avisa: "a oferta do cabo acabou". Alguma oferta
começou? Então marca como iniciada e avisa: "o cabo está em oferta".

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
    await scheduler.RunAsync(timeProvider.GetUtcNow(), stoppingToken);

    await Task.Delay(fetchFrequencyInSeconds * 1000, stoppingToken);
}
```

Uma passada, uma pausa, a próxima passada. A pausa começa quando a passada termina, então duas passadas nunca rodam ao
mesmo tempo em um mesmo worker.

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
  S["Começa uma passada"] --> E["Carrega as promoções anunciadas e ainda não encerradas"]
  E --> E1{"A hora do fim já passou?"}
  E1 -- "sim" --> E2["Marca como encerrada, depois publica ProductPromotionExpiredMessage"]
  E1 -- "não" --> U
  E2 --> U["Carrega as promoções ainda não anunciadas"]
  U --> U1{"Agora está entre o início e o fim?"}
  U1 -- "não" --> P["Pausa"]
  U1 -- "sim" --> U2{"O produto existe e não está em oferta?"}
  U2 -- "não" --> P
  U2 -- "sim" --> U3["Marca como anunciada, depois publica ProductPromotionMessage"]
  U3 --> P
```

### Primeiro, o que terminou {#first-what-has-ended}

```csharp
foreach (var promotion in applied.Where(p => p.HasEndedAt(nowUtc)))
{
    // ...
    await promotionRepository.SetPublishedExpiryAsync(promotion.PromotionId!, cancellationToken);
    await publisher.Publish(new ProductPromotionExpiredMessage(promotion.PromotionId!, promotion.Stockcode));
}
```

Uma oferta que chegou ao fim e uma que um admin parou são iguais aqui. Nas duas, a hora do fim já passou.

### Depois, o que começou {#then-what-has-begun}

Uma promoção está na hora quando o momento atual cai dentro do período dela:
`StartDateUtc <= nowUtc && nowUtc < EndDateUtc`. Para cada uma, o worker carrega o produto e confere duas coisas.

**O produto existe?** Se não, ele escreve um aviso no log e segue em frente. Ele pergunta de novo a cada passada, então o
aviso se repete até o período da promoção acabar.

**O produto já está em oferta?** Nesse caso a promoção espera:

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

Se o produto está livre, o worker marca a promoção e publica `ProductPromotionMessage`. A mensagem leva o preço normal
que o worker acabou de ler, o preço de oferta e a hora do fim, então o Tagging worker consegue calcular a economia sem
ler o produto.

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

## Primeiro marca, depois publica {#mark-first-then-publish}

Olhe de novo a ordem das duas linhas: `SetPublishedDateAsync`, depois `Publish`. A marca vai para o MongoDB e a mensagem
vai para o RabbitMQ. São dois sistemas, e nada faz os dois passos darem certo ou errado juntos. Se o programa para entre
eles, ou se o RabbitMQ está fora do ar, a promoção fica marcada e ninguém foi avisado. Nenhuma passada posterior conserta
isso, porque a marca diz que o trabalho está feito.

Inverter as linhas não eliminaria a brecha. Mudaria o que cai nela:

| Ordem | Se quebrar no meio | O que a loja mostra |
|---|---|---|
| Marcar, depois publicar (este projeto) | A mensagem nunca é enviada | A oferta não começa, ou não termina |
| Publicar, depois marcar | A mensagem saiu, a marca falta | A próxima passada repete um fim, o que é inofensivo. No caso de um início, ela encontra o produto já em oferta e espera. Sem a marca, essa oferta nunca termina |

A primeira se chama entrega **no máximo uma vez** (at most once): uma mensagem é enviada uma vez ou nenhuma. Sistemas de
verdade quase sempre escolhem o contrário, **pelo menos uma vez** (at least once), e preparam cada parte para lidar com
uma repetição. Neste projeto isso inclui a checagem de "já está em oferta", que teria de reconhecer a oferta da própria
promoção. [O outbox](/pt-BR/beyond/outbox) mostra como, e
[Mensagens perdidas](/pt-BR/operations/lost-messages), como consertar uma promoção que caiu na brecha.

## Quando uma passada falha {#when-a-pass-fails}

O laço não tem `try`. Se o MongoDB não responde, ou se o RabbitMQ está fora do ar na hora de publicar, o erro sai do laço.
No .NET, um erro que escapa de um serviço em segundo plano
[para o programa inteiro](https://learn.microsoft.com/dotnet/core/compatibility/core-libraries/6.0/hosting-exception-handling)
por padrão, e é isso que acontece aqui. O worker termina, e alguém precisa iniciá-lo de novo no painel do Aspire.

Há um lado bom: um programa parado é mais fácil de notar do que um que, em silêncio, não faz nada. O lado ruim é que
alguns segundos de reinício do RabbitMQ bastam para que nenhuma oferta comece nem termine mais, se uma promoção vencer
nesses segundos. [O que acontece quando uma parte falha](/pt-BR/operations/failures) passa por cada caso.

::: details Mais fundo: rode só um
Duas cópias deste worker leriam a mesma promoção como "não anunciada" e as duas a anunciariam. Marcar é uma atualização
simples, que não confere se a marca já está lá. O RabbitMQ também não as impediria, porque este worker só envia e não tem
fila. [Mais de uma instância](/pt-BR/beyond/scaling) mostra como fazer exatamente uma cópia vencer.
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
