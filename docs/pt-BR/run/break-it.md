# Quebre você mesmo

::: tip Em resumo
Ler sobre falhas é uma coisa. Provocá-las é o que faz a ideia ficar. Esta página tem seis exercícios: parar cada um dos
três workers em volta de uma oferta, pedir duas ofertas ao mesmo tempo, errar a senha vezes demais e tirar a senha. Cada
um diz o que fazer, o que esperar e por que acontece. Em dois deles uma mensagem se perde de vez, e é isso que eles
querem mostrar.
:::

## Antes de começar {#before-you-start}

Inicie a loja com o [Aspire](/pt-BR/run/aspire) e carregue os [dados de exemplo](/pt-BR/run/seed-data). Abra a vitrine, a
área Admin e o painel do Aspire lado a lado.

Para parar um programa, clique no quadrado na linha dele, na primeira página do painel. O quadrado vira um triângulo, que
inicia o programa de novo. Com o Aspire CLI, você pode fazer o mesmo na raiz do repositório:

```sh
aspire resource productdetails-worker stop
aspire resource productdetails-worker start
```

Os exercícios usam produtos que não estão em oferta nos dados de exemplo, um diferente de cada vez. Para desfazer tudo,
inicie todos os programas e rode o [script de dados de exemplo](/pt-BR/run/seed-data) de novo.

## 1. Pare o Promotion worker {#_1-stop-the-promotion-worker}

**O que fazer.** Pare `productdetails-promotion-worker`. Na área Admin, crie uma promoção para o Ukulele (`MG-006`) por 40.00.
Espere meio minuto. Depois inicie o worker de novo.

**O que esperar.** O formulário diz que a promoção foi criada, e nada mais acontece enquanto o worker está parado. Pouco depois
de ele iniciar, a vitrine mostra o ukulele por $40.00.

**Por quê.** A Promotion API salvou a promoção no MongoDB, e o trabalho dela acabou ali. O Promotion worker não espera ser
avisado sobre promoções. Ele lê a lista e procura as que já começaram e não estão marcadas como anunciadas. Uma lista num
banco continua lá depois de uma parada, então o worker põe tudo em dia na primeira olhada.

Nada se perdeu. Guarde isso para o próximo.

## 2. Pare o Product worker {#_2-stop-the-product-worker}

**O que fazer.** Pare `productdetails-worker`. Crie uma promoção para o Gig Bag (`MG-007`) por 30.00, com **End (local time)**
para daqui a uns cinco minutos. Olhe a vitrine por dez segundos e depois inicie o worker de novo.

**O que esperar.** O Gig Bag ganha uma faixa vermelha "Flash Deal" e um selo "Save $9.00", e continua custando $39.00. Depois que
você inicia o worker, tudo fica assim. Em **On sale now**, um **Refresh** não mostra o Gig Bag, então também não há botão
**Stop** para ele.

**Por quê.** O Promotion worker anunciou a oferta uma vez. O RabbitMQ entregou uma cópia a cada fila que existia, e as
filas do Product worker desapareceram quando ele parou. Só o Tagging worker recebeu a mensagem. O Promotion worker marcou
a promoção como anunciada, e por isso nunca mais a anuncia.

**Como isso se resolve.** Quando os cinco minutos acabam, o Promotion worker anuncia o fim. O Tagging worker desativa as
suas duas etiquetas. O Product worker já voltou e recebe essa mensagem, mas não encontra nenhuma oferta para desfazer, e
registra `Error while handling message.` com `Invalid Was Price '' for product MG-007.` O preço esteve certo o tempo todo,
então a loja está consistente de novo. A oferta simplesmente nunca aconteceu.

::: details O caso inverso, que é pior
Pare o Product worker enquanto uma oferta está valendo e depois encerre essa oferta. As etiquetas somem, mas o produto
continua com o preço de oferta, mesmo depois que o worker volta. O **Stop** da área Admin ainda responde "Promotion
stopped", mas a promoção já terminou e já foi anunciada, então nada acontece. Nenhum relógio resolve isso. Alguém precisa
consertar o registro, ou você roda o script de dados de exemplo de novo.
[Mensagens perdidas](/pt-BR/operations/lost-messages) mostra como perceber e como consertar à mão.
:::

## 3. Pare o Tagging worker {#_3-stop-the-tagging-worker}

