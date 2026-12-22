import { Link } from 'react-router'
import { useI18n } from '../i18n/useI18n'

export function NotFoundPage() {
  const { messages } = useI18n()
  return (
    <section className="narrow">
      <h1>{messages.errors.notFoundPage}</h1>
      <Link to="/lookup">{messages.errors.backHome}</Link>
    </section>
  )
}
