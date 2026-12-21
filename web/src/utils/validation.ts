/**
 * Input rules shared with the backend (FluentValidation uses the same patterns).
 * Validating on the client is for fast feedback only; the server is the authority.
 */
const ETH_ADDRESS = /^0x[0-9a-fA-F]{40}$/
const TX_HASH = /^0x[0-9a-fA-F]{64}$/

export type LookupKind = 'address' | 'transaction'

export function isEthAddress(value: string): boolean {
  return ETH_ADDRESS.test(value.trim())
}

export function isTxHash(value: string): boolean {
  return TX_HASH.test(value.trim())
}

/** Classifies a lookup query, or returns null when it is neither an address nor a tx hash. */
export function classifyLookup(value: string): LookupKind | null {
  if (isEthAddress(value)) return 'address'
  if (isTxHash(value)) return 'transaction'
  return null
}
