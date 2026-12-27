# Login

::: tip Em resumo
O admin digita uma senha e recebe de volta um **token**, um passe assinado que vale por uma hora nas duas APIs. Esta
página mostra o endpoint, as duas configurações por trás dele, o que há dentro do passe e o limite de cinco tentativas
por minuto. Sem uma senha nas configurações, a loja inteira fica somente leitura, de propósito.
:::

## Um passe na porta dos funcionários {#a-pass-at-the-staff-door}

A loja de música tem uma única senha para os funcionários. Quem a conhece diz a senha uma vez, na mesa ao lado da
porta dos funcionários, e recebe um passe de papel. O passe diz "Admin" e "válido até 15:20", e leva o carimbo da loja.
Pelo resto da hora, ninguém pede a senha de novo. Quem guarda uma porta olha o carimbo e o horário, e não precisa ligar
para a mesa.

A mesa é `POST /auth/login`. Os guardas são os endpoints protegidos da Product API e da Promotion API. As duas conhecem o
carimbo, então a Promotion API consegue conferir um passe que não foi ela que entregou.
[Login e tokens](/pt-BR/concepts/authentication) explica a ideia. Esta página trata do código.

## Pedir um token {#asking-for-a-token}

```mermaid
flowchart TB
  R["POST /auth/login"] --> L{"Mais de 5 tentativas neste minuto?"}
  L -- "sim" --> E429["429"]
  L -- "não" --> V{"Senha enviada, com até 200 caracteres?"}
  V -- "não" --> E400["400"]
  V -- "sim" --> D{"Há uma senha configurada?"}
  D -- "não" --> E503["503"]
  D -- "sim" --> P{"Ela confere?"}
  P -- "não" --> E401["401"]
  P -- "sim" --> OK["200 com token e hora de término"]
```

O corpo é `{ "password": "..." }`. Não há nome de usuário, porque só existe um admin. Uma resposta de sucesso é assim,
com o token encurtado:

```json
{
  "token": "eyJhbGciOiJIUzI1NiIs...",
  "expiresAtUtc": "2026-12-27T15:20:00+00:00"
}
```

O endpoint faz os três últimos passos do diagrama:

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

