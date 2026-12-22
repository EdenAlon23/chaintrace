import { TraceStatus, type TraceGraphDto, type TraceJobDto } from '../models'
import { api } from './apiClient'
import { attempt, fail, type Result } from './result'

export const isFinished = (job: Pick<TraceJobDto, 'status'>): boolean =>
  job.status === TraceStatus.Completed || job.status === TraceStatus.Failed

export function startTrace(seed: string, maxDepth: 1 | 2): Promise<Result<TraceJobDto>> {
  return attempt(async () => {
    const { data, error, response } = await api.POST('/api/v1/traces', { body: { seed, maxDepth, fanoutCap: 25 } })
    return data ? { ok: true, value: data } : fail(response.status, error)
  })
}

export function getTrace(id: string): Promise<Result<TraceJobDto>> {
  return attempt(async () => {
    const { data, error, response } = await api.GET('/api/v1/traces/{id}', { params: { path: { id } } })
    return data ? { ok: true, value: data } : fail(response.status, error)
  })
}

export function getTraceGraph(id: string): Promise<Result<TraceGraphDto>> {
  return attempt(async () => {
    const { data, error, response } = await api.GET('/api/v1/traces/{id}/graph', { params: { path: { id } } })
    return data ? { ok: true, value: data } : fail(response.status, error)
  })
}

/**
 * Polls until the trace finishes, backing off from 1 s to 5 s so a long trace does not hammer the
 * API. Returns a stop function; the callback receives every fresh job state.
 */
export function pollTrace(
  id: string,
  onUpdate: (result: Result<TraceJobDto>) => void,
  timers: { setTimeout: typeof setTimeout; clearTimeout: typeof clearTimeout } = globalThis,
): () => void {
  let stopped = false
  let handle: ReturnType<typeof setTimeout> | undefined
  let delay = 1_000

  const tick = async () => {
    const result = await getTrace(id)
    if (stopped) return
    onUpdate(result)
    const finished = result.ok ? isFinished(result.value) : result.reason !== 'network'
    if (!finished) {
      handle = timers.setTimeout(() => void tick(), delay)
      delay = Math.min(delay * 1.5, 5_000)
    }
  }

  void tick()
  return () => {
    stopped = true
    if (handle !== undefined) timers.clearTimeout(handle)
  }
}
