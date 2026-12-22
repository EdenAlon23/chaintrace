/**
 * Amounts arrive as decimal strings in the asset's smallest unit (wei for ETH). A JavaScript
 * number is exact only up to 2^53, far below uint256, so all arithmetic here uses BigInt.
 */
export function formatUnits(amountRaw: string, decimals: number | null, maxFractionDigits = 6): string {
  if (!/^\d+$/.test(amountRaw)) throw new Error(`Not a non-negative integer: ${amountRaw}`)
  const value = BigInt(amountRaw)
  if (decimals === null || decimals === 0) return groupThousands(value.toString())

  const base = 10n ** BigInt(decimals)
  const whole = value / base
  const fraction = (value % base).toString().padStart(decimals, '0').slice(0, maxFractionDigits).replace(/0+$/, '')
  const text = groupThousands(whole.toString())
  if (fraction.length > 0) return `${text}.${fraction}`
  // Truncated to zero but not actually zero: say so instead of showing a misleading "0".
  return whole === 0n && value > 0n ? `<0.${'0'.repeat(maxFractionDigits - 1)}1` : text
}

function groupThousands(digits: string): string {
  return digits.replace(/\B(?=(\d{3})+(?!\d))/g, ',')
}

/** 0x1234…cdef for tight spaces; the full value stays available as a title and to copy. */
export function shorten(value: string, keep = 6): string {
  return value.length <= keep * 2 + 3 ? value : `${value.slice(0, keep)}…${value.slice(-4)}`
}

export function formatDateTime(iso: string, language: 'en' | 'he'): string {
  // Always UTC, labelled: block times are evidence, and a reader in another zone must not misread them.
  return new Intl.DateTimeFormat(language === 'he' ? 'he-IL' : 'en-GB', {
    year: 'numeric',
    month: 'short',
    day: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
    hourCycle: 'h23',
    timeZone: 'UTC',
    timeZoneName: 'short',
  }).format(new Date(iso))
}
