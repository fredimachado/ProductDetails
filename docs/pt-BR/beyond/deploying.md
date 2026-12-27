# Faça o deploy

::: tip Em resumo
O Product Details roda no computador de quem desenvolve. Nada no repositório o põe num servidor: não há Dockerfile, nem
script de deploy, nem descrição de um ambiente de servidor, e nada desta página foi experimentado. A página lista, peça por
peça, do que um deploy precisaria, e qual dos atalhos de hoje doeria primeiro.
:::

## Abrir uma segunda loja {#opening-a-second-shop}

Na primeira loja de Mia, um interruptor perto da porta liga tudo. Para abrir uma segunda loja em outra rua, Mia precisa do
que o interruptor esconde: quais máquinas existem, que cabo vai onde, quem tem as chaves, e o que precisa estar pronto
antes de a porta abrir.

Aqui o interruptor é o [AppHost](/pt-BR/services/apphost). Ele inicia tudo no seu computador, distribui endereços e senhas
e mostra tudo num painel. Um **deploy** precisa fazer o mesmo trabalho em outros computadores, onde ninguém está
olhando.

## O que precisa rodar {#what-has-to-run}

| Peça | O que é num servidor |
|---|---|
| Product API, Promotion API | Dois programas web, acessíveis de fora |
| Promotion worker, Product worker, Tagging worker | Três programas sem endereço, sempre rodando |
| O job de migração | Um programa que roda uma vez para cada versão nova e termina |
| A aplicação web | Arquivos estáticos: HTML, JavaScript e imagens |
| MongoDB, RabbitMQ | Dois servidores com dados que precisam sobreviver |

