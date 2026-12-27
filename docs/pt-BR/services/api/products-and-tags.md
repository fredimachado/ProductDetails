# Produtos e tags

::: tip Em resumo
Quatro endpoints REST alteram o catálogo: cadastrar um produto, atualizar um produto, colocar uma etiqueta nele e tirar
uma etiqueta. Os quatro exigem um token de admin, seguem os mesmos passos e terminam com um sinal para as vitrines
abertas. A parte interessante é o que eles recusam, principalmente quando um produto está em oferta.
:::

## A etiquetadora e os adesivos {#the-price-gun-and-the-stickers}

Um funcionário anda pela loja com uma etiquetadora e um rolo de adesivos. A maior parte do trabalho é simples: uma
etiqueta de preço nova aqui, um adesivo **New** ali. Duas coisas pedem cuidado.

Um cabo de guitarra está em oferta. A etiqueta de preço mostra $18.90 em números grandes e $20.50 riscado. O
fornecedor aumentou o preço, então o preço normal precisa virar $22.00. O funcionário tem que mudar o número pequeno
e riscado e deixar o grande em paz.

E o adesivo amarelo **Save** não está no rolo. Ele pertence à oferta, e quem cuida das ofertas é que cola e descola.

As duas regras estão nesta parte da Product API.

## Os quatro endpoints {#the-four-endpoints}

| Endpoint | Corpo | O que faz |
|---|---|---|
| `POST /products/insert` | `stockcode`, `name`, `description`, `image`, `price` | Cadastra um produto |
| `POST /products/update` | Os mesmos cinco campos | Altera tudo, menos o código do produto |
| `POST /products/tags/assign` | `stockcode`, `category` | Coloca uma etiqueta |
| `POST /products/tags/remove` | `stockcode`, `category` | Tira uma etiqueta |

Um **código do produto**, como `MG-001`, é o nome do produto no sistema. Ele nunca muda depois que o produto existe.

Toda requisição passa pelos mesmos passos:

```mermaid
flowchart TB
  R[Requisição] --> T{"Token de admin válido?"}
  T -- "não" --> E1["401 ou 403"]
  T -- "sim" --> V{"Os campos fazem sentido?"}
  V -- "não" --> E2["400 com uma mensagem por campo"]
  V -- "sim" --> D{"As regras da loja permitem?"}
  D -- "não" --> E3["400 com um motivo"]
  D -- "sim" --> S["Grava no MongoDB"]
  S --> N["Avisa as vitrines"]
  N --> O["200, corpo vazio"]
```

A resposta de sucesso não tem corpo, então quem chamou pergunta o novo estado pelo GraphQL. Não existe endpoint que
apague um produto.

## Os campos fazem sentido? {#do-the-fields-make-sense}

