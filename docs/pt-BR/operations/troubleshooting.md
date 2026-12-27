# Solução de problemas

::: tip Em resumo
Cada item desta página tem um sintoma, a causa e a correção. Todos vêm de como o código e a configuração funcionam de
verdade. A maioria dos problemas acaba sendo um programa que não está rodando, então comece olhando para isso.
:::

## Primeiro, veja o que está rodando {#first-see-what-is-running}

Se o pão não está na prateleira, pergunte primeiro se o padeiro veio trabalhar. Abra o
[painel do Aspire](/pt-BR/run/look-inside) e confira três coisas:

1. **Resources.** Os dois contêineres e todos os programas deveriam estar rodando, menos `productdetails-dbmigration`, que
   termina e fica terminado.
2. **Structured logs.** Filtre pelos erros. "Error while handling message." significa que um worker descartou uma
   mensagem, e a entrada diz por quê.
3. **As filas do RabbitMQ,** em `http://localhost:45672`. Devem ser cinco. Se falta uma, ela é de um programa que não está
   escutando.

## Iniciar a loja {#starting-the-shop}

### Os contêineres não iniciam {#the-containers-do-not-start}

- **Sintoma.** `mongodb` e `rabbitmq` não chegam a rodar, e todo o resto fica esperando.
- **Causa.** O Docker não está rodando.
- **Correção.** Inicie o Docker Desktop ou o serviço do Docker, confira com `docker info` e inicie a loja de novo.

### Uma porta já está em uso {#a-port-is-already-in-use}

- **Sintoma.** Uma parte não inicia, e um log diz que um endereço ou uma porta já está em uso.
- **Causa.** O projeto usa portas fixas para as APIs (5076 e 5110), o MongoDB (57017) e o RabbitMQ (55672 e 45672). Outra
  coisa está com uma delas. Muitas vezes é uma segunda cópia deste projeto.
- **Correção.** Pare o outro programa. [Portas e URLs](/pt-BR/reference/ports) lista todas as portas e onde cada uma é
  definida.

### Um programa falha quando você o inicia sem o Aspire {#a-program-fails-when-you-start-it-without-aspire}

- **Sintoma.** Você roda um projeto com `dotnet run`, e ele para com "ADMIN_JWT_SIGNING_KEY must be set to at least 32
  UTF-8 bytes.", com um erro sobre `connectionString`, ou depois de um tempo porque não alcança o RabbitMQ ou o MongoDB.
- **Causa.** Normalmente o AppHost entrega a cada programa os endereços, as senhas e as chaves. Sem ele, alguns não têm
  endereço nenhum, e outros procuram o MongoDB e o RabbitMQ nas portas padrão, não nas que o AppHost usa.
- **Correção.** Inicie o AppHost. Para rodar um programa sozinho, passe os valores como variáveis de ambiente.
  [Configuração](/pt-BR/reference/configuration) os lista.

### O MongoDB recusa todos os programas {#mongodb-refuses-every-program}

- **Sintoma.** O `mongodb` roda, mas fica **Unhealthy** no painel. O job de migração, as APIs e os workers ficam em
  **Waiting**.
- **Causa.** Os segredos do Aspire foram apagados, e o volume do MongoDB foi mantido. O Aspire criou uma senha nova, e
  o banco de dados ainda tem a antiga.
