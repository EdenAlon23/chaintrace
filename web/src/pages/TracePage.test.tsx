import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { TraceStatus, TransferKind } from '../models'
import { resetAuthForTests } from '../services/authService'
import { fakeApi } from '../test/fakeApi'
import { expectNoAxeViolations, renderApp } from '../test/render'
import type { TraceGraphCanvasProps } from '../components/TraceGraphCanvas'

// jsdom has no canvas; the real Cytoscape renderer is covered by the Playwright test.
vi.mock('../components/TraceGraphCanvas', () => ({
  default: ({ elements, label, onSelectNode }: TraceGraphCanvasProps) => (
    <>
      <div role="img" aria-label={label} />
      {elements.nodes.map((n) => (
        <button key={n.data.id} type="button" onClick={() => onSelectNode(n.data.id)}>
          node {n.data.id}
        </button>
      ))}
    </>
  ),
}))

/** SYNTHETIC trace fixture shaped like the API's DTOs; not real chain data. */
const SEED = '0x' + '1'.repeat(40)
const PEER = '0x' + '2'.repeat(40)
const TX = '0x' + 'f'.repeat(64)
const job = (status: string, extra: object = {}) => ({
  id: 'tr-1',
  seedType: 'Address',
  seed: SEED,
  maxDepth: 2,
  fanoutCap: 25,
  fromBlock: null,
  toBlock: null,
  status,
  attempts: 1,
  addressesExpanded: 3,
  isPartial: false,
  error: null,
  createdAt: '2026-01-01T00:00:00Z',
  ...extra,
})
const GRAPH = {
  traceId: 'tr-1',
  status: TraceStatus.Completed,
  isPartial: false,
  nodes: [
    { address: SEED, depth: 0, isContract: false },
    { address: PEER, depth: 1, isContract: null },
  ],
  edges: [
    {
      id: 42,
      from: SEED,
      to: PEER,
      kind: TransferKind.Erc20,
      position: 'log:7',
      txHash: TX,
      blockNumber: 19000000,
      blockTime: '2026-01-01T12:00:00Z',
      tokenContract: '0x' + 'd'.repeat(40),
      symbol: 'USDT',
      decimals: 6,
      amountRaw: '1250000000',
      evidence: ['0198c2a0-0000-7000-8000-000000000001'],
    },
  ],
}

describe('TracePage', () => {
  beforeEach(() => resetAuthForTests())
  afterEach(() => vi.restoreAllMocks())

  it('shows progress, then the graph and an accessible transfer table', async () => {
    const statuses = [TraceStatus.Running, TraceStatus.Completed]
    const api = await fakeApi().signIn()
    api
      .on('GET', /\/traces\/tr-1$/, () => Response.json(job(statuses.shift() ?? TraceStatus.Completed)))
      .on('GET', /\/traces\/tr-1\/graph$/, GRAPH)
      .on('GET', /\/cases$/, { items: [], nextCursor: null })
    const { container } = renderApp('/traces/tr-1')

    expect(await screen.findByText('Collecting from the chain')).toBeInTheDocument()
    expect(await screen.findByText('Completed', {}, { timeout: 3_000 })).toBeInTheDocument()
    expect(await screen.findByRole('img', { name: /2 addresses, 1 transfers/ })).toBeInTheDocument()

    const table = screen.getByRole('table', { name: 'Transfers found by this trace' })
    expect(within(table).getByText('1,250 USDT')).toBeInTheDocument()
    await userEvent.click(within(table).getByRole('button', { name: 'Details' }))
    expect(screen.getByRole('heading', { name: 'Selected transfer' })).toBeInTheDocument()
    expect(screen.getByText('log:7')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: TX })).toHaveAttribute('href', `/lookup?q=${TX}`)

    await userEvent.click(screen.getByRole('button', { name: `node ${PEER}` }))
    expect(screen.getByRole('heading', { name: 'Selected address' })).toBeInTheDocument()
    await expectNoAxeViolations(container)
  })

  it('says why a trace failed and that a partial trace is partial', async () => {
    const api = await fakeApi().signIn()
    api.on('GET', /\/traces\/tr-1$/, job(TraceStatus.Failed, { error: 'Etherscan rejected the API key', isPartial: true }))
    renderApp('/traces/tr-1')
    expect(await screen.findByRole('alert')).toHaveTextContent('The trace failed: Etherscan rejected the API key')
    expect(screen.getByText(/Partial: at least one address/)).toBeInTheDocument()
    expect(api.sent('GET', /\/graph$/)).toHaveLength(0)
  })

  it('pins a finished trace to an open case and shows the content hash', async () => {
    const api = await fakeApi().signIn()
    api
      .on('GET', /\/traces\/tr-1$/, job(TraceStatus.Completed))
      .on('GET', /\/traces\/tr-1\/graph$/, GRAPH)
      .on('GET', /\/cases$/, {
        items: [
          { id: '0198c2a0-0000-7000-8000-0000000000c1', number: 'CT-2026-0001', title: 'Ransom', status: 'Open', createdBy: 'u', createdAt: '2026-01-01T00:00:00Z', updatedAt: '2026-01-01T00:00:00Z' },
          { id: '0198c2a0-0000-7000-8000-0000000000c2', number: 'CT-2026-0002', title: 'Closed one', status: 'Closed', createdBy: 'u', createdAt: '2026-01-01T00:00:00Z', updatedAt: '2026-01-01T00:00:00Z' },
        ],
        nextCursor: null,
      })
      .on('POST', /\/cases\/[^/]+\/evidence$/, { id: 'e1', kind: 'Trace', reference: 'tr-1', label: 'x', contentSha256: 'ab'.repeat(32), addedBy: 'u', addedAt: '2026-01-01T00:00:00Z' })
    renderApp('/traces/tr-1')

    const button = await screen.findByRole('button', { name: 'Pin this trace' })
    const select = screen.getByRole('combobox', { name: 'Case' })
    expect(within(select).queryByText(/Closed one/)).toBeNull() // only open cases accept evidence
    await userEvent.click(button)
    expect(screen.getByRole('combobox', { name: 'Case' })).toHaveAccessibleDescription('Choose a case.')

    await userEvent.selectOptions(select, 'CT-2026-0001 · Ransom')
    await userEvent.click(button)
    expect(await screen.findByText(new RegExp(`Pinned to CT-2026-0001. Its content hash is ${'ab'.repeat(32)}`))).toBeInTheDocument()
    const [request] = api.sent('POST', /\/evidence$/)
    expect(await request!.json()).toEqual({ kind: 'Trace', reference: 'tr-1', label: 'Trace from 0x1111…1111' })
  })
})
