import { classifyLookup, fieldErrors, isEthAddress, isTxHash, loginSchema, lookupSchema } from './validation'
import { safeNext } from './navigation'

const ADDRESS = '0x00000000219ab540356cBB839Cbe05303d7705Fa' // Ethereum beacon deposit contract
const TX = `0x${'a'.repeat(64)}`

describe('validation', () => {
  it('accepts a checksummed address and trims whitespace', () => {
    expect(isEthAddress(` ${ADDRESS} `)).toBe(true)
  })

  it('rejects addresses with wrong length or non-hex characters', () => {
    expect(isEthAddress(ADDRESS.slice(0, -1))).toBe(false)
    expect(isEthAddress(`0x${'g'.repeat(40)}`)).toBe(false)
    expect(isEthAddress('<script>alert(1)</script>')).toBe(false)
  })

  it('accepts a 32-byte tx hash', () => {
    expect(isTxHash(TX)).toBe(true)
  })

  it('classifies lookups', () => {
    expect(classifyLookup(ADDRESS)).toBe('address')
    expect(classifyLookup(TX)).toBe('transaction')
    expect(classifyLookup('hello')).toBeNull()
  })

  it('lookup schema trims and lowercases, so URLs are canonical', () => {
    expect(lookupSchema.parse({ query: `  ${ADDRESS} ` }).query).toBe(ADDRESS.toLowerCase())
    const result = lookupSchema.safeParse({ query: 'vitalik.eth' })
    expect(result.success).toBe(false)
    if (!result.success) expect(fieldErrors(result.error)).toEqual({ query: 'lookupInvalid' })
  })

  it('login schema reports one message key per field', () => {
    const result = loginSchema.safeParse({ email: 'not-an-email', password: 'short' })
    expect(result.success).toBe(false)
    if (!result.success) expect(fieldErrors(result.error)).toEqual({ email: 'emailInvalid', password: 'passwordLength' })
    expect(loginSchema.safeParse({ email: ' dana@example.test ', password: 'x'.repeat(12) }).success).toBe(true)
  })

  it.each([
    ['/lookup?q=0x1', '/lookup?q=0x1'],
    ['https://evil.example', '/lookup'],
    ['//evil.example', '/lookup'],
    ['/\\evil.example', '/lookup'],
    [null, '/lookup'],
  ])('only redirects to same-site paths after sign-in: %s', (next, expected) => {
    expect(safeNext(next)).toBe(expected)
  })
})
