import { fireEvent, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { resetAuthForTests } from '../services/authService'
import { fakeApi } from '../test/fakeApi'
import { expectNoAxeViolations, json, renderApp } from '../test/render'
import { sha256Hex } from '../utils/sha256'

/** SYNTHETIC fixtures shaped like the API's DTOs. */
const CASE_ID = '0198c2a0-0000-7000-8000-0000000000c1'
const caseDto = {
  id: CASE_ID,
  number: 'CT-2026-0001',
  title: 'Ransom payment',
  description: '',
  status: 'Open',
  createdBy: 'u',
  createdAt: '2026-01-01T00:00:00Z',
  updatedAt: '2026-01-01T00:00:00Z',
  version: '7',
  evidence: [],
}
const report = (extra: object = {}) => ({
  id: 'r1',
  caseId: CASE_ID,
  generatedBy: 'u',
  generatedAt: '2026-01-02T09:00:00Z',
  language: 'en',
  templateVersion: 'report-pdf/1',
  dataSha256: 'a'.repeat(64),
  pdfSha256: 'b'.repeat(64),
  ...extra,
})
const verification = (extra: object = {}) => ({
  reportId: 'r1',
  valid: true,
  dataHashMatches: true,
  pdfHashMatches: true,
  pdfReproducible: true,
  recordsUnchanged: true,
  recomputedDataSha256: 'a'.repeat(64),
  changedRecords: [],
  ...extra,
})

describe('Reports', () => {
  beforeEach(() => resetAuthForTests())
  afterEach(() => vi.restoreAllMocks())

  it('issues a report in the chosen language and shows a failed verify check by check', async () => {
    const api = await fakeApi().signIn()
    api
      .on('GET', /\/cases\/[^/]+$/, caseDto)
      .on('GET', /\/notes$/, { items: [], nextCursor: null })
      .on('GET', /\/reports$/, [])
      .on('POST', /\/reports$/, () => json(report({ language: 'he' }), 201))
      .on('POST', /\/reports\/r1\/verify$/, verification({ valid: false, recordsUnchanged: false, changedRecords: ['e1'] }))
    const { container } = renderApp(`/cases/${CASE_ID}`)

    const section = await screen.findByRole('region', { name: 'Reports' })
    expect(await within(section).findByText('No reports issued yet.')).toBeInTheDocument()
    await userEvent.selectOptions(within(section).getByLabelText('Report language'), 'he')
    await userEvent.click(within(section).getByRole('button', { name: 'Generate report' }))
    expect(await api.sent('POST', /\/reports$/)[0]!.json()).toEqual({ language: 'he' })
    expect(await within(section).findByText('b'.repeat(64))).toBeInTheDocument()

    await userEvent.click(within(section).getByRole('button', { name: 'Verify' }))
    expect(await within(section).findByText(/Not valid/)).toBeInTheDocument()
    expect(within(section).getByText(/Cited case records unchanged/)).toHaveTextContent('Fail')
    expect(within(section).getByText(/Stored PDF matches its hash/)).toHaveTextContent('Pass')
    expect(within(section).getByText('e1')).toBeInTheDocument()
    await expectNoAxeViolations(container)
  })

  it('hashes a chosen PDF locally and sends only the hash', async () => {
    const bytes = new TextEncoder().encode('%PDF-1.7 synthetic')
    const hash = await sha256Hex(bytes)
    const api = await fakeApi().signIn()
    api.on('GET', new RegExp(`/reports/by-pdf-hash/${hash}$`), report({ pdfSha256: hash })).on('POST', /\/verify$/, verification())
    const { container } = renderApp('/verify')

    const input = await screen.findByLabelText('Report PDF')
    fireEvent.change(input, { target: { files: [new File([bytes], 'report.pdf', { type: 'application/pdf' })] } })

    expect(await screen.findByText(/This exact file was issued by ChainTrace/)).toBeInTheDocument()
    expect(screen.getByText(hash)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Open the case' })).toHaveAttribute('href', `/cases/${CASE_ID}`)
    expect(api.sent('GET', /by-pdf-hash/)).toHaveLength(1)
    await userEvent.click(screen.getByRole('button', { name: 'Verify' }))
    expect(await screen.findByText(/^Valid:/)).toBeInTheDocument()
    await expectNoAxeViolations(container)
  })

  it('says plainly when a PDF was not issued by us', async () => {
    const api = await fakeApi().signIn()
    api.on('GET', /by-pdf-hash/, () => json({ title: 'Not Found' }, 404))
    renderApp('/verify', 'he')
    fireEvent.change(await screen.findByLabelText('קובץ ה-PDF של הדוח'), { target: { files: [new File(['x'], 'x.pdf')] } })
    expect(await screen.findByText(/לא הופק דוח עם ה-hash הזה/)).toBeInTheDocument()
  })
})
