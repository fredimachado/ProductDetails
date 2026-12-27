# Endpoints REST e validação

::: tip Em resumo
Toda mudança neste projeto começa com uma requisição HTTP a uma de duas APIs. Cada endereço tem a sua própria pasta, com
uma classe para a requisição, uma para as verificações e uma para o trabalho. Uma requisição mal preenchida é recusada
antes de o trabalho começar, e uma requisição que quebra uma regra da loja é recusada pela regra. Esta página acompanha
uma requisição pelas duas e explica as respostas que ela pode receber.
:::

## O formulário no balcão {#the-form-at-the-counter}

Alguém quer incluir um produto na loja de música. Preenche um formulário com o código do produto, o nome, a descrição, a
imagem e o preço, e o entrega ao atendente.

Primeiro o atendente olha só o formulário. Todos os campos estão preenchidos? O preço é maior que zero? Se não, o
formulário volta na hora, com uma anotação ao lado de cada campo errado. Para isso o atendente não precisa abrir nenhuma
gaveta.

Se o formulário está bom, o atendente abre o arquivo de produtos. Agora pode aparecer outro tipo de problema: já existe
um produto com esse código. Olhar o formulário nunca mostraria isso. Depende do que a loja tem.

Esses são os dois tipos de verificação numa API. A **validação** olha a requisição e nada mais. Uma **regra de domínio**
olha a requisição junto com o que está guardado.

## Uma pasta para cada endereço {#one-folder-for-each-address}

