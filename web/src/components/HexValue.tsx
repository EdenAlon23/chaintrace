import { shorten } from '../utils/format'

/**
 * Addresses and hashes are left-to-right even inside Hebrew text. <bdi dir="ltr"> isolates them,
 * so "0x…" is never reordered by the surrounding right-to-left paragraph.
 */
export function HexValue({ value, short = false }: { value: string; short?: boolean }) {
  return (
    <bdi dir="ltr" className="mono" title={short ? value : undefined}>
      {short ? shorten(value) : value}
    </bdi>
  )
}
