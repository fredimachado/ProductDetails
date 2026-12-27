# Portas e URLs

::: tip Em resumo
Uma porta é o número que identifica a entrada de um programa em uma máquina. Esta página lista todas as portas do projeto
quando ele roda com o Aspire, onde cada número é definido e o que fazer quando uma porta já está ocupada.
:::

Vários programas podem dividir uma máquina porque cada um escuta em uma **porta** própria, um número de 1 a 65535. Em
`http://localhost:5076`, `localhost` é a sua própria máquina e `5076` é a porta. Dois programas não podem escutar na mesma.

## Os endereços que você abre {#the-addresses-you-open}

| O quê | Endereço |
|---|---|
| Vitrine | Uma porta nova a cada início. O painel tem o link, ao lado de `productdetails-web`. |
| Admin area | O endereço da vitrine com `/admin` no final |
| Editor GraphQL | `http://localhost:5076/graphql` |
| Product API, página para experimentar os endpoints | `http://localhost:5076/swagger` |
| Promotion API, página para experimentar os endpoints | `http://localhost:5110/swagger` |
| Página de administração do RabbitMQ | `http://localhost:45672` |
| Painel do Aspire | `https://localhost:17141` |

Dois deles pedem um login:

- **A página de administração do RabbitMQ** tem o usuário `guest`. O painel mostra a senha nos detalhes de `rabbitmq`.
- **O painel do Aspire** quer um token. O link que o AppHost imprime ao iniciar já o contém, então abra esse link, e não
  o endereço puro.

## Tudo o que escuta {#everything-that-listens}

| Recurso | Porta na sua máquina | Porta dentro do contêiner | Definida em |
|---|---|---|---|
| `mongodb` | 57017 | 27017 | `Program.cs` do AppHost |
| `rabbitmq` | 55672 | 5672 | `Program.cs` do AppHost |
| `rabbitmq`, página de administração | 45672 | 15672 | `Program.cs` do AppHost |
| `productdetails-api` | 5076 | | O `launchSettings.json` dela |
| `productdetails-promotion-api` | 5110 | | O `launchSettings.json` dela |
| `productdetails-web` | Escolhida pelo Aspire | | A variável `PORT` |

As portas fixas pertencem a um programa auxiliar do Aspire chamado `dcp`, que repassa cada chamada para o contêiner ou a
API certa. Por isso o `docker ps` mostra outros números de porta para os dois contêineres. Procure-os ali pelo nome:
`mongodb-` e `rabbitmq-`, cada um seguido de algumas letras.

Os três workers e o job de migração não escutam em porta nenhuma. Eles só abrem conexões próprias, então nada consegue
chamá-los.

As APIs usam `http` puro, então as requisições, inclusive a que leva a senha do admin, não são criptografadas no caminho.
Em uma única máquina isso não é problema. [Faça o deploy](/pt-BR/beyond/deploying) diz o que muda em outros lugares.

::: details Por que a aplicação web recebe uma porta nova a cada vez
O AppHost acrescenta a aplicação web sem dizer uma porta. O Aspire então escolhe uma livre e a passa na variável `PORT`, que
o `vite.config.js` lê. As APIs aceitam chamadas de qualquer endereço, então não precisam conhecê-la.

Se você iniciar a aplicação web sozinha com `npm run dev`, não há `PORT`, e ela usa 3000.
:::

## As portas do próprio painel do Aspire {#the-aspire-dashboard-s-own-ports}

Elas estão no
[`launchSettings.json`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.AppHost/Properties/launchSettings.json)
do AppHost, que tem dois perfis. `https` vem primeiro, então é o que `dotnet run` usa.

| Finalidade | Perfil `https` | Perfil `http` |
|---|---|---|
| A página do painel | `https://localhost:17141` e `http://localhost:15244` | `http://localhost:15244` |
| Receber logs, métricas e traces | `https://localhost:21060` | `http://localhost:19249` |
| Informar o painel sobre os recursos | `https://localhost:22092` | `http://localhost:20142` |

O perfil `http` serve para uma máquina em que o certificado de desenvolvimento do `https` dá problema. O Aspire recusa
endereços sem criptografia para o painel, a menos que a variável de ambiente `ASPIRE_ALLOW_UNSECURED_TRANSPORT` seja
`true`, então o perfil a define. Inicie-o com
`dotnet run --project src/ProductDetails.AppHost --launch-profile http`.

## Caminhos {#paths}

| Programa | Caminhos |
|---|---|
| Product API | `/graphql`, `/auth/login`, `/products/...`, `/hubs/products`, `/swagger`, `/healthz`, `/health`, `/alive` |
| Promotion API | `/promotions`, `/promotions/stop`, `/swagger`, `/healthz`, `/health`, `/alive` |
| Aplicação web | `/admin` para a Admin area, todo o resto para a vitrine |

[Endpoints REST](/pt-BR/reference/rest-endpoints) e [Schema GraphQL](/pt-BR/reference/graphql-schema) descrevem o que eles
fazem.

## Conectar uma ferramenta sua {#connecting-a-tool-of-your-own}

O [MongoDB Compass](https://www.mongodb.com/products/tools/compass) e ferramentas parecidas conectam em `localhost:57017`.
O endereço completo, com usuário, senha e opções, está no painel: selecione `productdetails-api` e procure a variável de
ambiente `ConnectionStrings__mongodb`. Para ver os dados sem instalar nada, use o shell dentro do contêiner.
[Olhe por dentro](/pt-BR/run/look-inside) traz o comando.

## O site da documentação {#the-documentation-site}

`npm run dev` em `docs/` serve este site em `http://localhost:5173`, o padrão do [VitePress](https://vitepress.dev/). Se
essa porta estiver ocupada, ele tenta o número seguinte.

## Quando uma porta está ocupada {#when-a-port-is-taken}

Uma porta fixa tem uma desvantagem: só um programa pode ocupá-la. Se outro chegou antes, pare esse programa ou mude o
número.

| Para mudar | Altere |
|---|---|
| MongoDB ou RabbitMQ | O número no `Program.cs` do AppHost |
| Uma API | `applicationUrl` no `launchSettings.json` dela |

Com o Aspire, a aplicação web descobre sozinha o endereço novo de uma API. O
[script de dados de exemplo](/pt-BR/run/seed-data) não, então passe `-ApiUrl` ou `-PromotionApiUrl` para ele. Os padrões em
`config.js` só importam quando a aplicação web roda sem o Aspire.

Isto mostra qual programa usa uma porta, aqui a 5076:

```powershell
Get-Process -Id (Get-NetTCPConnection -LocalPort 5076 -State Listen).OwningProcess
```

Se a resposta for `dcp`, um AppHost ainda está rodando. Pare-o como [Rode com o Aspire](/pt-BR/run/aspire) descreve.
