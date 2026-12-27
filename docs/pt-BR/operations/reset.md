# Apague os dados

::: tip Em resumo
Na maioria das vezes, o script de dados de exemplo é tudo de que você precisa: ele esvazia a loja e a enche com os dados
de exemplo. Esta página também mostra como ter uma loja realmente vazia, como cancelar todos os tokens de admin e como
voltar ao estado de um download novo. Ela explica onde fica cada dado e cada senha, para você apagar a coisa certa.
:::

## Três lugares que lembram {#three-places-that-remember}

Imagine que você quer abrir a loja de música do zero. Esvaziar as prateleiras é a parte óbvia. Mas a loja também tem
um cofre com as chaves do depósito, e os funcionários ainda carregam os passes de hoje de manhã. Esvazie as prateleiras,
e as chaves continuam servindo. Troque a fechadura, e as chaves antigas não servem mais.

O projeto também guarda as coisas em três lugares:

| O quê | Onde fica |
|---|---|
| Produtos, promoções, etiquetas e quais migrações já rodaram | O volume Docker do MongoDB |
| As exchanges do RabbitMQ e o login dele | O volume Docker do RabbitMQ |
| A senha do admin, a senha do MongoDB, a chave que assina os tokens | O armazém de segredos do Aspire |

Um [volume](https://docs.docker.com/engine/storage/volumes/) é um armazenamento que o Docker mantém quando um contêiner é
removido. O [armazém de segredos](https://aspire.dev/reference/cli/commands/aspire-secret/) é um arquivo na sua pasta de
usuário, fora do repositório. `aspire secret path` mostra onde ele está.

Parar a loja não apaga nada disso. O próximo início encontra tudo como estava.

## De qual limpeza você precisa? {#which-reset-do-you-need}

| Você quer | Faça isto |
|---|---|
| Os dados de exemplo, novinhos | [Rode o script de dados](#reload-the-sample-data) |
| Uma loja vazia | [Remova o volume do MongoDB](#an-empty-shop) |
| Ninguém mais logado | [Troque a chave de assinatura](#cancel-every-token) |
| O estado de um download novo | [Remova volumes e segredos](#everything-from-zero) |

## Recarregue os dados de exemplo {#reload-the-sample-data}

Com a loja rodando, a partir da raiz do repositório, no PowerShell 7:

```powershell
./scripts/Seed-MusicGear.ps1 -AdminPassword "<admin password>"
```

O script apaga todos os documentos de `Products`, `Promotions` e `ProductTags`, **inclusive os seus**, sem perguntar.
Depois cria doze produtos e seis promoções pelas APIs. Ele não toca nas coleções em si, nos índices nem no registro das
migrações.

Ele também é o conserto mais rápido para uma oferta travada, porque o produto travado e a promoção dele são apagados junto
com o resto. As novas ofertas precisam dos workers, então inicie antes os que você tiver parado.
[Carregue os dados de exemplo](/pt-BR/run/seed-data) descreve cada passo e os erros possíveis.

## Uma loja vazia {#an-empty-shop}

O script sempre enche a loja de novo. Se você quer prateleiras vazias, remova o volume do MongoDB:

1. Pare a loja: **Ctrl+C** depois de `dotnet run` ou `aspire run`, ou `aspire stop` depois de `aspire start`. O Docker não
   remove um volume que um contêiner está usando.
2. Descubra o nome exato:

   ```sh
   docker volume ls --filter name=productdetails.apphost
   ```

   Ele se parece com `productdetails.apphost-<hash>-mongodb-data`.
3. Remova-o. Isso não pode ser desfeito:

   ```sh
   docker volume rm productdetails.apphost-<hash>-mongodb-data
   ```
4. Inicie a loja. O Aspire cria um volume novo, e a migração cria as coleções e os índices de novo.

Você pode deixar o volume do RabbitMQ onde está. As filas deste projeto são temporárias, então nenhuma mensagem sobrevive
nele, e os programas criam as exchanges se elas faltarem.

::: details A lista mostra mais de um hash
O Aspire monta o `<hash>` a partir da pasta em que o AppHost está. Uma segunda cópia do repositório em outra pasta tem os
seus próprios volumes, e a mesma cópia também, depois que você move ou renomeia a pasta. A loja então parece vazia, embora
nada tenha sido apagado. Volte a pasta para o lugar, e os dados aparecem de novo.
:::

## Cancele todos os tokens {#cancel-every-token}

Um token de admin vale por uma hora, e nada no servidor consegue cancelar um só. Você pode invalidar todos de uma vez
trocando a chave que os assina:

1. Remova a chave guardada:

   ```sh
   aspire secret delete Parameters:admin-jwt-signing-key
   ```
2. Pare a loja e inicie de novo. O AppHost cria uma chave nova, guarda-a e a entrega às duas APIs.

A partir daí, todo token mais antigo recebe 401. Uma área Admin aberta percebe na próxima mudança que você salvar e mostra
o formulário de login.

Trocar a **senha** não faz isso. A senha só é conferida no login, então um token que já existe continua funcionando até a
hora dele acabar. Já remover a senha de vez barra todos os tokens, porque as duas APIs passam a recusar toda requisição de
admin. [Login](/pt-BR/services/api/login) explica os dois casos.

## Tudo do zero {#everything-from-zero}

Isto traz de volta o estado de um download novo. Você vai precisar definir uma senha do admin de novo.

1. Pare a loja.
2. Remova os dois volumes, com os nomes de `docker volume ls`:

   ```sh
   docker volume rm productdetails.apphost-<hash>-mongodb-data productdetails.apphost-<hash>-rabbitmq-data
   ```
3. Apague os segredos deste projeto, na raiz do repositório:

   ```sh
   aspire secret delete Parameters:admin-password
   aspire secret delete Parameters:admin-jwt-signing-key
   aspire secret delete Parameters:mongodb-password
   ```
4. [Defina uma senha do admin](/pt-BR/run/aspire) e inicie a loja.

::: warning Nunca apague os segredos mantendo o volume do MongoDB
O MongoDB define a senha quando inicia com um volume vazio, e a guarda ali. Dali em diante, ele ignora a que o Aspire
passa. Se você apaga os segredos, o Aspire inventa uma senha nova, o volume antigo ainda espera a antiga, e todos os
programas são recusados. Remova o volume também, ou devolva o valor antigo em `Parameters:mongodb-password`.
:::

Se você só quer trocar a senha do admin, não apague nada. Grave a nova por cima da antiga e reinicie a loja:

```sh
aspire secret set Parameters:admin-password "<admin password>"
```

<div class="deeper">

**Para ir mais fundo:** [AppHost e service defaults](/pt-BR/services/apphost) mostra onde os volumes, as senhas e as chaves
são declarados. [Mensagens perdidas](/pt-BR/operations/lost-messages) conserta uma oferta sem apagar as outras.

</div>
