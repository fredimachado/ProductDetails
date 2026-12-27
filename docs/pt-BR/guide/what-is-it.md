# O que é o Product Details?

::: tip Em resumo
O Product Details é uma loja de música de mentira, escrita em .NET. Os visitantes veem os produtos numa página web, e
um admin pode pôr qualquer um deles em oferta. A loja é pequena de propósito. O que você aprende com ela é o que
acontece entre o clique que começa uma oferta e o preço novo na tela do visitante, porque cinco programas separados
fazem, cada um, uma parte desse trabalho.
:::

## Uma loja que faz ofertas {#a-shop-that-puts-things-on-sale}

Imagine uma pequena loja de música com prateleiras de verdade. Um jogo de cordas de guitarra está pendurado acima de
uma etiqueta de preço que diz $12.00. A pessoa que cuida da loja decide vender as cordas por $9.00 até domingo. Agora
alguém precisa:

1. Anotar a decisão: qual produto, qual preço, até quando.
2. Olhar a lista de decisões de vez em quando e notar que esta já começou.
3. Pôr $9.00 na etiqueta de preço e deixar os $12.00 antigos riscados.
4. Colar um adesivo amarelo "Save $3.00" (economize $3.00).
5. Desfazer os passos 3 e 4 no domingo.

Numa loja pequena, uma pessoa faz tudo isso. Numa loja grande, pessoas diferentes fazem, e elas precisam avisar umas às
outras quando chega a sua vez. O Product Details imita a loja grande. Cada tarefa é de um programa:

| Programa | O trabalho dele na loja |
|---|---|
| **Promotion API** | Anota a decisão de pôr um produto em oferta, ou de encerrar uma oferta antes da hora |
| **Promotion worker** | Confere a lista a cada poucos segundos e anuncia "esta oferta começou" ou "esta oferta acabou" |
| **Product worker** | Ouve o anúncio e muda o preço na etiqueta, ou põe o antigo de volta |
| **Tagging worker** | Ouve o mesmo anúncio e cola os adesivos, ou tira |
| **Product API** | Responde a quem pergunta o que a loja vende e por quanto, e avisa as páginas abertas quando algo muda |

