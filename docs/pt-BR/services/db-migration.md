# Migração do banco de dados

::: tip Em resumo
O job de migração prepara o banco de dados e termina. Ele cria as três coleções e seus índices, um passo numerado de
cada vez, e anota quais passos já foram feitos para nunca repetir nenhum. Hoje são quatro passos, e o quarto remove algo
que o terceiro criou. As APIs e os workers só iniciam depois que esse job terminou.
:::

## A loja antes da inauguração {#the-shop-before-opening-day}

Antes de uma loja de música abrir, alguém monta as prateleiras e coloca as placas: produtos aqui, adesivos ali,
promoções naquela gaveta. Isso acontece uma vez. Quando a loja precisa de mais uma prateleira, ninguém reconstrói a
loja. Alguém instala essa prateleira e anota no caderno, para que a próxima pessoa saiba que já está feito.

Uma **migração** é uma mudança dessas na estrutura de um banco de dados
([schema migration](https://en.wikipedia.org/wiki/Schema_migration) na Wikipedia, em inglês). O job de migração é um
pequeno programa .NET que guarda a lista de mudanças. A cada início ele lê o caderno, faz as mudanças que faltam e para.

O [MongoDB](https://www.mongodb.com/docs/manual/introduction/) não exige muita estrutura. Ele cria uma **coleção**, um
grupo de registros parecidos, na primeira vez que algo é salvo nela. O que vale a pena preparar é o **índice único**,
uma regra que o próprio MongoDB faz cumprir: dois registros não podem ter o mesmo valor nesse campo. O projeto usa um
para garantir que um código do produto pertença a um só produto.

## Como ele começa {#how-it-starts}

Fora as migrações, o programa são dois arquivos curtos. O primeiro conecta no banco e registra o trabalho:

```csharp
var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();

var db = await DB.InitAsync("ProductDetails",
    MongoClientSettings.FromConnectionString(builder.Configuration.GetConnectionString("MongoDb")));

builder.Services.AddSingleton(db);
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
```

Fonte: [`Program.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.DbMigration/Program.cs)

1. `AddServiceDefaults` acrescenta os logs, traces e health checks que todos os programas .NET daqui compartilham. Veja
   [AppHost e service defaults](/pt-BR/services/apphost).
2. `DB.InitAsync` vem do [MongoDB.Entities](https://mongodb-entities.com/), a biblioteca que o projeto usa para falar com
   o MongoDB. Ela abre o banco `ProductDetails` e envia um `ping`. Se o MongoDB não responde, o programa falha aqui,
   antes de ter mudado qualquer coisa.
3. `Worker` é registrado como hosted service, o nome que o .NET dá a um código que roda em segundo plano enquanto o
   programa está vivo.

O worker faz o trabalho e depois para o programa:

```csharp
protected override async Task ExecuteAsync(CancellationToken stoppingToken)
{
    _logger.LogInformation("Running migrations...");

    await db.MigrateAsync();

    _logger.LogInformation("Migrations complete.");

    _hostApplicationLifetime.StopApplication();
}
```

Fonte: [`Worker.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.DbMigration/Worker.cs)

A última linha é importante. Um host .NET com um serviço em segundo plano roda até alguém mandar parar. O
`StopApplication` transforma este programa em um job que roda uma vez só. Por isso, no painel do Aspire, o recurso
`productdetails-dbmigration` termina como **Finished** enquanto os outros serviços continuam em **Running**.

## Como o MigrateAsync decide o que rodar {#how-migrateasync-decides-what-to-run}

O `MigrateAsync` pertence ao MongoDB.Entities. Ele funciona como o caderno:

```mermaid
flowchart TB
  A["Encontra todas as classes que implementam IMigration"] --> B["Lê o maior número em _migration_history_"]
  B --> C{"Há migração com número maior?"}
  C -- "sim" --> D["Roda a de menor número"]
  D --> E["Salva número, nome e duração"]
  E --> C
  C -- "não" --> F["Pronto"]
```

- O número vem do nome da classe. `_001_initialize_productdetails` é a migração 1, chamada
  `initialize productdetails`.
- O caderno é uma coleção chamada `_migration_history_`, no mesmo banco. Cada registro guarda `Number`, `Name` e
  `TimeTakenSeconds`.
- A biblioteca compara apenas com o **maior** número salvo. Se duas pessoas criam migrações em dois branches e a de
  número 6 roda antes de a de número 5 entrar no código, a 5 é pulada para sempre naquele banco.

::: details O que acontece quando uma migração falha
A migração que falhou não é salva em `_migration_history_`, porque a gravação acontece depois do sucesso. O erro sai de
`ExecuteAsync`, o host para e, desde o .NET 11, `Run` lança o erro de novo, então o processo termina com um código de
falha
([notas da mudança](https://learn.microsoft.com/dotnet/core/compatibility/extensions/11/ihost-runasync-stopasync-throw-backgroundservice-failure)).

Na próxima vez que o job começa, ele tenta de novo a partir da migração que falhou. Não existe rollback: o que a
migração fez antes do erro fica no banco. As APIs e os workers não iniciam, porque esperam o job terminar sem erro. O painel
mostra cada um deles como **Failed to start**.
:::

## As quatro migrações e a história que elas contam {#the-four-migrations-and-their-story}

Cada migração é uma classe com um método, `UpgradeAsync`. Esta é a primeira:

```csharp
public class _001_initialize_productdetails : IMigration
{
    public async Task UpgradeAsync()
    {
        await DB.Default.CreateCollectionAsync<ProductEntity>(options => { });

        await DB.Default.Index<ProductEntity>()
            .Key(p => p.Stockcode, KeyType.Ascending)
            .Option(o => o.Unique = true)
            .CreateAsync();
    }
}
```

Fonte: [`_001_initialize_productdetails.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.DbMigration/Migrations/_001_initialize_productdetails.cs)

As duas seguintes fazem o mesmo para as outras coleções, e a última tira algo de lá:

| Migração | O que faz |
|---|---|
| [`_001_initialize_productdetails`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.DbMigration/Migrations/_001_initialize_productdetails.cs) | Cria `Products` com um índice único em `Stockcode` |
| [`_002_initialize_producttags`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.DbMigration/Migrations/_002_initialize_producttags.cs) | Cria `ProductTags` com um índice único em `Stockcode` |
| [`_003_initialize_promotions`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.DbMigration/Migrations/_003_initialize_promotions.cs) | Cria `Promotions` com um índice único em `Stockcode` |
| [`_004_delete_promotions_stockcode_index`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.DbMigration/Migrations/_004_delete_promotions_stockcode_index.cs) | Remove o índice que a número 3 criou |

Para produtos e etiquetas, "um registro por código do produto" está certo. Para promoções, está errado. Uma promoção não
é apagada quando termina, então um código único permitiria a cada produto uma única promoção na vida inteira. O cabo
poderia entrar em oferta uma vez e nunca mais.

O histórico do repositório mostra como foi. A migração 3 chegou junto com a primeira versão da Promotion API. Quatro dias
depois, no mesmo dia em que entrou o código para criar promoções, a migração 4 removeu o índice:

```csharp
await DB.Default.Index<PromotionEntity>()
    .DropAsync("Stockcode(Asc)");
```

`Stockcode(Asc)` é o nome que o MongoDB.Entities dá a um índice quando ninguém escolhe um: o campo e a direção.

A regra que substituiu o índice é mais flexível e mais exata: um produto pode ter muitas promoções, mas duas delas não
podem se sobrepor no tempo. Um índice único não consegue expressar isso, então a verificação fica no código que cria uma
promoção. Veja [Promotion API](/pt-BR/services/promotion-api).

### Por que não editar a migração 3? {#why-not-just-edit-migration-3}

Porque já existem bancos onde a migração 3 rodou. O número dela está no caderno deles, então uma versão editada nunca
rodaria ali, e esses bancos ficariam com o índice antigo. Uma migração nova chega a todos os bancos, antigos e novos. Em
um banco recém-criado, o job cria o índice e o remove instantes depois, o que não custa nada.

Essa é a regra prática para migrações: depois que uma rodou em algum lugar que importa, deixe como está e acrescente
outra.

## Quem espera pelo job {#who-waits-for-the-job}

O AppHost inicia o job assim:

```csharp
var dbMigration = builder.AddDotnetProject("productdetails-dbmigration",
    "../ProductDetails.DbMigration/ProductDetails.DbMigration.csproj")
    .WithReferenceWait(mongoDb);
```

Fonte: [`Program.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.AppHost/Program.cs) do AppHost

Ou seja, o job espera até o MongoDB estar saudável. Ele não precisa do RabbitMQ. No sentido contrário, as duas APIs e os
três workers esperam pelo job. Cada um deles tem esta linha:

```csharp
    .WaitForCompletion(dbMigration)
```

O [`WaitForCompletion`](https://aspire.dev/hub/glossary/waitforcompletion/) segura um programa até o job terminar, e
terminar sem erro. O `WaitFor`, que os programas usam para o MongoDB e o RabbitMQ, seria o errado aqui. Ele espera até
algo estar rodando, e um job que está rodando ainda não fez o trabalho dele.

```mermaid
flowchart TB
  M[("MongoDB")] --> J["Job de migração"]
  J -- "terminou" --> S["Duas APIs e três workers"]
  R[("RabbitMQ")] --> S
  S -- "a aplicação web espera pelas duas APIs" --> W["Aplicação web"]
```

Da segunda vez em diante, o job não encontra nada para fazer e a espera acaba num instante. É a primeira vez que precisa
dela. Se os serviços começassem lado a lado com o job, um deles poderia usar um banco que ainda não tem índices:

- **As leituras funcionariam.** Pedir produtos em uma coleção que não existe devolve uma lista vazia. O Promotion worker
  não encontraria promoções.
- **Uma gravação criaria a coleção antes da hora.** A migração ainda funcionaria, porque o MongoDB aceita uma requisição
  para criar uma coleção que já existe com as mesmas opções
  ([documentação do MongoDB](https://www.mongodb.com/docs/manual/reference/command/create/)).
- **Dois produtos com o mesmo código poderiam ser salvos.** O `ProductRepository` não procura um produto existente
  antes. Ele insere e deixa o índice único recusar o segundo. Sem o índice, os dois entrariam, e depois a migração 1
  falharia, porque o MongoDB não consegue construir um índice único sobre valores repetidos.

O último caso é raro, e trabalhoso de consertar. Uma linha em cada programa o elimina.

O `WaitForCompletion` só funciona enquanto o AppHost roda os programas na sua máquina. Em um sistema publicado o tráfego
é real, e outra coisa precisa garantir que o job vá primeiro.

<div class="deeper">

**Para ir mais fundo:** [Faça o deploy](/pt-BR/beyond/deploying) trata de rodar as migrações antes que a nova versão dos
serviços comece.

</div>

## Rodar de novo {#running-it-again}

O job roda toda vez que o AppHost inicia, e rodar duas vezes não muda nada. Duas coisas para saber:

- **Esvaziar as coleções não é recomeçar do zero.** O [script de dados de exemplo](/pt-BR/run/seed-data) apaga os
  documentos e não toca em `_migration_history_` nem nos índices, então depois dele o job não tem nada para fazer.
- **Apagar o volume do MongoDB é recomeçar do zero.** O caderno vai junto, e as quatro migrações rodam de novo no próximo
  início. Veja [Apague os dados](/pt-BR/operations/reset).

Se alguém remove uma coleção à mão, os índices dela também somem, mas o caderno continua dizendo que a migração rodou. O
job não traz o índice de volta.

::: details Duas cópias do job ao mesmo tempo
O `MigrateAsync` não usa nenhuma trava. Duas cópias iniciadas juntas leriam o mesmo maior número e rodariam as mesmas
migrações. Criar o mesmo índice duas vezes não faz mal. Remover um índice duas vezes é um erro, então a cópia mais lenta
poderia falhar na migração 4, e uma migração que muda dados poderia aplicar a mudança duas vezes. O AppHost inicia uma
cópia só, então isso só aparece em um deploy que rode várias.
:::

## Acrescentar uma migração {#adding-a-migration}

Imagine que buscar promoções ficou lento, porque depois da migração 4 nenhum índice ajuda a encontrar as promoções de um
produto. O próximo passo seria uma quinta classe na pasta
[`Migrations`](https://github.com/fredimachado/ProductDetails/tree/main/src/ProductDetails.DbMigration/Migrations). Este
é um esboço, não um código do repositório:

```csharp
public class _005_index_promotions_by_stockcode : IMigration
{
    public async Task UpgradeAsync()
    {
        await DB.Default.Index<PromotionEntity>()
            .Key(p => p.Stockcode, KeyType.Ascending)
            .Key(p => p.EndDateUtc, KeyType.Ascending)
            .CreateAsync();
    }
}
```

Não há lista para atualizar. A biblioteca encontra a classe pela interface. Use o próximo número livre, escolha um nome
curto e escreva a migração de modo que uma segunda execução, depois de uma falha no meio, não cause estrago.

As classes de entidade, como `PromotionEntity`, pertencem a
[`ProductDetails.Infrastructure`](https://github.com/fredimachado/ProductDetails/tree/main/src/ProductDetails.Infrastructure/Data)
e são internas a ele. O arquivo do projeto dá acesso ao job de migração. Isso evita uma segunda descrição dos mesmos
registros. O custo é que migrações antigas usam a entidade de hoje: renomeie `Stockcode` e a migração 1 muda junto.

<div class="deeper">

**Para ir mais fundo:** [Modelo de dados](/pt-BR/reference/data-model) lista todas as coleções, campos e índices depois
das quatro migrações.

</div>