import { getAccessToken, login, logout, refresh, resetAuthForTests, authStore } from './authService'
import { json } from '../test/render'

const USER = { id: '0195f0a0-0000-7000-8000-000000000001', email: 'a@b.test', displayName: 'Dana', role: 'Investigator' }
const token = (value: string) => ({ accessToken: value, expiresAt: new Date(Date.now() + 600_000).toISOString(), user: USER })

describe('authService', () => {
  beforeEach(() => resetAuthForTests())
  afterEach(() => vi.restoreAllMocks())

  it('keeps the access token in memory only', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(json(token('access-1')))
    const setItem = vi.spyOn(Storage.prototype, 'setItem')

    expect(await login('a@b.test', 'correct horse battery')).toEqual({ ok: true })
    expect(getAccessToken()).toBe('access-1')
    expect(authStore.getSnapshot()).toEqual({ status: 'signedIn', user: USER })
    expect(setItem).not.toHaveBeenCalled()
  })

  it.each([
    [401, 'invalid'],
    [429, 'rateLimited'],
    [500, 'error'],
  ] as const)('maps a %i login answer to %s', async (status, reason) => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(json({ title: 'x' }, status))
    expect(await login('a@b.test', 'correct horse battery')).toEqual({ ok: false, reason })
    expect(getAccessToken()).toBeNull()
  })

  it('refreshes once for many concurrent callers and sends the anti-CSRF header', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation(async () => json(token('access-2')))
    const results = await Promise.all([refresh(), refresh(), refresh()])

    expect(results).toEqual([true, true, true])
    expect(fetchMock).toHaveBeenCalledTimes(1)
    const [url, init] = fetchMock.mock.calls[0]!
    expect(String(url)).toMatch(/\/api\/v1\/auth\/refresh$/)
    expect(init?.headers).toMatchObject({ 'X-Requested-With': 'ChainTrace' })
    expect(init?.credentials).toBe('same-origin')
  })

  it('a rejected refresh ends the session', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(json(token('access-3'))).mockResolvedValueOnce(json({}, 401))
    await login('a@b.test', 'correct horse battery')
    expect(await refresh()).toBe(false)
    expect(authStore.getSnapshot().status).toBe('signedOut')
    expect(getAccessToken()).toBeNull()
  })

  it('signing out clears the session even if the server is unreachable', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(json(token('access-4'))).mockRejectedValueOnce(new TypeError('offline'))
    await login('a@b.test', 'correct horse battery')
    await logout()
    expect(authStore.getSnapshot()).toEqual({ status: 'signedOut', user: null })
  })
})
