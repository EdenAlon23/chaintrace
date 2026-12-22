import type { AddressDto } from '../models'
import { useI18n } from '../i18n/useI18n'
import { formatDateTime, formatUnits } from '../utils/format'
import { HexValue } from './HexValue'

export function AddressSummary({ address }: { address: AddressDto }) {
  const { messages, language } = useI18n()
  const t = messages.lookup
  const type = address.isContract === null ? t.unknownType : address.isContract ? t.contract : t.externallyOwned

  return (
    <section className="card" aria-labelledby="address-heading">
      <h2 id="address-heading" className="card-title">
        {t.address}
      </h2>
      <p className="hex-block">
        <HexValue value={address.address} />
      </p>
      <dl className="facts">
        <div>
          <dt>{t.kind}</dt>
          <dd>{type}</dd>
        </div>
        <div>
          <dt>{t.activity}</dt>
          <dd>
            {address.firstSeenAt && address.lastSeenAt ? (
              <>
                <time dateTime={address.firstSeenAt}>{formatDateTime(address.firstSeenAt, language)}</time>
                {' – '}
                <time dateTime={address.lastSeenAt}>{formatDateTime(address.lastSeenAt, language)}</time>
              </>
            ) : (
              t.noActivity
            )}
          </dd>
        </div>
      </dl>

      {address.totals.length > 0 ? (
        <div className="table-scroll">
          <table>
            <caption>{t.totals}</caption>
            <thead>
              <tr>
                <th scope="col">{t.asset}</th>
                <th scope="col">{t.transfersIn}</th>
                <th scope="col">{t.transfersOut}</th>
                <th scope="col">{t.received}</th>
                <th scope="col">{t.sent}</th>
              </tr>
            </thead>
            <tbody>
              {address.totals.map((total) => (
                <tr key={total.tokenContract ?? 'native'}>
                  <th scope="row">
                    {total.tokenContract === null ? t.native : (
                      <>
                        {total.symbol ?? t.unknownToken} <HexValue value={total.tokenContract} short />
                      </>
                    )}
                  </th>
                  <td className="num">{total.transfersIn}</td>
                  <td className="num">{total.transfersOut}</td>
                  <td className="num">
                    <bdi dir="ltr">{formatUnits(total.receivedRaw, total.tokenContract === null ? 18 : total.decimals)}</bdi>
                  </td>
                  <td className="num">
                    <bdi dir="ltr">{formatUnits(total.sentRaw, total.tokenContract === null ? 18 : total.decimals)}</bdi>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ) : null}
      <p className="muted small">{t.collectedOnly}</p>
    </section>
  )
}
