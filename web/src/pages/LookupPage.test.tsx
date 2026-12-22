import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { login, resetAuthForTests, restoreSession } from '../services/authService'
import { fakeApi } from '../test/fakeApi'
import { expectNoAxeViolations, json, renderApp } from '../test/render'

/** SYNTHETIC sample shaped like the API's LookupDto; not real chain data. */
const ADDRESS = '0x00000000000000000000000000000000000000aa'
const FOUND = {
  type: 'address',
  transaction: null,
  address: {
    address: ADDRESS,
    isContract: false,
    firstSeenAt: '2026-01-01T00:00:00Z',
    lastSeenAt: '2026-01-02T00:00:00Z',
    totals: [
      { tokenContract: null, symbol: null, decimals: null, transfersIn: 1, transfersOut: 2, receivedRaw: '1500000000000000000', sentRaw: '0' },
    ],
  },
}

async function signIn(fetchMock: ReturnType<typeof vi.spyOn>) {
  fetchMock.mockResolvedValueOnce(
    json({ accessToken: 't', expiresAt: new Date(Date.now() + 600_000).toISOString(), user: { id: 'u', email: 'e@x.test', displayName: 'Dana', role: 'Investigator' } }),
  )
  await login('e@x.test', 'correct horse battery')
}

describe('LookupPage', () => {
  beforeEach(() => resetAuthForTests())
  afterEach(() => vi.restoreAllMocks())

  it('sends signed-out visitors to sign in, keeping where they were going', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(json({}, 401))
    await restoreSession() // no valid refresh cookie
    renderApp(`/lookup?q=${ADDRESS}`)
    expect(await screen.findByRole('heading', { level: 1, name: 'Sign in' })).toBeInTheDocument()
  })

  it('validates before searching and shows the address summary', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch')
    await signIn(fetchMock)
    fetchMock.mockResolvedValue(json(FOUND))
    renderApp('/lookup')

    await userEvent.type(screen.getByLabelText('Address or transaction hash'), 'vitalik.eth')
    await userEvent.click(screen.getByRole('button', { name: 'Search' }))
    expect(screen.getByLabelText('Address or transaction hash')).toHaveAccessibleDescription(/Enter an Ethereum address/)
    expect(fetchMock).toHaveBeenCalledTimes(1) // only the sign-in

    await userEvent.clear(screen.getByLabelText('Address or transaction hash'))
    await userEvent.type(screen.getByLabelText('Address or transaction hash'), ADDRESS.toUpperCase().replace('0X', '0x'))
    await userEvent.click(screen.getByRole('button', { name: 'Search' }))

    expect(await screen.findByRole('heading', { name: 'Address' })).toBeInTheDocument()
    expect(screen.getByText(ADDRESS)).toHaveAttribute('dir', 'ltr')
    expect(screen.getByRole('cell', { name: '1.5' })).toBeInTheDocument()
    const request = fetchMock.mock.calls[1]![0] as Request
    expect(request.url).toContain(`/api/v1/lookup/${ADDRESS}`)
    expect(request.headers.get('Authorization')).toBe('Bearer t')
  })

  it('says plainly when nothing is collected yet', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch')
    await signIn(fetchMock)
    fetchMock.mockResolvedValue(json({ status: 404 }, 404))
    renderApp(`/lookup?q=${ADDRESS}`)
    expect(await screen.findByText(/Nothing has been collected/)).toHaveAttribute('role', 'status')
  })

  it.each(['en', 'he'] as const)('has no axe violations with a result shown (%s)', async (language) => {
    const fetchMock = vi.spyOn(globalThis, 'fetch')
    await signIn(fetchMock)
    fetchMock.mockResolvedValue(json(FOUND))
    const { container } = renderApp(`/lookup?q=${ADDRESS}`, language)
    await screen.findAllByRole('table')
    await expectNoAxeViolations(container)
  })

  it('starts a trace from a result and opens its progress page', async () => {
    const api = await fakeApi().signIn()
    api
      .on('GET', /\/lookup\//, () => json({ status: 404 }, 404))
      .on('POST', /\/traces$/, () => json({ id: 'tr-9', status: 'Pending' }, 202))
      .on('GET', /\/traces\/tr-9$/, { id: 'tr-9', seed: ADDRESS, status: 'Running', addressesExpanded: 0, isPartial: false, error: null })
    renderApp(`/lookup?q=${ADDRESS}`)

    await userEvent.click(await screen.findByRole('button', { name: '1 hop' }))
    await userEvent.click(screen.getByRole('button', { name: 'Start trace' }))
    expect(await screen.findByRole('heading', { level: 1, name: 'Trace' })).toBeInTheDocument()
    expect(await api.sent('POST', /\/traces$/)[0]!.json()).toEqual({ seed: ADDRESS, maxDepth: 1, fanoutCap: 25 })
  })
})
