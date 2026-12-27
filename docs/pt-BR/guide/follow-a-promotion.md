# Acompanhe uma promoção

::: tip Em resumo
Mia cuida da loja e põe um jogo de cordas de guitarra em oferta. Leo está com a vitrine aberta num navegador. Esta
página acompanha essa oferta do clique de Mia até o preço novo na tela de Leo, e depois de volta ao preço normal, quando
a oferta acaba. Cinco programas participam, e nenhum deles espera o trabalho inteiro terminar.
:::

## Antes da oferta {#before-the-sale}

O produto é **Electric Guitar Strings** (cordas de guitarra elétrica), com o código do produto `MG-002`. É por esse
código que todos os programas se referem a ele. As cordas custam $12.00 e não têm nenhum adesivo. Leo está olhando a
vitrine.

## A oferta começa {#the-sale-begins}

### Anotar a decisão {#writing-the-decision-down}

1. **Mia preenche um formulário.** Na área Admin, na aba **Promotions**, Mia escolhe as cordas, digita o preço de
   oferta 9.00, deixa o fim para daqui a uma semana e clica em **Create promotion**. O navegador de Mia primeiro
   confere se o preço de oferta é menor que o preço atual e se o fim está no futuro. Depois manda a promoção para a
   Promotion API, com "agora" como começo.
2. **A Promotion API confere e salva.** Ela verifica se Mia fez login, se as cordas existem, se elas já não estão em
   oferta, se nenhuma outra promoção delas cobre o mesmo período e se $9.00 é menor que o preço normal. Então guarda a
   promoção no banco de dados, o MongoDB, e responde "OK".

Mia vê "Promotion created. The sale price appears once the promotion worker applies it, usually within about 10
seconds." (a promoção foi criada, e o preço aparece quando o Promotion worker a aplicar). Até aqui só existe um
registro. As cordas ainda custam $12.00 na tela de Leo.

### Notar que ela começou {#noticing-that-it-has-begun}

3. **O Promotion worker olha.** A cada 10 segundos, esse programa em segundo plano lê as promoções guardadas e faz duas
   perguntas. Quais já terminaram? Quais já começaram e ainda não foram anunciadas? Desta vez ele encontra a de Mia.
4. **Ele anuncia a promoção e depois a marca.** Manda uma mensagem chamada `ProductPromotionMessage` ao RabbitMQ, o
   programa que leva mensagens de um lado para outro. A mensagem tem o id da promoção, o código do produto, o preço
   normal, o preço de oferta e a hora do fim. Quando o RabbitMQ confirma que está com a mensagem, o worker anota na
   promoção que ela foi anunciada, para a próxima olhada pular essa.

### Fazer o trabalho {#doing-the-work}

5. **O RabbitMQ faz duas cópias.** Dois programas pediram esse tipo de mensagem, e cada um tem a sua **fila** de
   mensagens. O RabbitMQ põe uma cópia em cada uma.
6. **O Product worker muda o preço.** Ele pega a sua cópia, muda o preço das cordas para $9.00 e guarda os $12.00
   antigos ao lado, como o preço anterior.
7. **O Tagging worker põe o adesivo.** Mais ou menos ao mesmo tempo, ele pega a outra cópia e guarda uma etiqueta
   **Save** no valor de $3.00. Se faltassem menos de dois dias para o fim da oferta, ele também poria uma etiqueta
   **Flash Deal**.

Os dois workers não esperam um pelo outro, e nenhum sabe que o outro existe.

### Avisar Leo {#telling-leo}

8. **Cada worker diz que algo mudou.** Depois do seu trabalho, cada um manda um segundo tipo de mensagem,
   `ProductChangedMessage`, que só leva o código do produto.
9. **A Product API passa o recado adiante.** Ela recebe as duas mensagens. Para cada uma, manda um sinal a todas as
   vitrines abertas. O sinal quer dizer "os produtos mudaram" e não leva nenhum outro dado.
10. **O navegador de Leo pergunta de novo.** Ele espera até passarem 0,3 segundo sem outro sinal, e assim dois sinais
    seguidos em geral causam uma requisição só. Então busca a lista de produtos. As cordas agora mostram **$9.00**, um
    $12.00 riscado e um selo amarelo **Save $3.00**. Leo não recarregou a página.

