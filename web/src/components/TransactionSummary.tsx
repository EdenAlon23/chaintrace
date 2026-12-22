import type { TransactionDto } from '../models'
import { useI18n } from '../i18n/useI18n'
import { formatDateTime, formatUnits } from '../utils/format'
import { Alert } from './Alert'
import { HexValue } from './HexValue'

export function TransactionSummary({ transaction: tx }: { transaction: TransactionDto }) {
  const { messages, language } = useI18n()
  const t = messages.lookup

  return (
    <section className="card" aria-labelledby="tx-heading">
      <h2 id="tx-heading" className="card-title">
        {t.transaction}
      </h2>
      <p className="hex-block">
        <HexValue value={tx.hash} />
      </p>
      {!tx.hasDetails ? <Alert tone="info">{t.partialTransaction}</Alert> : null}
      <dl className="facts">
        <div>
          <dt>{t.block}</dt>
          <dd className="num">{tx.blockNumber}</dd>
        </div>
        <div>
          <dt>{t.time}</dt>
          <dd>
            <time dateTime={tx.blockTime}>{formatDateTime(tx.blockTime, language)}</time>
          </dd>
        </div>
        {tx.hasDetails ? (
          <>
            <div>
              <dt>{t.from}</dt>
              <dd>{tx.from ? <HexValue value={tx.from} /> : null}</dd>
            </div>
            <div>
              <dt>{t.to}</dt>
              <dd>{tx.to ? <HexValue value={tx.to} /> : t.contractCreation}</dd>
            </div>
            <div>
              <dt>{t.value}</dt>
              <dd className="num">
                <bdi dir="ltr">{tx.valueWei ? `${formatUnits(tx.valueWei, 18)} ETH` : null}</bdi>
              </dd>
            </div>
            <div>
              <dt>{t.fee}</dt>
              <dd className="num">
                <bdi dir="ltr">{tx.feeWei ? `${formatUnits(tx.feeWei, 18, 8)} ETH` : null}</bdi>
              </dd>
            </div>
            <div>
              <dt>{t.status}</dt>
              <dd>{tx.status ? t.txStatus[tx.status] : t.unknownType}</dd>
            </div>
          </>
        ) : null}
      </dl>

      {tx.transfers.length > 0 ? (
        <div className="table-scroll">
          <table>
            <caption>{t.transfers}</caption>
            <thead>
              <tr>
                <th scope="col">{t.kind}</th>
                <th scope="col">{t.from}</th>
                <th scope="col">{t.to}</th>
                <th scope="col">{t.amount}</th>
              </tr>
            </thead>
            <tbody>
              {tx.transfers.map((transfer) => (
                <tr key={transfer.id}>
                  <td>{messages.trace.kinds[transfer.kind]}</td>
                  <td>
                    <HexValue value={transfer.from} short />
                  </td>
                  <td>
                    <HexValue value={transfer.to} short />
                  </td>
                  <td className="num">
                    <bdi dir="ltr">
                      {formatUnits(transfer.amountRaw, transfer.tokenContract === null ? 18 : transfer.decimals)}{' '}
                      {transfer.tokenContract === null ? t.native : (transfer.symbol ?? t.unknownToken)}
                    </bdi>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ) : null}
    </section>
  )
}
