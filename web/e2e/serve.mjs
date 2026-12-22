// Serves the production build (dist/) the way nginx does in the container: the same security
// headers, read from nginx.conf so there is one source of truth, an SPA fallback, and /api
// proxied to a running API. Used only by the Playwright tests.
import { createReadStream, readFileSync, statSync } from 'node:fs'
import { createServer, request as httpRequest } from 'node:http'
import { extname, join, normalize } from 'node:path'
import { fileURLToPath } from 'node:url'

const root = fileURLToPath(new URL('../dist/', import.meta.url))
const nginx = readFileSync(fileURLToPath(new URL('../nginx.conf', import.meta.url)), 'utf8')
const headers = Object.fromEntries([...nginx.matchAll(/add_header\s+([\w-]+)\s+"([^"]+)"\s+always;/g)].map((m) => [m[1], m[2]]))
if (!headers['Content-Security-Policy']) throw new Error('nginx.conf has no Content-Security-Policy header')

const api = new URL(process.env.CHAINTRACE_API ?? 'http://127.0.0.1:5099')
const port = Number(process.env.PORT ?? 4173)
const types = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.css': 'text/css', '.svg': 'image/svg+xml', '.json': 'application/json', '.ico': 'image/x-icon' }

createServer((req, res) => {
  if (req.url?.startsWith('/api/')) {
    const upstream = httpRequest(
      { hostname: api.hostname, port: api.port, path: req.url, method: req.method, headers: { ...req.headers, host: api.host } },
      (answer) => {
        res.writeHead(answer.statusCode ?? 502, answer.headers)
        answer.pipe(res)
      },
    )
    upstream.on('error', () => {
      res.writeHead(502).end()
    })
    req.pipe(upstream)
    return
  }

  const path = normalize(decodeURIComponent(new URL(req.url ?? '/', 'http://x').pathname)).replace(/^([/\\])+/, '')
  let file = join(root, path)
  if (!file.startsWith(root) || !isFile(file)) file = join(root, 'index.html')
  res.writeHead(200, { ...headers, 'Content-Type': types[extname(file)] ?? 'application/octet-stream' })
  createReadStream(file).pipe(res)
}).listen(port, '127.0.0.1', () => console.log(`serving dist on http://127.0.0.1:${port}, API at ${api.origin}`))

function isFile(path) {
  try {
    return statSync(path).isFile()
  } catch {
    return false
  }
}
