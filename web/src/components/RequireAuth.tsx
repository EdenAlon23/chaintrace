import { Navigate, Outlet, useLocation } from 'react-router'
import { useI18n } from '../i18n/useI18n'
import { useAuth } from '../services/useAuth'

/** Guards signed-in routes. This is UX only: the API checks every request on its own. */
export function RequireAuth() {
  const { status } = useAuth()
  const { messages } = useI18n()
  const location = useLocation()

  if (status === 'unknown') {
    return (
      <p role="status" className="muted">
        {messages.auth.restoring}
      </p>
    )
  }
  if (status === 'signedOut') {
    const next = encodeURIComponent(location.pathname + location.search)
    return <Navigate to={`/login?next=${next}`} replace />
  }
  return <Outlet />
}