Fonte: [`Endpoint.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/Auth/Login/Endpoint.cs)

A senha só é aceita no corpo em JSON. Normalmente o FastEndpoints também a procuraria no endereço, como em
`/auth/login?password=...`. Endereços vão parar nos arquivos de log de servidores web e proxies, então a classe da
requisição desliga isso com `[DontBind]`.

## Duas configurações {#two-settings}

As duas vêm de [variáveis de ambiente](https://pt.wikipedia.org/wiki/Vari%C3%A1vel_de_ambiente), valores entregues a um
programa quando ele inicia. O AppHost as define nas duas APIs.

| Variável | Se faltar | De onde o AppHost a tira |
|---|---|---|
| `ADMIN_JWT_SIGNING_KEY` | A API se recusa a iniciar | Criada na primeira execução e guardada no armazém de segredos do Aspire, um arquivo na sua pasta de usuário, fora do repositório |
| `ADMIN_PASSWORD` | A API inicia, e o login fica desligado | O parâmetro `admin-password`, que você mesmo define |

Elas são lidas uma vez, no início, por
[`AdminAuthSettings`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Auth/AdminAuthSettings.cs).
Mudar um valor não tem efeito até a API reiniciar.

**A chave de assinatura** é o carimbo. Ela precisa ter pelo menos 32 bytes, porque o método de assinatura, o HS256, exige
uma chave de 256 bits. Uma chave mais curta para o programa com "ADMIN_JWT_SIGNING_KEY must be set to at least 32 UTF-8
bytes." Sem a chave, nenhum token poderia ser criado nem conferido, então é melhor falhar logo do que no primeiro login.

**A senha** não é guardada como texto. As configurações guardam o seu
[hash](https://developer.mozilla.org/docs/Glossary/Hash_function) SHA-256, uma impressão digital de tamanho fixo, e
comparam as impressões:

```csharp
return CryptographicOperations.FixedTimeEquals(Hash(candidate ?? ""), _passwordHash);
```

Uma comparação comum para no primeiro caractere diferente, então um palpite quase certo demora um pouco mais que um
errado. `FixedTimeEquals` sempre leva o mesmo tempo, e o tempo não revela nada a um atacante.

### Modo somente leitura {#read-only-mode}

Não ter senha é uma escolha válida. Nesse caso a vitrine funciona, o login responde 503, e todo endpoint protegido
recusa: 401 sem token, e 403 mesmo com um token emitido antes de a senha ser removida. Você poderia colocar uma cópia
assim na internet e ninguém conseguiria mudar nada. É só por isso que a Promotion API lê a senha. Ela não tem login, mas
precisa saber se admins são permitidos.

## O que há dentro do token {#what-is-inside-the-token}

O token é um [JWT](https://jwt.io/introduction) (JSON Web Token): um pequeno trecho de JSON com uma assinatura. Quem o
tem consegue lê-lo. Ninguém consegue alterá-lo sem a chave de assinatura, porque a assinatura deixaria de bater.
[`AdminTokenIssuer`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Auth/AdminTokenIssuer.cs)
preenche estes **claims**, as afirmações do token:

| Claim | Valor |
|---|---|
| `iss`, quem o criou | `productdetails` |
| `aud`, para quem ele é | `productdetails-admin` |
| `sub`, `AdminId` | `admin` |
| `role` | `Admin` |
| `iat`, `nbf`, `exp` | Emitido agora, válido a partir de agora, válido por uma hora |

Um endpoint que exige um admin cita uma política, `Policies(AuthConstants.AdminPolicy)`. A política pede três coisas:

```csharp
p => p.RequireRole(AuthConstants.AdminRole)
      .RequireClaim(AuthConstants.AdminIdClaim)
      .RequireAssertion(_ => settings.IsLoginEnabled)
```

Os dois tipos de recusa significam coisas diferentes:

| Resposta | Significado |
|---|---|
| 401 | Nenhum token, ou um token vencido, alterado ou assinado com outra chave |
| 403 | O token é verdadeiro, mas a política diz não. Na prática, não há senha configurada |

::: details Mais fundo: a hora é exata, e os testes podem mexer no relógio
Muitos sistemas aceitam um token por alguns minutos depois do fim, para o caso de os relógios de dois servidores
discordarem. No ASP.NET Core essa folga é de cinco minutos, a menos que você a mude. Este projeto a define como zero,
então uma hora significa uma hora.

As configurações também trocam a verificação de validade da biblioteca por uma pequena função que consulta um
`TimeProvider`, o relógio substituível do .NET. Quem emite o token usa o mesmo relógio. Assim, um teste pode adiantar o
relógio em uma hora e ver o token ser recusado, sem esperar. [Testar sem o mundo externo](/pt-BR/concepts/testing) mostra
mais disso.
:::

## Cinco tentativas por minuto {#five-tries-a-minute}

Adivinhar uma senha só é viável se você puder tentar muitas vezes. Um
[limitador de requisições](https://learn.microsoft.com/aspnet/core/performance/rate-limit) permite cinco requisições por
minuto de cada endereço:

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

- Ele conta **requisições**, não erros. Cinco logins certos em um minuto também esgotam o limite, e uma requisição com a
  senha vazia também conta.
- A sexta requisição recebe 429 na hora. Ela não espera em uma fila, porque `QueueLimit` é 0.
- O minuto é uma **janela fixa**. Quando ele acaba, a contagem volta a zero, as cinco de uma vez.
- As contagens ficam na memória deste único processo. Reiniciar a API as apaga.

Com cinco tentativas por minuto, alguém poderia dar 7.200 palpites por dia de um só endereço. Isso é inútil contra uma
senha longa e aleatória, e mais que suficiente contra `guitar1`. O limite atrasa quem tenta adivinhar e não substitui uma
boa senha.

::: details Mais fundo: o que o endereço significa atrás de um proxy
O limitador usa o endereço do computador que se conectou. Atrás de um
[proxy reverso](https://developer.mozilla.org/docs/Glossary/Proxy_server), um servidor que repassa as requisições de todo
mundo, esse é o endereço do proxy. Todos os visitantes dividiriam as mesmas cinco tentativas, e uma pessoa poderia
trancar o admin do lado de fora. O código não lê os cabeçalhos em que um proxy repassa o endereço verdadeiro.
[Segurança num sistema de verdade](/pt-BR/beyond/security) trata disso.
:::

## O que não existe {#what-there-is-not}

Não há logout no servidor nem forma de cancelar um token específico. O botão **Logout** da área Admin faz o navegador
esquecer a cópia dele, e o token em si continua válido até a hora acabar. Para cancelar todos os tokens de uma vez,
troque a chave de assinatura e reinicie as duas APIs. [Apague os dados](/pt-BR/operations/reset#cancel-every-token)
mostra como.

Também não há usuários separados, então os logs não conseguem dizer qual pessoa mudou um preço.

<div class="deeper">

**Para ir mais fundo:** [A área Admin](/pt-BR/services/web/admin) mostra onde o navegador guarda o token.
[Segurança num sistema de verdade](/pt-BR/beyond/security) lista o que acrescentar antes de haver dinheiro de verdade
envolvido.

</div>