- **Correção.** Remova o volume também, o que apaga os dados.
  [Apague os dados](/pt-BR/operations/reset#everything-from-zero) tem os comandos.

### A loja está vazia, e antes não estava {#the-shop-is-empty-and-it-was-not-before}

- **Sintoma.** Os produtos sumiram depois que você moveu, renomeou ou clonou a pasta do repositório.
- **Causa.** Os nomes dos volumes do Docker dependem da pasta do AppHost. A pasta nova ganhou volumes novos e vazios.
- **Correção.** Volte a pasta para o lugar, ou [carregue os dados de exemplo](/pt-BR/run/seed-data) de novo.

## A área Admin {#the-admin-area}

### "Admin login is disabled on this server" {#admin-login-is-disabled-on-this-server}

- **Causa.** Não há senha do admin definida, então o site é somente leitura.
- **Correção.** [Defina a senha](/pt-BR/run/aspire), depois pare o AppHost e inicie de novo. As APIs só a leem quando
  iniciam.

### "Too many attempts, wait a minute", com a senha certa {#too-many-attempts-wait-a-minute-with-the-right-password}

- **Causa.** A API permite cinco requisições de login por minuto de um mesmo endereço, e conta as corretas também. O login
  do script de dados de exemplo também entra na conta.
- **Correção.** Espere um minuto. Reiniciar a Product API também zera a contagem.

### O formulário de login volta enquanto você trabalha {#the-login-form-comes-back-while-you-work}

- **Causa.** O token já tem uma hora, a chave de assinatura mudou, ou o servidor não tem mais uma senha. A primeira é a
  mais comum.
- **Correção.** Faça login de novo. O que você digitou no formulário aberto se perde.

## Ofertas {#sales}

### "Promotion created", e o preço não muda {#promotion-created-and-the-price-does-not-change}

- **Causa, da mais provável para a menos provável.**
  1. Ainda não se passaram dez segundos.
  2. O Promotion worker não está rodando, ou as passadas dele falham porque o RabbitMQ ou o MongoDB está fora do ar.
     Nesse caso o log dele diz "Promotion pass failed."
  3. O Product worker não estava escutando quando a oferta foi anunciada, ou recusou a mensagem.
- **Correção.** Inicie a parte que está parada. No segundo caso, a oferta então aparece sozinha. No terceiro, use
  [Mensagens perdidas](/pt-BR/operations/lost-messages) para consertar.

### Uma promoção para a semana que vem não aparece agora {#a-promotion-for-next-week-does-not-appear-now}

- **Causa.** É assim que deve ser. O Promotion worker anuncia uma promoção quando chega a hora do início dela.
- **Correção.** Não é preciso nenhuma. Para começar uma oferta agora, envie uma hora de início que já passou.

### Um selo "Save" com o preço normal, ou uma oferta sem selo {#a-save-badge-at-the-regular-price-or-a-sale-without-a-badge}

- **Causa.** Um dos dois workers perdeu a mensagem. Por alguns instantes depois de um início ou de um fim isso é normal,
  porque eles trabalham de forma independente.
- **Correção.** Se continuar assim, descubra qual worker perdeu o quê e
  [conserte](/pt-BR/operations/lost-messages#repair-it).

### Stop diz OK, e a oferta continua {#stop-says-ok-and-the-sale-stays}

- **Causa.** Por até dez segundos, isso é normal. Depois disso, ou o Promotion worker está parado, ou o fim já tinha sido
  anunciado e o Product worker o perdeu.
- **Correção.** Inicie o Promotion worker. Se ele estava rodando o tempo todo, siga
  [Um fim perdido](/pt-BR/operations/lost-messages#a-lost-end-the-sale-stays). Clicar em **Stop** de novo não muda nada.

### "overlaps with new promotion", e nada está em oferta {#overlaps-with-new-promotion-and-nothing-is-on-sale}

- **Causa.** Outra promoção do produto cobre parte do mesmo período. Ela pode estar planejada para mais tarde, ou foi
  recusada ou perdida no início. A área Admin não mostra nenhum dos dois tipos.
- **Correção.** Liste as promoções em um [shell do MongoDB](/pt-BR/run/look-inside) com
  `db.Promotions.find({ Stockcode: "MG-002" })`. Termine a nova antes de a outra começar, ou conserte a perdida. Uma
  promoção cujo `PublishedDateUtc` é `null` ainda não começou. Se o produto também não traz o id dela em `PromotionId`,
  você pode apagá-la com `db.Promotions.deleteOne({ _id: "<promotion id>" })`.

### "is already on sale", logo depois de parar a oferta {#is-already-on-sale-right-after-you-stopped-the-sale}

- **Causa.** O **Stop** só muda o fim da promoção. O preço continua sendo o de oferta até os workers agirem.
- **Correção.** Espere cerca de dez segundos e tente de novo.

### "must be lower than its regular price" {#must-be-lower-than-its-regular-price}

- **Causa.** O preço da promoção é igual ao preço normal, ou maior. Durante uma oferta, o preço normal é o que aparece
  riscado. Também pode ser que alguém o tenha mudado desde que você abriu o formulário.
- **Correção.** Clique em **Refresh** para ver o preço atual e escolha um menor.

## A vitrine {#the-storefront}

### Os preços só mudam depois de recarregar {#prices-change-only-after-a-reload}

- **Causa, da mais provável para a menos provável.**
  1. A página ficou sem conexão por mais de uns 40 segundos, ou foi aberta com a Product API fora do ar. Depois disso
     ela não tenta de novo.
  2. A Product API perdeu a conexão com o RabbitMQ. Ela responde às requisições, mas não fica sabendo que uma oferta
     começou ou terminou.
- **Correção.** Recarregue a página. No segundo caso, inicie o RabbitMQ de novo. A API reconecta sozinha.

### Preços e selos mostram dólares, seja qual for a sua configuração {#prices-and-badges-show-dollars-whatever-your-settings}

- **Causa.** O cifrão de dólar faz parte do código. A aplicação web o escreve na frente dos preços, e
  [`TagText.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/GraphQL/ProductTags/TagText.cs),
  na Product API, o escreve no selo **Save**. Nenhum dos dois pergunta qual é o idioma do seu computador.
- **Correção.** Para usar outra moeda, mude os dois lugares. Eles precisam combinar, porque aparecem lado a lado.

### Um produto está com a imagem quebrada {#a-product-has-a-broken-picture}

- **Causa.** O `image` dele não corresponde a um arquivo da aplicação web. A API recusa um nome
  vazio e aceita qualquer outro texto.
- **Correção.** Edite o produto na área Admin e escolha uma imagem da lista.

## Um worker para logo depois de iniciar {#a-worker-stops-right-after-it-starts}

- **Sintoma.** O programa termina enquanto está iniciando, e o log dele cita `RESOURCE_LOCKED`.
- **Causa.** Uma segunda cópia do mesmo worker está rodando e já está com as filas. Cada fila pertence a uma conexão,
  então o RabbitMQ recusa a recém-chegada. Uma segunda Product API termina do mesmo jeito.
- **Correção.** Pare a outra cópia e depois inicie a que você quer manter. Depois confira as ofertas que mudaram nesse
  meio-tempo.

## O script de dados de exemplo para {#the-seed-script-stops}

[Carregue os dados de exemplo](/pt-BR/run/seed-data) explica cada um dos erros dele. O que mais confunde é "mongosh
failed". O script se conecta ao MongoDB com criptografia, e o Aspire só a ativa se a sua máquina tem um
[certificado de desenvolvimento](/pt-BR/run/prerequisites). Crie um com `dotnet dev-certs https --trust` e reinicie a
loja.

<div class="deeper">

**Para ir mais fundo:** [O que acontece quando uma parte falha](/pt-BR/operations/failures) explica o comportamento por
trás destes itens. [Quebre você mesmo](/pt-BR/run/break-it) permite causar vários deles de propósito.

</div>
