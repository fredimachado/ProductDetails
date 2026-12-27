// The site's page structure, shared by every language. Each language gives its own text for the group keys and page
// paths below (see locales/), and keeps its pages in a folder with the same paths: /guide/key-ideas in English is
// /pt-BR/guide/key-ideas in Brazilian Portuguese.
//
// The order is the reading order for a newcomer. Each group goes one level deeper than the one before it.

export interface PageNode {
  path: string
  // Child pages, shown folded under this one in the sidebar.
  pages?: PageNode[]
  // false: the page is only on the website, and the PDF books leave it out (docs/book/build.ts). Their links to it go
  // to the website.
  book?: false
}

export interface GroupNode {
  key: string
  // Whether the group starts folded in the sidebar. Absent: the group cannot be folded.
  collapsed?: boolean
  // The group also appears in the top menu, linking to this page.
  nav?: { link: string; activeMatch: string }
  pages: PageNode[]
}

export const structure = [
  {
    key: 'start',
    nav: { link: '/guide/what-is-it', activeMatch: '/guide/' },
    pages: [
      { path: '/guide/what-is-it' },
      { path: '/guide/big-picture' },
      { path: '/guide/follow-a-promotion' },
      { path: '/guide/key-ideas' },
    ],
  },
  {
    key: 'run',
    nav: { link: '/run/prerequisites', activeMatch: '/run/' },
    pages: [
      { path: '/run/prerequisites' },
      { path: '/run/aspire' },
      { path: '/run/seed-data' },
      { path: '/run/try-it' },
      { path: '/run/look-inside' },
      { path: '/run/break-it' },
    ],
  },
  {
    key: 'concepts',
    collapsed: false,
    nav: { link: '/concepts/services-and-workers', activeMatch: '/concepts/' },
    pages: [
      { path: '/concepts/services-and-workers' },
      { path: '/concepts/layers' },
      { path: '/concepts/graphql' },
      { path: '/concepts/dataloaders' },
      { path: '/concepts/rest-apis' },
      { path: '/concepts/commands' },
      { path: '/concepts/documents' },
      { path: '/concepts/messaging' },
      { path: '/concepts/fan-out' },
      { path: '/concepts/scheduled-work' },
      { path: '/concepts/consistency' },
      { path: '/concepts/real-time' },
      { path: '/concepts/authentication' },
      { path: '/concepts/observability' },
      { path: '/concepts/testing' },
    ],
  },
  {
    key: 'services',
    collapsed: false,
    nav: { link: '/services/api/', activeMatch: '/services/' },
    pages: [
      {
        path: '/services/api/',
        pages: [
          { path: '/services/api/graphql' },
          { path: '/services/api/products-and-tags' },
          { path: '/services/api/login' },
          { path: '/services/api/live-updates' },
        ],
      },
      { path: '/services/promotion-api' },
      { path: '/services/promotion-worker' },
      { path: '/services/product-worker' },
      { path: '/services/tagging-worker' },
      { path: '/services/db-migration' },
      {
        path: '/services/web/',
        pages: [
          { path: '/services/web/storefront' },
          { path: '/services/web/admin' },
        ],
      },
      { path: '/services/messaging-library' },
      { path: '/services/apphost' },
    ],
  },
  {
    key: 'operations',
    collapsed: true,
    pages: [
      { path: '/operations/failures' },
      { path: '/operations/lost-messages' },
      { path: '/operations/reset' },
      { path: '/operations/troubleshooting' },
    ],
  },
  {
    key: 'beyond',
    collapsed: true,
    pages: [
      { path: '/beyond/durable-messaging' },
      { path: '/beyond/outbox' },
      { path: '/beyond/duplicates-and-conflicts' },
      { path: '/beyond/scaling' },
      { path: '/beyond/shared-database' },
      { path: '/beyond/deploying' },
      { path: '/beyond/monitoring' },
      { path: '/beyond/security' },
    ],
  },
  {
    key: 'reference',
    collapsed: true,
    nav: { link: '/reference/glossary', activeMatch: '/reference/' },
    pages: [
      { path: '/reference/graphql-schema' },
      { path: '/reference/rest-endpoints' },
      { path: '/reference/messages' },
      { path: '/reference/data-model' },
      { path: '/reference/configuration' },
      { path: '/reference/ports' },
      { path: '/reference/project-map' },
      { path: '/reference/tech-stack' },
      { path: '/reference/glossary' },
    ],
  },
  {
    key: 'contributing',
    collapsed: true,
    pages: [
      { path: '/contributing/checks' },
      { path: '/contributing/add-an-endpoint' },
      { path: '/contributing/add-a-message' },
      { path: '/contributing/docs', book: false },
      { path: '/contributing/translations', book: false },
    ],
  },
] satisfies GroupNode[]
