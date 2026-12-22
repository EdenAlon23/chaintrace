import type { CaseDto, CaseSummaryDto, EvidenceDto, NoteDto } from '../models'
import { api, authorizedFetch } from './apiClient'
import { attempt, fail, type Result } from './result'

type CaseStatusValue = CaseDto['status']
type EvidenceKindValue = EvidenceDto['kind']

export interface Page<T> {
  items: T[]
  nextCursor: string | null
}

export function listCases(cursor?: string): Promise<Result<Page<CaseSummaryDto>>> {
  return attempt(async () => {
    const { data, error, response } = await api.GET('/api/v1/cases', { params: { query: cursor ? { cursor, limit: 50 } : { limit: 50 } } })
    return data ? { ok: true, value: data } : fail(response.status, error)
  })
}

export function openCase(title: string, description: string): Promise<Result<CaseDto>> {
  return attempt(async () => {
    const { data, error, response } = await api.POST('/api/v1/cases', { body: { title, description } })
    return data ? { ok: true, value: data } : fail(response.status, error)
  })
}

export function getCase(id: string): Promise<Result<CaseDto>> {
  return attempt(async () => {
    const { data, error, response } = await api.GET('/api/v1/cases/{id}', { params: { path: { id } } })
    return data ? { ok: true, value: data } : fail(response.status, error)
  })
}

/**
 * Sends the version the user was looking at as If-Match. If someone else saved in between, the
 * API answers 412 ('stale') and nothing is overwritten; the page reloads the case and says so.
 */
export function updateCase(
  id: string,
  version: string,
  changes: { title?: string; description?: string; status?: CaseStatusValue },
): Promise<Result<CaseDto>> {
  return attempt(async () => {
    const { data, error, response } = await api.PATCH('/api/v1/cases/{id}', {
      params: { path: { id } },
      headers: { 'If-Match': `"${version}"` },
      body: { title: changes.title ?? null, description: changes.description ?? null, status: changes.status ?? null },
    })
    return data ? { ok: true, value: data } : fail(response.status, error)
  })
}

export function listNotes(caseId: string, cursor?: string): Promise<Result<Page<NoteDto>>> {
  return attempt(async () => {
    const { data, error, response } = await api.GET('/api/v1/cases/{id}/notes', {
      params: { path: { id: caseId }, query: cursor ? { cursor, limit: 100 } : { limit: 100 } },
    })
    return data ? { ok: true, value: data } : fail(response.status, error)
  })
}

export function addNote(caseId: string, body: string, correctsNoteId?: string): Promise<Result<NoteDto>> {
  return attempt(async () => {
    const { data, error, response } = await api.POST('/api/v1/cases/{id}/notes', {
      params: { path: { id: caseId } },
      body: { body, correctsNoteId: correctsNoteId ?? null },
    })
    return data ? { ok: true, value: data } : fail(response.status, error)
  })
}

export function pinEvidence(caseId: string, kind: EvidenceKindValue, reference: string, label: string): Promise<Result<EvidenceDto>> {
  return attempt(async () => {
    const { data, error, response } = await api.POST('/api/v1/cases/{id}/evidence', {
      params: { path: { id: caseId } },
      body: { kind, reference, label },
    })
    return data ? { ok: true, value: data } : fail(response.status, error)
  })
}

/**
 * Downloads the exact pinned bytes and checks their SHA-256 in the browser (Web Crypto) against
 * the hash the case lists. A mismatch is reported, never hidden.
 */
export async function downloadEvidence(
  caseId: string,
  evidence: Pick<EvidenceDto, 'id' | 'contentSha256'>,
): Promise<Result<{ blob: Blob; verified: boolean }>> {
  return attempt(async () => {
    const url = `${globalThis.location.origin}/api/v1/cases/${encodeURIComponent(caseId)}/evidence/${encodeURIComponent(evidence.id)}/content`
    const response = await authorizedFetch(new Request(url, { credentials: 'same-origin' }))
    if (!response.ok) return fail(response.status)
    const bytes = await response.arrayBuffer()
    const digest = await crypto.subtle.digest('SHA-256', bytes)
    const hex = [...new Uint8Array(digest)].map((b) => b.toString(16).padStart(2, '0')).join('')
    return { ok: true, value: { blob: new Blob([bytes], { type: 'application/json' }), verified: hex === evidence.contentSha256 } }
  })
}
