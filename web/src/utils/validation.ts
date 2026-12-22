import { z } from 'zod'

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
export type ValidationMessageKey = 'emailInvalid' | 'passwordLength' | 'lookupInvalid'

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
