# Consistência eventual

::: tip Em resumo
Depois que um admin salva uma promoção, a loja precisa de alguns segundos até o preço, a etiqueta e todos os navegadores
abertos concordarem com ela. Por um tempo, partes diferentes contam histórias um pouco diferentes. Esta página lista o que
um visitante pode ver no meio, explica por que isso é aceitável aqui e separa "um pouco atrasado" de "nunca", que é outro
problema.
:::

## Duas etiquetas, a alguns passos uma da outra {#two-labels-a-few-steps-apart}

Uma oferta de um cabo de instrumento começa na loja de música. Um ajudante troca a etiqueta de preço. O outro ainda está
a caminho com o adesivo "Save $1.60". Um cliente que passa nesse momento vê $18.90 e nenhum adesivo. Dez passos depois o
adesivo está colado, e a prateleira está certa de novo.

Ninguém errou. O trabalho tem várias partes, e as partes não acontecem no mesmo instante. Para esconder isso, a loja teria
de fechar o corredor até tudo estar pronto.

Em software, isso se chama **consistência eventual**. O nome vem do inglês "eventually", que quer dizer "no fim", e não
"de vez em quando". Se nada novo acontecer, todas as partes concordam no fim, e até lá podem ser diferentes. O contrário
é a **consistência forte**. Quem olha depois de uma mudança a vê inteira, onde quer que olhe.

## Para onde vai o tempo {#where-the-time-goes}

Vistos a partir do clique do admin, estes são os intervalos, um depois do outro:

```mermaid
flowchart TB
  Save["O admin salva a promoção"] -- "até 10 s" --> Pass["O Promotion worker olha"]
  Pass -- "mensagem" --> Price["O preço muda"]
  Pass -- "mensagem" --> Tag["A etiqueta aparece"]
  Price -- "mensagem, sinal" --> Wait["O navegador espera 0,3 s de silêncio"]
  Tag -- "mensagem, sinal" --> Wait
  Wait --> Fetch["O navegador busca os produtos"]
```

O primeiro intervalo é o longo. É a pausa do [Promotion worker](/pt-BR/concepts/scheduled-work), 10 segundos na
configuração Development. Os passos seguintes começam assim que uma mensagem chega. A última pausa é de 300
milissegundos, de propósito, para que dois sinais seguidos causem uma requisição só.

O primeiro intervalo existe para o admin também. A aba Promotions diz isso com todas as letras: "Promotion created. The
sale price appears once the promotion worker applies it, usually within about 10 seconds." Essa é a ferramenta mais
simples contra a confusão. Uma tela que promete "pronto" quando só o primeiro passo está pronto estaria errada. Uma que
diz o que vem a seguir é honesta e custa uma frase.

## O que um visitante pode ver no meio {#what-a-visitor-can-see-in-between}

O preço e a etiqueta são mudados por dois programas que não esperam um pelo outro. Veja o cabo, $20.50 antes e $18.90
durante a oferta:

| Momento | Preço exibido | Etiqueta exibida | O que aconteceu |
|---|---|---|---|
| A oferta começa | $18.90, antes $20.50 | Nenhuma ainda | O Product worker foi mais rápido |
| A oferta começa | $20.50 | Save $1.60 | O Tagging worker foi mais rápido |
| A oferta termina | $20.50 | Save $1.60 | O Product worker foi mais rápido |
| A oferta termina | $18.90, antes $20.50 | Nenhuma mais | O Tagging worker foi mais rápido |

As duas linhas do meio parecem estranhas, porque prometem uma economia sobre um preço normal. Elas duram até o worker mais
lento terminar e o navegador buscar de novo.

Um visitante cujo navegador não está conectado vê dados antigos por mais tempo. Uma vitrine que perdeu a conexão mantém
a última lista na tela até conectar de novo ou até alguém recarregar a página. A área Admin não escuta os sinais. Em
vez disso, a aba Promotions dela tem um botão **Refresh**.

### Duas leituras numa resposta {#two-reads-in-one-answer}

Há mais um intervalo, fácil de não notar. A resposta a uma única requisição pode misturar dois momentos. Para responder à
consulta `products`, a API lê todos os produtos e depois, numa segunda consulta, todas as etiquetas deles. Se um worker
grava entre as duas leituras, a resposta traz preços antigos e etiquetas novas. O próximo sinal conserta isso também,
porque o worker envia a mensagem dele depois de gravar.

## Menos cópias, menos contradições {#fewer-copies-fewer-contradictions}

A etiqueta Save guarda um valor, 1.60. O produto guarda dois preços cuja diferença também é 1.60. É um fato em dois
lugares, e os dois podem se afastar. Por exemplo, um admin pode subir o preço normal para $21.00 durante a oferta. A
etiqueta guardada continua dizendo 1.60.

A API evita a contradição não confiando na cópia:

