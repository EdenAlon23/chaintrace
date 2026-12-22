import type { LookupDto } from '../models'
import { api } from './apiClient'

export type LookupOutcome =
  | { status: 'found'; result: LookupDto }
  | { status: 'notFound' }
  | { status: 'invalid' }
  | { status: 'network' }
  | { status: 'error' }

/** Looks the query up in collected data. Never throws: every outcome is a value the page renders. */
export async function lookup(query: string): Promise<LookupOutcome> {
  try {
    const { data, response } = await api.GET('/api/v1/lookup/{query}', { params: { path: { query } } })
    if (data) return { status: 'found', result: data }
    if (response.status === 404) return { status: 'notFound' }
    if (response.status === 400) return { status: 'invalid' }
    return { status: 'error' }
  } catch {
    return { status: 'network' }
  }
}
