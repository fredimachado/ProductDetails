# Testar sem o mundo externo

::: tip Em resumo
Os testes deste projeto não precisam de banco de dados, nem de RabbitMQ, nem de espera. Eles trocam o mundo externo por
pequenos substitutos, inclusive um relógio que podem ajustar à mão. Esta página mostra como isso funciona para as regras e
para as APIs web. Ela também diz com clareza o que estes testes não conseguem contar, já que um substituto só prova aquilo
em que o autor dele acreditava.
:::

## Um ensaio com um calendário de papel {#a-rehearsal-with-a-paper-calendar}

A loja de música quer ter certeza de que uma oferta termina quando deveria. Ela poderia começar uma oferta de verdade,
esperar até domingo à meia-noite e olhar a prateleira. Isso leva dias, e, se algo der errado, os clientes veem.

Ou ela faz um ensaio nos fundos. A prateleira é uma mesa, o caderno é uma folha de papel, e alguém diz "suponha que é
domingo, meia-noite". Os ajudantes fazem o que fariam. Um minuto depois todos sabem se o plano funciona.

Um ensaio confere o plano. Ele não confere se a cola das etiquetas de verdade segura. Os dois tipos de verificação têm o
seu lugar, e é bom saber qual deles você tem.

Em programação, um **teste de unidade** é um ensaio desses para uma parte pequena. A mesa e a folha de papel se chamam
[test doubles](https://martinfowler.com/bliki/TestDouble.html) (dublês de teste). Um que funciona de verdade, só que de um
jeito mais simples, é um **fake**.

## Fakes atrás de interfaces {#fakes-behind-interfaces}

A classe que decide quando uma oferta começa, `PromotionScheduler`, precisa de três coisas: as promoções, os produtos e um
jeito de enviar mensagens. Ela as pede como [interfaces](/pt-BR/concepts/layers), uma lista de métodos sem código nenhum. O
programa em execução entrega as classes do MongoDB e do RabbitMQ. Um teste entrega fakes. Este substitui o RabbitMQ:

```csharp
internal sealed class FakeBusPublisher : IBusPublisher
{
    public List<IBusMessage> Published { get; } = [];
    public bool IsDown { get; set; }

    public Task Publish<T>(T message) where T : class, IBusMessage
    {
        if (IsDown)
        {
            throw new InvalidOperationException("The broker is down.");
        }

        Published.Add(message);
        return Task.CompletedTask;
    }
}
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/tests/ProductDetails.Domain.Tests/Promotions/Fakes.cs)

Ele "envia" uma mensagem pondo-a numa lista, e o teste olha a lista depois. Ele também sabe fazer o papel de um RabbitMQ
que não responde. Um teste liga `IsDown`, roda uma passada que falha, desliga de novo e confere que a passada seguinte
envia a mensagem. Com o broker de verdade, você teria de parar um contêiner para isso. Os repositórios fake fazem o
mesmo trabalho para promoções e produtos.

Não há nenhuma biblioteca de dublês de teste envolvida. Fakes escritos à mão custam algumas linhas, e um fake serve a muitos
testes. Eles também deixam um teste perguntar pelo resultado, "uma mensagem foi enviada?", em vez do caminho até ele, "este
método foi chamado com estes argumentos?". Um teste do segundo tipo quebra cada vez que alguém arruma o código, mesmo quando
ele continua funcionando.

## Um relógio que você pode ajustar {#a-clock-you-can-set}

Regras sobre tempo são chatas de testar, a não ser que a hora seja um valor comum. Aqui uma promoção vale de cinco minutos
atrás até daqui a cinco minutos:

```csharp
[Fact]
public async Task RunAsync_AppliedPromotion_IsRevertedOnlyWhenItEnds()
{
    // ...
    await _scheduler.RunAsync(Now, CancellationToken.None);
    _publisher.Published.Clear();

    await _scheduler.RunAsync(Now.AddMinutes(4), CancellationToken.None);
    _publisher.Published.Should().BeEmpty();

    await _scheduler.RunAsync(Now.AddMinutes(5), CancellationToken.None);
    _publisher.Published.Should().ContainSingle()
        // ...
    _promotions.IsExpired(promotion.PromotionId!).Should().BeTrue();
}
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/tests/ProductDetails.Domain.Tests/Promotions/PromotionSchedulerTests.cs)

Cinco minutos passam num instante. O teste também acerta a borda em cheio. Depois de quatro minutos nada acontece, e aos
cinco a oferta acabou. Erros em regras sobre tempo estão quase sempre nessas bordas, então teste-as de propósito: logo
antes, exatamente em cima, logo depois.

