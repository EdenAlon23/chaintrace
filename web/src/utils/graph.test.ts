import { TransferKind, type GraphEdgeDto, type GraphNodeDto } from '../models'
import { edgeAmount, edgeSymbol, nodeSize, toElements, transferCounts } from './graph'

/** SYNTHETIC addresses and amounts. */
const A = '0x' + 'a'.repeat(40)
const B = '0x' + 'b'.repeat(40)
const C = '0x' + 'c'.repeat(40)

function edge(id: number, from: string, to: string, extra: Partial<GraphEdgeDto> = {}): GraphEdgeDto {
  return {
    id,
    from,
    to,
    kind: TransferKind.Native,
    position: 'native',
    txHash: '0x' + String(id).padStart(64, '0'),
    blockNumber: 1,
    blockTime: '2026-01-01T00:00:00Z',
    tokenContract: null,
    symbol: null,
    decimals: null,
    amountRaw: '1000000000000000000',
    evidence: [],
    ...extra,
  }
}

const node = (address: string, depth: number): GraphNodeDto => ({ address, depth, isContract: false })

describe('graph helpers', () => {
  it('counts transfers per address in both directions, self-transfers once', () => {
    const counts = transferCounts([edge(1, A, B), edge(2, B, C), edge(3, A, A)])
    expect(Object.fromEntries(counts)).toEqual({ [A]: 2, [B]: 2, [C]: 1 })
  })

  it('grows node size logarithmically, never shrinking', () => {
    const sizes = [0, 1, 3, 10, 100, 2000].map(nodeSize)
    expect(sizes).toEqual([...sizes].sort((x, y) => x - y))
    expect(sizes[0]).toBe(18)
    expect(nodeSize(2000)).toBeLessThan(120) // a hot wallet stays on screen
  })

  it('labels ETH with 18 decimals and tokens with their own', () => {
    expect(edgeAmount(edge(1, A, B))).toBe('1')
    const usdt = edge(2, A, B, { kind: TransferKind.Erc20, symbol: 'USDT', decimals: 6, amountRaw: '2500000', tokenContract: C })
    expect(`${edgeAmount(usdt)} ${edgeSymbol(usdt, '?')}`).toBe('2.5 USDT')
    expect(edgeSymbol({ kind: TransferKind.Erc20, symbol: null }, 'Unknown token')).toBe('Unknown token')
  })

  it('drops edges whose endpoint is not a node, and finds the outer ring', () => {
    const elements = toElements([node(A, 0), node(B, 1), node(C, 2)], [edge(1, A, B), edge(2, B, '0x' + 'd'.repeat(40))], '?')
    expect(elements.edges.map((e) => e.data.id)).toEqual(['1'])
    expect(elements.maxDepth).toBe(2)
    expect(elements.edges[0]!.data.label).toBe('1 ETH')
  })
})
