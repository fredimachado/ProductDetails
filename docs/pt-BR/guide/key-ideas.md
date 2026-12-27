# As ideias em palavras simples

::: tip Em resumo
Este projeto usa quase trinta ideias que aparecem o tempo todo em sistemas de verdade. Esta página explica cada uma em
poucas frases, com um exemplo da loja de música e um link para a página que vai mais fundo. Leia uma vez de cima a
baixo. Volte quando uma palavra de outra página for estranha para você.
:::

## Dividir o trabalho {#splitting-the-work}

**Serviço.** Um programa que faz um trabalho, roda sozinho e está pronto para colaborar com outros. A loja tem dois
serviços que respondem a requisições e três que trabalham em segundo plano.
→ [Serviços e workers](/pt-BR/concepts/services-and-workers)

**API.** Um programa, ou um conjunto de endereços web, para o qual outros programas mandam requisições. A vitrine pede a
lista de produtos à Product API. A área Admin pede à Promotion API para começar uma oferta.
→ [Endpoints REST e validação](/pt-BR/concepts/rest-apis)

**Worker.** Um programa sem página e sem visitantes. Ele espera algo acontecer, faz a sua parte e volta a esperar. O
Tagging worker passa o dia sem fazer nada até ouvir que uma oferta começou ou terminou.
→ [Serviços e workers](/pt-BR/concepts/services-and-workers)

**Domínio e infraestrutura.** O domínio são as regras da própria loja, como "o preço de oferta precisa ser menor que o
preço normal". A infraestrutura é a parte técnica, como a forma de guardar um produto. O projeto deixa as duas em pastas
separadas, e assim você consegue ler e testar as regras sem um banco de dados.
→ [Domínio e infraestrutura](/pt-BR/concepts/layers)

## Perguntar e mudar {#asking-and-changing}

**GraphQL.** Uma linguagem para pedir dados a um servidor. A página diz os campos que quer, "código, preço e etiquetas",
e recebe exatamente esses, numa requisição só. Neste projeto, o GraphQL só lê.
→ [GraphQL](/pt-BR/concepts/graphql)

**DataLoader.** Um ajudante que junta muitas buscas pequenas e faz todas como uma. Doze produtos precisam, cada um, das
suas etiquetas. Sem um DataLoader são doze idas ao banco, como ir ao estoque uma vez por produto. Com ele, é uma ida só,
com uma lista na mão.
→ [DataLoaders e o problema N+1](/pt-BR/concepts/dataloaders)

**Endpoint REST.** Um endereço web que faz um trabalho quando você manda uma requisição, como `POST /promotions`, que
cria uma promoção. Neste projeto, toda mudança feita por um admin passa por um deles.
→ [Endpoints REST e validação](/pt-BR/concepts/rest-apis)

**Validação.** Conferir uma requisição antes de fazer qualquer coisa com ela. Um preço zero ou um produto sem nome é
recusado na porta, com uma mensagem que diz qual campo está errado.
→ [Endpoints REST e validação](/pt-BR/concepts/rest-apis)

**Comando e handler.** Um comando é um pequeno objeto que diz o que deve acontecer: "encerre a promoção do `MG-002`". O
handler dele é a única classe que faz isso. Para descobrir como uma oferta é encerrada, você abre um arquivo.
→ [Comandos e handlers](/pt-BR/concepts/commands)

## Guardar dados {#keeping-data}

**Banco de documentos.** Um banco que guarda cada registro como um documento com campos, como uma ficha preenchida, em
vez de espalhar o registro por linhas de várias tabelas. Todas as etiquetas de um produto ficam numa ficha só.
→ [Guardar dados no MongoDB](/pt-BR/concepts/documents)

**Repositório.** Uma classe cujo único trabalho é carregar e salvar um tipo de coisa. As regras pedem ao repositório "o
produto com este código" e nunca veem como o banco é consultado.
→ [Guardar dados no MongoDB](/pt-BR/concepts/documents)

**Migração.** Um passo numerado que prepara ou muda o banco, como "crie a coleção de produtos". Um pequeno job roda os
passos que ainda não rodaram, uma vez cada, e termina.
→ [Migração do banco de dados](/pt-BR/services/db-migration)

## Avisar uns aos outros {#telling-each-other}

**Mensagem e message broker.** Uma mensagem é um recado curto de um programa para quem tiver interesse, como "a oferta do
`MG-002` começou". O broker é o programa que recebe as mensagens e as distribui. Este projeto usa o RabbitMQ.
→ [Mensageria com RabbitMQ](/pt-BR/concepts/messaging)

