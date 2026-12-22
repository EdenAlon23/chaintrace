import { TraceStatus } from '../models'
import { resetAuthForTests } from './authService'
import { pollTrace } from './traceService'
import { fakeApi } from '../test/fakeApi'

const job = (status: string) => ({ id: 'tr-1', status, addressesExpanded: 0, isPartial: false })

describe('pollTrace', () => {
  beforeEach(() => {
    resetAuthForTests()
    vi.useFakeTimers()
  })
  afterEach(() => {
    vi.useRealTimers()
    vi.restoreAllMocks()
  })

  it('polls with growing delays until the trace finishes, then stops', async () => {
    const statuses = [TraceStatus.Pending, TraceStatus.Running, TraceStatus.Running, TraceStatus.Completed]
    const api = fakeApi().on('GET', /\/traces\/tr-1$/, () => Response.json(job(statuses.shift() ?? TraceStatus.Completed)))
    const seen: string[] = []
    pollTrace('tr-1', (result) => {
      if (result.ok) seen.push(result.value.status)
    })

    await vi.advanceTimersByTimeAsync(0)
    await vi.advanceTimersByTimeAsync(1_000)
    await vi.advanceTimersByTimeAsync(1_500)
    await vi.advanceTimersByTimeAsync(2_250)
    await vi.advanceTimersByTimeAsync(60_000)
    expect(seen).toEqual([TraceStatus.Pending, TraceStatus.Running, TraceStatus.Running, TraceStatus.Completed])
    expect(api.sent('GET', /\/traces\/tr-1$/)).toHaveLength(4)
  })

  it('stops when the page goes away', async () => {
    const api = fakeApi().on('GET', /\/traces\/tr-1$/, () => Response.json(job(TraceStatus.Running)))
    const stop = pollTrace('tr-1', () => {})
    await vi.advanceTimersByTimeAsync(0)
    stop()
    await vi.advanceTimersByTimeAsync(60_000)
    expect(api.sent('GET', /\/traces\/tr-1$/)).toHaveLength(1)
  })

  it('gives up on a missing trace instead of polling forever', async () => {
    const api = fakeApi()
    const results: string[] = []
    pollTrace('nope', (result) => results.push(result.ok ? 'ok' : result.reason))
    await vi.advanceTimersByTimeAsync(60_000)
    expect(results).toEqual(['notFound'])
    expect(api.requests).toHaveLength(1)
  })
})
