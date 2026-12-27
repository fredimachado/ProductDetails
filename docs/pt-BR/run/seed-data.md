# Carregue os dados de exemplo

::: tip Em resumo
Uma loja nova está vazia. O script `Seed-MusicGear.ps1` põe nela doze produtos e seis ofertas. Antes disso, ele apaga
todos os produtos, promoções e etiquetas que existirem, então também serve para arrumar uma loja bagunçada. A maior parte
dos dados entra pelas duas APIs, e assim as ofertas começam do mesmo jeito que começam quando um admin as cria.
:::

## O que é popular o banco {#what-seeding-is}

Encher um sistema vazio com dados de exemplo se chama popular o banco, ou **seeding**, em inglês. Pense numa loja prestes
a abrir: antes de destrancar as portas, alguém abre as caixas, põe etiquetas de preço em tudo e começa as ofertas de
inauguração.

Há duas formas de fazer isso. Você pode escrever os registros direto no banco, o que é rápido, mas pula todas as regras e
todos os workers. Ou pode fazer o que uma pessoa faria, pelas mesmas portas. Este script faz principalmente a segunda
coisa. Com isso, ele também testa o sistema inteiro: se as ofertas aparecem, as APIs, o RabbitMQ, o Promotion worker e o
Product worker fizeram a sua parte.

## Antes de rodar {#before-you-run-it}