Nem toda classe recebe a hora como um valor. As que precisam olhar um relógio pedem um
[`TimeProvider`](https://learn.microsoft.com/dotnet/standard/datetime/timeprovider-overview), e um teste entrega um cujo
`Now` ele pode mudar. Os testes do [token do admin](/pt-BR/concepts/authentication) usam isso para ir até um segundo antes e
um segundo depois da hora. O relógio deles começa no ano de 2030, por um motivo esperto que um comentário no código explica.
Se alguma parte lesse o relógio de verdade por engano, estaria anos fora, e o teste falharia.

Uma regra escapa. Se uma oferta ganha a etiqueta Flash Deal depende de `DateTimeOffset.UtcNow`, o relógio de verdade, lido
no meio do handler. Nenhum teste consegue ajustar isso, e não há nenhum para essa regra. Se você quer uma primeira mudança
pequena neste projeto, passe um `TimeProvider` para lá.

## Testar uma API sem rede {#testing-an-api-without-a-network}

Alguns erros não estão em nenhuma classe sozinha. O endpoint está mesmo protegido? Uma senha errada leva a 401? A sexta
tentativa é recusada? Para essas perguntas, os testes iniciam uma aplicação ASP.NET Core de verdade na memória:

```csharp
private static WebApplicationBuilder CreateBuilder(IConfiguration config, TimeProvider clock)
{
    var builder = WebApplication.CreateSlimBuilder();
    builder.WebHost.UseTestServer();

    // Registered before AddAdminAuth, whose TryAdd keeps it.
    builder.Services.AddSingleton(clock);
    builder.Services.AddAdminAuth(config);

    return builder;
}
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/tests/ProductDetails.Api.Tests/Auth/TestHosts.cs)

`UseTestServer` troca o servidor web por um que recebe as requisições direto do teste, sem porta de rede. A requisição
segue então o caminho de sempre, por limite de tentativas, verificação de login, validação e endpoint. É muito código
de verdade para um teste. Um endpoint de etiquetas que não pede mais a política de admin, por exemplo, apareceria aqui e
em nenhum teste de unidade.

Repare no que os testes não fazem. Eles não iniciam o programa em si. Montam uma pequena aplicação só com as partes de
que precisam. Isso deixa o MongoDB de fora, e tem um custo. Se alguém apagasse uma linha do `Program.cs` de verdade, ou
mudasse a ordem dos passos nele, estes testes continuariam passando.

## O que um fake não consegue contar {#what-a-fake-cannot-tell-you}

Um fake se comporta como o autor dele acha que a coisa de verdade se comporta. A consulta que procura promoções que se
sobrepõem é um bom exemplo. A de verdade é um filtro do MongoDB. O fake tem a mesma regra mais uma vez, escrita em C#.
Um teste com o fake poderia provar que o handler reage certo a uma sobreposição, e ninguém escreveu esse teste ainda.
Se o filtro do MongoDB tivesse `<=` onde deveria ter `<`, nenhum teste notaria.

::: details O mesmo objeto, ou uma cópia?
Olhe de perto dois dos fakes. O das etiquetas entrega uma cópia do que guarda, como um banco faria. O dos produtos entrega o
próprio objeto guardado. Se um handler mudasse o produto e esquecesse de salvá-lo, a mudança estaria no fake do mesmo jeito,
e o teste passaria. O primeiro jeito é melhor. Quando você escrever um fake, entregue cópias, ou faça o teste conferir que o
método de salvar foi chamado. Os testes das etiquetas fazem as duas coisas.
:::

## O que os testes cobrem {#what-the-tests-cover}

Há dois projetos de teste, um para as regras do domínio e um para a Product API.

| Coberto | Não coberto |
|---|---|
| Regras de um produto, e de revisá-lo durante uma oferta | Os comandos que aplicam e encerram o preço de uma oferta |
| Criar e parar uma promoção | Os endpoints da Promotion API |
| Quando as promoções são anunciadas, também depois de uma passada que falhou | O laço do worker, e o envio pelo RabbitMQ |
| Que as etiquetas de uma promoção são postas uma vez só | A regra da Flash Deal, e encerrar as etiquetas de uma promoção |
| Login, token, política de admin, limite de tentativas | Consultas GraphQL e DataLoaders |
| Endpoints de admin para produtos e etiquetas | Todas as consultas e índices do MongoDB |
| O texto das etiquetas, e o sinal para os navegadores | A aplicação web |

A coluna da esquerda é onde está a maioria das decisões, então é um bom começo. A da direita tem dois tipos de lacuna. Os
comandos que aplicam uma oferta poderiam ser testados amanhã com os fakes que já existem. O código do MongoDB e do RabbitMQ
precisa da coisa de verdade.

Para isso, muitos projetos usam o [Testcontainers](https://testcontainers.com/). O teste inicia um MongoDB de verdade no
Docker, roda contra ele e o joga fora. Testes assim levam segundos em vez de milissegundos. Alguns deles, para as consultas
que importam, pegam o que nenhum fake pega. Um passo além,
[o Aspire consegue iniciar o sistema inteiro](https://aspire.dev/testing/overview/) para um teste. Um teste que cria uma
promoção e espera o preço novo cobriria as mensagens, as filas e os dois workers. Seria lento, e seria o único a provar que
as partes se encaixam.

Uma regra prática comum é: muitos testes pequenos, menos com um banco de verdade e pouquíssimos que precisam de tudo.

## Bons hábitos para copiar {#good-habits-to-copy}

- **O nome diz o que deveria acontecer.** `RunAsync_PromotionThatEndedBeforeItWasApplied_IsNeverAppliedOrReverted` é
  comprido. Quando ele falha, você sabe o problema antes de abrir o arquivo.
- **Testes para o que não pode acontecer.** Depois de uma mudança recusada, os testes conferem que nada foi salvo e que
  nenhum sinal saiu.
- **Nenhum estado compartilhado.** Cada teste faz os seus próprios fakes, então a ordem dos testes não importa.

<div class="deeper">

**Para ir mais fundo:** [Rode as verificações](/pt-BR/contributing/checks) tem os comandos, para os testes e para a
aplicação web. [Domínio e infraestrutura](/pt-BR/concepts/layers) explica as interfaces que tornam os fakes possíveis, e
[Acrescente um endpoint](/pt-BR/contributing/add-an-endpoint) inclui escrever o teste dele.

</div>

## Para saber mais {#learn-more}

- Martin Fowler, [Mocks aren't stubs](https://martinfowler.com/articles/mocksArentStubs.html)
- Ham Vocke, [The practical test pyramid](https://martinfowler.com/articles/practical-test-pyramid.html)
- Microsoft, [Unit testing best practices](https://learn.microsoft.com/dotnet/core/testing/unit-testing-best-practices)
- Microsoft, [Test ASP.NET Core middleware](https://learn.microsoft.com/aspnet/core/test/middleware), sobre o servidor de
  teste
