import { Navigate, Route, Routes } from 'react-router'
import { AppShell } from './components/AppShell'
import { RequireAuth } from './components/RequireAuth'
import { CasePage } from './pages/CasePage'
import { CasesPage } from './pages/CasesPage'
import { LoginPage } from './pages/LoginPage'
import { LookupPage } from './pages/LookupPage'
import { NotFoundPage } from './pages/NotFoundPage'
import { TracePage } from './pages/TracePage'
import { VerifyPdfPage } from './pages/VerifyPdfPage'

/** Routes without a router, so tests can mount them in a MemoryRouter at any URL. */
export function AppRoutes() {
  return (
    <Routes>
      <Route element={<AppShell />}>
        <Route path="/login" element={<LoginPage />} />
        <Route element={<RequireAuth />}>
          <Route path="/" element={<Navigate to="/lookup" replace />} />
          <Route path="/lookup" element={<LookupPage />} />
          <Route path="/traces/:id" element={<TracePage />} />
          <Route path="/cases" element={<CasesPage />} />
          <Route path="/cases/:id" element={<CasePage />} />
          <Route path="/verify" element={<VerifyPdfPage />} />
        </Route>
        <Route path="*" element={<NotFoundPage />} />
      </Route>
    </Routes>
  )
}
