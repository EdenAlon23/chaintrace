/**
 * Named views of the generated OpenAPI types. Components import from here, never from the
 * generated file, so a regenerated file shows up as type errors in one place.
 * Regenerate with `npm run gen:api` after the backend's contract changes.
 */
import type { components } from './api.generated'

type Schemas = components['schemas']

export type UserDto = Schemas['UserDto']
export type UserRole = Schemas['UserRole']
export type TokenResponse = Schemas['TokenResponse']
export type LookupDto = Schemas['LookupDto']
export type AddressDto = Schemas['AddressDto']
export type AssetTotalDto = Schemas['AssetTotalDto']
export type TransactionDto = Schemas['TransactionDto']
export type GraphEdgeDto = Schemas['GraphEdgeDto']
export type GraphNodeDto = Schemas['GraphNodeDto']
export type TraceJobDto = Schemas['TraceJobDto']
export type TraceGraphDto = Schemas['TraceGraphDto']
export type NeighborhoodDto = Schemas['NeighborhoodDto']
export type CaseDto = Schemas['CaseDto']
export type CaseSummaryDto = Schemas['CaseSummaryDto']
export type NoteDto = Schemas['NoteDto']
export type EvidenceDto = Schemas['EvidenceDto']
export type ReportDto = Schemas['ReportDto']
export type ReportVerificationDto = Schemas['ReportVerificationDto']

/** RFC 9457 problem details, as every API error is reported. */
export interface ProblemDetails {
  type?: string
  title?: string
  status?: number
  detail?: string
  traceId?: string
}

/*
 * Enum values as the API sends them (names, via JsonStringEnumConverter). Typed against the
 * generated unions, so a renamed or removed member on the server is a compile error here.
 */
export const TraceStatus = { Pending: 'Pending', Running: 'Running', Completed: 'Completed', Failed: 'Failed' } as const satisfies Record<string, Schemas['TraceJobStatus']>
export const CaseStatus = { Open: 'Open', Closed: 'Closed' } as const satisfies Record<string, Schemas['CaseStatus']>
export const EvidenceKind = { Trace: 'Trace', Address: 'Address', Transaction: 'Transaction' } as const satisfies Record<string, Schemas['EvidenceKind']>
export const TransferKind = { Native: 'Native', Internal: 'Internal', Erc20: 'Erc20' } as const satisfies Record<string, Schemas['TransferKind']>
