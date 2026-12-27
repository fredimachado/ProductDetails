# A área Admin

::: tip Em resumo
A área Admin é o escritório da loja, em `/admin`. Depois do login ela mostra duas abas: uma para cadastrar e editar
produtos e suas etiquetas, outra para iniciar e parar promoções. Ela não guarda nenhuma regra que realmente importe. As
APIs conferem tudo de novo. Esta página acompanha a senha, o token e cada tipo de mudança, e mostra o que acontece quando
o token vence no meio do seu trabalho.
:::

## A chave do escritório {#the-key-to-the-back-office}

Na porta dos fundos da loja, você diz a senha uma vez e recebe um crachá do dia. Dali em diante você mostra o crachá, e
não a senha. O crachá tem uma hora de validade impressa, e ninguém consegue estendê-la.

Aqui o crachá é um **token**, um texto assinado que prova que você fez login. Ele vale por uma hora.
[Login e tokens](/pt-BR/concepts/authentication) explica como ele é feito. Esta página mostra o que a aplicação web faz
com ele.

![A área Admin com a aba Products aberta: uma tabela com imagem, código do produto, nome, preço, preço normal, etiquetas e um botão Edit para cada um dos doze produtos](/images/admin.png)

## Os arquivos {#the-files}

| Arquivo | O que faz |
|---|---|
| [`AdminApp.jsx`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/admin/AdminApp.jsx) | Mostra o formulário de login ou as duas abas, e encerra a sessão |
| [`LoginForm.jsx`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/admin/LoginForm.jsx) | O formulário da senha |
| [`session.js`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/admin/session.js) | Salva, lê e apaga o token |
| [`adminApi.js`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/admin/adminApi.js) | Todas as chamadas que mudam algo e o tratamento de erros |
| [`ProductsAdmin.jsx`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/admin/ProductsAdmin.jsx), `ProductForm.jsx`, `ProductTagsCell.jsx`, `productImages.js` | A aba Products |
| [`PromotionsAdmin.jsx`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/admin/PromotionsAdmin.jsx) | A aba Promotions |

## Fazer login {#logging-in}

O formulário envia a senha para `POST /auth/login` na Product API. Se a senha está certa, a resposta traz um token e a
hora em que ele vence:

```json
{
  "token": "eyJhbGciOiJIUzI1NiIs...",
  "expiresAtUtc": "2026-12-27T15:30:00+00:00"
}
```

