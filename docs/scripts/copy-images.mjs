// Copies docs/images into docs/public/images, so pages can show the same diagrams and screenshots as the README with
// paths that start with /images/. Runs before `npm run dev`, `npm run build` and `npm run book`. The copy is
// ignored by git; docs/images stays the only place to change them.
import { cpSync, rmSync } from 'node:fs'
import { dirname, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const docs = resolve(dirname(fileURLToPath(import.meta.url)), '..')
const source = resolve(docs, 'images')
const target = resolve(docs, 'public', 'images')

rmSync(target, { recursive: true, force: true })
cpSync(source, target, { recursive: true })
console.log(`Copied ${source} to ${target}`)
