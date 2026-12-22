import { useEffect, useState, type FormEvent } from 'react'
import { Link } from 'react-router'
import { useI18n } from '../i18n/useI18n'
import { CaseStatus, type CaseSummaryDto, type EvidenceDto } from '../models'
import { listCases, pinEvidence } from '../services/caseService'
import { fieldErrors, pinSchema } from '../utils/validation'
import { Alert } from './Alert'
import { FormField } from './FormField'
import { SelectField } from './SelectField'

type Cases = { state: 'loading' } | { state: 'ready'; items: CaseSummaryDto[] } | { state: 'failed' }

interface PinToCaseProps {
  kind: EvidenceDto['kind']
  reference: string
  defaultLabel: string
  submitLabel: string
}

/**
 * Freezes what is on screen into a case as evidence. The server re-reads the data itself and
 * hashes it; the browser only says which object to pin, so a tampered client cannot forge content.
 */
export function PinToCase({ kind, reference, defaultLabel, submitLabel }: PinToCaseProps) {
  const { messages, format } = useI18n()
  const t = messages.trace
  const [cases, setCases] = useState<Cases>({ state: 'loading' })
  const [caseId, setCaseId] = useState('')
  const [label, setLabel] = useState(defaultLabel)
  const [errors, setErrors] = useState<{ caseId?: string; label?: string }>({})
  const [busy, setBusy] = useState(false)
  const [result, setResult] = useState<{ ok: true; text: string } | { ok: false; text: string } | null>(null)

  useEffect(() => {
    let current = true
    void listCases().then((page) => {
      if (!current) return
      setCases(page.ok ? { state: 'ready', items: page.value.items.filter((c) => c.status === CaseStatus.Open) } : { state: 'failed' })
    })
    return () => {
      current = false
    }
  }, [])

  async function onSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const parsed = pinSchema.safeParse({ caseId, label })
    if (!parsed.success) {
      const keys = fieldErrors<'caseId' | 'label'>(parsed.error)
      setErrors({
        ...(keys.caseId ? { caseId: messages.validation[keys.caseId] } : {}),
        ...(keys.label ? { label: messages.validation[keys.label] } : {}),
      })
      return
    }
    setErrors({})
    setBusy(true)
    const pinned = await pinEvidence(parsed.data.caseId, kind, reference, parsed.data.label)
    setBusy(false)
    if (pinned.ok) {
      const number = cases.state === 'ready' ? (cases.items.find((c) => c.id === parsed.data.caseId)?.number ?? '') : ''
      setResult({ ok: true, text: format(t.pinned, { case: number, hash: pinned.value.contentSha256 }) })
    } else {
      setResult({ ok: false, text: pinned.problem ?? (pinned.reason === 'network' ? messages.errors.network : messages.errors.generic) })
    }
  }

  if (cases.state === 'loading') return null
  if (cases.state === 'failed') return <Alert tone="error">{messages.errors.generic}</Alert>

  return (
    // Named by its action: a page can hold several of these (trace, address, transaction).
    <section className="card stack" aria-label={submitLabel}>
      <h2 className="card-title">
        {t.pinTitle}
      </h2>
      {cases.items.length === 0 ? (
        <p className="muted">
          {t.noOpenCases} <Link to="/cases">{messages.nav.cases}</Link>
        </p>
      ) : (
        <form noValidate onSubmit={(event) => void onSubmit(event)} className="stack">
          <SelectField
            label={t.pinCase}
            value={caseId}
            onChange={(event) => setCaseId(event.target.value)}
            placeholder={t.chooseCase}
            options={cases.items.map((c) => ({ value: c.id, label: `${c.number} · ${c.title}` }))}
            error={errors.caseId}
          />
          <FormField label={t.pinLabel} value={label} onChange={(event) => setLabel(event.target.value)} maxLength={200} error={errors.label} />
          <div>
            <button type="submit" className="button" disabled={busy}>
              {submitLabel}
            </button>
          </div>
        </form>
      )}
      {result ? <Alert tone={result.ok ? 'info' : 'error'}>{result.text}</Alert> : null}
    </section>
  )
}
