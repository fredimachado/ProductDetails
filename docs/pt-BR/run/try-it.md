# Experimente

::: tip Em resumo
Este é um passeio guiado pela loja em funcionamento. Você olha a vitrine, faz login na área Admin, muda um preço, dá uma
etiqueta a um produto e começa e encerra uma oferta com a vitrine aberta ao lado. No fim, você faz o mesmo sem as páginas
web: uma pergunta em GraphQL e uma mudança por REST com um token.
:::

## Antes de começar {#before-you-start}

Você precisa da loja [rodando](/pt-BR/run/aspire) com uma senha do admin e dos
[dados de exemplo](/pt-BR/run/seed-data) carregados. O passeio usa os produtos do script. Se você mudou algum, rode o
script de novo para voltar ao começo.

Abra a aplicação web em **duas** janelas do navegador, lado a lado. O endereço está no painel, na linha
`productdetails-web`. Deixe a vitrine numa delas. Na outra, acrescente `/admin` ao endereço.

## 1. Olhe a vitrine {#_1-look-around-the-storefront}

Embaixo do título **Music gear** há doze produtos.

- **Instrument Cable 3m** custa $18.90. O preço normal, $20.50, aparece riscado. Um selo amarelo diz "Save $1.60"
  (economize $1.60), e uma faixa no canto diz "Flash Deal".
- **Crash Cymbal 20 inch** também está em oferta, mas não tem faixa. A oferta dele dura 30 dias, e só uma oferta com
  menos de dois dias pela frente é um flash deal.
- **Ukulele** tem uma faixa "Best Seller" e nenhuma oferta.

A vitrine é só isso. Os quadros não são links.

::: details O selo mostra outra moeda
O texto do selo é escrito pela Product API, que formata o valor com as configurações regionais da máquina onde ela roda.
Os preços são formatados pela página web, sempre com um cifrão de dólar. Numa máquina em português do Brasil, por
exemplo, o selo diz "R$" ao lado de um preço em "$". Os números são os mesmos.
:::

## 2. Faça login na área Admin {#_2-log-in-to-the-admin-area}

1. A segunda janela mostra **Admin login**. Digite a senha que você definiu para o AppHost e clique em **Log in**.
2. Você vê a aba **Products**: uma tabela com o preço de cada produto, o preço anterior (Was price) durante uma oferta
   e as etiquetas.

O login vale por uma hora, e só nesta aba do navegador. Uma aba nova pede a senha de novo. Se a página disser "Admin login
is disabled on this server", o AppHost não tem senha. [Rode com o Aspire](/pt-BR/run/aspire#set-the-admin-password)
mostra como definir uma.

## 3. Mude um preço {#_3-change-a-price}

1. Na linha do `MG-009`, Guitar Cable 3m, clique em **Edit**. Um formulário com o título **Edit MG-009** abre acima da
   tabela.
2. Mude **Regular price** de 9 para 9.5 e clique em **Save product**.
3. Olhe a vitrine. O cabo custa $9.50, e você não recarregou a página.

Essa mudança é imediata porque só um programa participa. A própria Product API salva o produto e avisa todas as vitrines
abertas.

Agora tente um produto que está em oferta:

1. Clique em **Edit** no `MG-001`. O formulário mostra o preço normal, 20.5, e uma nota dizendo que o produto está em
   oferta por $18.90 e que o preço de oferta é mantido.
2. Mude **Regular price** para 18 e clique em **Save product**. A Product API recusa, e o formulário mostra o motivo: o
   preço normal precisa ser maior que o preço de oferta atual.
3. Clique em **Cancel**.

## 4. Dê uma etiqueta a um produto {#_4-give-a-product-a-label}

1. Na linha do `MG-002`, Electric Guitar Strings, abra a lista **Add tag** e escolha **Clearance** (liquidação). A
   vitrine mostra uma faixa "Clearance" nas cordas.
2. Na linha do `MG-006`, o ukulele, acrescente **New** (novo). A tabela do Admin mostra as duas etiquetas, mas a vitrine
   continua mostrando só "Best Seller". Cabe uma faixa por produto, e a aplicação web escolhe a primeira desta lista que o
   produto tiver: Flash Deal, Clearance, Best Seller, New.
3. Clique no **×** das duas etiquetas que você acrescentou para tirá-las.

Um admin pode pôr e tirar três etiquetas: **New**, **Best Seller** e **Clearance**. **Save** e **Flash Deal** não têm ×,
porque pertencem a uma oferta.

## 5. Comece uma oferta {#_5-start-a-sale}

1. Clique na aba **Promotions**.
2. Em **Create promotion**, abra **Product** e escolha Electric Guitar Strings. A lista só tem produtos que não estão em
   oferta.
3. Digite `9` em **Promotional price**. Deixe **End (local time)** como está, daqui a uma semana.
4. Clique em **Create promotion**. A página diz "Promotion created. The sale price appears once the promotion worker
   applies it, usually within about 10 seconds."
