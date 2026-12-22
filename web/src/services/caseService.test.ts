import { resetAuthForTests } from './authService'
import { downloadEvidence, updateCase } from './caseService'
import { fakeApi } from '../test/fakeApi'
import { json } from '../test/render'

const CASE = { id: 'c1', number: 'CT-2026-0001', title: 'T', description: '', status: 'Open', version: '8', evidence: [] }

describe('caseService', () => {
  beforeEach(() => resetAuthForTests())
  afterEach(() => vi.restoreAllMocks())

  it('sends the version as a strong If-Match ETag', async () => {
    const api = fakeApi().on('PATCH', /\/cases\/c1$/, CASE)
    const result = await updateCase('c1', '7', { title: 'New' })
    expect(result.ok).toBe(true)
    const [request] = api.sent('PATCH', /\/cases\/c1$/)
    expect(request!.headers.get('If-Match')).toBe('"7"')
    expect(await request!.json()).toEqual({ title: 'New', description: null, status: null })
  })

  it('reports a lost update as stale, not as a generic error', async () => {
    fakeApi().on('PATCH', /\/cases\/c1$/, () => json({ title: 'The case was changed by someone else.' }, 412))
    const result = await updateCase('c1', '7', { title: 'New' })
    expect(result).toEqual({ ok: false, reason: 'stale', problem: 'The case was changed by someone else.' })
  })

  it('verifies downloaded evidence against its SHA-256', async () => {
    const body = '{"a":1}'
    const sha = 'd4a6c8ad1c8a43b1d0a1b6c0ac3e5c8e4e44f6d79e1c1a1a0e56f55c6d84d1c1' // deliberately wrong
    const real = [...new Uint8Array(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(body)))].map((b) => b.toString(16).padStart(2, '0')).join('')
    fakeApi().on('GET', /\/evidence\/e1\/content$/, () => new Response(body, { headers: { 'Content-Type': 'application/json' } }))

    const good = await downloadEvidence('c1', { id: 'e1', contentSha256: real })
    expect(good.ok && good.value.verified).toBe(true)
    const bad = await downloadEvidence('c1', { id: 'e1', contentSha256: sha })
    expect(bad.ok && bad.value.verified).toBe(false)
  })
})
