import { useEffect } from 'react'
import { BrowserRouter } from 'react-router'
import { AppRoutes } from './AppRoutes'
import { I18nProvider } from './i18n/I18nProvider'
import { restoreSession } from './services/authService'

export default function App() {
  // A reload loses the in-memory access token; the HttpOnly refresh cookie may still be valid.
  useEffect(() => {
    void restoreSession()
  }, [])

  return (
    <I18nProvider>
      <BrowserRouter>
        <AppRoutes />
      </BrowserRouter>
    </I18nProvider>
  )
}
