---
layout: home

hero:
  name: Product Details
  text: Aprenda como serviços .NET se encaixam acompanhando uma promoção
  tagline: Uma pequena loja de música feita com .NET. Alguém põe um jogo de cordas de guitarra em oferta, e cinco programas, um banco de dados e um message broker transformam isso num preço novo em todas as páginas abertas.
  image:
    src: /logo.svg
    alt: Logo do Product Details, uma etiqueta de preço
  actions:
    - theme: brand
      text: Comece aqui
      link: /pt-BR/guide/what-is-it
    - theme: alt
      text: Rode na sua máquina
      link: /pt-BR/run/prerequisites
    - theme: alt
      text: Ver no GitHub
      link: https://github.com/fredimachado/ProductDetails

features:
  - title: 1. Comece aqui
    details: O que é o projeto, de quais programas ele é feito e uma oferta acompanhada do formulário do Admin até a tela de um visitante, e de volta. Ainda sem código.
    link: /pt-BR/guide/what-is-it
    linkText: Leia a visão geral
  - title: 2. Rode o projeto
    details: Instale as ferramentas, inicie tudo com um comando, carregue um pequeno catálogo, comece uma oferta e veja o preço mudar.
    link: /pt-BR/run/prerequisites
    linkText: Coloque para rodar
  - title: 3. Aprenda as ideias
    details: GraphQL, REST, mensageria, trabalho com hora marcada, atualizações ao vivo e login, cada um explicado do zero e depois mostrado no código do projeto.
    link: /pt-BR/concepts/services-and-workers
    linkText: Leia os conceitos
  - title: 4. Conheça cada serviço a fundo
    details: As duas APIs, os três workers, o job de migração, a aplicação web e o código de mensageria, com links para o código-fonte.
    link: /pt-BR/services/api/
    linkText: Explore os serviços
  - title: Quando algo dá errado
    details: O que acontece quando um worker para ou uma mensagem se perde, como consertar os dados à mão e como recomeçar.
    link: /pt-BR/operations/failures
    linkText: Leia sobre as falhas
  - title: Referência
    details: O schema GraphQL, os endpoints REST, as mensagens, as configurações, as portas, o mapa de pastas e um glossário com todos os termos do site.
    link: /pt-BR/reference/glossary
    linkText: Abra a referência
---

## Como este site está organizado {#how-this-site-is-organized}

O site vai do simples ao detalhado. Você pode parar em qualquer nível.

1. **Comece aqui** explica o que a loja faz com palavras do dia a dia. Se você for ler só quatro páginas, leia estas.
2. **Rode o projeto** coloca a loja para funcionar no seu computador, para você experimentar cada ideia enquanto lê.
3. **Conceitos** ensina uma ideia por página. Cada página começa pela ideia em geral e depois mostra como este projeto a
   usa.
4. **Os serviços** e **Referência** descrevem o código de verdade: cada endpoint, mensagem, coleção e configuração.
5. **Quando algo dá errado** mostra o que para de funcionar quando uma parte falha, o que volta sozinho e o que não
   volta.
6. **Além deste projeto** trata do que o projeto deixa de fora e um sistema de verdade precisa ter, de mensagens que
   sobrevivem a uma queda a mais de uma cópia do mesmo programa. **Como contribuir** mostra como rodar as verificações
   e mudar o código ou este site.

As palavras que você talvez não conheça têm um link na primeira vez que uma página as usa. O
[glossário](/pt-BR/reference/glossary) reúne todas num só lugar.

Alguns diagramas são mais largos que a página e encolhem para caber. Clique num deles para ver em tamanho real, e
clique de novo ou aperte Escape para fechar.

## Leia como um livro {#read-it-as-a-book}

Quase todas as páginas deste site também estão num livro em PDF, montado para ler do começo ao fim, com sumário, números
de página e links entre os capítulos. Baixe a versão mais recente:

- [Product Details, em português do Brasil (PDF)](https://github.com/fredimachado/ProductDetails/releases/latest/download/ProductDetails-pt-BR.pdf)
- [Product Details, em inglês (PDF)](https://github.com/fredimachado/ProductDetails/releases/latest/download/ProductDetails-en.pdf)

O site é sempre o mais novo. O livro é publicado a partir dele de vez em quando, e a página de direitos autorais diz
qual versão você tem.

## A loja que você vai acompanhar {#the-shop-you-will-follow}

![A vitrine lista doze produtos de música, seis deles em oferta, com o preço normal riscado, um selo amarelo Save e, em três deles, uma faixa vermelha Flash Deal](/images/storefront.png)

Todo preço riscado desta página chegou ali do mesmo jeito.
[Acompanhe uma promoção](/pt-BR/guide/follow-a-promotion) mostra o caminho passo a passo.
