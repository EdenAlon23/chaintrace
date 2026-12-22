import { useState } from 'react'
import { useI18n } from '../i18n/useI18n'
import type { ReportVerificationDto } from '../models'
import { verifyReport } from '../services/reportService'
import type { Result } from '../services/result'
import { Alert } from './Alert'
import { HexValue } from './HexValue'

const CHECKS = ['dataHashMatches', 'pdfHashMatches', 'pdfReproducible', 'recordsUnchanged'] as const

/** Runs the server-side verify and shows each check, so a failure says exactly what failed. */
export function ReportVerification({ reportId }: { reportId: string }) {
  const { messages } = useI18n()
  const t = messages.reports
  const [busy, setBusy] = useState(false)
  const [result, setResult] = useState<Result<ReportVerificationDto> | null>(null)

  async function onVerify() {
    setBusy(true)
    setResult(await verifyReport(reportId))
    setBusy(false)
  }

  return (
    <div className="stack">
      <div>
        <button type="button" className="button button-quiet" onClick={() => void onVerify()} disabled={busy}>
          {busy ? t.verifying : t.verify}
        </button>
      </div>
      {result && !result.ok ? <Alert tone="error">{result.reason === 'network' ? messages.errors.network : messages.errors.generic}</Alert> : null}
      {result?.ok ? (
        <div className="stack" role="status">
          <Alert tone={result.value.valid ? 'info' : 'error'}>{result.value.valid ? t.valid : t.invalid}</Alert>
          <ul className="check-list">
            {CHECKS.map((check) => (
              <li key={check}>
                {t.checks[check]}: <strong>{result.value[check] ? t.pass : t.fail}</strong>
              </li>
            ))}
          </ul>
          {result.value.changedRecords.length > 0 ? (
            <p className="small">
              {t.changed}
              {result.value.changedRecords.map((id) => (
                <span key={id}>
                  {' '}
                  <HexValue value={id} />
                </span>
              ))}
            </p>
          ) : null}
        </div>
      ) : null}
    </div>
  )
}
