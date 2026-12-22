import { useEffect, useState, type FormEvent } from 'react'
import { useI18n } from '../i18n/useI18n'
import type { ReportDto } from '../models'
import { downloadReportPdf, generateReport, listReports, type ReportLanguage } from '../services/reportService'
import type { Result } from '../services/result'
import { formatDateTime } from '../utils/format'
import { Alert } from './Alert'
import { HexValue } from './HexValue'
import { ReportVerification } from './ReportVerification'
import { SelectField } from './SelectField'

/** Issue a report for this case, list issued ones, download each (hash-checked) and verify it. */
export function CaseReports({ caseId }: { caseId: string }) {
  const { messages, language } = useI18n()
  const t = messages.reports
  const [reports, setReports] = useState<{ caseId: string; result: Result<ReportDto[]> } | null>(null)
  const [reportLanguage, setReportLanguage] = useState<ReportLanguage>(language)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [downloads, setDownloads] = useState<Record<string, string>>({})

  useEffect(() => {
    let live = true
    void listReports(caseId).then((result) => {
      if (live) setReports({ caseId, result })
    })
    return () => {
      live = false
    }
  }, [caseId])

  const list = reports?.caseId === caseId && reports.result.ok ? reports.result.value : null

  async function onGenerate(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    const issued = await generateReport(caseId, reportLanguage)
    setBusy(false)
    if (issued.ok) {
      setReports((previous) => ({ caseId, result: { ok: true, value: [issued.value, ...(previous?.result.ok ? previous.result.value : [])] } }))
    } else {
      setError(issued.problem ?? (issued.reason === 'network' ? messages.errors.network : messages.errors.generic))
    }
  }

  async function onDownload(report: ReportDto) {
    const result = await downloadReportPdf(report)
    if (!result.ok) {
      setDownloads((previous) => ({ ...previous, [report.id]: result.reason === 'network' ? messages.errors.network : messages.errors.generic }))
      return
    }
    if (!result.value.verified) {
      setDownloads((previous) => ({ ...previous, [report.id]: t.downloadMismatch }))
      return
    }
    // Only a file whose hash matched is offered to save; its name carries the hash.
    const url = URL.createObjectURL(result.value.blob)
    const link = document.createElement('a')
    link.href = url
    link.download = `chaintrace-report-${report.pdfSha256}.pdf`
    link.click()
    URL.revokeObjectURL(url)
  }

  return (
    <section className="card stack" aria-labelledby="reports-heading">
      <h2 id="reports-heading" className="card-title">
        {t.title}
      </h2>
      <p className="muted small">{t.intro}</p>
      <form noValidate onSubmit={(event) => void onGenerate(event)} className="row-actions">
        <SelectField
          label={t.language}
          value={reportLanguage}
          onChange={(event) => setReportLanguage(event.target.value === 'he' ? 'he' : 'en')}
          options={[
            { value: 'en', label: t.languages.en },
            { value: 'he', label: t.languages.he },
          ]}
        />
        <button type="submit" className="button" disabled={busy}>
          {busy ? t.generating : t.generate}
        </button>
      </form>
      {error ? <Alert tone="error">{error}</Alert> : null}
      {reports?.caseId === caseId && !reports.result.ok ? <Alert tone="error">{messages.errors.generic}</Alert> : null}
      {list && list.length === 0 ? <p className="muted">{t.none}</p> : null}
      {list && list.length > 0 ? (
        <ul className="note-list">
          {list.map((report) => (
            <li key={report.id} className="note stack">
              <dl className="facts">
                <div>
                  <dt>{t.issued}</dt>
                  <dd>
                    <time dateTime={report.generatedAt}>{formatDateTime(report.generatedAt, language)}</time> ·{' '}
                    {t.languages[report.language === 'he' ? 'he' : 'en']}
                  </dd>
                </div>
                <div>
                  <dt>{t.pdfHash}</dt>
                  <dd>
                    <HexValue value={report.pdfSha256} />
                  </dd>
                </div>
                <div>
                  <dt>{t.dataHash}</dt>
                  <dd>
                    <HexValue value={report.dataSha256} />
                  </dd>
                </div>
              </dl>
              <div className="row-actions">
                <button type="button" className="button button-quiet" onClick={() => void onDownload(report)}>
                  {t.download}
                </button>
              </div>
              {downloads[report.id] ? <Alert tone="error">{downloads[report.id]}</Alert> : null}
              <ReportVerification reportId={report.id} />
            </li>
          ))}
        </ul>
      ) : null}
    </section>
  )
}
