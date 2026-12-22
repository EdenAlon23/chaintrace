import { formatDateTime, formatUnits, shorten } from './format'

describe('formatUnits', () => {
  it('keeps uint256 amounts exact', () => {
    const max = (2n ** 256n - 1n).toString()
    expect(formatUnits(max, 0)).toBe('115,792,089,237,316,195,423,570,985,008,687,907,853,269,984,665,640,564,039,457,584,007,913,129,639,935')
  })

  it.each([
    ['1000000000000000000', 18, '1'],
    ['1500000000000000000', 18, '1.5'],
    ['123456789', 6, '123.456789'],
    ['0', 18, '0'],
    ['1', 18, '<0.000001'],
    ['42', null, '42'],
  ])('formats %s with %s decimals as %s', (raw, decimals, expected) => {
    expect(formatUnits(raw, decimals)).toBe(expected)
  })

  it('refuses anything that is not a decimal integer', () => {
    expect(() => formatUnits('1e18', 18)).toThrow()
    expect(() => formatUnits('-1', 18)).toThrow()
  })

  it('shortens long hex values', () => {
    expect(shorten('0x00000000219ab540356cbb839cbe05303d7705fa')).toBe('0x0000…05fa')
  })
})

describe('formatDateTime', () => {
  it('shows UTC and says so, in both languages', () => {
    expect(formatDateTime('2026-01-02T03:04:05Z', 'en')).toMatch(/03:04:05.*UTC/)
    expect(formatDateTime('2026-01-02T03:04:05Z', 'he')).toMatch(/03:04:05/)
  })
})
