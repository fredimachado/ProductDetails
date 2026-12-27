# Login e tokens

::: tip Em resumo
Todo mundo pode olhar a loja. Só o admin pode mudá-la. O admin digita uma senha uma vez e recebe um token assinado, que o
navegador mostra em cada mudança durante a próxima hora. Esta página explica o que há nesse token, como um segundo
programa consegue conferi-lo sem perguntar ao primeiro e quais ataques os pequenos detalhes do código servem para impedir.
:::

## Uma pulseira na porta {#a-wristband-at-the-door}

A loja de música tem uma porta para o escritório. De manhã, o gerente diz a senha para quem está na recepção e recebe uma
pulseira de papel. Nela está escrito "gerente, válida até as 10 horas", com um carimbo que só a loja consegue fazer.

Dali em diante ninguém pede a senha. Em cada porta, alguém olha a pulseira. O carimbo é nosso? Ainda está valendo? Diz
gerente? Ninguém precisa ligar para a recepção. Às 10 horas a pulseira não vale mais nada, e o gerente passa na recepção de
novo.

Em software, provar quem você é se chama **autenticação**. Decidir o que você pode fazer é **autorização**. A pulseira é
um **token**.

## A vida de um login {#the-life-of-a-login}

```mermaid
sequenceDiagram
  participant B as Navegador do admin
  participant A as Product API
  participant P as Promotion API
  B->>A: senha
  A-->>B: token, válido por 1 hora
  B->>A: mudar um produto, com o token
  Note over A: confere a assinatura,<br/>a hora e o papel
  B->>P: criar uma promoção, com o token
  Note over P: faz as mesmas verificações,<br/>não pergunta a ninguém
```