5. Olhe a vitrine. Em uns dez segundos, as cordas mudam para $9.00, com $12.00 riscado e um selo "Save $3.00".
6. De volta à janela do Admin, clique em **Refresh**, ao lado de **On sale now**. As cordas estão na lista. A área Admin
   não se atualiza sozinha.

O que você esperou no passo 5 foi o Promotion worker, que procura promoções novas a cada 10 segundos.
[Acompanhe uma promoção](/pt-BR/guide/follow-a-promotion) conta o resto.

## 6. Encerre a oferta {#_6-stop-the-sale}

1. Na linha das cordas, em **On sale now**, clique em **Stop**. A página diz "Promotion stopped. The regular price returns
   once the promotion worker reverts it, usually within about 10 seconds."
2. Olhe a vitrine. As cordas voltam a $12.00, e o selo desaparece.
3. Clique em **Refresh**. A linha sumiu.

## 7. Faça um flash deal {#_7-make-a-flash-deal}

Comece outra oferta das cordas e, desta vez, ponha **End (local time)** para amanhã. As cordas ganham a faixa vermelha
"Flash Deal" além do selo. Encerre a oferta quando terminar.

A decisão é tomada uma vez só, quando a oferta começa. Uma oferta que começa com uma semana pela frente não vira um flash
deal quando chega o último dia.

## 8. Pergunte com GraphQL {#_8-ask-with-graphql}

A vitrine busca os dados com [GraphQL](/pt-BR/concepts/graphql), e você pode perguntar do mesmo jeito. Abra
`http://localhost:5076/graphql` num navegador. A Product API serve ali o
[Nitro](https://chillicream.com/docs/nitro/), uma página para escrever e enviar consultas. Crie um documento, cole isto e
rode:

```graphql
query {
  product(stockcode: "MG-001") {
    name
    price
    wasPrice
    tags {
      category
      text
    }
  }
}
```

A resposta tem o mesmo formato da pergunta:

```json
{
  "data": {
    "product": {
      "name": "Instrument Cable 3m",
      "price": 18.9,
      "wasPrice": 20.5,
      "tags": [
        { "category": "Save", "text": "Save $1.60" },
        { "category": "FlashDeal", "text": "Flash Deal" }
      ]
    }
  }
}
```

Tire `wasPrice` da consulta e envie de novo. Ele some da resposta também. Não é preciso login, porque qualquer pessoa pode
ler o catálogo.

## 9. Mude algo com REST {#_9-change-something-with-rest}

Toda mudança feita por um admin passa por um endpoint REST e precisa de um [token](/pt-BR/concepts/authentication), um
passe assinado que você recebe ao fazer login. Isto refaz o passo 4, sem a área Admin:

::: code-group
```powershell [PowerShell]
$api = "http://localhost:5076"
$json = "application/json"

$login = Invoke-RestMethod "$api/auth/login" -Method Post -ContentType $json `
    -Body '{ "password": "<admin password>" }'
$headers = @{ Authorization = "Bearer $($login.token)" }

Invoke-RestMethod "$api/products/tags/assign" -Method Post -ContentType $json `
    -Headers $headers -Body '{ "stockcode": "MG-002", "category": "Clearance" }'
```
```sh [Bash]
API=http://localhost:5076

curl -X POST $API/auth/login -H "Content-Type: application/json" \
  -d '{ "password": "<admin password>" }'

# Copy the token from the answer.
TOKEN="<token>"

curl -X POST $API/products/tags/assign -H "Content-Type: application/json" \
  -H "Authorization: Bearer $TOKEN" \
  -d '{ "stockcode": "MG-002", "category": "Clearance" }'
```
:::

A faixa aparece na vitrine. Envie a segunda requisição sem o cabeçalho `Authorization`, e a API responde
`401 Unauthorized`. Envie a categoria `Save`, e ela responde `400`, com a mensagem "Category must be one of New,
BestSeller, Clearance." Para tirar a faixa, envie o mesmo corpo para `/products/tags/remove`.

::: details O mesmo com o Swagger
Cada API também serve o [Swagger](https://swagger.io/tools/swagger-ui/), uma página que lista os endpoints e deixa você
enviar requisições pelo navegador: `http://localhost:5076/swagger` para a Product API e `http://localhost:5110/swagger`
para a Promotion API. Envie a sua senha para `POST /auth/login` na primeira, copie o token da resposta, clique em
**Authorize** e cole. O token funciona nas duas páginas, mas você precisa colar em cada uma.
:::

## Volte ao começo {#put-it-back}

Rode o [script de dados de exemplo](/pt-BR/run/seed-data) de novo sempre que quiser os doze produtos originais de volta.

<div class="deeper">

**Para ir mais fundo:** [Olhe por dentro](/pt-BR/run/look-inside) mostra as mensagens e os registros por trás de cada
passo, e [Quebre você mesmo](/pt-BR/run/break-it) desliga partes da loja enquanto você a usa.
[Endpoints REST](/pt-BR/reference/rest-endpoints) e [Schema GraphQL](/pt-BR/reference/graphql-schema) listam tudo o que as
APIs oferecem.

</div>
