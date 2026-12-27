# Changelog of the Product Details book

Every version of the PDF books, newest first. The Book workflow uses the section of a version as the notes of its
GitHub release, so each section starts with `## ` and the version, exactly as in `edition.json`.

## 1.1.0

Published 27 December 2026.

Sales now start and end even when RabbitMQ or MongoDB goes away for a while. The book describes how, in both
languages.

- "Promotion worker" explains why the worker sends a message first and marks the promotion afterwards, and how it goes
  on after a failed pass. Two smaller diagrams replace one that was hard to read.
- "The outbox", "Messages that survive" and "Duplicates and conflicts" start from what the project does today. The
  promotions collection already works like an outbox, and the publisher waits for RabbitMQ's receipt.
- "Lost messages", "What happens when a part fails" and "Troubleshooting" name the losses that remain and how to
  repair them.
- "Promotion API" and "Products and tags" describe two new rules. A sale must be cheaper than the regular price, and a
  product needs an image.
- "Database migration" and "AppHost and service defaults" show that every service waits until the database is ready.
- The exercise "Add an endpoint" is rewritten. You cancel a planned promotion without getting in the worker's way.
- "The big picture" has a new, larger diagram, and its seven steps are now in the text.

## 1.0.0

Published 27 December 2026.

- The first edition, in English and Brazilian Portuguese, made from the pages of the documentation website.
