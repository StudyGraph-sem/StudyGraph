import { get } from 'node:https'
import { existsSync } from 'node:fs'
import { mkdir, readFile, writeFile, mkdtemp, readdir, rm } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { createClient } from '@hey-api/openapi-ts'
import { format } from 'prettier'

const root = fileURLToPath(new URL('../', import.meta.url))
const snapshot = join(root, 'openapi/studygraph.json')
const destination = join(root, 'src/api/generated')
const check = process.argv.includes('--check')
if (process.argv.includes('--pull')) {
  const url = new URL(
    process.env.STUDYGRAPH_OPENAPI_URL ?? 'https://localhost:7138/openapi/v1.json',
  )
  const certificate = join(root, 'node_modules/.cache/studygraph/localhost.pem')
  const ca =
    url.hostname === 'localhost' && existsSync(certificate)
      ? await readFile(certificate)
      : undefined
  const document = await new Promise((resolve, reject) => {
    const request = get(url, { ca, timeout: 10000 }, (response) => {
      if (response.statusCode !== 200) {
        response.resume()
        reject(new Error(`OpenAPI HTTP ${response.statusCode}`))
        return
      }
      let body = ''
      response.setEncoding('utf8')
      response.on('data', (chunk) => {
        body += chunk
      })
      response.on('end', () => {
        try {
          resolve(JSON.parse(body))
        } catch (error) {
          reject(error)
        }
      })
    })
    request.on('timeout', () => request.destroy(new Error('OpenAPI request timed out')))
    request.on('error', reject)
  })
  if (!document.openapi || !document.paths) throw new Error('Invalid OpenAPI document')
  await mkdir(join(root, 'openapi'), { recursive: true })
  await writeFile(snapshot, JSON.stringify(document, null, 2) + '\n')
}
const temporary = await mkdtemp(join(tmpdir(), 'studygraph-api-'))
try {
  await createClient({
    input: snapshot,
    output: { path: temporary },
    plugins: [{ name: '@hey-api/typescript', comments: false }],
  })
  const files = (await readdir(temporary)).filter((file) => file.endsWith('.ts'))
  if (!files.includes('types.gen.ts')) throw new Error('The generator did not produce API types')
  await mkdir(destination, { recursive: true })
  for (const file of files) {
    const text = await format(await readFile(join(temporary, file), 'utf8'), {
      parser: 'typescript',
      semi: false,
      singleQuote: true,
    })
    const target = join(destination, file)
    if (check) {
      if (!existsSync(target) || (await readFile(target, 'utf8')) !== text)
        throw new Error('API types are outdated. Run npm run api:generate')
    } else await writeFile(target, text)
  }
  console.log(
    check
      ? 'API types match the OpenAPI snapshot.'
      : 'API types generated from the OpenAPI snapshot.',
  )
} finally {
  await rm(temporary, { recursive: true, force: true })
}
