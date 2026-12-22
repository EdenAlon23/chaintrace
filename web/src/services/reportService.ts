import type { ReportDto, ReportVerificationDto } from '../models'
import { sha256Hex } from '../utils/sha256'
import { api, authorizedFetch } from './apiClient'
import { attempt, fail, type Result } from './result'

export type ReportLanguage = 'en' | 'he'

/** Issues a new report. The server renders the PDF and stores it with both hashes; it never changes after. */
export function generateReport(caseId: string, language: ReportLanguage): Promise<Result<ReportDto>> {
  return attempt(async () => {
    const { data, error, response } = await api.POST('/api/v1/cases/{id}/reports', { params: { path: { id: caseId } }, body: { language } })
    return data ? { ok: true, value: data } : fail(response.status, error)
  })
}

export function listReports(caseId: string): Promise<Result<ReportDto[]>> {
  return attempt(async () => {
    const { data, error, response } = await api.GET('/api/v1/cases/{id}/reports', { params: { path: { id: caseId } } })
    return data ? { ok: true, value: data } : fail(response.status, error)
  })
}

export function verifyReport(reportId: string): Promise<Result<ReportVerificationDto>> {
  return attempt(async () => {
    const { data, error, response } = await api.POST('/api/v1/reports/{id}/verify', { params: { path: { id: reportId } } })
    return data ? { ok: true, value: data } : fail(response.status, error)
  })
}

/** Looks a PDF up by its hash. Only the 64-character hash is sent; the file stays in the browser. */
export function findReportByPdfHash(sha256: string): Promise<Result<ReportDto>> {
  return attempt(async () => {
    const { data, error, response } = await api.GET('/api/v1/reports/by-pdf-hash/{sha256}', { params: { path: { sha256 } } })
    return data ? { ok: true, value: data } : fail(response.status, error)
  })
}

/** Hashes a file the user picked, locally. */
export async function hashFile(file: Blob): Promise<string> {
  return sha256Hex(await file.arrayBuffer())
}

/** Downloads the issued PDF and checks its SHA-256 in the browser before offering it. */
export async function downloadReportPdf(report: Pick<ReportDto, 'id' | 'pdfSha256'>): Promise<Result<{ blob: Blob; verified: boolean }>> {
  return attempt(async () => {
    const url = `${globalThis.location.origin}/api/v1/reports/${encodeURIComponent(report.id)}/pdf`
    const response = await authorizedFetch(new Request(url, { credentials: 'same-origin' }))
    if (!response.ok) return fail(response.status)
    const bytes = await response.arrayBuffer()
    const verified = (await sha256Hex(bytes)) === report.pdfSha256
    return { ok: true, value: { blob: new Blob([bytes], { type: 'application/pdf' }), verified } }
  })
}
