import { Navigate, Route, Routes } from 'react-router'
import { AppShell } from './components/AppShell'
import { RequireAuth } from './components/RequireAuth'
import { LoginPage } from './pages/LoginPage'
import { LookupPage } from './pages/LookupPage'
import { NotFoundPage } from './pages/NotFoundPage'

/** Routes without a router, so tests can mount them in a MemoryRouter at any URL. */
export function AppRoutes() {
  return (
    <Routes>
      <Route element={<AppShell />}>
        <Route path="/login" element={<LoginPage />} />
        <Route element={<RequireAuth />}>
          <Route path="/" element={<Navigate to="/lookup" replace />} />
          <Route path="/lookup" element={<LookupPage />} />
        </Route>
        <Route path="*" element={<NotFoundPage />} />
      </Route>
    </Routes>
  )
}