Um **endpoint** é um endereço de uma API junto com o que ele faz. `POST /products/insert` é um deles. `POST` é o
[método HTTP](https://developer.mozilla.org/docs/Web/HTTP/Reference/Methods) para enviar algo a ser processado.

O Product Details escreve os seus endpoints com o [FastEndpoints](https://fast-endpoints.com/), uma biblioteca que dá a
cada endpoint uma classe própria. O estilo mais tradicional do ASP.NET Core junta vários num
[controller](https://learn.microsoft.com/aspnet/core/web-api/). Aqui a pasta `Products/Insert` tem tudo sobre um
endereço:

| Arquivo | O que tem nele |
|---|---|
| `Request.cs` | Os campos do formulário |
| `Validator.cs` | As verificações desses campos |
| `Endpoint.cs` | O endereço, quem pode chamá-lo e o trabalho |
| `Summary.cs` | Uma descrição e um exemplo para a página do Swagger |

[Pasta](https://github.com/fredimachado/ProductDetails/tree/main/src/ProductDetails.Api/Products/Insert)

Este é o endpoint:

```csharp
public override void Configure()
{
    Post("/products/insert");
    Policies(AuthConstants.AdminPolicy);
}

public override async Task HandleAsync(Request request, CancellationToken cancellationToken)
{
    // ...
    await _productRepository.InsertAsync(product, cancellationToken);
    await _notifier.NotifyAsync(cancellationToken);

    await Send.OkAsync(cancellationToken);
}
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/Products/Insert/Endpoint.cs)

`Configure` roda uma vez, quando o programa inicia. `HandleAsync` roda para cada requisição que chegou até ali. A
linha deixada de fora transforma a requisição num `Product`. Não há código de verificação, porque o validador já rodou.

Ao iniciar, o FastEndpoints procura no programa as classes de endpoint e de validador e liga as que usam a mesma classe
de requisição. Não há lista para manter em dia. Os dois endpoints de etiquetas, assign e remove, dividem uma requisição e
um validador na pasta acima deles.

## As verificações do formulário {#the-checks-on-the-form}

Um validador é uma lista de regras, escrita com o
[FluentValidation](https://docs.fluentvalidation.net/en/latest/):

```csharp
public Validator()
{
    RuleFor(x => x.Stockcode)
        .NotEmpty()
        .MinimumLength(2)
        .MaximumLength(10);
    // ...
    RuleFor(x => x.Price)
        .GreaterThan(0);
}
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/Products/Insert/Validator.cs)

Quando alguma regra falha, o código do endpoint nunca roda. Quem chamou recebe o status 400 e uma lista dos campos que
precisam de atenção. Para uma etiqueta que um admin não pode atribuir à mão, ela fica assim:

```json
{
  "statusCode": 400,
  "message": "One or more errors occurred!",
  "errors": {
    "category": ["Category must be one of New, BestSeller, Clearance."]
  }
}
```

Uma lista para cada campo é do que um formulário numa tela precisa, para mostrar todos os enganos de uma vez.

::: details Um validador vive tanto quanto o programa
O FastEndpoints cria cada validador uma vez e o usa em todas as requisições. Uma regra como
`GreaterThan(DateTimeOffset.UtcNow)` leria o relógio só nessa ocasião. Depois de uma semana, "no futuro" ainda
significaria "depois da segunda-feira passada". Por isso o validador da Promotion API usa
`.Must(end => end > DateTimeOffset.UtcNow)`, que lê o relógio cada vez que a regra roda. Um comentário no
[código dele](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Promotion.Api/Promotions/Create/Validator.cs)
avisa a próxima pessoa.
:::

## O caminho de uma requisição {#the-way-of-a-request}

```mermaid
flowchart TB
  In["POST com um corpo JSON"] --> Auth{"Token de admin válido?"}
  Auth -- "não" --> E401["401 ou 403"]
  Auth -- "sim" --> Valid{"Formulário bem preenchido?"}
  Valid -- "não" --> E400["400 com uma lista de campos"]
  Valid -- "sim" --> Work["O código do endpoint"]
  Work -- "uma regra da loja recusa" --> Rule["400 com um motivo"]
  Work -- "algo quebra" --> E500["500"]
  Work -- "pronto" --> Ok["200"]
```

A ordem importa. A verificação do login vem primeiro, então a requisição de um estranho é recusada antes que alguém
leia o formulário. A verificação do formulário vem antes do trabalho, então nada precisa ser desfeito.

Os códigos são [status HTTP](https://developer.mozilla.org/docs/Web/HTTP/Reference/Status) padrão. O primeiro dígito diz
de quem é a vez: com 4, quem chamou deve mudar algo; com 5, o problema é do servidor. Mais dois aparecem no endpoint de
login, 429 para tentativas demais e 503 quando nenhuma senha do admin está definida. Veja
[Login e tokens](/pt-BR/concepts/authentication).

## Quando uma regra da loja diz não {#when-a-shop-rule-says-no}

As regras ficam no domínio e recusam lançando uma exceção, como `DuplicateProductException`. Todas essas exceções têm a
mesma classe base, `DomainException`. Um trecho de código em volta de todos os endpoints captura o que for lançado e o
transforma numa resposta:

```csharp
var isDomainException = exHandlerFeature.Error is DomainException;
var code = isDomainException ? 400 : ctx.Response.StatusCode;
var reason = exHandlerFeature.Error.Message;

// ...

var errorResponse = new InternalErrorResponse
{
    Status = isDomainException ? "Bad Request" : "Internal Server Error!",
    Code = code,
    Reason = useGenericReason && !isDomainException ? "An unexpected error has occurred." : reason,
    Note = "See application log for stack trace."
};
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/ExceptionHandlerExtensions.cs)

Uma exceção de domínio leva uma mensagem escrita para pessoas, então quem chamou pode lê-la: "Product MG-001 already
exists." Qualquer outra é uma surpresa, e a mensagem pode ter detalhes sobre o servidor. Em Production, quem chamou
recebe uma frase neutra no lugar. Durante o desenvolvimento a mensagem real é mais útil, então ela é enviada.

Os endpoints ficam curtos por causa disso. Nenhum deles tem um bloco `try`, e uma regra nova não exige código novo na
API.

## Onde poderia ser mais rigoroso {#where-it-could-be-stricter}

**Toda recusa é um 400.** O HTTP tem códigos mais precisos. Um produto que não existe poderia ser
[404](https://developer.mozilla.org/docs/Web/HTTP/Reference/Status/404), e um código já usado poderia ser
[409](https://developer.mozilla.org/docs/Web/HTTP/Reference/Status/409). Com um código para tudo, um programa que chama
a API precisa ler o texto para distinguir os casos. A área Admin mostra o texto a uma pessoa, então aqui isso não faz
mal.

**Há vários formatos de erro.** Uma validação que falha tem `errors`, e uma regra quebrada tem `reason`. A aplicação web
precisa procurar os dois:

```js
const error = await response.json().catch(() => null);
const messages = Object.values(error?.errors ?? {}).flat();
throw new AdminApiError(
  response.status,
  messages.length ? messages : [error?.reason ?? `HTTP ${response.status}`],
);
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/admin/adminApi.js)

Existe um padrão para isso, o [problem details](https://www.rfc-editor.org/rfc/rfc9457), com nomes de campos fixos como
`title`, `status` e `detail`. O 503 do endpoint de login o segue. O tratador de exceções tem a intenção. Ele define o tipo
de conteúdo `application/problem+json`, mas a linha seguinte escreve o corpo com `WriteAsJsonAsync`, que troca o tipo de
conteúdo de volta para `application/json`, e os nomes dos campos são próprios.

**Recusas viram erros no log.** O tratador escreve toda exceção no log no nível Error, com o stack trace, inclusive
"Product MG-001 already exists". Um engano de digitação de um admin fica parecendo um defeito do sistema, o que importa
quando alguém configura um alarme para erros.

**Os endereços não são REST de livro.** Em [REST](https://pt.wikipedia.org/wiki/REST) o endereço diz o nome de uma coisa e
o método diz o que fazer com ela, como em `PUT /products/MG-001`. Aqui o endereço diz o que fazer e o método é sempre
`POST`. É fácil de ler e funciona. Você abre mão do que o `PUT` promete, que enviar a mesma requisição duas vezes é
seguro.

## Por que as mudanças usam REST {#why-changes-use-rest-at-all}

As leituras passam pelo [GraphQL](/pt-BR/concepts/graphql), que também poderia levar as mudanças. Uma mudança não
aproveita o ponto forte dele, a escolha de campos. "Inclua este produto" tem um formulário, uma permissão e um resultado,
e um status diz esse resultado de um jeito que toda ferramenta entende. O preço é que a aplicação web fala duas línguas
com a Product API.

<div class="deeper">

**Para ir mais fundo:** [Endpoints REST](/pt-BR/reference/rest-endpoints) lista todos os endereços com os seus campos e
limites. [Acrescente um endpoint](/pt-BR/contributing/add-an-endpoint) mostra passo a passo como escrever um, e
[Domínio e infraestrutura](/pt-BR/concepts/layers) acompanha uma regra do formulário até o banco de dados.

</div>

## Para saber mais {#learn-more}

- FastEndpoints, [Get started](https://fast-endpoints.com/docs/get-started) e
  [Validation](https://fast-endpoints.com/docs/validation)
- FluentValidation, [Documentação](https://docs.fluentvalidation.net/en/latest/)
- Microsoft, [Web API design best practices](https://learn.microsoft.com/azure/architecture/best-practices/api-design)
