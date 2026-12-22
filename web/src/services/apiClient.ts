import createClient from 'openapi-fetch'
import type { paths } from '../models/api.generated'
import { getAccessToken, refresh } from './authService'

function withToken(request: Request): Request {
  const token = getAccessToken()
  if (token) request.headers.set('Authorization', `Bearer ${token}`)
  return request
}

/**
 * Adds the access token; on 401, refreshes once (shared with any concurrent caller) and retries
 * the request a single time. A second 401 is returned as is: the session really is over.
 */
export async function authorizedFetch(request: Request): Promise<Response> {
  const retry = request.clone()
  const first = await fetch(withToken(request))
  if (first.status !== 401) return first
  if (!(await refresh())) return first
  return fetch(withToken(retry))
}

/** Typed against the OpenAPI document: a wrong path, parameter or field is a compile error. */
export const api = createClient<paths>({
  baseUrl: globalThis.location?.origin ?? '',
  fetch: authorizedFetch,
  credentials: 'same-origin',
})
