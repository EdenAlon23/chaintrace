import { useState, type FormEvent } from 'react'
import { Navigate, useNavigate, useSearchParams } from 'react-router'
import { Alert } from '../components/Alert'
import { FormField } from '../components/FormField'
import { useI18n } from '../i18n/useI18n'
import { login } from '../services/authService'
import { useAuth } from '../services/useAuth'
import { safeNext } from '../utils/navigation'
import { fieldErrors, loginSchema, type ValidationMessageKey } from '../utils/validation'

export function LoginPage() {
  const { messages } = useI18n()
  const { status } = useAuth()
  const navigate = useNavigate()
  const [params] = useSearchParams()
  const [errors, setErrors] = useState<Partial<Record<'email' | 'password', ValidationMessageKey>>>({})
  const [serverError, setServerError] = useState<string | null>(null)
  const [submitting, setSubmitting] = useState(false)
  const next = safeNext(params.get('next'))

  if (status === 'signedIn') return <Navigate to={next} replace />

  async function onSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const parsed = loginSchema.safeParse({ email: form.get('email'), password: form.get('password') })
    setServerError(null)
    if (!parsed.success) {
      setErrors(fieldErrors<'email' | 'password'>(parsed.error))
      return
    }

    setErrors({})
    setSubmitting(true)
    const result = await login(parsed.data.email, parsed.data.password)
    setSubmitting(false)
    if (result.ok) {
      void navigate(next, { replace: true })
      return
    }
    setServerError(
      result.reason === 'invalid'
        ? messages.auth.invalidCredentials
        : result.reason === 'rateLimited'
          ? messages.auth.tooManyAttempts
          : result.reason === 'network'
            ? messages.errors.network
            : messages.errors.generic,
    )
  }

  return (
    <section className="narrow" aria-labelledby="login-heading">
      <h1 id="login-heading">{messages.auth.signInTitle}</h1>
      {serverError ? <Alert tone="error">{serverError}</Alert> : null}
      <form noValidate onSubmit={(event) => void onSubmit(event)} className="stack">
        <FormField
          label={messages.auth.email}
          name="email"
          type="email"
          autoComplete="username"
          inputMode="email"
          ltr
          required
          error={errors.email ? messages.validation[errors.email] : undefined}
        />
        <FormField
          label={messages.auth.password}
          name="password"
          type="password"
          autoComplete="current-password"
          required
          error={errors.password ? messages.validation[errors.password] : undefined}
        />
        <button type="submit" className="button" disabled={submitting} aria-busy={submitting}>
          {submitting ? messages.auth.submitting : messages.auth.submit}
        </button>
      </form>
    </section>
  )
}
