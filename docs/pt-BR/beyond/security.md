# Segurança num sistema de verdade

::: tip Em resumo
O login do projeto é pequeno e cuidadoso: tokens de vida curta, um limite de tentativas, e nenhum acesso até que uma senha
seja definida. Uma loja de verdade precisa de mais. Todos usam a mesma senha, um token roubado funciona até expirar, e o
limite de tentativas deixa de fazer sentido atrás de um proxy. Esta página passa por cada brecha, diz quão séria ela é aqui
e termina com o que consertar primeiro.
:::

## Uma chave para todo mundo {#one-key-for-everybody}

Mia tem uma única chave do escritório, e todos que ajudam têm uma cópia. Ela abre todas as gavetas. Quando um ajudante vai
embora, Mia precisa trocar a fechadura e dar uma chave nova a todos. E quando falta dinheiro no caixa, a chave não diz quem
esteve lá.

Essa é a senha do admin compartilhada. Funciona para uma pessoa. Deixa de funcionar com a segunda.

## O que já está bem feito {#what-is-already-done-well}

- **Fechado por padrão.** Sem `ADMIN_PASSWORD` ninguém consegue entrar, e até os tokens antigos são recusados.
- **A senha é comparada em tempo constante.** O tempo da resposta não diz nada sobre quanto de um palpite estava certo.
- **Os tokens valem por uma hora,** e as duas APIs conferem a assinatura, o emissor, a audiência e a validade.
- **Uma chave de assinatura ausente ou curta impede o programa de iniciar.** Ele não consegue rodar inseguro por acidente.
- **Toda regra também é conferida fora do navegador.** As verificações nos formulários da área Admin só estão lá para
  ajudar.

[Login e tokens](/pt-BR/concepts/authentication) explica como cada uma dessas coisas funciona.

## Sem nomes, sem histórico {#no-names-no-history}

Todo token diz a mesma coisa: `sub` é `admin`. Então o sistema não consegue responder "quem pôs o prato de bateria em
oferta por um dólar?". Ele também não anota que alguém fez isso. Uma promoção não tem um campo para quem a criou.

