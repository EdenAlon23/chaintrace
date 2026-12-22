import { resetAuthForTests } from './authService'
import { downloadReportPdf } from './reportService'
import { fakeApi } from '../test/fakeApi'
import { sha256Hex } from '../utils/sha256'

describe('reportService', () => {
  beforeEach(() => resetAuthForTests())
  afterEach(() => vi.restoreAllMocks())

  it('checks a downloaded PDF against its recorded hash', async () => {
    const body = '%PDF-1.7 synthetic'
    const real = await sha256Hex(new TextEncoder().encode(body))
    fakeApi().on('GET', /\/reports\/r1\/pdf$/, () => new Response(body, { headers: { 'Content-Type': 'application/pdf' } }))

    const good = await downloadReportPdf({ id: 'r1', pdfSha256: real })
    expect(good.ok && good.value.verified).toBe(true)
    const bad = await downloadReportPdf({ id: 'r1', pdfSha256: '0'.repeat(64) })
    expect(bad.ok && bad.value.verified).toBe(false)
  })
})
