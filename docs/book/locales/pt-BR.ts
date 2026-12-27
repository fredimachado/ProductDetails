import type { BookLocale } from './types.ts'

export default {
  site: 'pt-BR',
  file: 'pt-BR',
  lang: 'pt-BR',

  title: 'Product Details',
  subtitle: 'Aprenda como serviços .NET se encaixam acompanhando uma promoção',
  author: 'Fredi Machado',
  coverCredit: 'e o Claude, que digitou quase tudo',
  description:
    'Uma pequena loja de música feita com .NET. Uma promoção vai da página do admin, por APIs, uma fila de mensagens e ' +
    'workers, até cada vitrine aberta, e cada etapa mostra como funciona uma peça de um sistema moderno.',
  keywords: ['.NET', 'GraphQL', 'RabbitMQ', 'MongoDB', 'SignalR', 'Aspire', 'React', 'workers', 'mensageria'],
  thanks: `
<p>Quero agradecer à minha esposa, Mariana, o amor da minha vida, por estar sempre ao meu lado nos melhores e nos
piores momentos, mesmo quando priorizei minha carreira e não consegui dar a ela toda a atenção e o apoio de que ela
precisava.</p>
<p>Isabella (16) e Rafaella (11), amo muito vocês duas. Vocês são o motivo pelo qual a mãe de vocês e eu trabalhamos
tanto e fazemos o nosso melhor para dar a vocês a melhor educação e guiá-las para que sejam a melhor versão de vocês
mesmas.</p>`,
  aboutAuthor: {
    title: 'Sobre o autor',
    html: `
<p>Fredi Machado é engenheiro de software e mora em Queensland, na Austrália. Marido, pai, apaixonado por eletrônica
e guitarrista, Fredi é fascinado por tecnologia e astronomia.</p>
<p>No Product Details, Fredi põe as partes de um sistema .NET moderno lado a lado, numa loja pequena o bastante para
rodar num computador só, e este livro acompanha uma promoção por elas.</p>
<p>Site: <a href="https://fredimachado.com">fredimachado.com</a><br>
GitHub: <a href="https://github.com/fredimachado">github.com/fredimachado</a></p>`,
  },
  backCover: {
    heading: 'Acompanhe uma promoção por um sistema .NET inteiro.',
    html: `
<p>O Product Details é uma pequena loja de música feita com .NET e React. Alguém põe um cabo de guitarra em promoção.
Segundos depois, o preço cai, uma etiqueta vermelha aparece, e todo navegador aberto mostra a mudança. Por trás disso
há duas APIs, três workers, uma fila de mensagens e um banco de dados, e este livro mostra como cada um faz a sua parte
em código que você pode rodar no seu computador.</p>
<ul>
<li>GraphQL para ler, REST para escrever, e o motivo de usar os dois</li>
<li>Mensagens com RabbitMQ, e um evento que move vários workers</li>
<li>Trabalho com hora marcada, atualizações ao vivo, login e tokens</li>
<li>Onde mensagens se perdem, e o que uma loja de verdade acrescentaria</li>
</ul>
<p>Cada capítulo começa com a ideia em palavras do dia a dia e depois mostra o código. Leia até onde precisar.</p>`,
  },

  words: {
    cover: 'Capa',
    contents: 'Sumário',
    part: 'Parte',
    chapter: 'Capítulo',
    figure: 'Figura',
    version: 'Versão',
    edition: (version, date) => `Versão ${version}, publicada em ${date}`,
    builtFrom: (commit, dirty) =>
      dirty
        ? `Gerado a partir do commit ${commit}, com mudanças ainda não commitadas.`
        : `Gerado a partir do commit ${commit}.`,
    animated: 'Esta figura se move no site. Assista em',
  },

  colophon: [
    'Este livro é o site de documentação do Product Details em forma de livro. Os dois são feitos das mesmas páginas, então dizem ' +
      'a mesma coisa. O site é sempre o mais novo: {site}.',
    'O código que ele descreve, e o código-fonte deste livro, estão no GitHub: {repo}. Achou um erro? Abra uma issue lá.',
  ],

  preface: {
    title: 'Sobre este livro',
    html: `
<p>O Product Details é uma pequena loja de música feita com .NET e React. Um admin põe um produto em promoção, e uma
corrente de programas pequenos muda o preço, coloca as etiquetas e atualiza cada vitrine aberta. Quando a promoção
acaba, eles põem tudo de volta. Cada elo dessa corrente é uma peça que você encontra em sistemas maiores: uma API
GraphQL, endpoints REST, workers em segundo plano, RabbitMQ, MongoDB e SignalR. Este livro acompanha uma promoção pelo
código.</p>

<h2>Como este livro está organizado</h2>
<p>O livro vai do simples ao detalhado. Você pode parar em qualquer nível.</p>
<ol>
<li><strong>Comece aqui</strong> explica o que a loja faz em palavras do dia a dia. Se você for ler só quatro capítulos,
leia esses.</li>
<li><strong>Rode o projeto</strong> coloca a loja para rodar no seu computador, para você testar cada ideia enquanto lê
sobre ela, e termina com exercícios que a quebram de propósito.</li>
<li><strong>Conceitos</strong> ensina uma ideia por capítulo. Cada capítulo começa pela ideia em geral e depois mostra
como o projeto a usa.</li>
<li><strong>Os serviços</strong> e <strong>Referência</strong> descrevem o código de verdade: cada endpoint, mensagem,
coleção e configuração.</li>
<li><strong>Quando algo dá errado</strong> mostra o que acontece quando uma parte falha, como uma mensagem pode se
perder e como você se recupera.</li>
<li><strong>Além deste projeto</strong> trata do que o projeto deixa de fora e um sistema de verdade precisa: mensagens
que sobrevivem a uma queda, o outbox, várias instâncias, deploy, monitoramento e segurança.</li>
<li><strong>Como contribuir</strong> mostra como rodar as verificações e acompanha a criação de um endpoint e de uma
mensagem.</li>
</ol>

<h2>Como ler</h2>
<p>Palavras que talvez você não conheça têm um link na primeira vez que aparecem num capítulo, e o glossário, na parte
Referência, as reúne. Links para outros capítulos levam até eles, e as notas “Para ir mais fundo” no fim de uma seção
dão a página para onde apontam. Links para o código abrem o arquivo no GitHub.</p>
<p>O livro tem o mesmo texto do site de documentação e é organizado para ser lido do começo ao fim.</p>
<p>O site fica em {site}.</p>
<p>O NCafe, um projeto maior do mesmo autor, tem um livro como este. Ele constrói várias das peças que este livro só
descreve, como o outbox, as novas tentativas e as filas de dead letters:
<a href="https://fredimachado.github.io/NCafe/pt-BR/">fredimachado.github.io/NCafe/pt-BR</a>.</p>
`,
  },

  parts: {
    start: 
      'O que a loja faz, os programas que a compõem e uma promoção acompanhada da página do admin até a ' +
      'vitrine. Ainda sem código.',
    run: 'Instale as ferramentas, suba tudo com um comando, encha a loja, comece uma promoção e veja ela aparecer.',
    concepts: 
      'GraphQL, REST, mensageria, workers, atualizações ao vivo, login e mais, cada um explicado do zero e ' +
      'depois mostrado no código.',
    services: 
      'As duas APIs, os workers, a aplicação web e o código que os conecta, passo a passo, com links para o ' +
      'código.',
    operations: 
      'O que acontece quando o RabbitMQ, o MongoDB ou um worker para, como uma mensagem pode se perder e como ' +
      'recomeçar.',
    beyond: 
      'O que uma loja de verdade acrescenta e este projeto deixa de fora: mensagens duráveis, o outbox, várias ' +
      'instâncias, deploy, monitoramento e segurança.',
    reference: 
      'O schema GraphQL, endpoints REST, mensagens, dados, configurações, portas, o mapa de pastas e um ' +
      'glossário.',
    contributing: 
      'Como rodar as verificações, e dois exemplos completos: um endpoint novo e uma mensagem nova com o seu ' +
      'consumidor.',
  },
} satisfies BookLocale
