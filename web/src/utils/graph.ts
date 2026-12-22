import { TransferKind, type GraphEdgeDto, type GraphNodeDto } from '../models'
import { formatUnits } from './format'

/** ETH and internal ETH have 18 decimals; a token's come from its contract (null when unknown). */
export function edgeDecimals(edge: Pick<GraphEdgeDto, 'kind' | 'decimals'>): number | null {
  return edge.kind === TransferKind.Erc20 ? edge.decimals : 18
}

export function edgeSymbol(edge: Pick<GraphEdgeDto, 'kind' | 'symbol'>, unknownToken: string): string {
  return edge.kind === TransferKind.Erc20 ? (edge.symbol ?? unknownToken) : 'ETH'
}

export function edgeAmount(edge: Pick<GraphEdgeDto, 'kind' | 'decimals' | 'amountRaw'>): string {
  return formatUnits(edge.amountRaw, edgeDecimals(edge), 4)
}

/** Transfers touching each address, counting both directions. */
export function transferCounts(edges: readonly Pick<GraphEdgeDto, 'from' | 'to'>[]): Map<string, number> {
  const counts = new Map<string, number>()
  for (const edge of edges) {
    counts.set(edge.from, (counts.get(edge.from) ?? 0) + 1)
    if (edge.to !== edge.from) counts.set(edge.to, (counts.get(edge.to) ?? 0) + 1)
  }
  return counts
}

/**
 * Node diameter in pixels. Grows with log2 of the transfer count, so an exchange hot wallet with
 * 2,000 transfers is visibly bigger than a wallet with 3, without swallowing the screen.
 * Sized by count, not value: ETH and tokens cannot be added up without prices, and a price feed
 * would bring in data that is not on the chain.
 */
export function nodeSize(transfers: number): number {
  return Math.round(18 + 9 * Math.log2(1 + Math.max(0, transfers)))
}

export interface GraphElements {
  nodes: { data: { id: string; label: string; depth: number; size: number; contract: boolean } }[]
  edges: { data: { id: string; source: string; target: string; label: string } }[]
  maxDepth: number
}

/**
 * Cytoscape element definitions. Edges whose endpoint is not among the nodes (should not happen,
 * but a capped neighbourhood could produce one) are dropped rather than crashing the renderer.
 */
export function toElements(nodes: readonly GraphNodeDto[], edges: readonly GraphEdgeDto[], unknownToken: string): GraphElements {
  const counts = transferCounts(edges)
  const known = new Set(nodes.map((node) => node.address))
  return {
    nodes: nodes.map((node) => ({
      data: {
        id: node.address,
        label: `${node.address.slice(0, 6)}…${node.address.slice(-4)}`,
        depth: node.depth,
        size: nodeSize(counts.get(node.address) ?? 0),
        contract: node.isContract === true,
      },
    })),
    edges: edges
      .filter((edge) => known.has(edge.from) && known.has(edge.to))
      .map((edge) => ({
        data: {
          id: String(edge.id),
          source: edge.from,
          target: edge.to,
          label: `${edgeAmount(edge)} ${edgeSymbol(edge, unknownToken)}`,
        },
      })),
    maxDepth: nodes.reduce((max, node) => Math.max(max, node.depth), 0),
  }
}