Uma [API](https://pt.wikipedia.org/wiki/Interface_de_programa%C3%A7%C3%A3o_de_aplica%C3%A7%C3%B5es) é um programa que
espera requisições, isto é, pedidos de outros programas, e responde a elas. Um **worker** é um programa a que ninguém
pede nada. Ele roda em segundo plano e age quando alguma coisa acontece.

## O que você vê {#what-you-see}

A **vitrine** é a página que o visitante abre. Ela lista os produtos com os preços:

![A vitrine com doze produtos de música. O cabo de instrumento custa $18.90 em vez de $20.50, com um selo amarelo Save $1.60 e uma faixa vermelha Flash Deal](/images/storefront.png)

O cabo do primeiro quadro está em oferta. O preço normal, $20.50, aparece riscado, um selo amarelo diz quanto você
economiza, e uma faixa vermelha marca o produto como **Flash Deal**, uma oferta relâmpago, que tinha menos de dois dias
pela frente quando começou. Foram os programas da tabela que puseram tudo isso ali. O ukulele não está em oferta. A
faixa **Best Seller** (mais vendido) é uma etiqueta que uma pessoa dá a um produto.

A **área Admin** é onde trabalha quem cuida da loja. Ela pede uma senha:

![A área Admin com uma tabela dos doze produtos, os preços, os preços normais durante uma oferta e as etiquetas, além de botões para acrescentar e editar produtos](/images/admin.png)

A aba **Products**, na imagem, lista o catálogo e deixa você acrescentar produtos, editar e dar etiquetas a eles. A aba
**Promotions** começa e encerra ofertas.

Este site usa duas palavras para isso. Uma **promoção** é o registro da decisão: produto, preço, começo e fim. Uma
**oferta** é o que o visitante vê por causa dela.

## Por que vale a pena estudar uma oferta {#why-a-sale-is-worth-studying}

Pôr um produto em oferta parece ser só mudar um número. Olhando de perto, há várias partes:

- Ela começa num momento e termina em outro, e pode não haver ninguém no teclado em nenhum dos dois.
- Ela muda duas coisas, o preço e os adesivos, e precisa desfazer exatamente o que fez.
- Ela tem de lembrar o preço normal enquanto dura.
- Quem já está com a página aberta deveria ver a mudança sem recarregar.

Essas quatro necessidades trazem ideias que os sistemas grandes usam todos os dias: trabalho com hora marcada, mensagens
entre programas, um anúncio que vários programas ouvem e atualizações ao vivo no navegador. Aqui elas aparecem num
projeto pequeno o bastante para ler em uma ou duas tardes.

## O que você pode aprender com ele {#what-you-can-learn-from-it}

Cada ideia tem a sua página em **Conceitos**. Você não precisa conhecer nenhuma ainda.

- [Serviços e workers](/pt-BR/concepts/services-and-workers): por que o trabalho é dividido e quanto custa dividir.
- [GraphQL](/pt-BR/concepts/graphql) e [endpoints REST](/pt-BR/concepts/rest-apis): duas formas de uma página web
  conversar com um servidor.
- [Comandos e handlers](/pt-BR/concepts/commands): uma classe pequena para cada ação que o sistema sabe fazer.
- [Guardar dados no MongoDB](/pt-BR/concepts/documents): um banco que guarda documentos em vez de linhas de tabela.
- [Mensageria com RabbitMQ](/pt-BR/concepts/messaging) e
  [um evento, vários consumidores](/pt-BR/concepts/fan-out): programas que anunciam coisas em vez de chamar uns aos
  outros.
- [Trabalho com hora marcada](/pt-BR/concepts/scheduled-work): como uma oferta começa e termina sem ninguém olhando.
- [Atualizações ao vivo](/pt-BR/concepts/real-time): como uma página aberta fica sabendo que um preço mudou.
- [Login e tokens](/pt-BR/concepts/authentication): como a área Admin mantém estranhos do lado de fora.
- [Observabilidade](/pt-BR/concepts/observability): como descobrir o que um conjunto de programas está fazendo.

## Para quem é {#who-it-is-for}

Basta conseguir ler um pouco de C# ou JavaScript. A primeira parte de cada página explica a ideia sem código, e cada
termo novo é explicado onde aparece pela primeira vez.

Se você já constrói sistemas assim, continue além das primeiras seções. As páginas também dão o comportamento exato: o
que acontece quando duas coisas chegam na ordem errada, quais mensagens se perdem quando um programa está parado e o
que um sistema de verdade faria diferente.

## O que ele não é {#what-it-is-not}

O Product Details é um projeto de estudo e deixa coisas de fora para continuar fácil de ler.

- **Você não consegue comprar nada.** Não há carrinho, pedido, pagamento nem controle de estoque. A vitrine é uma
  página com uma lista de produtos.
- **Não há contas de usuário.** Uma senha compartilhada abre a área Admin.
  [Segurança num sistema de verdade](/pt-BR/beyond/security) diz do que uma loja real precisaria.
- **Ele não é um conselho para dividir uma loja deste tamanho.** Preços e adesivos ficam em dois programas para mostrar
  um anúncio chegando a dois ouvintes. Uma loja real deste tamanho poderia fazer tudo num programa só, e
  [Serviços e workers](/pt-BR/concepts/services-and-workers) compara as duas opções.
- **Ele pode perder uma mensagem.** Se um worker for parado na hora errada, um preço ou um adesivo fica errado até
  alguém consertar. O site mostra como provocar isso, como perceber e
  [como evitar](/pt-BR/beyond/durable-messaging).

## Para onde ir agora {#where-to-go-next}

- [A visão geral](/pt-BR/guide/big-picture) mostra todos os programas e como eles se conectam.
- [Acompanhe uma promoção](/pt-BR/guide/follow-a-promotion) leva uma oferta pelo sistema inteiro.
- Se você prefere experimentar primeiro, vá para [O que instalar](/pt-BR/run/prerequisites).
