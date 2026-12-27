# Security in a real system

::: tip In short
The project's login is small and careful: short-lived tokens, a limit on attempts, and no access at all until a password
is set. A real shop needs more. Everyone shares one password, a stolen token works until it expires, and the limit on
attempts stops making sense behind a proxy. This page goes through each gap, says how serious it is here, and ends with
what to fix first.
:::

## One key for everybody

Mia has a single key to the office, and everyone who helps out has a copy. It opens every drawer. When a helper leaves,
Mia has to change the lock and give everyone a new key. And when the till is short, the key can't say who was there.

That is the shared admin password. It works for one person. It stops working with the second.

## What is already done well

- **Closed by default.** Without `ADMIN_PASSWORD` nobody can log in, and even older tokens are refused.
- **The password is compared in constant time.** The time to answer says nothing about how much of a guess was right.
- **Tokens live for one hour,** and both APIs check the signature, the issuer, the audience and the expiry.
- **A missing or short signing key stops the program at startup.** It can't run insecurely by accident.
- **Every rule is checked outside the browser too.** The checks in the Admin forms are only there to help.

[Login and tokens](/concepts/authentication) explains how each of these works.

## No names, no history

Every token says the same thing: `sub` is `admin`. So the system can't answer "who put the cymbal on sale for one
dollar?". It also doesn't write down that anybody did. A promotion has no field for its author.

The usual answer is not a table of users and passwords of your own. It is an
[identity provider](https://en.wikipedia.org/wiki/Identity_provider), such as Microsoft Entra ID or Keycloak, that checks
people's passwords and second factors and hands out tokens
([OpenID Connect](https://openid.net/developers/how-connect-works/)). The APIs already work with tokens, so they would
change little: they would trust another issuer. The login endpoint and the shared password would go away.

With names in the tokens, two more things become possible. Roles, such as "may start sales" and "may edit products", and
a record of who changed what.

## A token can't be taken back

A token is valid until its hour is over. No list of valid tokens exists, so there is nothing to remove one from. The
**Logout** button only makes the browser forget its copy. This is what ends a stolen token early:

| Action | Effect |
|---|---|
| Change the admin password | None. Old tokens keep working. |
| Change the signing key and restart both APIs | All tokens stop working, everyone logs in again |
| Remove the password and restart both APIs | Nobody has access until it is set again |

The first row surprises people. The password is needed only to get a token, and the signature does not depend on it. If a
token or the password has leaked, change **both** the password and the signing key.

One hour is a fair compromise for a small shop. Systems that need more use tokens of a few minutes together with a
renewal that the server can refuse.

## A token in the browser

The Admin area keeps the token in the browser's
[`sessionStorage`](https://developer.mozilla.org/docs/Web/API/Window/sessionStorage). It is gone when the tab closes, and
other websites can't read it. But every script that runs on the shop's own page can. If an attacker manages to run code
there ([cross-site scripting](https://developer.mozilla.org/docs/Web/Security/Attacks/XSS)), the token can be copied and
used elsewhere.

React helps, because it treats text from the server as text and not as HTML. A
[content security policy](https://developer.mozilla.org/docs/Web/HTTP/Guides/CSP), a list of the places scripts may come
from, helps more, and the project sends none.

The stricter way is an `HttpOnly` cookie, which no script can read. The browser then sends it by itself, even when
another website causes the request, so the APIs need protection against
[forged requests](https://developer.mozilla.org/docs/Web/Security/Attacks/CSRF). Neither choice is free.

::: details One key that signs and checks
Both APIs hold the same signing key, because the method used, HS256, signs and checks with one key. The Promotion API
only needs to check, but it could also create tokens. If someone breaks into either one, they can make themselves an
admin.

With a pair of keys, for example RS256, the Product API would keep the private key and sign, and the Promotion API would
get the public one, which can only check. An identity provider works this way.
:::

## Any website may call the APIs

Browsers let a page read answers from another address only if that address agrees. This is called
[CORS](https://developer.mozilla.org/docs/Web/HTTP/Guides/CORS). Both APIs agree to everyone:

```csharp
options.AddPolicy(AllowAllPolicy,
    policy => policy.AllowAnyOrigin()
                    .AllowAnyMethod()
                    .AllowAnyHeader())
```

Source: [`CorsExtensions.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/CorsExtensions.cs)

This is less dangerous than it looks, because of the choice above. The token is not in a cookie, so another website can't
use Mia's login. It can only read what every visitor may read. If you ever switch to cookies, this policy has to go
first.

On a server, name the web app's address with `WithOrigins`. And keep in mind that CORS is a rule for browsers. A script on
someone's computer ignores it.

## Limits behind a proxy

The login allows five attempts a minute for each address:

```csharp
options.AddPolicy(PolicyName, context => RateLimitPartition.GetFixedWindowLimiter(
    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
    _ => new FixedWindowRateLimiterOptions
    {
        PermitLimit = 5,
        Window = TimeSpan.FromMinutes(1),
        QueueLimit = 0,
    }));
```

Source: [`LoginRateLimit.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/Auth/Login/LoginRateLimit.cs)

A real site usually has a [reverse proxy](https://en.wikipedia.org/wiki/Reverse_proxy) in front, a server that accepts
all requests and passes them on. To the API, every request then comes from the proxy. All visitors share one address and
one set of five attempts. A stranger who sends five wrong passwords a minute keeps Mia out for as long as they like.

ASP.NET Core can read the original address from the `X-Forwarded-For` header that proxies add, with its
[forwarded headers middleware](https://learn.microsoft.com/aspnet/core/host-and-deploy/proxy-load-balancer). It is off
unless you turn it on, and it must run before the rate limiter. Tell it which proxies to believe. Anyone can send that
header, and an API that believes everyone gives an attacker a new address, and five new attempts, for every request.

Even when it works, the limit only slows down guessing. Five a minute are 7,200 a day from one address, and an attacker
can have many addresses. A long random password is what stops them. The limit is also counted separately in
[each copy of the API](/beyond/scaling).

## Open doors behind the shop

- **No HTTPS.** The programs listen on plain HTTP, and nothing redirects. On a server the password and the tokens
  must travel encrypted, which is usually the proxy's job.
- **The API description is public.** Both APIs serve their [Swagger](https://swagger.io/docs/specification/v3_0/about/)
  pages in every environment, and `/graphql?sdl` on the Product API gives anyone the GraphQL schema. That is no hole by
  itself, since every write checks the token. It does hand out a map.
- **One login for all programs.** All programs use the same MongoDB user and the same RabbitMQ user, and both are the
  administrators that the containers create. Whoever gets into the Tagging worker can delete the products. Give each
  program [its own user](/beyond/shared-database#clear-ownership-without-moving-anything) with only the rights it needs.
- **A password in the repository.** The AppHost's development settings contain the password of the local RabbitMQ. It
  protects a container on your own computer, so that is fine there. Never use it anywhere else.

## What this project would add first

If this went online tomorrow, in this order:

1. **HTTPS, new secrets and a long random admin password.** No code changes.
2. **Forwarded headers with a list of known proxies,** so that the limit on attempts means something again.
3. **CORS for the web app's address only,** and Swagger only in Development.
4. **A user of their own for each program,** in MongoDB and RabbitMQ.
5. **An identity provider,** as soon as a second person needs access.

<div class="deeper">

**Go deeper:** [Login](/services/api/login) goes through the code of the login endpoint. NCafe's
[security page](https://fredimachado.github.io/NCafe/beyond/security) covers secrets, encryption between services and
scanning images for known holes.

</div>