**Exchange, fila e routing key.** Uma exchange é o balcão onde as mensagens são entregues. Uma fila guarda as mensagens
de um ouvinte até ele pegar cada uma. A routing key é o rótulo da mensagem, que o broker usa para decidir quais filas
recebem uma cópia.
→ [Mensageria com RabbitMQ](/pt-BR/concepts/messaging)

**Confirmação.** Quando um programa acaba de tratar uma mensagem, ele diz "pronto" ao broker. Ele também pode dizer "não
consegui tratar esta". Aqui, essa segunda resposta quer dizer que a mensagem é jogada fora.
→ [Mensageria com RabbitMQ](/pt-BR/concepts/messaging)

**Fan-out.** Uma mensagem, vários ouvintes, cada um com a sua cópia. "A oferta começou" vai para o programa que muda
preços e para o programa que põe adesivos. Você poderia acrescentar um terceiro ouvinte sem mexer nesses dois.
→ [Um evento, vários consumidores](/pt-BR/concepts/fan-out)

## Tempo e ordem {#time-and-order}

**Trabalho com hora marcada.** Ninguém clica quando uma oferta termina à meia-noite de domingo. Um worker olha as
promoções guardadas a cada 10 segundos e age nas que chegaram à sua hora, como alguém que confere o calendário na parede.
→ [Trabalho com hora marcada](/pt-BR/concepts/scheduled-work)

**Consistência eventual.** Por um instante depois de uma mudança, as partes do sistema discordam: o preço já mudou e o
adesivo ainda não. Pouco depois, elas voltam a concordar. Muitos sistemas aceitam essa janela, porque ela deixa cada
parte trabalhar sozinha.
→ [Consistência eventual](/pt-BR/concepts/consistency)

**Atualizações ao vivo.** Normalmente uma página só fica sabendo de uma mudança quando pergunta. A vitrine também mantém
uma conexão aberta, e o servidor dá um toque no ombro dela quando os produtos mudam. Aí a página pede a lista nova.
→ [Atualizações ao vivo](/pt-BR/concepts/real-time)

## Deixar entrar quem pode {#letting-the-right-people-in}

**Login e token.** O admin digita a senha uma vez e recebe um **token**, um passe assinado que vale por uma hora. Toda
requisição seguinte mostra o passe, e assim a senha não precisa viajar de novo. As duas APIs aceitam o mesmo passe.
→ [Login e tokens](/pt-BR/concepts/authentication)

**Limite de tentativas (rate limiting).** Permitir só uma certa quantidade de tentativas num período. Depois de cinco
tentativas de login em um minuto, a próxima é recusada, com a senha certa ou não. Isso torna lento o trabalho de
adivinhar senhas.
→ [Login e tokens](/pt-BR/concepts/authentication)

## Rodar e observar {#running-and-watching-it}

**Contêiner.** Um programa empacotado com tudo de que precisa para rodar. O MongoDB e o RabbitMQ rodam em contêineres do
[Docker](https://docs.docker.com/get-started/docker-overview/), e por isso você não precisa instalá-los.
→ [O que instalar](/pt-BR/run/prerequisites)

**Aspire.** Uma ferramenta que inicia todas as peças com um comando, diz a cada uma onde encontrar as outras e mostra
todas num painel.
→ [Rode com o Aspire](/pt-BR/run/aspire)

**Observabilidade.** Conseguir dizer o que um sistema está fazendo a partir do que ele informa: logs (o que aconteceu),
métricas (quanto e com que rapidez) e traces (o caminho de um trabalho por vários programas).
→ [Observabilidade](/pt-BR/concepts/observability)

**Fake.** Um substituto simples usado num teste, como um repositório que guarda os produtos numa lista, ou um relógio
que você acerta à mão. Com eles, um teste pode perguntar "o que acontece quando esta oferta termina?" sem banco de dados
e sem esperar.
→ [Testar sem o mundo externo](/pt-BR/concepts/testing)

## Quando dá errado {#when-it-goes-wrong}

**Mensagem perdida.** Uma mensagem que não tinha ninguém para receber, ou que foi descartada depois de um erro. O
trabalho que ela pedia nunca acontece. Neste projeto isso é possível, e vale a pena entender.
→ [Mensagens perdidas](/pt-BR/operations/lost-messages)

**Outbox.** Uma forma de garantir que uma mensagem seja enviada se a mudança que ela anuncia foi salva, mesmo quando um
programa cai entre as duas coisas. Este projeto não tem um. Muitos sistemas de verdade têm.
→ [O outbox](/pt-BR/beyond/outbox)

**Duplicatas e conflitos.** A mesma mensagem pode chegar duas vezes, e dois programas podem mudar o mesmo produto ao
mesmo tempo. Os dois casos pedem cuidado, ou a segunda mudança desfaz a primeira sem ninguém notar.
→ [Duplicatas e conflitos](/pt-BR/beyond/duplicates-and-conflicts)