Quase toda a espera está no passo 3. Se Mia clicar logo depois de o worker ter olhado, a promoção espera quase 10
segundos pela próxima olhada.

## A mesma história em sequência {#the-same-story-as-a-sequence}

As setas cheias são requisições. As tracejadas são respostas, mensagens e sinais. O banco de dados e o RabbitMQ ficaram
de fora para o desenho continuar pequeno.

```mermaid
sequenceDiagram
  actor Mia
  participant PA as Promotion API
  participant PS as Promotion worker
  participant W as Product worker
  participant T as Tagging worker
  participant A as Product API
  actor Leo

  Mia->>PA: criar promoção
  PA-->>Mia: OK, salva
  Note over PS: próxima olhada,<br/>até 10 s depois
  PS-->>W: oferta começou
  PS-->>T: oferta começou
  W-->>A: produto mudou
  T-->>A: produto mudou
  A-->>Leo: os produtos mudaram
  Leo->>A: quero os produtos
```

As quatro setas entre um worker e outro programa passam todas pelo RabbitMQ.

::: details O que Leo pode ver no meio do caminho
O preço e a etiqueta são salvos por dois programas em momentos um pouco diferentes. Se o navegador de Leo buscar a lista
entre os dois, ele pode mostrar o preço novo sem o selo, ou o selo com o preço antigo. O sinal do segundo worker vem em
seguida, e a próxima busca mostra os dois. [Consistência eventual](/pt-BR/concepts/consistency) lista todas essas
janelas.
:::

## A oferta termina {#the-sale-ends}

Uma oferta termina de uma de duas formas. Ou a hora do fim passa, ou Mia clica em **Stop** na aba **Promotions**. As
duas seguem o mesmo caminho:

1. **O fim fica no passado.** Se Mia clicou em **Stop**, a Promotion API muda o fim da promoção para este momento. Ela
   não faz mais nada. Se a hora do fim passou sozinha, nada precisa ser escrito.
2. **O Promotion worker nota** na próxima olhada. Ele manda `ProductPromotionExpiredMessage` e depois marca a promoção
   como terminada.
3. **O Product worker** põe os $12.00 de volta no preço e limpa o preço anterior.
4. **O Tagging worker** desativa as etiquetas que vieram desta promoção. As outras etiquetas ficam como estão.
5. **A tela de Leo** acompanha, pelo mesmo sinal de antes. As cordas custam $12.00 de novo.

O produto lembra qual promoção pôs o preço de oferta. Se chegar uma mensagem sobre outra promoção, o Product worker vê
que ela não corresponde e deixa o preço como está.

## Quando falta um programa {#when-a-program-is-missing}

Suponha que o Product worker esteja parado quando o passo 5 acontece. O RabbitMQ não tem uma fila para ele, então há uma
cópia em vez de duas, e ela vai para o Tagging worker. As cordas ganham um selo **Save $3.00** e continuam custando
$12.00. Iniciar o Product worker de novo não ajuda, porque o Promotion worker já marcou a promoção como anunciada e não
vai repetir o anúncio.

Essa é uma fraqueza real do projeto, e ensina bastante. Você pode provocá-la em
[Quebre você mesmo](/pt-BR/run/break-it), consertar o estrago com
[Mensagens perdidas](/pt-BR/operations/lost-messages) e ler como os sistemas de verdade evitam isso em
[Mensagens que sobrevivem](/pt-BR/beyond/durable-messaging).

Se quem está parado é o RabbitMQ, o Promotion worker não consegue anunciar nada. Ele também não marca nada, então tenta
de novo na próxima olhada. Se quem está parado é o próprio Promotion worker, nenhuma mensagem se perde. A promoção
espera no banco, e o worker a encontra quando volta. Só uma promoção que termine antes disso nunca vira uma oferta.

<div class="deeper">

**Para ir mais fundo:** [Promotion worker](/pt-BR/services/promotion-worker),
[Product worker](/pt-BR/services/product-worker) e [Tagging worker](/pt-BR/services/tagging-worker) mostram o código por
trás de cada passo. [Um evento, vários consumidores](/pt-BR/concepts/fan-out) explica por que cada worker recebe a sua
própria cópia.

</div>
