# Login and tokens

::: tip In short
Everybody may look at the shop. Only the admin may change it. The admin types a password once and gets a signed token,
which the browser shows with every change for the next hour. This page explains what is in that token, how a second
program can check it without asking the first, and which attacks the small details in the code are there to stop.
:::

## A wristband at the door

The music shop has a door to the back office. In the morning, the manager says the password to the person at the front
desk and gets a paper wristband. On it is written "manager, valid until 10 o'clock", with a stamp that only the shop
can make.

From then on nobody asks for the password. At each door, somebody looks at the wristband. Is the stamp ours? Is it still
valid? Does it say manager? They don't have to phone the front desk. At 10 o'clock the wristband is worthless, and the
manager goes to the desk again.

In software, proving who you are is called **authentication**. Deciding what you may do is **authorization**. The
wristband is a **token**.

## The life of a login

```mermaid
sequenceDiagram
  participant B as Admin's browser
  participant A as Product API
  participant P as Promotion API
  B->>A: password
  A-->>B: token, valid for 1 hour
  B->>A: change a product, with the token
  Note over A: checks the signature,<br/>the time and the role
  B->>P: create a promotion, with the token
  Note over P: makes the same checks,<br/>asks nobody
```

The password goes over the network once per hour, to one address. Everything after that uses the token. The browser
sends it in a request header, `Authorization: Bearer`, followed by the token. "Bearer" means that whoever carries it is
let in, so a stolen token works for the thief as well. Hence the short life. It is also why a real server needs
[HTTPS](https://developer.mozilla.org/docs/Glossary/HTTPS), which encrypts the connection. This project uses plain HTTP,
which is fine only on your own computer.

## What is in the token

The token is a [JSON Web Token](https://jwt.io/introduction), or JWT. It is a piece of text with three parts: a
header, the content, and a signature. This is the content of one, decoded:

```json
{
  "sub": "admin",
  "role": "Admin",
  "AdminId": "admin",
  "iss": "productdetails",
  "aud": "productdetails-admin",
  "iat": 1796212800,
  "nbf": 1796212800,
  "exp": 1796216400
}
```

Each entry is called a **claim**. `iss` is who issued the token, and `aud` whom it is meant for. The three times are
seconds since 1970: issued at, not valid before, and expires. The last is exactly 3,600 seconds later than the first.

The content is not secret. Anybody who holds the token can read it, so never put a password or a private detail into one.
What nobody can do is change it. The signature is computed from the content and a secret **signing key**, with a method
called [HMAC](https://en.wikipedia.org/wiki/HMAC) with SHA-256. If somebody changes one character of the content, the
signature no longer fits.

## One key, two APIs

The Product API issues tokens. The Promotion API only checks them. Both get the same signing key from the environment
variable `ADMIN_JWT_SIGNING_KEY`, and that is all it takes to check a signature. There is no session list and no call
between them.

The key has to be at least 32 bytes long, as this method requires. A program with a shorter key, or none, refuses to
start. That is better than starting and failing at the first login. With Aspire you don't have to think about it. The
AppHost makes up a key on the first run and keeps it, so tokens still work after a restart.

Sharing a key has a side effect. Who can check a signature with it can also make one. The Promotion API never issues a
token, but it could, and so could anybody who breaks into it. With two programs of the same team that is fine. With
many, use a pair of keys. One program signs with the private key, and all others check with the public one, which
cannot sign. That is how dedicated login services work.

## The checks at the door

Six endpoints change something, and each has the line `Policies(AuthConstants.AdminPolicy)`. This is the policy:

```csharp
services.AddAuthorization(options =>
    options.AddPolicy(
        AuthConstants.AdminPolicy,
        p => p.RequireRole(AuthConstants.AdminRole)
              .RequireClaim(AuthConstants.AdminIdClaim)
              .RequireAssertion(_ => settings.IsLoginEnabled)));
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Auth/AdminAuthExtensions.cs)

First the token itself is checked: signature, issuer, audience and times. If that fails, or if there is no token, the
answer is 401, "I don't know who you are". Then comes the policy. If it fails, the answer is 403, "I know who you are,
and you may not".

Everything else is open. The products, the GraphQL queries and the signal for [live updates](/concepts/real-time) need
no login, since the storefront is public.

### No password, no admin

The last line of the policy is unusual. It asks whether a password is configured at all. Without `ADMIN_PASSWORD` the
whole site is read-only. Login answers 503 with the title "Admin login is disabled", and every admin endpoint refuses.
Even a token that was valid a minute ago now gets 403. For this check the Promotion API needs the password setting too,
although nobody logs in there. Both programs read it once, when they start.

That is a safe default. Somebody who runs the project without reading the instructions gets a shop that nobody can
change. The alternative, a built-in password such as `admin`, has opened many systems to strangers.

## Checking a password without giving hints

```csharp
public bool PasswordMatches(string candidate)
{
    if (_passwordHash is null)
    {
        return false;
    }

    return CryptographicOperations.FixedTimeEquals(Hash(candidate ?? ""), _passwordHash);
}
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Auth/AdminAuthSettings.cs)

Why not simply `candidate == password`? An ordinary comparison stops at the first letter that differs. A guess with a
correct beginning therefore takes a tiny bit longer. By measuring many answers, an attacker could find the password
letter by letter. This is called a [timing attack](https://en.wikipedia.org/wiki/Timing_attack). `FixedTimeEquals`
always looks at every byte.

It compares only values of the same length and gives up at once if the lengths differ. So the code first turns both
into SHA-256 hashes, which are always 32 bytes long. The length of the password stays hidden too.

Two more details follow the same thought. The password must be in the JSON body. The code refuses to take it from the
address of the request, because addresses end up in log files. And it may have at most 200 characters, so nobody can
keep the server busy with a password the size of a book.

::: details Is a plain SHA-256 hash good enough for passwords?
Not for a table of users. If such a table is stolen, an attacker can try billions of guesses per second against fast
hashes. For stored passwords, use a slow method made for the purpose, with a random salt for each user. OWASP has a
[list of them](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html). ASP.NET Core Identity
does it for you.

Here nothing is stored. The password itself comes from the settings when the program starts, and the hash lives in memory
only. Whoever can read that memory can read the settings too. The hash is there to make both sides equally long.
:::

## Slowing down guesses

An attacker can also just try. The login accepts five attempts per minute from one network address, and answers the
sixth with 429, "too many requests". Every attempt counts, the right ones as well. That leaves one address at most
7,200 guesses in a day. Against `guitar1` that may be enough. Against four random words it is hopeless.

The limit has edges worth knowing:

- **The window is fixed.** Five attempts at the end of one minute and five at the start of the next make ten in a few
  seconds. For this purpose that does not matter.
- **The count lives in memory.** A restart clears it, and two copies of the API would each count for themselves.
- **It counts addresses.** An attacker with a hundred computers gets five attempts for each. And behind a proxy, all
  visitors may seem to come from the proxy's address. Then they share the five attempts, and one attacker can lock the
  admin out. The API has to be told to trust the header in which the proxy passes on the real address.

## What a token cannot do

A token can't be taken back. When the admin clicks **Logout**, the browser forgets the token, and the server learns
nothing. A copy of it would work until its hour is over. Changing the password does not end tokens either, because no
password is in them. Changing the signing key does, for all of them at once. From then on they get 401.

This is the usual trade. Tokens need no lookup, so there is no place to write "not this one". Systems that need a real
logout keep tokens very short, a few minutes, and renew them with a second token that is stored on the server and can be
deleted there.

The browser keeps the token in [`sessionStorage`](https://developer.mozilla.org/docs/Web/API/Window/sessionStorage),
which belongs to one tab and is emptied when the tab closes. A script on the page can read it. If an attacker managed to
run their own script there, which is called [cross-site scripting](https://owasp.org/www-community/attacks/xss/), they
could take the token. A cookie marked `HttpOnly` cannot be read by scripts, but it opens the way to a different attack,
[cross-site request forgery](https://owasp.org/www-community/attacks/csrf), which needs its own defense. For one admin
and a demo shop, `sessionStorage` and one hour are a fair choice.

One shared password has a limit of its own. Every token says `admin`, so nobody can tell who changed a price. As soon as
two people work in the Admin area, give them accounts, and leave the login to a product made for it.
[Security in a real system](/beyond/security) continues there.

<div class="deeper">

**Go deeper:** [Login](/services/api/login) goes through the endpoint step by step. [The Admin area](/services/web/admin)
shows how the browser deals with an expired session, and [Configuration](/reference/configuration) lists both settings.

</div>

## Learn more

- OWASP, [Authentication cheat sheet](https://cheatsheetseries.owasp.org/cheatsheets/Authentication_Cheat_Sheet.html)
- Microsoft, [Policy-based authorization](https://learn.microsoft.com/aspnet/core/security/authorization/policies)
- Microsoft, [Rate limiting middleware](https://learn.microsoft.com/aspnet/core/performance/rate-limit)
- IETF, [RFC 7519: JSON Web Token](https://www.rfc-editor.org/rfc/rfc7519)
