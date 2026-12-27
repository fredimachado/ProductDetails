# REST endpoints and validation

::: tip In short
Every change in this project starts with an HTTP request to one of two APIs. Each address has its own folder, with a
class for the request, one for the checks and one for the work. A request that is filled in wrongly is refused before
the work starts, and a request that breaks a shop rule is refused by the rule. This page follows a request through both
and explains the answers it can get.
:::

## The form at the counter

Someone wants to add a product to the music shop. They fill in a form with the product code, the name, the description,
the picture and the price, and hand it to the clerk.

The clerk first looks at the form alone. Is every box filled in? Is the price above zero? If not, the form goes straight
back with a note next to each wrong box. The clerk does not need to open a drawer for that.

If the form is fine, the clerk opens the product cabinet. Now a different problem can turn up: there already is a
product with this code. No look at the form could have told them that. It depends on what the shop has.

Those are the two kinds of checking in an API. **Validation** looks at the request and nothing else. A **domain rule**
looks at the request together with what is stored.

## One folder for each address

An **endpoint** is one address of an API together with what it does. `POST /products/insert` is one. `POST` is the
[HTTP method](https://developer.mozilla.org/docs/Web/HTTP/Reference/Methods) for sending something to be processed.

Product Details writes its endpoints with [FastEndpoints](https://fast-endpoints.com/), a library that gives each
endpoint a class of its own. ASP.NET Core's more traditional style puts many of them into one
[controller](https://learn.microsoft.com/aspnet/core/web-api/). Here the folder `Products/Insert` holds everything about
one address:

| File | What is in it |
|---|---|
| `Request.cs` | The fields of the form |
| `Validator.cs` | The checks on those fields |
| `Endpoint.cs` | The address, who may call it, and the work |
| `Summary.cs` | A description and an example for the Swagger page |

[Folder](https://github.com/fredimachado/ProductDetails/tree/main/src/ProductDetails.Api/Products/Insert)

This is the endpoint:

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

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/Products/Insert/Endpoint.cs)

`Configure` runs once, when the program starts. `HandleAsync` runs for each request that got this far. The line
left out turns the request into a `Product`. There is no checking code, because the validator has already run.

At startup FastEndpoints searches the program for endpoint and validator classes and connects those that use the same
request class. No list has to be kept up to date. The two tag endpoints, assign and remove, share one request and one
validator in the folder above them.

## The checks on the form

A validator is a list of rules, written with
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

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/Products/Insert/Validator.cs)

When any rule fails, the endpoint's own code never runs. The caller gets status 400 and a list of the fields that need
attention. For a tag that an admin may not assign by hand, it looks like this:

```json
{
  "statusCode": 400,
  "message": "One or more errors occurred!",
  "errors": {
    "category": ["Category must be one of New, BestSeller, Clearance."]
  }
}
```

A list for each field is what a form on a screen needs, so that all mistakes can be shown at once.

::: details A validator lives as long as the program
FastEndpoints creates each validator once and uses it for every request. A rule such as
`GreaterThan(DateTimeOffset.UtcNow)` would read the clock on that one occasion. After a week, "in the future" would
still mean "after last Monday". The Promotion API's validator therefore uses `.Must(end => end > DateTimeOffset.UtcNow)`,
which reads the clock each time the rule runs. A comment in
[its code](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Promotion.Api/Promotions/Create/Validator.cs)
warns the next person.
:::

## The way of a request

```mermaid
flowchart TB
  In["POST with a JSON body"] --> Auth{"Valid admin token?"}
  Auth -- "no" --> E401["401 or 403"]
  Auth -- "yes" --> Valid{"Form filled in correctly?"}
  Valid -- "no" --> E400["400 with a list of fields"]
  Valid -- "yes" --> Work["The endpoint's code"]
  Work -- "a shop rule refuses" --> Rule["400 with a reason"]
  Work -- "something breaks" --> E500["500"]
  Work -- "done" --> Ok["200"]
```

The order matters. The login check comes first, so a request from a stranger is turned away before anybody reads its
form. The form check comes before the work, so nothing has to be undone.

The codes are standard [HTTP status codes](https://developer.mozilla.org/docs/Web/HTTP/Reference/Status). The first digit
tells you whose turn it is: with 4 the caller should change something, with 5 the server has a problem. Two more appear
on the login endpoint, 429 for too many attempts and 503 when no admin password is set. See
[Login and tokens](/concepts/authentication).

## When a shop rule says no

Rules live in the domain, and they refuse by throwing an exception, such as `DuplicateProductException`. All of these
exceptions share a base class, `DomainException`. One piece of code around all endpoints catches whatever is thrown and
turns it into an answer:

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

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/ExceptionHandlerExtensions.cs)

A domain exception carries a message written for people, so the caller may read it: "Product MG-001 already exists."
Anything else is a surprise, and its message may contain details about the server. In Production the caller gets a
neutral sentence instead. During development the real message is more useful, so it is sent.

The endpoints stay short because of this. None of them has a `try` block, and a new rule needs no new code in the API.

## Where it could be stricter

**Every refusal is a 400.** HTTP has more precise codes. A missing product could be
[404](https://developer.mozilla.org/docs/Web/HTTP/Reference/Status/404), and a code that is taken could be
[409](https://developer.mozilla.org/docs/Web/HTTP/Reference/Status/409). With one code for all, a program that calls the
API has to read the text to tell them apart. The Admin area shows the text to a person, so here it does no harm.

**There are several shapes of error.** A failed validation has `errors`, and a broken rule has `reason`. The web app has
to look for both:

```js
const error = await response.json().catch(() => null);
const messages = Object.values(error?.errors ?? {}).flat();
throw new AdminApiError(
  response.status,
  messages.length ? messages : [error?.reason ?? `HTTP ${response.status}`],
);
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/admin/adminApi.js)

There is a standard for this, [problem details](https://www.rfc-editor.org/rfc/rfc9457), with fixed field names such as
`title`, `status` and `detail`. The login endpoint's 503 follows it. The exception handler means to. It sets the content
type `application/problem+json`, but the line after it writes the body with `WriteAsJsonAsync`, which sets the content
type to `application/json` again, and the field names are its own.

**Refusals are logged as errors.** The handler writes every exception to the log at the level Error with its stack
trace, including "Product MG-001 already exists". An admin's typing mistake then looks like a fault of the system, which
matters once somebody sets an alarm on errors.

**The addresses are not textbook REST.** In [REST](https://en.wikipedia.org/wiki/REST) the address names a thing and the
method says what to do with it, as in `PUT /products/MG-001`. Here the address says what to do and the method is always
`POST`. It reads well and works. You give up what `PUT` promises, that sending the same request twice is safe.

## Why changes use REST at all

Reads go through [GraphQL](/concepts/graphql), which could also carry changes. A change has no use for its main strength,
choosing fields. "Add this product" has one form, one permission and one outcome, and a status code says that outcome in a
way that every tool understands. The price is that the web app speaks two languages to the Product API.

<div class="deeper">

**Go deeper:** [REST endpoints](/reference/rest-endpoints) lists every address with its fields and limits.
[Add an endpoint](/contributing/add-an-endpoint) walks through writing one, and
[Domain and infrastructure](/concepts/layers) follows one rule from the form to the database.

</div>

## Learn more

- FastEndpoints, [Get started](https://fast-endpoints.com/docs/get-started) and
  [Validation](https://fast-endpoints.com/docs/validation)
- FluentValidation, [Documentation](https://docs.fluentvalidation.net/en/latest/)
- Microsoft, [Web API design best practices](https://learn.microsoft.com/azure/architecture/best-practices/api-design)
