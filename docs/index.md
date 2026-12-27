---
layout: home

hero:
  name: Product Details
  text: Learn how .NET services fit together by following a sale
  tagline: A small music shop built with .NET. Someone puts a pack of guitar strings on sale, and five programs, a database and a message broker turn that into a new price on every open page.
  image:
    src: /logo.svg
    alt: Product Details logo, a price tag
  actions:
    - theme: brand
      text: Start here
      link: /guide/what-is-it
    - theme: alt
      text: Run it on your machine
      link: /run/prerequisites
    - theme: alt
      text: View on GitHub
      link: https://github.com/fredimachado/ProductDetails

features:
  - title: 1. Start here
    details: What the project is, the programs it is made of, and one sale followed from the Admin form to a visitor's screen and back. No code yet.
    link: /guide/what-is-it
    linkText: Read the overview
  - title: 2. Run it
    details: Install the tools, start everything with one command, load a small catalog, then start a sale and watch the price change.
    link: /run/prerequisites
    linkText: Get it running
  - title: 3. Learn the ideas
    details: GraphQL, REST, messaging, work on a timer, live updates and logins, each explained from zero and then shown in the project's code.
    link: /concepts/services-and-workers
    linkText: Read the concepts
  - title: 4. Go deep into each service
    details: The two APIs, the three workers, the migration job, the web app and the messaging code, with links to the source.
    link: /services/api/
    linkText: Explore the services
  - title: When things go wrong
    details: What happens when a worker stops or a message is lost, how to repair the data by hand, and how to start again.
    link: /operations/failures
    linkText: Read about failures
  - title: Reference
    details: The GraphQL schema, REST endpoints, messages, settings, ports, the folder map and a glossary of every term on this site.
    link: /reference/glossary
    linkText: Open the reference
---

## How this site is organized

The site goes from simple to detailed. You can stop at any level.

1. **Start here** explains what the shop does in everyday words. If you only read four pages, read these.
2. **Run it** gets the shop running on your computer, so you can try each idea as you read about it.
3. **Concepts** teaches one idea per page. Each page starts with the idea in general, then shows how this project uses
   it.
4. **The services** and **Reference** describe the real code: every endpoint, message, collection and setting.
5. **When things go wrong** shows what stops working when a part fails, what comes back by itself and what does not.
6. **Beyond this project** covers what the project leaves out and a real system needs, from messages that survive a
   crash to running more than one copy of a program. **Contributing** shows how to run the checks and change the code or
   this site.

Words you may not know are linked the first time a page uses them. The [glossary](/reference/glossary) collects all of
them in one place.

Some diagrams are wider than the page and shrink to fit. Click one to see it full size, and click again or press
Escape to close it.

## Read it as a book

Nearly every page of this site is also in a PDF book, laid out for reading from start to end, with a contents list, page
numbers and links between chapters. Download the latest version:

- [Product Details, in English (PDF)](https://github.com/fredimachado/ProductDetails/releases/latest/download/ProductDetails-en.pdf)
- [Product Details, in Brazilian Portuguese (PDF)](https://github.com/fredimachado/ProductDetails/releases/latest/download/ProductDetails-pt-BR.pdf)

The site is always the newest. The book is published from it now and then, and its copyright page says which version
you have.

## The shop you will follow

![The storefront lists twelve music products, six of them on sale with the regular price crossed out, a yellow Save badge and, on three of them, a red Flash Deal flag](/images/storefront.png)

Every crossed-out price on this page got there the same way. [Follow one promotion](/guide/follow-a-promotion) walks
through it step by step.
