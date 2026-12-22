import { authorizedFetch } from './apiClient'
import { login, resetAuthForTests } from './authService'
import { json } from '../test/render'

const USER = { id: 'u', email: 'a@b.test', displayName: 'Dana', role: 'Investigator' }
const token = (value: string) => ({ accessToken: value, expiresAt: new Date(Date.now() + 600_000).toISOString(), user: USER })

describe('authorizedFetch', () => {
  beforeEach(() => resetAuthForTests())
  afterEach(() => vi.restoreAllMocks())

  it('refreshes after a 401 and retries once with the new token', async () => {
    const seen: (string | null)[] = []
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const request = input instanceof Request ? input : new Request(String(input))
      if (request.url.endsWith('/auth/login')) return json(token('old'))
      if (request.url.endsWith('/auth/refresh')) return json(token('new'))
      seen.push(request.headers.get('Authorization'))
      return request.headers.get('Authorization') === 'Bearer new' ? json({ ok: true }) : json({}, 401)
    })
    await login('a@b.test', 'correct horse battery')

    const response = await authorizedFetch(new Request('http://localhost/api/v1/auth/me'))
    expect(response.status).toBe(200)
    expect(seen).toEqual(['Bearer old', 'Bearer new'])
  })

  it('returns the 401 when the refresh fails too', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async () => json({}, 401))
    const response = await authorizedFetch(new Request('http://localhost/api/v1/cases'))
    expect(response.status).toBe(401)
  })
})
