import { NavLink, Outlet } from 'react-router'
import { useI18n } from '../i18n/useI18n'
import { logout } from '../services/authService'
import { useAuth } from '../services/useAuth'
import { LanguageSwitch } from './LanguageSwitch'

export function AppShell() {
  const { messages, format } = useI18n()
  const { status, user } = useAuth()
  return (
    <>
      <a className="skip-link" href="#main">
        {messages.skipToContent}
      </a>
      <header className="top-bar">
        <div className="top-bar-inner">
          <div className="brand">
            <span className="brand-name">{messages.appName}</span>
            <span className="brand-tagline">{messages.tagline}</span>
          </div>
          {status === 'signedIn' ? (
            <nav aria-label={messages.nav.mainLabel} className="main-nav">
              <NavLink to="/lookup">{messages.nav.lookup}</NavLink>
              <NavLink to="/cases">{messages.nav.cases}</NavLink>
              <NavLink to="/verify">{messages.nav.verify}</NavLink>
            </nav>
          ) : null}
          <div className="top-bar-actions">
            <LanguageSwitch />
            {user ? (
              <>
                <span className="signed-in-as">{format(messages.auth.signedInAs, { name: user.displayName })}</span>
                <button type="button" className="button button-quiet" onClick={() => void logout()}>
                  {messages.auth.signOut}
                </button>
              </>
            ) : null}
          </div>
        </div>
      </header>
      <main id="main" className="page" tabIndex={-1}>
        <Outlet />
      </main>
    </>
  )
}
