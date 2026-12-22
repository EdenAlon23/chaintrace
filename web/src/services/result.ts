import type { ProblemDetails } from '../models'

/**
 * Every service call returns a value, never throws: pages render each case explicitly.
 * `problem` carries the API's own message (ProblemDetails title), which the server writes for
 * people to read; it is shown as text, so React escapes it.
 */
export type Result<T> =
  | { ok: true; value: T }
  | { ok: false; reason: 'notFound' | 'invalid' | 'conflict' | 'stale' | 'network' | 'error'; problem?: string }

export function fail(status: number, body?: unknown): Result<never> {
  const problem = (body as ProblemDetails | undefined)?.title
  const reason =
    status === 404 ? 'notFound' : status === 400 || status === 422 ? 'invalid' : status === 409 ? 'conflict' : status === 412 || status === 428 ? 'stale' : 'error'
  return problem ? { ok: false, reason, problem } : { ok: false, reason }
}

/** Runs a typed API call and folds network failures into the result. */
export async function attempt<T>(call: () => Promise<Result<T>>): Promise<Result<T>> {
  try {
    return await call()
  } catch {
    return { ok: false, reason: 'network' }
  }
}