A senha passa pela rede uma vez por hora, para um endereço só. Tudo depois disso usa o token. O navegador o envia num
cabeçalho da requisição, `Authorization: Bearer`, seguido do token. "Bearer" quer dizer portador: quem o carrega entra,
então um token roubado funciona também para o ladrão. Daí a vida curta. Por isso também um servidor de verdade precisa
de [HTTPS](https://developer.mozilla.org/docs/Glossary/HTTPS), que criptografa a conexão. Este projeto usa HTTP simples,
o que só serve no seu próprio computador.

## O que há no token {#what-is-in-the-token}

O token é um [JSON Web Token](https://pt.wikipedia.org/wiki/JSON_Web_Token), ou JWT. É um texto com três partes: um
cabeçalho, o conteúdo e uma assinatura. Este é o conteúdo de um, decodificado:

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

Cada entrada se chama **claim** (afirmação). `iss` é quem emitiu o token, e `aud` para quem ele serve. Os três horários são
segundos desde 1970: emitido em, não vale antes de, e expira. O último vem exatamente 3.600 segundos depois do primeiro.

O conteúdo não é segredo. Quem tem o token consegue lê-lo, então nunca ponha uma senha ou um dado pessoal num token. O que
ninguém consegue é mudá-lo. A assinatura é calculada a partir do conteúdo e de uma **chave de assinatura** secreta, com um
método chamado [HMAC](https://pt.wikipedia.org/wiki/HMAC) com SHA-256. Se alguém muda um caractere do conteúdo, a
assinatura não bate mais.

## Uma chave, duas APIs {#one-key-two-apis}

A Product API emite tokens. A Promotion API só os confere. As duas recebem a mesma chave de assinatura da variável de
ambiente `ADMIN_JWT_SIGNING_KEY`, e isso basta para conferir uma assinatura. Não há lista de sessões nem chamada entre
elas.

A chave precisa ter pelo menos 32 bytes, como esse método exige. Um programa com uma chave mais curta, ou nenhuma, se
recusa a iniciar. É melhor do que iniciar e falhar no primeiro login. Com o Aspire você não precisa pensar nisso. O AppHost
inventa uma chave na primeira execução e a guarda, então os tokens ainda funcionam depois de um reinício.

Compartilhar uma chave tem um efeito colateral. Quem consegue conferir uma assinatura com ela também consegue fazer uma. A
Promotion API nunca emite um token, mas poderia, e quem a invadisse também. Com dois programas do mesmo time, tudo bem. Com
muitos, use um par de chaves. Um programa assina com a chave privada, e todos os outros conferem com a pública, que não
assina. É assim que os serviços dedicados de login funcionam.

## As verificações na porta {#the-checks-at-the-door}

Seis endpoints mudam alguma coisa, e cada um tem a linha `Policies(AuthConstants.AdminPolicy)`. Esta é a política:

```csharp
services.AddAuthorization(options =>
    options.AddPolicy(
        AuthConstants.AdminPolicy,
        p => p.RequireRole(AuthConstants.AdminRole)
              .RequireClaim(AuthConstants.AdminIdClaim)
              .RequireAssertion(_ => settings.IsLoginEnabled)));
```

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Auth/AdminAuthExtensions.cs)

Primeiro o próprio token é conferido: assinatura, emissor, destinatário e horários. Se isso falha, ou se não há token, a
resposta é 401, "não sei quem você é". Depois vem a política. Se ela falha, a resposta é 403, "sei quem você é, e você não
pode".

Todo o resto é aberto. Os produtos, as consultas GraphQL e o sinal das
[atualizações ao vivo](/pt-BR/concepts/real-time) não pedem login, já que a vitrine é pública.

### Sem senha, sem admin {#no-password-no-admin}

A última linha da política é incomum. Ela pergunta se existe uma senha configurada. Sem `ADMIN_PASSWORD`, o site inteiro
é só de leitura. O login responde 503 com o título "Admin login is disabled", e todo endpoint de admin recusa. Até um
token que valia há um minuto agora recebe 403. Por causa dessa verificação, a Promotion API também precisa da
configuração da senha, embora ninguém faça login nela. Os dois programas a leem uma vez, quando iniciam.

É um padrão seguro. Quem roda o projeto sem ler as instruções recebe uma loja que ninguém consegue mudar. A alternativa,
uma senha embutida como `admin`, já abriu muitos sistemas para estranhos.

## Conferir uma senha sem dar pistas {#checking-a-password-without-giving-hints}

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

[Código](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/Auth/AdminAuthSettings.cs)

Por que não simplesmente `candidate == password`? Uma comparação comum para na primeira letra diferente. Por isso um palpite
com o começo certo demora um tiquinho a mais. Medindo muitas respostas, um atacante poderia achar a senha letra por letra.
Isso se chama [ataque de temporização](https://pt.wikipedia.org/wiki/Ataque_de_temporiza%C3%A7%C3%A3o). `FixedTimeEquals`
olha sempre todos os bytes.

Ela só compara valores do mesmo tamanho e desiste na hora se os tamanhos são diferentes. Por isso o código primeiro
transforma os dois em hashes SHA-256, que têm sempre 32 bytes. Assim o tamanho da senha também fica escondido.

Mais dois detalhes seguem a mesma ideia. A senha precisa estar no corpo JSON. O código se recusa a pegá-la do endereço da
requisição, porque endereços vão parar em arquivos de log. E ela pode ter no máximo 200 caracteres, para ninguém ocupar o
servidor com uma senha do tamanho de um livro.

::: details Um simples hash SHA-256 basta para senhas?
Para uma tabela de usuários, não. Se uma tabela assim é roubada, um atacante pode testar bilhões de palpites por segundo
contra hashes rápidos. Para senhas guardadas, use um método lento feito para isso, com um salt aleatório para cada usuário.
A OWASP tem uma [lista deles](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html). O ASP.NET
Core Identity faz isso por você.

Aqui nada é guardado. A própria senha vem das configurações quando o programa inicia, e o hash só existe na memória. Quem
consegue ler essa memória também consegue ler as configurações. O hash está ali para deixar os dois lados do mesmo tamanho.
:::

## Frear os palpites {#slowing-down-guesses}

Um atacante também pode simplesmente tentar. O login aceita cinco tentativas por minuto de um mesmo endereço de rede e
responde à sexta com 429, "requisições demais". Toda tentativa conta, as certas também. Isso deixa a um endereço no
máximo 7.200 palpites por dia. Contra `guitar1` pode bastar. Contra quatro palavras aleatórias não há esperança.

O limite tem bordas que vale a pena conhecer:

- **A janela é fixa.** Cinco tentativas no fim de um minuto e cinco no começo do seguinte dão dez em poucos segundos. Para
  este propósito, não importa.
- **A contagem vive na memória.** Um reinício a zera, e duas cópias da API contariam cada uma por si.
- **Ela conta endereços.** Um atacante com cem computadores ganha cinco tentativas para cada um. E, atrás de um proxy,
  todos os visitantes podem parecer vir do endereço do proxy. Aí eles dividem as cinco tentativas, e um atacante
  consegue deixar o admin de fora. A API precisa ser avisada para confiar no cabeçalho em que o proxy repassa o endereço
  verdadeiro.

## O que um token não consegue fazer {#what-a-token-cannot-do}

Um token não pode ser tomado de volta. Quando o admin clica em **Logout**, o navegador esquece o token, e o servidor não
fica sabendo de nada. Uma cópia dele funcionaria até a hora acabar. Mudar a senha também não encerra os tokens, porque
não há senha neles. Mudar a chave de assinatura encerra, todos de uma vez. Daí em diante eles recebem 401.

Essa é a troca de sempre. Tokens não precisam de consulta, então não há onde escrever "este não". Sistemas que precisam de
um logout de verdade usam tokens muito curtos, de alguns minutos, e os renovam com um segundo token, que fica guardado no
servidor e pode ser apagado lá.

O navegador guarda o token em [`sessionStorage`](https://developer.mozilla.org/docs/Web/API/Window/sessionStorage), que
pertence a uma aba e se esvazia quando a aba fecha. Um script na página consegue lê-lo. Se um atacante conseguisse rodar
o próprio script ali, o que se chama [cross-site scripting](https://owasp.org/www-community/attacks/xss/), poderia levar
o token. Um cookie marcado como `HttpOnly` não pode ser lido por scripts, mas abre caminho para outro ataque, o
[cross-site request forgery](https://owasp.org/www-community/attacks/csrf), que precisa da sua própria defesa. Para um
admin e uma loja de demonstração, `sessionStorage` e uma hora são uma escolha razoável.

Uma senha compartilhada tem um limite próprio. Todo token diz `admin`, então ninguém sabe quem mudou um preço. Assim que
duas pessoas trabalharem na área Admin, dê contas a elas e deixe o login para um produto feito para isso.
[Segurança num sistema de verdade](/pt-BR/beyond/security) continua daí.

<div class="deeper">

**Para ir mais fundo:** [Login](/pt-BR/services/api/login) percorre o endpoint passo a passo.
[A área Admin](/pt-BR/services/web/admin) mostra como o navegador lida com uma sessão que expirou, e
[Configuração](/pt-BR/reference/configuration) lista os dois ajustes.

</div>

## Para saber mais {#learn-more}

- OWASP, [Authentication cheat sheet](https://cheatsheetseries.owasp.org/cheatsheets/Authentication_Cheat_Sheet.html)
- Microsoft, [Policy-based authorization](https://learn.microsoft.com/aspnet/core/security/authorization/policies)
- Microsoft, [Rate limiting middleware](https://learn.microsoft.com/aspnet/core/performance/rate-limit)
- IETF, [RFC 7519: JSON Web Token](https://www.rfc-editor.org/rfc/rfc7519)
