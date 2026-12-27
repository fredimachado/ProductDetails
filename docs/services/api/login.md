# Login

::: tip In short
The admin types one password and gets back a **token**, a signed pass that is good for one hour on both APIs. This page
shows the endpoint, the two settings behind it, what is inside the pass, and the limit of five tries a minute. Without
a password in the settings the whole shop becomes read-only, on purpose.
:::

## A pass at the staff door

The music shop has one staff password. Whoever knows it says it once, at the desk by the staff door, and gets a paper
pass. The pass says "Admin" and "valid until 15:20", and it carries the shop's stamp. For the rest of the hour nobody
asks for the password again. Anyone who guards a door looks at the stamp and the time, and does not have to call the
desk.

The desk is `POST /auth/login`. The guards are the protected endpoints of the Product API and the Promotion API. Both
know the stamp, so the Promotion API can check a pass that it did not hand out.
[Login and tokens](/concepts/authentication) explains the idea. This page is about the code.

## Asking for a token

```mermaid
flowchart TB
  R["POST /auth/login"] --> L{"Over 5 tries this minute?"}
  L -- "yes" --> E429["429"]
  L -- "no" --> V{"Password sent, up to 200 characters?"}
  V -- "no" --> E400["400"]
  V -- "yes" --> D{"Is a password configured?"}
  D -- "no" --> E503["503"]
  D -- "yes" --> P{"Does it match?"}
  P -- "no" --> E401["401"]
  P -- "yes" --> OK["200 with token and end time"]
```

The body is `{ "password": "..." }`. There is no user name, because there is only one admin. A successful answer looks
like this, with the token shortened:

```json
{
  "token": "eyJhbGciOiJIUzI1NiIs...",
  "expiresAtUtc": "2026-12-27T15:20:00+00:00"
}
```

The endpoint does the last three steps of the diagram:

```csharp
if (!_settings.IsLoginEnabled)
{
    await Send.ResultAsync(TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                                                title: "Admin login is disabled"));
    return;
}

if (!_settings.PasswordMatches(request.Password))
{
    await Send.UnauthorizedAsync(cancellationToken);
    return;
}

var token = _issuer.Issue();
```

Source: [`Endpoint.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/Auth/Login/Endpoint.cs)

The password is accepted in the JSON body only. FastEndpoints would normally also look for it in the address, as in
`/auth/login?password=...`. Addresses end up in the log files of web servers and proxies, so the request class switches
that off with `[DontBind]`.

## Two settings

Both come from
[environment variables](https://en.wikipedia.org/wiki/Environment_variable), values given to a program when it starts.
The AppHost sets them on both APIs.

| Variable | If it is missing | Where the AppHost gets it |
|---|---|---|
| `ADMIN_JWT_SIGNING_KEY` | The API refuses to start | Created on the first run and kept in Aspire's secret store, a file in your user folder outside the repository |
| `ADMIN_PASSWORD` | The API starts, and login is off | The parameter `admin-password`, which you set yourself |

They are read once, at startup, by
[`AdminAuthSettings`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Auth/AdminAuthSettings.cs).
Changing a value has no effect until the API restarts.

**The signing key** is the stamp. It must be at least 32 bytes long, because the signature method, HS256, needs a key of
256 bits. A shorter one stops the program with "ADMIN_JWT_SIGNING_KEY must be set to at least 32 UTF-8 bytes." Without a
key no token could be made or checked, so it is better to fail at once than at the first login.

**The password** is not kept as text. The settings store its SHA-256 [hash](https://developer.mozilla.org/docs/Glossary/Hash_function),
a fixed-length fingerprint, and compare fingerprints:

```csharp
return CryptographicOperations.FixedTimeEquals(Hash(candidate ?? ""), _passwordHash);
```

A normal comparison stops at the first character that differs, so a nearly right guess takes slightly longer than a
wrong one. `FixedTimeEquals` always takes the same time, and the time tells an attacker nothing.

### Read-only mode

A missing password is a valid choice. Then the storefront works, the login answers 503, and every protected endpoint
refuses: 401 without a token, and 403 even with a token that was issued before the password was removed. You could put
such a copy on the internet and nobody could change anything. The Promotion API reads the password for this reason only.
It has no login, but it must know whether admins are allowed at all.

## What is inside the token

The token is a [JWT](https://jwt.io/introduction) (JSON Web Token): a small piece of JSON with a signature. Anyone who
has it can read it. Nobody can change it without the signing key, because the signature would no longer fit.
[`AdminTokenIssuer`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Auth/AdminTokenIssuer.cs)
fills in these **claims**, the statements in the token:

| Claim | Value |
|---|---|
| `iss`, who made it | `productdetails` |
| `aud`, whom it is for | `productdetails-admin` |
| `sub`, `AdminId` | `admin` |
| `role` | `Admin` |
| `iat`, `nbf`, `exp` | Issued now, valid from now, valid for one hour |

An endpoint that needs an admin names a policy, `Policies(AuthConstants.AdminPolicy)`. The policy asks for three things:

```csharp
p => p.RequireRole(AuthConstants.AdminRole)
      .RequireClaim(AuthConstants.AdminIdClaim)
      .RequireAssertion(_ => settings.IsLoginEnabled)
```

The two kinds of refusal mean different things:

| Answer | Meaning |
|---|---|
| 401 | No token, or one that is expired, changed, or signed with another key |
| 403 | The token is real, but the policy says no. In practice, no password is configured |

::: details Deeper: the hour is exact, and tests can move the clock
Many systems accept a token for a few minutes after its end, in case two servers' clocks disagree. In ASP.NET Core that
allowance is five minutes unless you change it. This project sets it to zero, so one hour means one hour.

The settings also replace the library's own check of the end time with a small function that asks a `TimeProvider`, .NET's
replaceable clock. The token's issuer uses the same one. A test can then move the clock forward by an hour and see the
token refused, without waiting. [Testing without the outside world](/concepts/testing) shows more of this.
:::

## Five tries a minute

Guessing a password is only practical if you may guess often. A
[rate limiter](https://learn.microsoft.com/aspnet/core/performance/rate-limit) allows five requests a minute from each
address:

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

- It counts **requests**, not mistakes. Five successful logins in a minute also use up the limit, and so does a request
  with an empty password.
- The sixth request gets 429 at once. It does not wait in line, because `QueueLimit` is 0.
- The minute is a **fixed window**. When it ends, the count goes back to zero, all five at once.
- The counts live in the memory of this one process. Restarting the API clears them.

At five tries a minute somebody could make 7,200 guesses a day from one address. That is hopeless against a long random
password and plenty against `guitar1`. The limit slows guessing down and does not replace a good password.

::: details Deeper: what the address means behind a proxy
The limiter uses the address of the computer that connected. Behind a [reverse proxy](https://developer.mozilla.org/docs/Glossary/Proxy_server),
a server that passes on everybody's requests, that is the proxy's address. All visitors would then share the same five
tries, and one person could lock the admin out. The code does not read the headers in which a proxy passes the real
address on. [Security in a real system](/beyond/security) covers this.
:::

## What there is not

There is no logout on the server and no way to cancel one token. The **Logout** button in the Admin area makes the browser
forget its copy, and the token itself stays valid until its hour is over. To cancel all tokens at once, change the
signing key and restart both APIs. [Reset the data](/operations/reset#cancel-every-token) shows how.

There are also no separate users, so the logs cannot say which person changed a price.

<div class="deeper">

**Go deeper:** [The Admin area](/services/web/admin) shows where the browser keeps the token.
[Security in a real system](/beyond/security) lists what to add before real money is involved.

</div>
