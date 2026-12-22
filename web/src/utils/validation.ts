import { z } from 'zod'

// Zod compiles object schemas with `new Function` when it can. Our CSP (script-src 'self') forbids
// eval, and even zod's guarded probe shows up as a CSP violation report, so turn the JIT off.
z.config({ jitless: true })

/**
 * Input rules mirrored from the backend (EthAddress, TxHash, password policy).
 * Validating on the client is for fast feedback only; the server is the authority and checks again.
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

/**
 * Schemas return message keys, not text, so the form can show them in the current language.
 * The keys are checked against the validation messages at compile time.
 */
export type ValidationMessageKey =
  | 'emailInvalid'
  | 'passwordLength'
  | 'lookupInvalid'
  | 'titleRequired'
  | 'descriptionTooLong'
  | 'noteRequired'
  | 'labelRequired'
  | 'caseRequired'

export const loginSchema = z.object({
  email: z.string().trim().pipe(z.email({ error: 'emailInvalid' satisfies ValidationMessageKey }).max(254, { error: 'emailInvalid' })),
  password: z.string().min(12, { error: 'passwordLength' }).max(128, { error: 'passwordLength' }),
})

export type LoginInput = z.infer<typeof loginSchema>

/** Lowercased: the API stores addresses and hashes lowercase, and the URL should be canonical. */
export const lookupSchema = z.object({
  query: z
    .string()
    .trim()
    .refine((value) => classifyLookup(value) !== null, { error: 'lookupInvalid' satisfies ValidationMessageKey })
    .transform((value) => value.toLowerCase()),
})

/** Limits mirror CaseFile, CaseNote and CaseEvidence in ChainTrace.Core. */
export const caseSchema = z.object({
  title: z.string().trim().min(1, { error: 'titleRequired' satisfies ValidationMessageKey }).max(200, { error: 'titleRequired' }),
  description: z.string().trim().max(4000, { error: 'descriptionTooLong' satisfies ValidationMessageKey }),
})

export type CaseInput = z.infer<typeof caseSchema>

export const noteSchema = z.object({
  body: z.string().trim().min(1, { error: 'noteRequired' satisfies ValidationMessageKey }).max(10_000, { error: 'noteRequired' }),
})

export const pinSchema = z.object({
  caseId: z.guid({ error: 'caseRequired' satisfies ValidationMessageKey }),
  label: z.string().trim().min(1, { error: 'labelRequired' satisfies ValidationMessageKey }).max(200, { error: 'labelRequired' }),
})

/** First error key per field, for forms that show one message under each input. */
export function fieldErrors<T extends string>(error: z.ZodError): Partial<Record<T, ValidationMessageKey>> {
  const result: Partial<Record<T, ValidationMessageKey>> = {}
  for (const issue of error.issues) {
    const field = issue.path[0]
    if (typeof field === 'string' && !(field in result)) {
      result[field as T] = issue.message as ValidationMessageKey
    }
  }
  return result
}