```csharp
public static TagModel[] WithCurrentSaving(ProductModel product, TagModel[] tags)
{
    if (product.WasPrice is not { } wasPrice)
    {
        return tags;
    }

    var saving = wasPrice - product.Price;
    return tags.Select(tag => tag.Category == nameof(TagCategory.Save)
        ? tag with { Value = saving, Text = For(TagCategory.Save, saving) }
        : tag).ToArray();
}
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/GraphQL/ProductTags/TagText.cs)

Enquanto o produto está em oferta, o valor é calculado de novo a partir dos dois preços toda vez que alguém pergunta. O
visitante vê "Save $2.10", que combina com os preços ao lado. É um hábito útil. Um valor que você calcula na hora de ler
não tem como estar desatualizado.

A etiqueta Flash Deal é o caso contrário. O Tagging worker decide uma vez, quando a oferta começa, se ela termina em menos
de dois dias. Ninguém olha de novo. Uma oferta de cinco dias nunca ganha a etiqueta, nem no último dia.

## Por que isso é aceitável aqui {#why-this-is-acceptable-here}

Pergunte o que dá errado se alguém vê o estado mais antigo. Aqui a resposta é curta. Um visitante lê o preço de antes por
alguns segundos, e nada é vendido neste site.

O que a loja ganha em troca? Cada parte pode trabalhar sozinha. Salvar uma promoção funciona com o Tagging worker parado.
Um worker lento nunca faz um admin esperar. E ninguém precisa de uma transação que abranja dois programas.

Com um checkout a pergunta fica mais difícil, mas a resposta é a mesma na maioria das lojas. O preço na prateleira pode ter
alguns segundos de idade, e o preço no recibo não. Um programa decide no momento do pedido, a partir do próprio produto, e
avisa o cliente se o preço mudou.

Alguns dados não deveriam ser eventualmente consistentes de jeito nenhum. A regra "uma oferta por produto" é um exemplo.
O Product worker lê o produto logo antes de gravar, confere a regra ali e recusa uma segunda oferta. Sobra só uma
pequena brecha entre a leitura e a gravação, que [Duplicatas e conflitos](/pt-BR/beyond/duplicates-and-conflicts) fecha.
Quando uma regra precisa valer, confira-a onde os dados são gravados, não a partir de uma cópia.

## Atrasado não é o mesmo que nunca {#late-is-not-the-same-as-never}

A palavra "eventual" é uma promessa de que as partes vão concordar um dia, e alguma coisa precisa cumpri-la. Neste projeto
a promessa vale enquanto todos os programas estão rodando. Quando um está parado, uma mensagem pode se perder, e aí a
diferença é permanente. A loja não fica certa depois de dez segundos, nem depois de dez horas.

| | Atrasado | Nunca |
|---|---|---|
| Exemplo | Preço mudou, etiqueta ainda não | Preço mudou, etiqueta nunca vem |
| Causa | O outro worker ainda está ocupado | O outro worker estava parado, ou o handler falhou |
| O que conserta | Esperar | Alguém que perceba |

Há dois jeitos de cumprir a promessa. O primeiro é não perder mensagens, com filas duráveis e novas tentativas, como em
[Mensagens que sobrevivem](/pt-BR/beyond/durable-messaging). O segundo é uma **reconciliação**, um job que roda de vez em
quando, compara o que é com o que deveria ser e conserta a diferença. Nesta loja ele perguntaria: para cada promoção que
está valendo, o produto dela tem o preço da oferta e a etiqueta? Sistemas grandes costumam ter os dois, porque o segundo
também acha erros em que ninguém pensou.

::: details Outro sentido do mesmo termo
Muitos textos explicam a consistência eventual com cópias de um banco em vários servidores. Uma gravação vai para um
servidor e chega aos outros um momento depois, então um leitor que pergunta a outro servidor vê o valor antigo. Aqui há um
servidor MongoDB só, e uma leitura depois de uma gravação a vê. O atraso neste projeto vem de trabalho que é feito mais
tarde, por outro programa. O efeito para quem lê é quase o mesmo, e as perguntas a fazer também.
:::

## Perguntas para o seu próprio sistema {#questions-for-your-own-system}

- Que idade estes dados podem ter antes que alguém seja prejudicado ou se irrite? Dez segundos e uma hora levam a desenhos
  diferentes.
- A pessoa que fez a mudança a vê? As pessoas perdoam uma atualização atrasada para os outros. Elas se preocupam quando o
  próprio clique parece não fazer nada.
- Como você descobre que "atrasado" virou "nunca"? Meça. O número de promoções que já começaram e não estão no produto
  deveria ser zero quase o tempo todo.

<div class="deeper">

**Para ir mais fundo:** [Acompanhe uma promoção](/pt-BR/guide/follow-a-promotion) percorre os mesmos segundos passo a
passo. [Atualizações ao vivo](/pt-BR/concepts/real-time) explica o sinal para os navegadores, e
[Mensagens perdidas](/pt-BR/operations/lost-messages) mostra como consertar uma diferença que não some.

</div>

## Para saber mais {#learn-more}

- Werner Vogels, [Eventually consistent](https://www.allthingsdistributed.com/2008/12/eventually_consistent.html)
- Microsoft, [Challenges and solutions for distributed data management](https://learn.microsoft.com/dotnet/architecture/microservices/architect-microservice-container-applications/distributed-data-management)
- Wikipédia, [Consistência eventual](https://pt.wikipedia.org/wiki/Consist%C3%AAncia_eventual)
