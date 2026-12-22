import { useI18n } from '../i18n/useI18n'
import type { GraphEdgeDto } from '../models'
import { formatDateTime } from '../utils/format'
import { edgeAmount, edgeSymbol } from '../utils/graph'
import { HexValue } from './HexValue'

interface TransferTableProps {
  edges: readonly GraphEdgeDto[]
  selectedEdgeId: string | null
  onSelect: (edgeId: string) => void
}

/** The accessible twin of the graph: every edge is a row, reachable by keyboard. */
export function TransferTable({ edges, selectedEdgeId, onSelect }: TransferTableProps) {
  const { messages, language } = useI18n()
  const t = messages.trace
  const l = messages.lookup
  return (
    <div className="table-scroll">
      <table>
        <caption>{t.tableCaption}</caption>
        <thead>
          <tr>
            <th scope="col">{l.time}</th>
            <th scope="col">{l.from}</th>
            <th scope="col">{l.to}</th>
            <th scope="col">{l.amount}</th>
            <th scope="col">
              <span className="visually-hidden">{t.details}</span>
            </th>
          </tr>
        </thead>
        <tbody>
          {edges.map((edge) => {
            const id = String(edge.id)
            return (
              <tr key={id} aria-selected={selectedEdgeId === id}>
                <td>
                  <time dateTime={edge.blockTime}>{formatDateTime(edge.blockTime, language)}</time>
                </td>
                <td>
                  <HexValue value={edge.from} short />
                </td>
                <td>
                  <HexValue value={edge.to} short />
                </td>
                <td className="num">
                  <bdi dir="ltr">
                    {edgeAmount(edge)} {edgeSymbol(edge, l.unknownToken)}
                  </bdi>
                </td>
                <td>
                  <button type="button" className="button button-quiet" onClick={() => onSelect(id)} aria-pressed={selectedEdgeId === id}>
                    {t.details}
                  </button>
                </td>
              </tr>
            )
          })}
        </tbody>
      </table>
    </div>
  )
}
