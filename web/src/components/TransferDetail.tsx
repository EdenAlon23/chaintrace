import { Link } from 'react-router'
import { useI18n } from '../i18n/useI18n'
import { EvidenceKind, type GraphEdgeDto } from '../models'
import { formatDateTime, shorten } from '../utils/format'
import { edgeAmount, edgeSymbol } from '../utils/graph'
import { HexValue } from './HexValue'
import { PinToCase } from './PinToCase'

export function TransferDetail({ edge }: { edge: GraphEdgeDto }) {
  const { messages, language, format } = useI18n()
  const t = messages.trace
  const l = messages.lookup
  return (
    <div className="stack">
      <section className="card stack" aria-labelledby="transfer-heading">
        <h2 id="transfer-heading" className="card-title">
          {t.selected}
        </h2>
        <dl className="facts">
          <div>
            <dt>{l.amount}</dt>
            <dd>
              <bdi dir="ltr">
                {edgeAmount(edge)} {edgeSymbol(edge, l.unknownToken)}
              </bdi>{' '}
              <span className="muted small">({t.kinds[edge.kind] ?? edge.kind})</span>
            </dd>
          </div>
          <div>
            <dt>{l.from}</dt>
            <dd>
              <Link to={`/lookup?q=${edge.from}`}>
                <HexValue value={edge.from} />
              </Link>
            </dd>
          </div>
          <div>
            <dt>{l.to}</dt>
            <dd>
              <Link to={`/lookup?q=${edge.to}`}>
                <HexValue value={edge.to} />
              </Link>
            </dd>
          </div>
          <div>
            <dt>{l.transaction}</dt>
            <dd>
              <Link to={`/lookup?q=${edge.txHash}`}>
                <HexValue value={edge.txHash} />
              </Link>
            </dd>
          </div>
          <div>
            <dt>{l.block}</dt>
            <dd className="num">{edge.blockNumber}</dd>
          </div>
          <div>
            <dt>{l.time}</dt>
            <dd>
              <time dateTime={edge.blockTime}>{formatDateTime(edge.blockTime, language)}</time>
            </dd>
          </div>
          <div>
            <dt>{t.position}</dt>
            <dd>
              <bdi dir="ltr" className="mono">
                {edge.position}
              </bdi>
            </dd>
          </div>
          {edge.tokenContract ? (
            <div>
              <dt>{l.asset}</dt>
              <dd>
                <HexValue value={edge.tokenContract} />
              </dd>
            </div>
          ) : null}
          <div>
            <dt>{t.sources}</dt>
            <dd>
              {edge.evidence.map((id) => (
                <div key={id}>
                  <bdi dir="ltr" className="mono small">
                    {id}
                  </bdi>
                </div>
              ))}
            </dd>
          </div>
        </dl>
      </section>
      <PinToCase key={edge.txHash} kind={EvidenceKind.Transaction} reference={edge.txHash} defaultLabel={format(t.transactionLabel, { hash: shorten(edge.txHash) })} submitLabel={t.pinTransaction} />
    </div>
  )
}
