import { useState, type ChangeEvent } from 'react'
import { Link } from 'react-router'
import { Alert } from '../components/Alert'
import { HexValue } from '../components/HexValue'
import { ReportVerification } from '../components/ReportVerification'
import { useI18n } from '../i18n/useI18n'
import type { ReportDto } from '../models'
import { findReportByPdfHash, hashFile } from '../services/reportService'
import type { Result } from '../services/result'
import { formatDateTime } from '../utils/format'

type State = { kind: 'idle' } | { kind: 'hashing' } | { kind: 'done'; hash: string; lookup: Result<ReportDto> }

/**
 * "Someone handed me this PDF: is it ours, and is it unchanged?" The file never leaves the
 * browser; its SHA-256 is the question. A single changed byte gives a different hash, so a match
 * proves the file is exactly the one ChainTrace issued.
 */
export function VerifyPdfPage() {
  const { messages, language, format } = useI18n()
  const t = messages.verifyPdf
  const [state, setState] = useState<State>({ kind: 'idle' })

  async function onFile(event: ChangeEvent<HTMLInputElement>) {
    const file = event.target.files?.[0]
    if (!file) return
    setState({ kind: 'hashing' })
    const hash = await hashFile(file)
    setState({ kind: 'done', hash, lookup: await findReportByPdfHash(hash) })
  }

  return (
    <article aria-labelledby="verify-heading" className="stack">
      <h1 id="verify-heading">{t.title}</h1>
      <p className="muted">{t.intro}</p>
      <div className="field">
        <label htmlFor="report-file">{t.file}</label>
        <input id="report-file" type="file" accept="application/pdf,.pdf" className="input" onChange={(event) => void onFile(event)} />
      </div>
      {state.kind === 'hashing' ? (
        <p role="status" className="muted">
          {t.hashing}
        </p>
      ) : null}
      {state.kind === 'done' ? (
        <section className="card stack" aria-live="polite">
          <p>
            {t.hash}: <HexValue value={state.hash} />
          </p>
          {state.lookup.ok ? (
            <>
              <Alert tone="info">
                {format(t.found, { caseId: state.lookup.value.caseId, date: formatDateTime(state.lookup.value.generatedAt, language) })}
              </Alert>
              <Link to={`/cases/${state.lookup.value.caseId}`}>{t.openCase}</Link>
              <ReportVerification reportId={state.lookup.value.id} />
            </>
          ) : (
            <Alert tone="error">{state.lookup.reason === 'notFound' ? t.unknown : state.lookup.reason === 'network' ? messages.errors.network : messages.errors.generic}</Alert>
          )}
        </section>
      ) : null}
    </article>
  )
}
