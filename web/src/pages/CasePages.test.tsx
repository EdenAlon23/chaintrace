import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { resetAuthForTests } from '../services/authService'
import { fakeApi } from '../test/fakeApi'
import { expectNoAxeViolations, json, renderApp } from '../test/render'

/** SYNTHETIC case fixtures shaped like the API's DTOs. */
const ID = '0198c2a0-0000-7000-8000-0000000000c1'
const caseDto = (extra: object = {}) => ({
  id: ID,
  number: 'CT-2026-0001',
  title: 'Ransom payment',
  description: 'Victim paid on 1 Jan.',
  status: 'Open',
  createdBy: 'u',
  createdAt: '2026-01-01T00:00:00Z',
  updatedAt: '2026-01-01T00:00:00Z',
  version: '7',
  evidence: [],
  ...extra,
})
const note = (id: string, body: string, correctsNoteId: string | null = null) => ({
  id,
  caseId: ID,
  authorId: 'u',
  body,
  correctsNoteId,
  createdAt: '2026-01-01T10:00:00Z',
})

describe('Cases pages', () => {
  beforeEach(() => resetAuthForTests())
  afterEach(() => vi.restoreAllMocks())

  it('lists cases and opens a new one after validating it', async () => {
    const api = await fakeApi().signIn()
    api
      .on('GET', /\/cases$/, { items: [caseDto()], nextCursor: null })
      .on('POST', /\/cases$/, () => json(caseDto({ title: 'New lead' }), 201))
      .on('GET', /\/cases\/[^/]+$/, caseDto({ title: 'New lead' }))
      .on('GET', /\/notes$/, { items: [], nextCursor: null })
      .on('GET', /\/reports$/, [])
    const { container } = renderApp('/cases')

    expect(await screen.findByRole('link', { name: 'CT-2026-0001' })).toHaveAttribute('href', `/cases/${ID}`)
    await expectNoAxeViolations(container)

    await userEvent.click(screen.getByRole('button', { name: 'Open case' }))
    expect(screen.getByLabelText('Title')).toHaveAccessibleDescription('Enter a title of 1 to 200 characters.')
    expect(api.sent('POST', /\/cases$/)).toHaveLength(0)

    await userEvent.type(screen.getByLabelText('Title'), '  New lead  ')
    await userEvent.click(screen.getByRole('button', { name: 'Open case' }))
    expect(await screen.findByRole('heading', { level: 1, name: /New lead/ })).toBeInTheDocument()
    expect(await api.sent('POST', /\/cases$/)[0]!.json()).toEqual({ title: 'New lead', description: '' })
  })

  it('refuses to overwrite a newer version and shows what is current', async () => {
    const api = await fakeApi().signIn()
    let reads = 0
    api
      .on('GET', /\/cases\/[^/]+$/, () => json(reads++ === 0 ? caseDto() : caseDto({ title: 'Renamed by Avi', version: '9' })))
      .on('GET', /\/notes$/, { items: [], nextCursor: null })
      .on('GET', /\/reports$/, [])
      .on('PATCH', /\/cases\/[^/]+$/, () => json({ title: 'The case was changed by someone else.' }, 412))
    renderApp(`/cases/${ID}`)

    await userEvent.click(await screen.findByRole('button', { name: 'Edit details' }))
    const title = screen.getByLabelText('Title')
    await userEvent.clear(title)
    await userEvent.type(title, 'My rename')
    await userEvent.click(screen.getByRole('button', { name: 'Save' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(/Someone else changed this case/)
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Renamed by Avi')
    expect(api.sent('PATCH', /\/cases\//)[0]!.headers.get('If-Match')).toBe('"7"')
  })

  it('adds notes and corrections without editing the original', async () => {
    const api = await fakeApi().signIn()
    api
      .on('GET', /\/cases\/[^/]+$/, caseDto())
      .on('GET', /\/notes$/, { items: [note('n1', 'Funds went to 0xabc.')], nextCursor: null })
      .on('POST', /\/notes$/, async (request: Request) => {
        const body = (await request.json()) as { body: string; correctsNoteId: string | null }
        return json(note('n2', body.body, body.correctsNoteId))
      })
    const { container } = renderApp(`/cases/${ID}`)

    const notes = await screen.findByRole('region', { name: 'Notes' })
    await userEvent.click(await within(notes).findByRole('button', { name: 'Write a correction' }))
    await userEvent.type(screen.getByLabelText('Correction to the note above'), 'It was 0xabd, not 0xabc.')
    await userEvent.click(screen.getByRole('button', { name: 'Add note' }))

    expect(await screen.findByText('It was 0xabd, not 0xabc.')).toBeInTheDocument()
    expect(screen.getByText('Funds went to 0xabc.')).toBeInTheDocument() // the original stays
    expect(screen.getByRole('link', { name: 'Correction of an earlier note' })).toHaveAttribute('href', '#note-n1')
    expect(screen.getByText(/Corrected by a later note/)).toBeInTheDocument()
    expect(await api.sent('POST', /\/notes$/)[0]!.json()).toEqual({ body: 'It was 0xabd, not 0xabc.', correctsNoteId: 'n1' })
    await expectNoAxeViolations(container)
  })

  it('hides note writing on a closed case', async () => {
    const api = await fakeApi().signIn()
    api.on('GET', /\/cases\/[^/]+$/, caseDto({ status: 'Closed' })).on('GET', /\/notes$/, { items: [], nextCursor: null })
      .on('GET', /\/reports$/, [])
    renderApp(`/cases/${ID}`, 'he')
    expect(await screen.findByText(/התיק סגור/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'הוספת הערה' })).toBeNull()
  })
})