**O que fazer.** Pare `productdetails-tagging-worker`. Crie uma promoção para o Dynamic Microphone de código `MG-012` por 45.00 e
deixe o fim como está. Depois de dez segundos, inicie o worker de novo.

**O que esperar.** O microfone custa $45.00, com $55.00 riscado, e não tem selo "Save". O selo não aparece depois que o worker
inicia.

**Por quê.** É a mesma perda do exercício 2, do outro lado. Os dois workers não dependem um do outro, então o preço está
certo sem as etiquetas. É essa independência que você ganha com a divisão. O custo é que uma oferta pode ficar pela metade,
e nenhum programa confere se as duas metades chegaram.

**Como arrumar.** Clique em **Refresh** e depois em **Stop** no microfone. O preço volta. O Tagging worker registra um aviso que
começa com `Product tag not found`, porque não tem etiquetas para desativar, e segue em frente.

## 4. Peça duas ofertas ao mesmo tempo {#_4-ask-for-two-sales-at-once}

**O que fazer.** Crie uma promoção para as palhetas, Guitar Picks (`MG-003`), por 5.00. Sem clicar em **Refresh**, escolha as
palhetas de novo e crie uma segunda promoção por 4.00.

**O que esperar.** A segunda é recusada. A mensagem começa com `Promotion`, o id da primeira promoção e
`overlaps with new promotion for product MG-003` (se sobrepõe à promoção nova).

**Por quê.** A lista de produtos do formulário foi carregada antes da primeira oferta, então ainda oferece as palhetas. A
Promotion API confere por conta própria. Ela procura uma promoção guardada do mesmo produto cujo período tenha algum
momento em comum com o da nova. A regra protege o preço normal: se uma segunda oferta começasse em cima da primeira, o
preço anterior seria o da primeira oferta, e o verdadeiro seria esquecido.

Duas promoções que se encostam são aceitas. Uma pode começar no momento exato em que a outra termina. O formulário do
Admin sempre começa uma promoção agora, então planejar uma para mais tarde exige uma requisição à Promotion API.

## 5. Erre a senha vezes demais {#_5-guess-the-password-too-often}

**O que fazer.** Clique em **Logout** na área Admin. Digite uma senha errada cinco vezes seguidas e depois a certa.

**O que esperar.** As cinco primeiras tentativas dizem "Wrong password". A sexta diz "Too many attempts, wait a minute", embora a
senha esteja certa. Depois de um minuto, você consegue fazer login.

**Por quê.** A Product API conta as tentativas de login por endereço de rede e permite cinco por minuto. Ela conta antes
de olhar a senha, então uma senha certa também é recusada. A cinco tentativas por minuto, um milhão de palpites leva mais
de quatro meses. Um login que você fez logo antes também conta, então o limite pode chegar uma tentativa mais cedo.

## 6. Tire a senha {#_6-take-the-password-away}

**O que fazer.** Pare a loja, remova a senha e inicie de novo:

```sh
aspire secret delete Parameters:admin-password
```

**O que esperar.** A vitrine funciona, e as ofertas em andamento ainda terminam na hora. Quando você tenta fazer login, a página
diz "Admin login is disabled on this server". Se você ainda estava com o login de antes, a próxima mudança na área Admin
leva você de volta ao formulário de login.

**Por quê.** Sem senha, as duas APIs iniciam em **modo somente leitura**. O login responde 503, "não disponível", e todo
token é recusado, mesmo um que ainda não venceu. Uma loja com uma configuração esquecida fica fechada para mudanças, em
vez de aberta para todo mundo.

**Como arrumar.** [Defina a senha](/pt-BR/run/aspire#set-the-admin-password) de novo e reinicie.

## O que os exercícios têm em comum {#what-the-exercises-have-in-common}

Compare os três primeiros. O Promotion worker lê uma lista guardada, então pode sair e depois pôr tudo em dia. Os outros
dois workers ouvem anúncios, e um anúncio que ninguém ouve se perde. As duas formas de trabalhar são úteis, mas neste
projeto só a primeira sobrevive a uma parada. [Mensagens que sobrevivem](/pt-BR/beyond/durable-messaging) mostra o que é
preciso para dar à segunda a mesma resistência.

<div class="deeper">

**Para ir mais fundo:** [O que acontece quando uma parte falha](/pt-BR/operations/failures) trata das partes que esta
página não toca: as duas APIs, o MongoDB e o RabbitMQ.

</div>
