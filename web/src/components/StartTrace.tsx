import { useState } from 'react'
import { useNavigate } from 'react-router'
import { useI18n } from '../i18n/useI18n'
import { startTrace } from '../services/traceService'
import { Alert } from './Alert'

/** Starts a background trace from an address or transaction and opens its progress page. */
export function StartTrace({ seed }: { seed: string }) {
  const { messages } = useI18n()
  const t = messages.trace
  const navigate = useNavigate()
  const [depth, setDepth] = useState<1 | 2>(2)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function onStart() {
    setBusy(true)
    setError(null)
    const result = await startTrace(seed, depth)
    setBusy(false)
    if (result.ok) {
      void navigate(`/traces/${result.value.id}`)
    } else {
      setError(result.problem ?? (result.reason === 'network' ? messages.errors.network : messages.errors.generic))
    }
  }

  return (
    <section className="card stack" aria-labelledby="start-trace-heading">
      <h2 id="start-trace-heading" className="card-title">
        {t.start}
      </h2>
      <p className="muted small">{t.startHint}</p>
      <fieldset className="row-actions">
        <legend className="visually-hidden">{t.depthLabel}</legend>
        {([1, 2] as const).map((value) => (
          <button key={value} type="button" className="chip" aria-pressed={depth === value} onClick={() => setDepth(value)}>
            {value === 1 ? t.depthOne : t.depthTwo}
          </button>
        ))}
      </fieldset>
      <div>
        <button type="button" className="button" disabled={busy} onClick={() => void onStart()}>
          {busy ? t.starting : t.start}
        </button>
      </div>
      {error ? <Alert tone="error">{error}</Alert> : null}
    </section>
  )
}