A resposta de costume não é uma tabela própria de usuários e senhas. É um
[provedor de identidade](https://en.wikipedia.org/wiki/Identity_provider) (identity provider), como o Microsoft Entra ID ou
o Keycloak, que confere as senhas e os segundos fatores das pessoas e entrega tokens
([OpenID Connect](https://openid.net/developers/how-connect-works/)). As APIs já trabalham com tokens, então mudariam
pouco: passariam a confiar em outro emissor. O endpoint de login e a senha compartilhada iriam embora.

Com nomes nos tokens, mais duas coisas ficam possíveis: papéis, como "pode começar ofertas" e "pode editar produtos", e um
registro de quem mudou o quê.

## Um token não pode ser tomado de volta {#a-token-can-t-be-taken-back}

Um token vale até a sua hora acabar. Não existe uma lista de tokens válidos, então não há de onde tirar um. O botão
**Logout** só faz o navegador esquecer a cópia dele. Isto é o que encerra um token roubado antes da hora:

| Ação | Efeito |
|---|---|
| Trocar a senha do admin | Nenhum. Os tokens antigos continuam funcionando. |
| Trocar a chave de assinatura e reiniciar as duas APIs | Todos os tokens param de funcionar, e todos entram de novo |
| Remover a senha e reiniciar as duas APIs | Ninguém tem acesso até ela ser definida de novo |

A primeira linha surpreende. A senha só é necessária para conseguir um token, e a assinatura não depende dela. Se um token
ou a senha vazou, troque **os dois**: a senha e a chave.

Uma hora é um meio-termo razoável para uma loja pequena. Sistemas que precisam de mais usam tokens de poucos minutos junto
com uma renovação que o servidor pode recusar.

## Um token no navegador {#a-token-in-the-browser}

A área Admin guarda o token no
[`sessionStorage`](https://developer.mozilla.org/docs/Web/API/Window/sessionStorage) do navegador. Ele some quando a aba
fecha, e outros sites não conseguem lê-lo. Mas todo script que roda na própria página da loja consegue. Se um atacante der
um jeito de rodar código ali ([cross-site scripting](https://developer.mozilla.org/docs/Web/Security/Attacks/XSS)), o token
pode ser copiado e usado em outro lugar.

O React ajuda, porque trata o texto que vem do servidor como texto, e não como HTML. Uma
[content security policy](https://developer.mozilla.org/docs/Web/HTTP/Guides/CSP), uma lista dos lugares de onde os scripts
podem vir, ajuda mais, e o projeto não envia nenhuma.

O jeito mais rígido é um cookie `HttpOnly`, que nenhum script consegue ler. O navegador então o envia sozinho, até quando
é outro site que provoca a requisição, e as APIs passam a precisar de proteção contra
[requisições forjadas](https://developer.mozilla.org/docs/Web/Security/Attacks/CSRF). Nenhuma das duas escolhas é de graça.

::: details Uma chave que assina e confere
As duas APIs têm a mesma chave de assinatura, porque o método usado, HS256, assina e confere com uma chave só. A Promotion
API só precisa conferir, mas também poderia criar tokens. Quem invadir qualquer uma das duas consegue se tornar admin.

Com um par de chaves, por exemplo RS256, a Product API ficaria com a chave privada e assinaria, e a Promotion API receberia
a pública, que só consegue conferir. Um provedor de identidade funciona assim.
:::

## Qualquer site pode chamar as APIs {#any-website-may-call-the-apis}

Os navegadores só deixam uma página ler respostas de outro endereço se esse endereço concordar. Isso se chama
[CORS](https://developer.mozilla.org/docs/Web/HTTP/Guides/CORS). As duas APIs concordam com todo mundo:

```csharp
options.AddPolicy(AllowAllPolicy,
    policy => policy.AllowAnyOrigin()
                    .AllowAnyMethod()
                    .AllowAnyHeader())
```

Fonte: [`CorsExtensions.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Infrastructure/CorsExtensions.cs)

Isso é menos perigoso do que parece, por causa da escolha acima. O token não está num cookie, então outro site não consegue
usar o login de Mia. Só consegue ler o que todo visitante pode ler. Se um dia você mudar para cookies, essa política é a
primeira coisa que precisa sair.

Num servidor, indique o endereço da aplicação web com `WithOrigins`. E lembre que CORS é uma regra para navegadores. Um script no
computador de alguém a ignora.

## Limites atrás de um proxy {#limits-behind-a-proxy}

O login permite cinco tentativas por minuto para cada endereço:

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

Fonte: [`LoginRateLimit.cs`](https://github.com/fredimachado/ProductDetails/blob/main/src/ProductDetails.Api/Auth/Login/LoginRateLimit.cs)

Um site de verdade costuma ter um [proxy reverso](https://en.wikipedia.org/wiki/Reverse_proxy) na frente, um servidor que
recebe todas as requisições e as passa adiante. Para a API, então, toda requisição vem do proxy. Todos os visitantes
dividem um endereço e um único conjunto de cinco tentativas. Um desconhecido que envia cinco senhas erradas por minuto
deixa Mia do lado de fora pelo tempo que quiser.

O ASP.NET Core consegue ler o endereço original do cabeçalho `X-Forwarded-For`, que os proxies acrescentam, com o seu
[middleware de forwarded headers](https://learn.microsoft.com/aspnet/core/host-and-deploy/proxy-load-balancer). Ele fica
desligado a menos que você o ligue, e precisa rodar antes do limitador. Diga a ele em quais proxies acreditar. Qualquer um
pode enviar esse cabeçalho, e uma API que acredita em todos dá ao atacante um endereço novo, e cinco tentativas novas, a
cada requisição.

Mesmo quando funciona, o limite só atrasa quem tenta adivinhar. Cinco por minuto são 7.200 por dia a partir de um endereço,
e um atacante pode ter muitos endereços. O que o detém é uma senha longa e aleatória. O limite também é contado em separado
em [cada cópia da API](/pt-BR/beyond/scaling).

## Portas abertas nos fundos da loja {#open-doors-behind-the-shop}

- **Sem HTTPS.** Os programas escutam em HTTP comum, e nada redireciona. Num servidor a senha e os tokens precisam viajar
  criptografados, o que em geral é trabalho do proxy.
- **A descrição da API é pública.** As duas APIs servem as suas páginas do
  [Swagger](https://swagger.io/docs/specification/v3_0/about/) em todos os ambientes, e `/graphql?sdl` na Product API
  entrega o schema GraphQL a qualquer pessoa. Isso não é uma falha por si só, já que toda escrita confere o token. Mas
  entrega um mapa.
- **Um login para todos os programas.** Todos usam o mesmo usuário do MongoDB e o mesmo usuário do RabbitMQ, e os dois são
  os administradores que os contêineres criam. Quem entrar no Tagging worker consegue apagar os produtos. Dê a cada
  programa [o seu próprio usuário](/pt-BR/beyond/shared-database#clear-ownership-without-moving-anything), só com os
  direitos de que ele precisa.
- **Uma senha no repositório.** As configurações de desenvolvimento do AppHost contêm a senha do RabbitMQ local. Ela
  protege um contêiner no seu próprio computador, então ali não há problema. Nunca a use em outro lugar.

## O que este projeto acrescentaria primeiro {#what-this-project-would-add-first}

Se ele fosse para a internet amanhã, nesta ordem:

1. **HTTPS, segredos novos e uma senha do admin longa e aleatória.** Nenhuma mudança de código.
2. **Forwarded headers com uma lista de proxies conhecidos,** para o limite de tentativas voltar a significar algo.
3. **CORS só para o endereço da aplicação web,** e Swagger só em Development.
4. **Um usuário próprio para cada programa,** no MongoDB e no RabbitMQ.
5. **Um provedor de identidade,** assim que uma segunda pessoa precisar de acesso.

<div class="deeper">

**Para ir mais fundo:** [Login](/pt-BR/services/api/login) percorre o código do endpoint de login. A
[página de segurança](https://fredimachado.github.io/NCafe/pt-BR/beyond/security) do NCafe cobre segredos, criptografia
entre serviços e a busca de falhas conhecidas em imagens.

</div>
