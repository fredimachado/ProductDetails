# O que acontece quando uma parte falha

::: tip Em resumo
Cada parte da loja pode parar sozinha, e as outras continuam. Algumas se atualizam quando voltam. Outras perderam algo de
vez. A tabela mostra qual é qual. As seções abaixo seguem cada falha pelo código, para você saber o que esperar e o que
fazer.
:::

| Parou | O que as pessoas notam | Quando volta |
|---|---|---|
| [Product API](#product-api) | Páginas novas mostram um erro. Sem login, sem edição de produtos | Tudo certo na hora. Páginas abertas há muito tempo precisam ser recarregadas |
| [Promotion API](#promotion-api) | Ninguém consegue criar nem parar uma oferta | Tudo certo na hora |
| [Promotion worker](#promotion-worker) | As ofertas não começam nem terminam | Ele se atualiza |
| [Product worker](#product-worker) | As ofertas começam e terminam sem mudar o preço | **Os preços perdidos continuam errados** |
| [Tagging worker](#tagging-worker) | Os preços mudam, os selos não | **Os selos perdidos continuam errados** |
| [RabbitMQ](#rabbitmq) | As ofertas não começam nem terminam | As ofertas que venceram seguem. **Um worker que reconecta tarde as perde** |
| [MongoDB](#mongodb) | Quase tudo falha | As ofertas que venceram seguem. **Uma mensagem que estava sendo tratada se perde** |
| Aplicação web | As páginas não carregam. As que já estão abertas funcionam | Tudo certo na hora |

O que está em negrito precisa de uma pessoa. [Mensagens perdidas](/pt-BR/operations/lost-messages) tem os consertos.

## Por que algumas partes se atualizam e outras não {#why-some-parts-catch-up-and-others-do-not}

Pense em dois colegas da loja de música que saem para almoçar. Um trabalha a partir do calendário na parede. Depois
do almoço ele olha para o calendário, e tudo o que venceu continua escrito lá. O outro trabalha a partir do que as
pessoas avisam em voz alta. O que foi dito durante o almoço, ele nunca ouviu.

O Promotion worker lê uma lista no banco de dados, então é do primeiro tipo. O Product worker e o Tagging worker escutam
mensagens. As filas deles no RabbitMQ só existem enquanto eles estão conectados, então são do segundo tipo.

Este é o caminho de uma oferta. Tudo o que vem depois de uma parte parada espera ou fica sem receber:

```mermaid
flowchart TB
  A["A Promotion API grava a promoção"] --> DB[(MongoDB)]
  DB --> B["O Promotion worker a anuncia"]
  B --> MQ[["RabbitMQ"]]
  MQ --> C["Product worker: preço"]
  MQ --> D["Tagging worker: etiquetas"]
  C --> E["A Product API avisa as vitrines"]
  D --> E
```

Você pode parar e iniciar cada parte no painel do Aspire. [Quebre você mesmo](/pt-BR/run/break-it) transforma vários
desses casos em exercícios.

## Product API {#product-api}

**O que as pessoas veem.** Uma vitrine que já está aberta mantém os produtos e os preços. Uma página aberta agora mostra
uma mensagem de erro no lugar dos produtos. Ninguém consegue fazer login nem alterar um produto.

**O que continua.** A Promotion API e os workers não precisam da Product API, então as ofertas começam e terminam como
planejado. As mensagens "um produto mudou" dos workers não encontram fila e são descartadas. Isso não faz mal, porque uma
página que se conecta depois pede a lista completa de qualquer jeito.

**Quando volta.** Uma página aberta tenta reconectar na hora e depois de 2, 10 e 30 segundos. Se uma das tentativas
funciona, ela carrega a lista de novo. Depois da última ela desiste e mostra preços antigos até alguém recarregá-la.

## Promotion API {#promotion-api}

**O que as pessoas veem.** A área Admin não consegue criar nem parar uma oferta. Todo o resto funciona, e as ofertas já
planejadas começam e terminam na hora certa, porque estão no banco de dados.

**Quando volta.** Não há nada para recuperar. Uma requisição que falhou nunca foi gravada, então envie de novo.

## Promotion worker {#promotion-worker}

**O que as pessoas veem.** A área Admin diz "Promotion created", e nada acontece. Ofertas que já deveriam ter acabado
continuam. O **Stop** é aceito e ainda não tem efeito visível.

**Quando volta.** A primeira passada encontra tudo o que venceu. Ele anuncia primeiro os encerramentos atrasados e depois
os inícios cujo período ainda está correndo. Uma oferta cujo período inteiro passou nesse meio-tempo nunca acontece.

Um erro não para este worker. Uma passada que falha deixa "Promotion pass failed." no log dele, com o motivo, e a
próxima passada começa depois da pausa de sempre. Se as ofertas pararam de andar embora o worker esteja rodando, procure
primeiro essa linha.

## Product worker {#product-worker}

**O que as pessoas veem.** Uma oferta que começa ganha o selo **Save** e mantém o preço normal. Uma oferta que termina
perde o selo e **mantém o preço de oferta**.

**Por que não se resolve sozinho.** O Promotion worker enviou a mensagem, o RabbitMQ a confirmou, e a promoção ganhou a
marca. A fila do Product worker não existia, então o RabbitMQ descartou aquela cópia sem erro. Nada a envia de novo.

**O que fazer.** Inicie o worker e depois conserte as promoções que mudaram enquanto ele estava fora. Um encerramento
perdido é o caso mais caro, porque a loja continua vendendo barato demais até alguém perceber.

## Tagging worker {#tagging-worker}

**O que as pessoas veem.** Uma oferta que começa tem o preço certo e nenhum selo. Uma oferta que termina volta ao preço
normal e deixa para trás as etiquetas **Save** e **Flash Deal**.

**O que fazer.** O mesmo de antes: inicie o worker e conserte. Até lá, a loja parece errada e cobra o preço certo.

## RabbitMQ {#rabbitmq}

**O que as pessoas veem.** Navegar, fazer login e editar produtos funcionam, e as edições até chegam às vitrines abertas,
porque a Product API as avisa diretamente. Dá para criar promoções. Nenhuma oferta começa nem termina.

**O que acontece por dentro.** Os programas reagem de formas diferentes:

- **O Product worker, o Tagging worker e a Product API** perdem a conexão e continuam rodando. A biblioteca do RabbitMQ
  [tenta reconectar](https://www.rabbitmq.com/client-libraries/dotnet-api-guide#recovery) a cada 5 segundos e recria as
  filas quando consegue. As mensagens que esperavam nas filas antigas se perderam.
- **O Promotion worker** reconecta do mesmo jeito. Até lá, toda passada em que uma promoção vence falha na hora de
  publicar. O erro vai para o log, nada é marcado, e a próxima passada tenta de novo.

Então nenhuma promoção fica marcada sem ter sido anunciada. Quando a conexão volta, a próxima passada anuncia tudo o que
venceu nesse meio-tempo.

**O que fazer.** Inicie o RabbitMQ. Todos os programas reconectam sem reiniciar, e as cinco filas deles aparecem de novo
na página de gerenciamento do RabbitMQ. Depois confira as ofertas que venceram durante a falha, como descreve
[Mensagens perdidas](/pt-BR/operations/lost-messages#how-to-notice).

Conferir é necessário porque cada programa reconecta em um momento próprio. Se o Promotion worker volta alguns segundos
antes do Tagging worker, ele anuncia uma oferta para a qual o Tagging worker ainda não tem fila. O RabbitMQ confirma a
mensagem e descarta aquela cópia. Se você quer ter certeza, pare o Promotion worker antes de iniciar o RabbitMQ, e
inicie-o de novo quando as cinco filas estiverem lá.

## MongoDB {#mongodb}

**O que as pessoas veem.** As vitrines abertas mantêm o que mostram. Páginas novas e todas as mudanças falham, mas não
na hora. O [driver do MongoDB](https://www.mongodb.com/docs/drivers/csharp/current/) procura o servidor por até 30
segundos antes de desistir. O GraphQL tem o seu próprio limite de tempo para uma requisição, também de 30 segundos, e
então responde com status 500 e a mensagem "The request exceeded the configured timeout of `00:00:30`."

**O que acontece por dentro.** O Promotion worker não consegue ler as promoções. Depois de cerca de 30 segundos a
passada falha, o erro vai para o log, e o worker tenta de novo. Se o MongoDB cai logo depois de uma mensagem ser
publicada, a marca fica faltando, e uma passada posterior a grava ou anuncia a promoção uma segunda vez. As duas coisas
são inofensivas.

A Product API continua rodando, e o endereço `/health` dela ainda diz `Healthy`, porque nenhuma verificação de saúde
consulta o MongoDB. Se o Product worker ou o Tagging worker está tratando uma mensagem nesse momento, o handler falha, e
a mensagem é descartada.

**O que fazer.** Inicie o MongoDB. Todos os programas voltam a usar o banco sozinhos. Depois confira as promoções que
mudaram por volta da hora da falha.

## Quando um handler lança uma exceção {#when-a-handler-throws}

Um **handler** é o código que roda para uma mensagem. Se ele lança uma exceção, o programa continua, e só essa mensagem se
perde, para esse worker. O log do worker diz "Error while handling message." com o motivo. Estas são as causas que o
código pode produzir:

| Causa | Preço | Etiquetas |
|---|---|---|
| O preço de oferta não é menor que o preço normal. A Promotion API confere isso na criação, mas o preço normal pode baixar antes de a oferta começar | Recusado | Recusadas |
| O Promotion worker anunciou a mesma promoção duas vezes | A repetição é recusada | A repetição não muda nada |
| Duas promoções sobrepostas foram criadas no mesmo instante | A segunda é recusada | As das duas são colocadas |
| O MongoDB não respondeu | Não muda | Não mudam |
| O RabbitMQ caiu depois de a mudança ser gravada | Muda, sem aviso às páginas abertas | Mudam, sem aviso às páginas abertas |

Nas três primeiras linhas, a mensagem merecia ser descartada. Na quarta, uma segunda tentativa teria funcionado, e ela
não existe. [Mensagens que sobrevivem](/pt-BR/beyond/durable-messaging) mostra como acrescentá-la.

::: details Por que uma promoção recusada causa um segundo erro mais tarde
O Promotion worker não sabe que a mensagem dele foi recusada. Quando chega o fim da promoção, ele anuncia o fim também. O
Product worker não encontra oferta para desfazer e registra uma `InvalidWasPriceException`: "Invalid Was Price '' for
product MG-002." Esta é inofensiva. Procure mais atrás no log o erro do início.
:::

## Quando tudo inicia ao mesmo tempo {#when-everything-starts-at-once}

O Aspire inicia os três workers juntos, assim que o MongoDB e o RabbitMQ estão prontos e o job de migração terminou. O
Promotion worker faz a primeira passada imediatamente. Se uma oferta terminou enquanto a loja inteira estava desligada,
o fim dela é anunciado nessa passada, e os outros dois talvez ainda não tenham criado as filas. O RabbitMQ então
confirma a mensagem e a descarta, e ela se perde, embora nada tenha falhado.

É uma questão de instantes, e não vai acontecer sempre. Se você inicia a loja de manhã e a oferta de ontem à noite ainda
está na prateleira, esta é a causa provável. Com os dados de exemplo é fácil encontrar esse caso, porque três das ofertas
terminam depois de 47 horas.

<div class="deeper">

**Para ir mais fundo:** [Mensagens perdidas](/pt-BR/operations/lost-messages) é o próximo passo quando uma oferta não
começou ou não terminou. [O que vigiar em produção](/pt-BR/beyond/monitoring) mostra como saber dessas falhas antes de um
cliente.

</div>
