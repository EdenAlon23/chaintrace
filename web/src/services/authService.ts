import type { TokenResponse, UserDto } from '../models'

/**
 * Session handling, kept out of React so it can be tested and shared by the API client.
 *
 * - The access token lives only in this module's memory. localStorage would hand it to any
 *   script that runs on the page (XSS); memory is gone on reload, which is what the refresh
 *   cookie is for.
 * - The refresh token is an HttpOnly cookie scoped to /api/v1/auth: this code never sees it.
 * - Refresh calls send X-Requested-With, which a cross-site form cannot set (CSRF defence the
 *   API checks).
 * - Refreshes are single-flight: ten requests hitting 401 at once trigger one refresh, not ten,
 *   which matters because every refresh rotates the cookie and a replayed one revokes the session.
 */
export type AuthStatus = 'unknown' | 'signedIn' | 'signedOut'

export interface AuthSnapshot {
  status: AuthStatus
  user: UserDto | null
}

export type LoginResult = { ok: true } | { ok: false; reason: 'invalid' | 'rateLimited' | 'network' | 'error' }

const AUTH_BASE = '/api/v1/auth'
const CSRF_HEADER = { 'X-Requested-With': 'ChainTrace' } as const
/** Refresh this long before expiry, so a request never races an expiring token. */
const REFRESH_MARGIN_MS = 60_000

let accessToken: string | null = null
let snapshot: AuthSnapshot = { status: 'unknown', user: null }
let refreshTimer: ReturnType<typeof setTimeout> | null = null
let refreshInFlight: Promise<boolean> | null = null
const listeners = new Set<() => void>()

function publish(next: AuthSnapshot): void {
  snapshot = next
  for (const listener of listeners) listener()
}

function startSession(token: TokenResponse): void {
  accessToken = token.accessToken
  publish({ status: 'signedIn', user: token.user })
  scheduleRefresh(Date.parse(token.expiresAt))
}

function endSession(): void {
  accessToken = null
  if (refreshTimer) clearTimeout(refreshTimer)
  refreshTimer = null
  publish({ status: 'signedOut', user: null })
}

function scheduleRefresh(expiresAtMs: number): void {
  if (refreshTimer) clearTimeout(refreshTimer)
  const delay = Math.max(expiresAtMs - Date.now() - REFRESH_MARGIN_MS, 5_000)
  refreshTimer = setTimeout(() => void refresh(), delay)
}

function url(path: string): string {
  return `${globalThis.location?.origin ?? ''}${AUTH_BASE}${path}`
}

export const authStore = {
  subscribe(listener: () => void): () => void {
    listeners.add(listener)
    return () => listeners.delete(listener)
  },
  getSnapshot(): AuthSnapshot {
    return snapshot
  },
}

export function getAccessToken(): string | null {
  return accessToken
}

export async function login(email: string, password: string): Promise<LoginResult> {
  let response: Response
  try {
    response = await fetch(url('/login'), {
      method: 'POST',
      credentials: 'same-origin',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ email, password }),
    })
  } catch {
    return { ok: false, reason: 'network' }
  }

  if (response.ok) {
    startSession((await response.json()) as TokenResponse)
    return { ok: true }
  }
  if (response.status === 401 || response.status === 400) return { ok: false, reason: 'invalid' }
  if (response.status === 429) return { ok: false, reason: 'rateLimited' }
  return { ok: false, reason: 'error' }
}

/** True when a new access token was obtained. A 401 ends the session; a network error keeps it. */
export function refresh(): Promise<boolean> {
  refreshInFlight ??= (async () => {
    try {
      const response = await fetch(url('/refresh'), { method: 'POST', credentials: 'same-origin', headers: CSRF_HEADER })
      if (response.ok) {
        startSession((await response.json()) as TokenResponse)
        return true
      }
      endSession()
      return false
    } catch {
      if (snapshot.status === 'unknown') endSession()
      return false
    } finally {
      refreshInFlight = null
    }
  })()
  return refreshInFlight
}

/** On page load: the cookie may still hold a valid session. */
export async function restoreSession(): Promise<void> {
  await refresh()
}

export async function logout(): Promise<void> {
  const token = accessToken
  endSession()
  try {
    await fetch(url('/logout'), {
      method: 'POST',
      credentials: 'same-origin',
      headers: { ...CSRF_HEADER, ...(token ? { Authorization: `Bearer ${token}` } : {}) },
    })
  } catch {
    // Signed out locally either way; the refresh token expires on its own.
  }
}

/** Test hook: back to a fresh page load. */
export function resetAuthForTests(): void {
  if (refreshTimer) clearTimeout(refreshTimer)
  accessToken = null
  refreshTimer = null
  refreshInFlight = null
  snapshot = { status: 'unknown', user: null }
}
