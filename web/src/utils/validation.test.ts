import { classifyLookup, isEthAddress, isTxHash } from './validation'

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
})