Cada endpoint é uma pasta com alguns arquivos pequenos: `Request.cs` para os campos, `Validator.cs` para as
verificações, `Endpoint.cs` para o trabalho e `Summary.cs` para a página do Swagger. O validador usa o
[FluentValidation](https://docs.fluentvalidation.net/), uma biblioteca em que uma regra se lê quase como uma frase:

```csharp
RuleFor(x => x.Stockcode)
    .NotEmpty()
    .MinimumLength(2)
    .MaximumLength(10);
// ...
RuleFor(x => x.Image)
    .NotEmpty();

RuleFor(x => x.Price)
    .GreaterThan(0);
```

| Campo | Regra |
|---|---|
| `stockcode` | 2 a 10 caracteres |
| `name` | 2 a 50 caracteres |
| `description` | 2 a 2000 caracteres |
| `image` | Não pode estar vazio |
| `price` | Maior que 0 |

Estas são as regras para cadastrar e editar um produto. Os dois endpoints de etiquetas só exigem um `stockcode` que não
esteja vazio e uma `category` que um admin possa colocar.

Quando uma verificação falha, o código do endpoint não roda, e a resposta lista as mensagens de cada campo. Esta é a
resposta a uma etiqueta que um admin não pode colocar:

```json
{
  "statusCode": 400,
  "message": "One or more errors occurred!",
  "errors": {
    "category": ["Category must be one of New, BestSeller, Clearance."]
  }
}
```

`image` é a primeira parte do nome de um arquivo na aplicação web, como `cable` para `cable-sm.png`. Ele não pode estar
vazio, porque o schema GraphQL promete uma imagem para cada produto. Um único produto sem ela quebraria a lista inteira.
A API não tem como saber quais arquivos a aplicação web tem, então um nome errado é gravado e resulta em um quadro de
produto com a imagem quebrada. O formulário da área Admin evita isso oferecendo uma lista com os nomes que existem.

## Cadastrar um produto {#adding-a-product}

O endpoint de cadastro é o caminho mais curto do projeto entre a requisição e o banco de dados:

```csharp
var product = new Product(request.Stockcode, request.Name, request.Description, request.Image, request.Price);

await _productRepository.InsertAsync(product, cancellationToken);
await _notifier.NotifyAsync(cancellationToken);

await Send.OkAsync(cancellationToken);
```

Ele não confere se o código já está em uso. Olhar primeiro e gravar depois deixaria uma brecha em que outra requisição
poderia gravar o mesmo código. Em vez disso, quem recusa o segundo é o banco de dados, porque `Stockcode` tem um
**índice único**, uma lista que o MongoDB mantém para que dois produtos não tenham o mesmo código. O repositório
transforma essa recusa em uma regra da loja, "Product MG-001 already exists.", com status 400.

## Alterar um produto {#changing-a-product}

É na atualização que a oferta importa. O endpoint carrega o produto e pede que ele mesmo se revise:

```csharp
public Product Revise(string name, string description, string image, decimal regularPrice)
{
    if (WasPrice is null)
    {
        return new Product(Stockcode, name, description, image, regularPrice);
    }

    if (regularPrice <= Price)
    {
        throw new InvalidRegularPriceException(Stockcode, regularPrice, Price);
    }

    return new Product(Stockcode, name, description, image, Price, regularPrice, PromotionId);
}
```

Fonte: [`Product.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Domain/Products/Product.cs)

O `price` da requisição sempre significa o preço **normal**. O que acontece com ele depende do produto:

| O produto está | `price` vai para | O preço atual |
|---|---|---|
| Fora de oferta | `Price` | Vira o novo |
| Em oferta | `WasPrice` | Continua sendo o preço de oferta |

No caso do cabo de $18.90, enviar 22 muda o número riscado para $22.00. Enviar 18 é recusado: "The regular price
18 of product MG-001 must be higher than its current sale price 18.9." Do contrário, o quadro mostraria uma oferta mais
cara que o preço normal. O produto também mantém o seu `PromotionId`, a ligação com a promoção que iniciou a oferta,
para que a oferta ainda consiga terminar direito.

Portanto, um admin não consegue encerrar uma oferta editando o produto. Esse é o trabalho do **Stop** na
[Promotion API](/pt-BR/services/promotion-api).

::: details Mais fundo: uma edição e uma oferta no mesmo momento
A atualização lê o produto, altera em memória e grava todos os campos de volta. O Product worker faz o mesmo quando uma
oferta começa ou termina. Se os dois leem o produto antes de qualquer um gravar, vale quem grava por último, e a outra
mudança se perde.

Suponha que um admin corrija um erro de digitação no instante exato em que uma oferta começa. O worker grava o preço de
oferta. A requisição do admin, que leu o produto logo antes, grava o preço normal de volta e limpa o `WasPrice`. A
promoção conta como aplicada, e o produto custa o preço normal. No caminho contrário, o erro de digitação volta.

A brecha dura só o tempo de uma leitura e uma gravação, então é improvável que você a veja na sua máquina. Nada no
código a impede. [Duplicatas e conflitos](/pt-BR/beyond/duplicates-and-conflicts) mostra duas formas de fechá-la.
:::

## Colocar e tirar uma etiqueta {#putting-a-tag-on-and-taking-it-off}

Há dois tipos de etiqueta. As etiquetas **manuais** são a opinião de um admin sobre um produto: `New`, `BestSeller`,
`Clearance`. As etiquetas de **promoção**, `Save` e `FlashDeal`, vêm de uma oferta, e só o
[Tagging worker](/pt-BR/services/tagging-worker) as coloca. A lista das manuais fica em um só lugar, junto das regras
da loja:

```csharp
public static readonly IReadOnlySet<TagCategory> ManualCategories =
    new HashSet<TagCategory> { TagCategory.New, TagCategory.BestSeller, TagCategory.Clearance };
```

O validador usa essa lista, então pedir `Save` dá 400 com "Category must be one of New, BestSeller, Clearance." A grafia
precisa ser idêntica: `bestseller` e `Best Seller` também são recusados. O handler do comando confere a mesma lista de
novo. Essa segunda verificação nunca dispara por este endpoint, e protege a regra caso outro programa envie o comando um
dia.

Os dois endpoints de etiquetas enviam um **comando**, um objeto que descreve a ação, a um handler. Cadastrar e atualizar
falam direto com o repositório. Os dois estilos funcionam. [Comandos e handlers](/pt-BR/concepts/commands) os compara.

Colocar uma etiqueta faz isto, em ordem:

1. Confere se o produto existe. Se não: "The product MG-099 was not found.", status 400.
2. Carrega o registro de etiquetas do produto ou começa um vazio.
3. Acrescenta a etiqueta, a menos que o produto já a tenha ligada.
4. Grava o registro.

Tirar é parecido, mas não apaga. A etiqueta é desligada, e etiquetas desligadas nunca são devolvidas. Colocar a mesma
etiqueta depois substitui a entrada antiga, então o registro não cresce a cada mudança.

As duas ações podem ser repetidas sem risco. Colocar uma etiqueta duas vezes deixa uma só, e tirar uma etiqueta que não
está lá não muda nada. A resposta é 200 todas as vezes. Uma operação que você pode repetir sem mudar o resultado se
chama [idempotente](https://developer.mozilla.org/docs/Glossary/Idempotent).

::: details Mais fundo: as etiquetas têm a mesma corrida
Gravar etiquetas também significa ler, combinar e gravar a lista inteira. O Tagging worker grava o mesmo registro. Se
uma oferta começa no mesmo instante em que um admin coloca **Clearance**, uma das duas mudanças pode se perder. O
conserto é simples: coloque a etiqueta de novo, ou veja [Mensagens perdidas](/pt-BR/operations/lost-messages) para as
etiquetas da oferta.
:::

## Avisar as vitrines {#telling-the-storefronts}

Todo endpoint chama `NotifyAsync` depois de gravar, e as vitrines abertas carregam os produtos de novo. O sinal vai
direto desta API para os navegadores. Ele não passa pelo RabbitMQ, então uma edição na área Admin aparece mesmo com o
RabbitMQ parado. [O hub de produtos](/pt-BR/services/api/live-updates) tem os detalhes.

O sinal é enviado mesmo quando nada mudou, por exemplo depois de tirar uma etiqueta que não estava lá. Isso custa uma
busca a mais.

<div class="deeper">

**Para ir mais fundo:** [Endpoints REST](/pt-BR/reference/rest-endpoints) lista todos os campos, status e mensagens.
[A área Admin](/pt-BR/services/web/admin) mostra os formulários que chamam esses endpoints.

</div>
