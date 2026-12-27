import type { BookLocale } from './types.ts'

export default {
  site: 'root',
  file: 'en',
  lang: 'en',

  title: 'Product Details',
  subtitle: 'Learn how .NET services fit together by following a sale',
  author: 'Fredi Machado',
  coverCredit: 'and Claude, who did most of the typing',
  description:
    'A small music shop built with .NET. A sale goes from the admin page through APIs, a message queue and workers to ' +
    'every open storefront, and each step shows how one piece of a modern system works.',
  keywords: ['.NET', 'GraphQL', 'RabbitMQ', 'MongoDB', 'SignalR', 'Aspire', 'React', 'workers', 'messaging'],
  thanks: `
<p>I want to thank my wife Mariana, the love of my life, for always being on my side in the best and worst times,
even when I prioritized my career and couldn't give her all the attention and support she needed.</p>
<p>Isabella (16) and Rafaella (11), I love you both so much. You are the reason your mom and I work so hard and try
our best to give you the best education and guide you to be the best versions of yourselves.</p>`,
  aboutAuthor: {
    title: 'About the author',
    html: `
<p>Fredi Machado is a software engineer in Queensland, Australia. Husband, father, electronics geek and guitarist,
Fredi is fascinated by technology and astronomy.</p>
<p>Product Details is where Fredi puts the parts of a modern .NET system next to each other in a shop small enough to run
on one computer, and this book follows a sale through them.</p>
<p>Website: <a href="https://fredimachado.com">fredimachado.com</a><br>
GitHub: <a href="https://github.com/fredimachado">github.com/fredimachado</a></p>`,
  },
  backCover: {
    heading: 'Follow one sale through a whole .NET system.',
    html: `
<p>Product Details is a small music shop built with .NET and React. Someone puts a guitar cable on sale. Seconds later its
price drops, a red tag appears, and every open browser shows it. Behind that are two APIs, three workers, a message
queue and a database, and this book shows how each one does its part in code you can run on your own computer.</p>
<ul>
<li>GraphQL for reading, REST for writing, and why both</li>
<li>Messages with RabbitMQ, and one event that drives several workers</li>
<li>Work on a timer, live updates, login and tokens</li>
<li>Where messages get lost, and what a real shop would add</li>
</ul>
<p>Every chapter starts with the idea in everyday words, then shows the code. Read as far as you need.</p>`,
  },

  words: {
    cover: 'Cover',
    contents: 'Contents',
    part: 'Part',
    chapter: 'Chapter',
    figure: 'Figure',
    version: 'Version',
    edition: (version, date) => `Version ${version}, published ${date}`,
    builtFrom: (commit, dirty) =>
      dirty ? `Built from commit ${commit}, with changes not yet committed.` : `Built from commit ${commit}.`,
    animated: 'This figure moves on the website. Watch it at',
  },

  colophon: [
    'This book is the Product Details documentation website in book form. Both are made from the same pages, so they say the same ' +
      'thing. The website is always the newest: {site}.',
    'The code it describes, and the source of this book, are on GitHub: {repo}. Found a mistake? Open an issue there.',
  ],

  preface: {
    title: 'About this book',
    html: `
<p>Product Details is a small music shop built with .NET and React. An admin puts a product on sale, and a chain of small
programs changes its price, tags it, and updates every open storefront. When the sale ends, they put everything back.
Each link in that chain is one piece you meet in larger systems: a GraphQL API, REST endpoints, background workers,
RabbitMQ, MongoDB and SignalR. This book follows a sale through the code.</p>

<h2>How this book is organized</h2>
<p>The book goes from simple to detailed. You can stop at any level.</p>
<ol>
<li><strong>Start here</strong> explains what the shop does in everyday words. If you only read four chapters, read
these.</li>
<li><strong>Run it</strong> gets the shop running on your computer, so you can try each idea as you read about it, and
ends with exercises that break it on purpose.</li>
<li><strong>Concepts</strong> teaches one idea per chapter. Each chapter starts with the idea in general, then shows how
the project uses it.</li>
<li><strong>The services</strong> and <strong>Reference</strong> describe the real code: every endpoint, message,
collection and setting.</li>
<li><strong>When things go wrong</strong> shows what happens when a part fails, how a message can get lost, and how you
recover.</li>
<li><strong>Beyond this project</strong> covers what the project leaves out and a real system needs: messages that
survive a crash, the outbox, several instances, deployment, monitoring and security.</li>
<li><strong>Contributing</strong> shows how to run the checks and walks through adding an endpoint and a message.</li>
</ol>

<h2>Reading it</h2>
<p>Words you may not know are linked the first time a chapter uses them, and the glossary in the Reference part
collects them. Links to other chapters take you there, and the “Go deeper” notes at the end of a section give the page
they point to. Links to the source code open it on GitHub.</p>
<p>The book has the same text as the documentation website and is laid out for reading from start to end.</p>
<p>The website is at {site}.</p>
<p>NCafe, a larger project by the same author, has a book like this one. It builds several of the pieces this book only
describes, such as the outbox, retries and dead-letter queues:
<a href="https://fredimachado.github.io/NCafe/">fredimachado.github.io/NCafe</a>.</p>
`,
  },

  parts: {
    start: 
      'What the shop does, the programs it is made of, and one sale followed from the admin page to the ' +
      'storefront. No code yet.',
    run: 
      'Install the tools, start everything with one command, fill the shop, then start a sale and watch it ' +
      'appear.',
    concepts: 
      'GraphQL, REST, messaging, workers, live updates, login and more, each explained from zero and then shown ' +
      'in the code.',
    services: 
      'The two APIs, the workers, the web app and the code that connects them, step by step, with links to the ' +
      'source.',
    operations: 
      'What happens when RabbitMQ, MongoDB or a worker stops, how a message can get lost, and how to start ' +
      'again.',
    beyond: 
      'What a real shop adds that this project leaves out: durable messages, the outbox, several instances, ' +
      'deployment, monitoring and security.',
    reference: 'The GraphQL schema, REST endpoints, messages, data, settings, ports, the folder map and a glossary.',
    contributing: 'How to run the checks, and two worked examples: a new endpoint and a new message with its consumer.',
  },
} satisfies BookLocale
