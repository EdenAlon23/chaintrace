import { useEffect, useState, type FormEvent } from 'react'
import { useSearchParams } from 'react-router'
import { AddressSummary } from '../components/AddressSummary'
import { Alert } from '../components/Alert'
import { FormField } from '../components/FormField'
import { TransactionSummary } from '../components/TransactionSummary'
import { useI18n } from '../i18n/useI18n'
import { lookup, type LookupOutcome } from '../services/lookupService'
import { lookupSchema } from '../utils/validation'

type View = { state: 'idle' } | { state: 'loading' } | { state: 'done'; outcome: LookupOutcome }

interface Answer {
  query: string
  outcome: LookupOutcome
}

/**
 * The query lives in the URL (?q=), so a lookup can be bookmarked, shared with a colleague and
 * revisited with the back button. The page reacts to the URL; the form only changes it.
 */
export function LookupPage() {
  const { messages } = useI18n()
  const t = messages.lookup
  const [params, setParams] = useSearchParams()
  const query = params.get('q') ?? ''
  const [input, setInput] = useState(query)
  const [inputError, setInputError] = useState<string | undefined>(undefined)
  const [answer, setAnswer] = useState<Answer | null>(null)
  const parsedQuery = lookupSchema.safeParse({ query })
  const canonical = parsedQuery.success ? parsedQuery.data.query : null

  // The view is derived from the URL and the last answer; only the fetch is a side effect.
  const view: View =
    canonical === null ? { state: 'idle' } : answer?.query === canonical ? { state: 'done', outcome: answer.outcome } : { state: 'loading' }

  useEffect(() => {
    if (canonical === null) return
    let current = true // a slower earlier response must not overwrite a newer one
    void lookup(canonical).then((outcome) => {
      if (current) setAnswer({ query: canonical, outcome })
    })
    return () => {
      current = false
    }
  }, [canonical])

  function onSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const parsed = lookupSchema.safeParse({ query: input })
    if (!parsed.success) {
      setInputError(messages.validation.lookupInvalid)
      return
    }
    setInputError(undefined)
    setInput(parsed.data.query)
    setParams({ q: parsed.data.query })
  }

  return (
    <section aria-labelledby="lookup-heading" className="stack">
      <div>
        <h1 id="lookup-heading">{t.title}</h1>
        <p className="muted">{t.intro}</p>
      </div>
      <form noValidate onSubmit={onSubmit} className="search-form" role="search">
        <FormField
          label={t.queryLabel}
          name="q"
          value={input}
          onChange={(event) => setInput(event.target.value)}
          placeholder="0x…"
          autoComplete="off"
          spellCheck={false}
          ltr
          error={inputError}
        />
        <button type="submit" className="button" disabled={view.state === 'loading'}>
          {view.state === 'loading' ? t.searching : t.submit}
        </button>
      </form>
      <LookupResult view={view} />
    </section>
  )
}

function LookupResult({ view }: { view: View }) {
  const { messages } = useI18n()
  if (view.state === 'idle') return null
  if (view.state === 'loading') {
    return (
      <p role="status" className="muted">
        {messages.lookup.searching}
      </p>
    )
  }

  const { outcome } = view
  switch (outcome.status) {
    case 'found':
      if (outcome.result.address) return <AddressSummary address={outcome.result.address} />
      if (outcome.result.transaction) return <TransactionSummary transaction={outcome.result.transaction} />
      return <Alert tone="error">{messages.errors.generic}</Alert>
    case 'notFound':
      return <Alert tone="info">{messages.lookup.notFound}</Alert>
    case 'invalid':
      return <Alert tone="error">{messages.validation.lookupInvalid}</Alert>
    case 'network':
      return <Alert tone="error">{messages.errors.network}</Alert>
    case 'error':
      return <Alert tone="error">{messages.errors.generic}</Alert>
  }
}