- A loja está rodando, com uma senha do admin definida. [Rode com o Aspire](/pt-BR/run/aspire) mostra as duas coisas.
- Você tem o [PowerShell 7.3 ou mais novo](/pt-BR/run/prerequisites#powershell).
- Você pode perder o que está na loja. O script apaga tudo sem perguntar.

## Rode {#run-it}

Abra o PowerShell 7 (`pwsh`) na raiz do repositório:

```powershell
./scripts/Seed-MusicGear.ps1 -AdminPassword "<admin password>"
```

O comando fica no histórico do PowerShell, com a senha junto. Para evitar isso, digite a senha quando for pedida e deixe
o script ler de uma variável de ambiente:

```powershell
$env:ADMIN_PASSWORD = Read-Host -MaskInput "Admin password"
./scripts/Seed-MusicGear.ps1
```

Deixe a vitrine aberta num navegador enquanto ele roda. Os produtos aparecem sem recarregar a página, e os preços de
oferta vêm uns dez segundos depois.

## O que ele faz, passo a passo {#what-it-does-step-by-step}

1. **Faz login.** Ele manda a senha para `POST /auth/login` e guarda o token que recebe. Se o login falhar, o script para
   aqui, e nada foi apagado.
2. **Esvazia a loja.** Ele roda uma linha de JavaScript dentro do contêiner do MongoDB que apaga todos os documentos de
   `Products`, `Promotions` e `ProductTags`. As coleções, os índices e o registro de quais migrações rodaram ficam.
3. **Acrescenta doze produtos**, um `POST /products/insert` para cada, com o preço normal.
4. **Cria seis promoções** pela Promotion API. Cada uma começa um minuto no passado, e por isso já conta como começada na
   próxima olhada do Promotion worker.
5. **Põe a etiqueta Best Seller** no ukulele, escrita direto no MongoDB.
6. **Espera as ofertas.** A cada dois segundos, ele pede os produtos à Product API e conta quantos já têm um preço
   anterior (`wasPrice`). Quando os seis têm, ele mostra uma tabela e `Done.`

Estas são as ofertas que ele cria:

| Produto | Preço normal | Preço de oferta | Dura |
|---|---|---|---|
| `MG-001` Instrument Cable 3m | $20.50 | $18.90 | 47 horas |
| `MG-004` Crash Cymbal 20 inch | $99.00 | $80.00 | 30 dias |
| `MG-005` Distortion Pedal | $89.00 | $79.90 | 30 dias |
| `MG-008` Drumsticks | $14.00 | $11.00 | 47 horas |
| `MG-010` Dynamic Microphone | $95.00 | $86.00 | 30 dias |
| `MG-011` Guitar T-Shirt | $29.00 | $24.00 | 47 horas |

Uma oferta com menos de dois dias pela frente ganha uma etiqueta **Flash Deal**. É por isso que três delas duram 47
horas. Dois dias depois de você rodar o script, essas três ofertas já acabaram e os preços voltaram ao normal. Rode o
script de novo para trazer as ofertas de volta.

::: details O que o script pula ao escrever direto no MongoDB
Dois dos passos não passam pelas APIs.

**Apagar** não tem outro jeito. Nenhuma das APIs tem um endpoint que apague um produto, uma promoção ou um registro de
etiquetas. Como a exclusão não manda nenhum sinal, uma vitrine aberta continua mostrando os produtos antigos até o
primeiro produto novo ser acrescentado.

**A etiqueta Best Seller** poderia passar por `POST /products/tags/assign`, o endpoint que a área Admin usa. O script
escreve o documento por conta própria, no formato que a Product API guardaria. Por isso, a etiqueta do ukulele não prova
nada sobre esse endpoint.
:::

## Opções {#options}

| Parâmetro | Padrão | Use quando |
|---|---|---|
| `-AdminPassword` | A variável de ambiente `ADMIN_PASSWORD` | Sempre, a não ser que a variável esteja definida |
| `-ApiUrl` | `http://localhost:5076` | A Product API roda em outro endereço |
| `-PromotionApiUrl` | `http://localhost:5110` | A Promotion API roda em outro endereço |
| `-TimeoutSeconds` | `90` | Sua máquina precisa de mais tempo para aplicar as ofertas |

O script encontra o banco procurando um contêiner em execução cujo nome começa com `mongodb-`. Se houver duas cópias da
loja rodando, ele usa a primeira que encontrar.

## Quando ele para com um erro {#when-it-stops-with-an-error}

| O que você vê | O que quer dizer |
|---|---|
| `Pass -AdminPassword or set ADMIN_PASSWORD` | Você não passou nenhuma senha |
| Um erro de conexão no login | A Product API não está rodando, ou roda em outro endereço |
| Status 401 no login | A senha está errada |
| Status 429 no login | Mais de cinco tentativas de login em um minuto. Espere um minuto |
| Status 503 no login | O AppHost não tem senha do admin. Defina uma e inicie de novo |
| `MongoDB container not found` | Nenhum contêiner em execução tem um nome que começa com `mongodb-` |
| `mongosh failed with exit code` | O script chegou ao contêiner, mas não ao banco |
| `Only <n> of 6 promotions were applied` | O tempo acabou antes de todos os preços mudarem |

Nos seis primeiros casos, nada foi apagado. Depois dos dois últimos, a loja pode estar pela metade. Resolva a causa e
rode o script de novo, porque ele sempre começa esvaziando a loja.

Para `mongosh failed`, confira primeiro o
[certificado de desenvolvimento](/pt-BR/run/prerequisites#trust-the-development-certificate). O script sempre se conecta
com criptografia. Sem um certificado, o Aspire inicia o MongoDB sem ela, e os dois não conseguem conversar.

Para o último, veja o Promotion worker e o Product worker no painel. A própria mensagem fala do tagging worker, mas o
script conta preços, e quem muda preços é o Product worker. Se só o Tagging worker estiver parado, o script diz `Done.`,
e as ofertas ficam sem os selos Save.

<div class="deeper">

**Para ir mais fundo:** [Acompanhe uma promoção](/pt-BR/guide/follow-a-promotion) conta o que acontece entre os passos 4
e 6. [Apague os dados](/pt-BR/operations/reset) mostra as outras formas de recomeçar. O script é o
[`Seed-MusicGear.ps1`](https://github.com/fredimachado/ProductDetails/blob/main/scripts/Seed-MusicGear.ps1).

</div>
