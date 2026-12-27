# Aplicação web

::: tip Em resumo
A aplicação web é tudo o que uma pessoa vê: a vitrine para os visitantes e a área Admin para quem cuida da loja. Ela é um
único programa em [React](https://react.dev/) que roda no navegador e fala com as duas APIs. Esta página mostra como ela
começa, como escolhe qual das duas partes mostrar, como encontra as APIs e como a pasta está organizada.
:::

## Uma vitrine, um escritório {#one-shop-window-one-back-office}

Uma loja de música tem uma vitrine que qualquer pessoa pode olhar e um escritório atrás de uma porta trancada. São salas
diferentes no mesmo prédio, com as mesmas luzes e a mesma pintura. A aplicação web é esse prédio:

- **A vitrine**, em `/`, mostra os produtos, os preços e os adesivos. Sem login. Veja
  [A vitrine](/pt-BR/services/web/storefront).
- **A área Admin**, em `/admin`, pede uma senha e depois deixa você editar produtos, etiquetas e promoções. Veja
  [A área Admin](/pt-BR/services/web/admin).

O código está em
[`src/productdetails-web`](https://github.com/fredimachado/ProductDetails/tree/main/src/productdetails-web). É JavaScript
puro em arquivos `.jsx`, que misturam JavaScript com uma marcação parecida com HTML. Não há TypeScript.

## Do que ela é feita {#what-it-is-made-of}

| Ferramenta | O que faz aqui |
|---|---|
| [React](https://react.dev/learn) 19 | Monta a página com **componentes**, funções que devolvem um pedaço da página |
| [Vite](https://vite.dev/guide/) 8 | Serve os arquivos enquanto você desenvolve e os empacota para publicar |
| [Apollo Client](https://www.apollographql.com/docs/react) 4 | Envia consultas [GraphQL](/pt-BR/concepts/graphql) e guarda as respostas |
| [Cliente JavaScript do SignalR](https://learn.microsoft.com/aspnet/core/signalr/javascript-client) | Mantém a conexão em que o servidor diz "algo mudou" |
| [Tailwind CSS](https://tailwindcss.com/docs/styling-with-utility-classes) 4 | Estilos, escritos na marcação como nomes de classe curtos |

Não há biblioteca de rotas, de estado nem de formulários. Duas telas não precisam delas.

## Como ela começa {#how-it-starts}

O navegador carrega `index.html`, uma página quase vazia com um `div` e um script. O script,
[`main.jsx`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/main.jsx), desenha o
componente `App` dentro desse `div`. O `App` é todo o topo do programa:

```js
const client = new ApolloClient({
  link: new HttpLink({ uri: GRAPHQL_URL }),
  cache: new InMemoryCache()
});

const App = () => {
  return (
    <ApolloProvider client={client}>
      {window.location.pathname.startsWith("/admin") ? <AdminApp /> : <ProductList />}
    </ApolloProvider>
  )
}
```

Fonte: [`App.jsx`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/App.jsx)

1. Um `ApolloClient` é criado para a página. Ele conhece o endereço do endpoint GraphQL e guarda as respostas na
   memória.
2. O `ApolloProvider` deixa esse cliente disponível para todos os componentes abaixo dele.
3. Uma linha decide qual metade mostrar, a partir do endereço. Esse é todo o roteamento que existe.

A linha é curta e tem consequências. O endereço é lido uma vez, então ir da vitrine para a área Admin é um carregamento
completo da página. O link **View store**, na área Admin, é um link comum, e depois dele as respostas na memória começam
vazias. Qualquer caminho que comece com `/admin`, até `/administrator`, mostra a área Admin, e todos os outros mostram a
vitrine. Não existe "página não encontrada".

::: details O que um servidor web precisa fazer quando você publica isto
Não existe nenhum arquivo chamado `admin`. O servidor de desenvolvimento do Vite responde a todo caminho desconhecido com
`index.html`, e é por isso que `/admin` funciona na sua máquina
([appType](https://vite.dev/config/shared-options#apptype) na documentação do Vite). Um servidor de arquivos simples
responderia 404. Se você hospedar o resultado de `npm run build`, configure o mesmo comportamento.
:::

## Três caminhos até o servidor {#three-ways-to-the-back-end}

```mermaid
flowchart TB
  subgraph B["Navegador"]
    S["Vitrine"]
    A["Área Admin"]
  end
  S -- "GraphQL: lista de produtos" --> P["Product API"]
  P -- "SignalR: ProductsChanged" --> S
  A -- "GraphQL: lista de produtos" --> P
  A -- "REST: login, produtos, etiquetas" --> P
  A -- "REST: promoções" --> Q["Promotion API"]
```

- **Ler** passa sempre pelo GraphQL. Cada tela tem a sua própria consulta. A vitrine pede etiquetas e descrições, a aba
  de promoções só códigos, nomes e preços.
- **Gravar** passa sempre pelos [endpoints REST](/pt-BR/concepts/rest-apis), com um token de login. Só a área Admin
  grava.
- **Ficar sabendo das mudanças** passa por uma conexão [SignalR](/pt-BR/concepts/real-time). Só a vitrine escuta.

O navegador nunca fala com o MongoDB, com o RabbitMQ nem com os workers.

A aplicação web e as APIs têm endereços diferentes, então o navegador pergunta a cada API se ela aceita chamadas desta
página ([CORS](https://developer.mozilla.org/docs/Web/HTTP/Guides/CORS)). As duas APIs respondem sim para todo mundo.
Isso é prático na sua máquina e [permissivo demais em um sistema de verdade](/pt-BR/beyond/security).

## Como ela encontra as APIs {#how-it-finds-the-apis}

Três linhas guardam todos os endereços:

```js
export const API_URL = import.meta.env.VITE_API_URL ?? "http://localhost:5076";
export const PROMOTION_API_URL = import.meta.env.VITE_PROMOTION_API_URL ?? "http://localhost:5110";
export const GRAPHQL_URL = `${API_URL}/graphql`;
```

Fonte: [`config.js`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/src/config.js)

`import.meta.env` é o jeito do Vite de passar configurações. O AppHost define as duas variáveis quando inicia a aplicação
web. Sem elas, o código usa as portas que as duas APIs têm em suas próprias configurações de início, então também
funciona quando você inicia cada parte à mão.

::: details Estas configurações ficam gravadas no resultado
O Vite troca `import.meta.env.VITE_API_URL` pelo valor enquanto serve ou empacota os arquivos. Um build feito com um
endereço fica com ele. Para apontar para outra API, gere o build de novo. Pelo mesmo motivo, nunca coloque um segredo em
uma variável `VITE_`: todo mundo que abre a página consegue lê-lo.
:::

A porta da própria aplicação web está em
[`vite.config.js`](https://github.com/fredimachado/ProductDetails/blob/main/src/productdetails-web/vite.config.js):

```js
server: {
  // The AppHost assigns the port via PORT; 3000 is the standalone default.
  port: Number(process.env.PORT) || 3000
}
```

## A pasta {#the-folder}

| Caminho | O que há nele |
|---|---|
| `index.html`, `src/main.jsx`, `src/App.jsx` | O começo do programa |
| `src/config.js` | Os endereços das APIs |
| `src/components/` | A vitrine: lista, quadro do produto, preço, etiquetas e o hook que escuta as mudanças |
| `src/admin/` | A área Admin: login, sessão, chamadas às APIs e as duas abas |
| `src/index.css` | Cores, tamanhos e a fonte |
| `public/images/products/` | Duas imagens por produto, `-sm` e `-lg`. O código usa só as pequenas. |

Um **hook** é uma função cujo nome começa com `use` e que dá uma habilidade a um componente, como lembrar um valor ou
rodar código quando ele aparece ([documentação do React](https://react.dev/reference/react/hooks)).

## Estilos {#styling}

O `src/index.css` define o visual uma vez só, com nomes: `--color-deal` é o amarelo de um adesivo Save, `--color-tag-flash`
é o vermelho de uma flash deal. O Tailwind transforma cada nome em nomes de classe, então um componente escreve `bg-deal`
ou `text-text-muted` e nunca um código de cor. Para mudar a cor de todos os adesivos Save, mude uma linha.

A fonte é a Figtree, carregada do Google Fonts, e o `index.html` carrega uma segunda folha de estilos do
`use.typekit.net`, da Adobe. As duas precisam de internet. Sem ela, a página usa a fonte sem serifa do próprio navegador.

## Rodar só ela {#run-it-on-its-own}

É raro precisar, porque o AppHost a inicia. Se você vai mexer só no visual, inicie as APIs como preferir e depois:

```sh
cd src/productdetails-web
npm install
npm run dev
```

Ela escuta em `http://localhost:3000`. `npm run lint` procura erros no código, e `npm run build` grava os arquivos
empacotados em `dist`. Não há testes automatizados para a aplicação web. Veja
[Rode as verificações](/pt-BR/contributing/checks).

<div class="deeper">

**Para ir mais fundo:** [A vitrine](/pt-BR/services/web/storefront) acompanha um produto da consulta até o quadro dele na
tela, e [A área Admin](/pt-BR/services/web/admin) acompanha uma senha do formulário até um token.

</div>