A página salva os dois no
[session storage](https://developer.mozilla.org/docs/Web/API/Window/sessionStorage), um pequeno armazenamento que
pertence a uma aba do navegador. Ele sobrevive a um recarregamento e some quando a aba fecha. Uma segunda aba precisa
fazer login de novo. A senha não é salva em lugar nenhum.

Quando o login falha, o `adminApi.js` transforma o código de status em uma frase:

| Status | O que o formulário diz | Significado |
|---|---|---|
| 401 | Wrong password | Senha errada |
| 429 | Too many attempts, wait a minute | Tentativas demais, espere um minuto |
| 503 | Admin login is disabled on this server | O login de admin está desligado |

O último significa que o servidor foi iniciado sem senha do admin. Veja [Login](/pt-BR/services/api/login).

## Enviar uma mudança {#sending-a-change}

Toda mudança passa por uma função, `postJson`. Antes de enviar qualquer coisa, ela olha de novo a sessão salva:

```js
if (token !== undefined) {
  // Read storage again so expiry is checked at the time of the request.
  const session = loadSession();
  if (session?.token !== token) {
    notifyUnauthorized(!session);
    throw new AdminApiError(0, ["Your admin session is no longer valid"]);
  }
  headers.Authorization = `Bearer ${token}`;
}
```

`loadSession` não devolve nada para um token que já venceu, então um token vencido nunca sai do navegador. Caso contrário,
o token viaja no header `Authorization`, e a API o confere.

Se a API recusa a mudança, a função procura a melhor explicação que encontrar:

```js
const error = await response.json().catch(() => null);
const messages = Object.values(error?.errors ?? {}).flat();
throw new AdminApiError(
  response.status,
  messages.length ? messages : [error?.reason ?? `HTTP ${response.status}`],
);
```

As APIs têm dois formatos de erro. Um formulário que quebra uma regra simples volta com uma lista em `errors`. Uma regra
da loja que diz não, como uma segunda promoção na mesma semana, volta com uma frase em `reason`, e um erro inesperado
também. Uma resposta sem nenhum dos dois aparece como o seu número, por exemplo `HTTP 404`. [Endpoints REST](/pt-BR/reference/rest-endpoints) lista todos.

## Quando o token vence {#when-the-token-runs-out}

```mermaid
stateDiagram-v2
  state "Sem login" as LoggedOut
  state "Com login" as LoggedIn
  state "Vencido" as Expired
  [*] --> LoggedOut
  LoggedOut --> LoggedIn: senha certa
  LoggedIn --> LoggedOut: Logout
  LoggedIn --> Expired: a janela recebe foco depois de uma hora
  LoggedIn --> Expired: uma mudança é enviada depois de uma hora
  LoggedIn --> LoggedOut: uma API responde 401 ou 403
  Expired --> LoggedIn: senha certa
```

Não há um cronômetro. A página percebe um token vencido em um de dois momentos: quando você volta para a janela do
navegador ou quando tenta salvar algo. Aí ela apaga a sessão e mostra o formulário de login com "Your session expired,
log in again". O que você tinha digitado em um formulário aberto se perde. Se você recarregar a página
em vez disso, o formulário de login aparece sem essa mensagem.

Se uma API responde 401 ou 403, a sessão também termina, mas o formulário de login não mostra mensagem. Isso acontece,
por exemplo, quando o servidor foi reiniciado sem senha do admin. Para o navegador, o token ainda parece bom, e o servidor
não aceita mais nenhum.

As duas partes da página se avisam por um evento do navegador chamado `productdetails-admin-unauthorized`. A função que
fala com a API o envia, e o `AdminApp` escuta. Assim nenhuma aba precisa de código próprio para "você saiu".

::: details Sair não cancela o token
**Logout** apaga o token do navegador. O servidor não mantém uma lista de tokens, então uma cópia dele continuaria
funcionando até a hora acabar. [Segurança num sistema de verdade](/pt-BR/beyond/security) trata disso e também de por que
um token no session storage pode ser lido por qualquer script que rode na página.
:::

## A aba Products {#the-products-tab}

A tabela vem da mesma lista GraphQL que a vitrine usa, com `fetchPolicy: "network-only"`: abrir a aba sempre pergunta ao
servidor e nunca mostra antes uma resposta antiga.

**Cadastrar e editar** usam um só formulário.

- O **código do produto** não pode mudar depois que o produto existe, porque todo o resto se refere a ele.
- A **imagem** é escolhida entre doze nomes em `productImages.js`. A lista é escrita à mão, então um novo arquivo de
  imagem também precisa de uma linha ali.
- O campo de **preço** se chama "Regular price" (preço normal) e mostra `wasPrice ?? price`. Durante uma oferta você edita
  o preço normal, e uma nota embaixo diz qual preço de oferta é mantido. O novo preço normal precisa continuar acima do
  preço de oferta, ou a API recusa.
- Ao cadastrar, o formulário primeiro procura o código na lista que está na tela. A API também confere. A primeira
  verificação só evita uma viagem.

As **etiquetas** são mudadas direto na tabela. Você pode acrescentar e remover **New**, **Best Seller** e **Clearance**.
**Save** e **Flash Deal** aparecem sem botão de remover, porque pertencem a uma promoção, e quem cuida delas é o Tagging
worker.

Depois de cada mudança, a página pede a lista de novo. Enquanto uma etiqueta está sendo salva, ou enquanto o formulário
está aberto, os controles de etiqueta de todas as linhas ficam desligados.

## A aba Promotions {#the-promotions-tab}

O lado esquerdo é um formulário com três campos: produto, preço promocional e fim. O lado direito lista o que está em
oferta agora.

A página não tem uma lista de promoções, porque nenhuma das APIs oferece uma. Ela se baseia nos produtos: um produto com
`wasPrice` está em oferta. Isso tem efeitos que você pode ver:

- O formulário só oferece produtos que não estão em oferta.
- **On sale now** não consegue mostrar quando uma oferta termina, nem uma promoção que foi salva e espera a sua vez.

O formulário confere três coisas antes de enviar: há um produto escolhido, o preço é menor que o atual e o fim está no
futuro. A [Promotion API](/pt-BR/services/promotion-api) confere de novo o preço e o fim. A verificação do formulário
poupa uma viagem e responde na hora. A da API é a que vale, porque uma requisição também pode ser enviada sem este
formulário.

Uma promoção sempre começa agora:

```js
await createPromotion(token, {
  stockcode: product.stockcode,
  promotionalPrice: price,
  startDateUtc: now.toISOString(),
  endDateUtc: end.toISOString(),
});
```

`now` é o relógio do computador do navegador. Para planejar uma oferta para a semana que vem, você precisa
[chamar a API por conta própria](/pt-BR/run/try-it). O fim vem preenchido com sete dias a partir de agora. Você o digita no
seu fuso horário, e `toISOString` o converte para UTC, a hora de referência do mundo todo.

### Por que nada muda quando você clica {#why-nothing-changes-when-you-click}

**Create promotion** responde rápido com "Promotion created", e a tabela da direita fica como estava. Salvar uma promoção
é só anotá-la. O Promotion worker a encontra na próxima passada, em até dez segundos, e só então o preço muda. **Stop**
funciona do mesmo jeito no sentido contrário.

A área Admin não fica sabendo, já que só a vitrine escuta as mudanças. Clique em **Refresh** para ver o novo estado. Até
lá, o formulário ainda oferece um produto cuja oferta já começou, e o botão **Stop** de uma oferta encerrada continua ali.
Clicar em qualquer um deles não faz mal: a API responde com uma frase que explica por que não.

<div class="deeper">

**Para ir mais fundo:** [Acompanhe uma promoção](/pt-BR/guide/follow-a-promotion) mostra tudo o que acontece depois do
clique, e [Trabalho com hora marcada](/pt-BR/concepts/scheduled-work) explica os dez segundos.

</div>
