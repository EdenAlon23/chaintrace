import { login } from '../services/authService'
import { json } from './render'

type Handler = (request: Request, match: RegExpMatchArray) => Response | Promise<Response>

/**
 * A tiny in-test API: routes by method and path, records every request, and answers 404 for
 * anything unrouted so a forgotten route fails loudly instead of hanging.
 * All bodies served through it are SYNTHETIC test fixtures, not chain data.
 */
export function fakeApi() {
  const routes: { method: string; path: RegExp; handler: Handler }[] = []
  const requests: Request[] = []
  const spy = vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
    const request = input instanceof Request ? input : new Request(new URL(String(input), globalThis.location.origin), init)
    requests.push(request.clone())
    const { pathname } = new URL(request.url)
    for (const route of routes) {
      const match = route.method === request.method ? pathname.match(route.path) : null
      if (match) return route.handler(request, match)
    }
    return json({ title: `Unrouted ${request.method} ${pathname}` }, 404)
  })
  const api = {
    spy,
    requests,
    on(method: string, path: RegExp, handler: Handler | unknown) {
      routes.unshift({ method, path, handler: typeof handler === 'function' ? (handler as Handler) : () => json(handler) })
      return api
    },
    async signIn() {
      api.on('POST', /\/auth\/login$/, {
        accessToken: 't',
        expiresAt: new Date(Date.now() + 600_000).toISOString(),
        user: { id: 'u', email: 'e@x.test', displayName: 'Dana', role: 'Investigator' },
      })
      await login('e@x.test', 'correct horse battery')
      return api
    },
    sent(method: string, path: RegExp): Request[] {
      return requests.filter((r) => r.method === method && path.test(new URL(r.url).pathname))
    },
  }
  return api
}
