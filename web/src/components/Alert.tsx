import type { ReactNode } from 'react'

/** role="alert" for errors (announced at once), role="status" for neutral results (announced politely). */
export function Alert({ tone, children }: { tone: 'error' | 'info'; children: ReactNode }) {
  return (
    <div className={`alert alert-${tone}`} role={tone === 'error' ? 'alert' : 'status'}>
      {children}
    </div>
  )
}