O pacote de costume para um programa é uma **imagem de contêiner**, um arquivo com o programa e tudo de que ele precisa
([introdução do Docker](https://docs.docker.com/get-started/docker-concepts/the-basics/what-is-an-image/), em inglês). O
SDK do .NET consegue criar uma sem Dockerfile, para programas web e para workers:

```sh
dotnet publish src/ProductDetails.Worker --os linux --arch x64 /t:PublishContainer
```

O [Microsoft Learn](https://learn.microsoft.com/dotnet/core/containers/sdk-publish) descreve as opções, como o registry
para onde mandar a imagem.

## Configuração {#configuration}

Um programa recebe as suas configurações de fora, e assim a mesma imagem roda em qualquer lugar. Estas são as que
importam:

| Configuração | Quem usa | Hoje, pelo AppHost |
|---|---|---|
| `ConnectionStrings__MongoDb` | Todos os programas .NET | O contêiner local |
| `ConnectionStrings__RabbitMq` | Product API e os workers | O contêiner local |
| `ADMIN_PASSWORD` | As duas APIs | Um parâmetro que você define |
| `ADMIN_JWT_SIGNING_KEY` | As duas APIs | Gerada uma vez e guardada |
| `VITE_API_URL`, `VITE_PROMOTION_API_URL` | A aplicação web | Os dois endereços locais |

Duas delas pedem cuidado.

**Alguns programas têm um valor reserva.** Os arquivos `appsettings.json` da Product API, do Product worker, do Tagging
worker e do job de migração contêm um endereço do MongoDB em `localhost`. Os dois workers têm um para o RabbitMQ também,
com um login de exemplo. Se a configuração de verdade falta num servidor, esses programas não avisam. Eles tentam
`localhost` e mostram um erro de conexão, que aponta para o lugar errado.

**Os endereços da aplicação web ficam embutidos.** O [Vite](https://vite.dev/guide/env-and-mode) troca
`import.meta.env.VITE_API_URL` pelo valor quando gera os arquivos. No JavaScript pronto, ele é texto comum. Então um build
para o servidor de testes não pode ser reaproveitado no de verdade, a menos que a aplicação leia os endereços de um arquivo
pequeno quando inicia. Pelo mesmo motivo, nunca ponha um segredo numa variável `VITE_`: todo visitante consegue ler.

## Segredos {#secrets}

A senha do admin, a chave de assinatura e as duas strings de conexão são segredos. No seu computador os dois
primeiros ficam no [armazém de segredos do Aspire](https://aspire.dev/reference/cli/commands/aspire-secret/), um
arquivo na sua pasta de usuário, fora do repositório. Esse armazém é só para desenvolvimento.

Num servidor eles pertencem ao cofre de segredos da plataforma, como os
[Secrets do Kubernetes](https://kubernetes.io/docs/concepts/configuration/secret/) ou um cofre de chaves na nuvem. Crie
novos para cada ambiente. Em especial, não reaproveite a senha do RabbitMQ das configurações de desenvolvimento do
AppHost. Ela está no repositório, então todo mundo a tem.

As duas APIs precisam da mesma chave de assinatura. Se recebem chaves diferentes, o login funciona e toda promoção falha
com 401, porque a Promotion API não consegue conferir um token que a Product API assinou.

## O banco de dados vai primeiro {#the-database-goes-first}

Código novo muitas vezes espera um índice ou uma coleção nova, então o [job de migração](/pt-BR/services/db-migration)
deve terminar antes que os programas novos iniciem. No AppHost, todos os outros programas .NET esperam por ele. Essa
linha, [`WaitForCompletion`](/pt-BR/services/apphost), só funciona no seu computador e não tem efeito num deploy.

Num servidor isso vira um passo à parte: rode o job, confira que ele termina sem erro, e só então inicie o resto. Nesse
tempo os programas **antigos** ainda rodam com o banco **novo**. Então uma migração pode acrescentar coisas, mas não pode
remover nem renomear o que o código antigo usa. A remoção espera uma versão posterior. Isso é conhecido como
[expandir e contrair](https://martinfowler.com/bliki/ParallelChange.html) (expand and contract).

::: details A quarta migração, vista assim
A migração 3 tornou o código do produto único em `Promotions`, e a migração 4 derrubou esse índice, para um produto poder
ter várias promoções. Derrubar um limite é seguro nessa ordem. O código antigo roda bem sem o índice.

A outra direção não é segura. Um índice único novo pode falhar por causa de dados que já estão lá, e pode fazer o código
antigo falhar com dados que ele costumava gravar.
:::

## Parar sem perder uma oferta {#stopping-without-losing-a-sale}

Este é o atalho que doeria primeiro. A fila de um worker é apagada quando o worker para
([Mensagens que sobrevivem](/pt-BR/beyond/durable-messaging)). Uma oferta que começa enquanto o Product worker reinicia se
perde.

Enquanto as filas não forem duráveis, a ordem da atualização pode proteger você. O Promotion worker é o único programa que
começa e encerra ofertas, e ele não perde nada por estar desligado. Na próxima passada, acha tudo o que chegou na hora
nesse meio-tempo. Só é pulada uma promoção que começou e acabou enquanto ele estava desligado.

```mermaid
flowchart TB
  A["Pare o Promotion worker"] --> B["Espere os outros workers terminarem"]
  B --> C["Rode o job de migração"]
  C --> D["Atualize o Product worker, o Tagging worker e as APIs"]
  D --> E["Confira no RabbitMQ que os dois workers têm as suas filas"]
  E --> F["Inicie o Promotion worker"]
```

A vitrine fica no ar o tempo todo, fora o reinício da Product API. As ofertas que estão na hora começam um pouco
atrasadas.

Muitas plataformas fazem, em vez disso, uma **atualização gradual** (rolling update): iniciam a cópia nova antes de
parar a antiga. Com as filas exclusivas de hoje, o worker novo é recusado e para ao iniciar, enquanto o antigo está lá.
A plataforma então o inicia de novo e de novo, ou desiste da atualização. Para os workers, escolha "primeiro parar,
depois iniciar", que o Kubernetes chama de
[`Recreate`](https://kubernetes.io/docs/concepts/workloads/controllers/deployment/#strategy).
[Mais de uma instância](/pt-BR/beyond/scaling) tem os detalhes.

## Ele está saudável? {#is-it-healthy}

Uma plataforma pergunta a cada programa se ele está bem e o reinicia se não está. As respostas daqui dizem pouco:

- `/healthz`, nas duas APIs, sempre responde `Ok`, com o MongoDB acessível ou não.
- `/health` e `/alive` só existem no ambiente Development.
- Os workers não têm endereço nenhum. A plataforma só vê se o processo está rodando, e um Promotion worker em que toda
  passada falha está.

## O que o AppHost consegue gerar {#what-the-apphost-can-generate}

O AppHost já conhece todos os programas, conexões e segredos, e o Aspire consegue transformar isso em arquivos para um
destino de verdade. [`aspire publish`](https://aspire.dev/deployment/deploy-with-aspire/) os escreve, e `aspire deploy`
também os aplica. Os dois precisam de um **ambiente de computação** (compute environment) no AppHost, que diz qual é o
destino: Docker Compose, Kubernetes, Azure Container Apps e outros. Este AppHost não tem nenhum, então hoje os comandos não
têm o que fazer.

Acrescentar um deixaria algumas decisões em aberto:

- **A aplicação web.** Na hora de publicar, ela é só um conjunto de arquivos, e algo precisa
  [servi-los](https://aspire.dev/integrations/frameworks/javascript/).
- **Os endereços no navegador.** `VITE_API_URL` precisa ser o endereço público da API, conhecido na hora de gerar os
  arquivos.
- **MongoDB e RabbitMQ.** O AppHost roda um contêiner de cada, com um volume na mesma máquina. Ninguém faz backup disso.
  Num servidor, use um serviço gerenciado, ou planeje o backup antes do primeiro produto de verdade.

## O que este projeto acrescentaria primeiro {#what-this-project-would-add-first}

1. **Filas duráveis,** para que uma atualização não precise mais de uma ordem cuidadosa.
2. **Health checks que conferem alguma coisa,** incluindo um para os workers.
3. **HTTPS e um proxy na frente,** com o [endereço repassado](/pt-BR/beyond/security#limits-behind-a-proxy) configurado.
4. **Um ambiente Docker Compose no AppHost.** É o menor destino, e mostra o que mais está faltando.

<div class="deeper">

**Para ir mais fundo:** [O que vigiar em produção](/pt-BR/beyond/monitoring) é a próxima pergunta depois de "está
rodando?". O NCafe tem uma página sobre
[mudar um sistema enquanto ele está em uso](https://fredimachado.github.io/NCafe/pt-BR/beyond/deploying).

</div>
