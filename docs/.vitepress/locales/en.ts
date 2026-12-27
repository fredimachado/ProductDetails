import type { Locale } from './types'

export default {
  label: 'English',
  flag: '/flags/us.svg',
  lang: 'en',
  description: 'Learn how .NET services fit together by following a sale through a small music shop.',

  groups: {
    start: 'Start here',
    run: 'Run it',
    concepts: 'Concepts',
    services: 'The services',
    operations: 'When things go wrong',
    beyond: 'Beyond this project',
    reference: 'Reference',
    contributing: 'Contributing',
  },

  pages: {
    '/guide/what-is-it': 'What is Product Details?',
    '/guide/big-picture': 'The big picture',
    '/guide/follow-a-promotion': 'Follow one promotion',
    '/guide/key-ideas': 'The ideas in plain words',

    '/run/prerequisites': 'What to install',
    '/run/aspire': 'Run with Aspire',
    '/run/seed-data': 'Load the sample data',
    '/run/try-it': 'Try it out',
    '/run/look-inside': 'Look inside',
    '/run/break-it': 'Break it yourself',

    '/concepts/services-and-workers': 'Services and workers',
    '/concepts/layers': 'Domain and infrastructure',
    '/concepts/graphql': 'GraphQL',
    '/concepts/dataloaders': 'DataLoaders and the N+1 problem',
    '/concepts/rest-apis': 'REST endpoints and validation',
    '/concepts/commands': 'Commands and handlers',
    '/concepts/documents': 'Storing data in MongoDB',
    '/concepts/messaging': 'Messaging with RabbitMQ',
    '/concepts/fan-out': 'One event, several consumers',
    '/concepts/scheduled-work': 'Work on a timer',
    '/concepts/consistency': 'Eventual consistency',
    '/concepts/real-time': 'Live updates',
    '/concepts/authentication': 'Login and tokens',
    '/concepts/observability': 'Observability',
    '/concepts/testing': 'Testing without the outside world',

    '/services/api/': 'Product API',
    '/services/api/graphql': 'The GraphQL side',
    '/services/api/products-and-tags': 'Products and tags',
    '/services/api/login': 'Login',
    '/services/api/live-updates': 'The products hub',
    '/services/promotion-api': 'Promotion API',
    '/services/promotion-worker': 'Promotion worker',
    '/services/product-worker': 'Product worker',
    '/services/tagging-worker': 'Tagging worker',
    '/services/db-migration': 'Database migration',
    '/services/web/': 'Web app',
    '/services/web/storefront': 'The storefront',
    '/services/web/admin': 'The Admin area',
    '/services/messaging-library': 'The messaging code',
    '/services/apphost': 'AppHost and service defaults',

    '/operations/failures': 'What happens when a part fails',
    '/operations/lost-messages': 'Lost messages',
    '/operations/reset': 'Reset the data',
    '/operations/troubleshooting': 'Troubleshooting',

    '/beyond/durable-messaging': 'Messages that survive',
    '/beyond/outbox': 'The outbox',
    '/beyond/duplicates-and-conflicts': 'Duplicates and conflicts',
    '/beyond/scaling': 'More than one instance',
    '/beyond/shared-database': 'One database, several services',
    '/beyond/deploying': 'Deploying it',
    '/beyond/monitoring': 'What to watch in production',
    '/beyond/security': 'Security in a real system',

    '/reference/graphql-schema': 'GraphQL schema',
    '/reference/rest-endpoints': 'REST endpoints',
    '/reference/messages': 'Messages',
    '/reference/data-model': 'Data model',
    '/reference/configuration': 'Configuration',
    '/reference/ports': 'Ports and URLs',
    '/reference/project-map': 'Project map',
    '/reference/tech-stack': 'Tech stack',
    '/reference/glossary': 'Glossary',

    '/contributing/checks': 'Run the checks',
    '/contributing/add-an-endpoint': 'Add an endpoint',
    '/contributing/add-a-message': 'Add a message and a consumer',
    '/contributing/docs': 'Edit this site',
    '/contributing/translations': 'Translate this site',
  },

  // VitePress's defaults are already in English; only the text this site changes is here.
  theme: {
    outline: { level: [2, 3], label: 'On this page' },
    footer: { message: 'Product Details is a learning project. It is not meant for production.' },
  },

  editLinkText: 'Suggest a change to this page',

  diagrams: {
    dialogLabel: 'Enlarged diagram',
    enlargeHint: 'Click to see it full size',
  },
} satisfies Locale
