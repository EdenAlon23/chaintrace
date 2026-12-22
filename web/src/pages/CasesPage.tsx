import { useEffect, useState, type FormEvent } from 'react'
import { Link, useNavigate } from 'react-router'
import { Alert } from '../components/Alert'
import { FormField } from '../components/FormField'
import { TextAreaField } from '../components/TextAreaField'
import { useI18n } from '../i18n/useI18n'
import type { CaseSummaryDto } from '../models'
import { listCases, openCase } from '../services/caseService'
import { formatDateTime } from '../utils/format'
import { caseSchema, fieldErrors } from '../utils/validation'

type List = { state: 'loading' } | { state: 'ready'; items: CaseSummaryDto[]; nextCursor: string | null } | { state: 'failed'; message: string }

export function CasesPage() {
  const { messages, language } = useI18n()
  const t = messages.cases
  const navigate = useNavigate()
  const [list, setList] = useState<List>({ state: 'loading' })
  const [title, setTitle] = useState('')
  const [description, setDescription] = useState('')
  const [errors, setErrors] = useState<{ title?: string; description?: string }>({})
  const [busy, setBusy] = useState(false)
  const [openError, setOpenError] = useState<string | null>(null)

  useEffect(() => {
    let live = true
    void listCases().then((page) => {
      if (!live) return
      setList(page.ok ? { state: 'ready', ...page.value } : { state: 'failed', message: page.reason === 'network' ? messages.errors.network : messages.errors.generic })
    })
    return () => {
      live = false
    }
  }, [messages])

  async function loadMore(cursor: string) {
    const page = await listCases(cursor)
    if (page.ok) setList((previous) => (previous.state === 'ready' ? { state: 'ready', items: [...previous.items, ...page.value.items], nextCursor: page.value.nextCursor } : previous))
  }

  async function onOpen(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const parsed = caseSchema.safeParse({ title, description })
    if (!parsed.success) {
      const keys = fieldErrors<'title' | 'description'>(parsed.error)
      setErrors({
        ...(keys.title ? { title: messages.validation[keys.title] } : {}),
        ...(keys.description ? { description: messages.validation[keys.description] } : {}),
      })
      return
    }
    setErrors({})
    setBusy(true)
    const opened = await openCase(parsed.data.title, parsed.data.description)
    setBusy(false)
    if (opened.ok) void navigate(`/cases/${opened.value.id}`)
    else setOpenError(opened.problem ?? (opened.reason === 'network' ? messages.errors.network : messages.errors.generic))
  }

  return (
    <section aria-labelledby="cases-heading" className="stack">
      <div>
        <h1 id="cases-heading">{t.title}</h1>
        <p className="muted">{t.intro}</p>
      </div>

      {list.state === 'loading' ? (
        <p role="status" className="muted">
          {messages.lookup.searching}
        </p>
      ) : null}
      {list.state === 'failed' ? <Alert tone="error">{list.message}</Alert> : null}
      {list.state === 'ready' ? (
        list.items.length === 0 ? (
          <p className="muted">{t.empty}</p>
        ) : (
          <div className="table-scroll">
            <table>
              <caption className="visually-hidden">{t.title}</caption>
              <thead>
                <tr>
                  <th scope="col">{t.number}</th>
                  <th scope="col">{t.caseTitle}</th>
                  <th scope="col">{t.status}</th>
                  <th scope="col">{t.updated}</th>
                </tr>
              </thead>
              <tbody>
                {list.items.map((item) => (
                  <tr key={item.id}>
                    <th scope="row">
                      <Link to={`/cases/${item.id}`}>
                        <bdi dir="ltr">{item.number}</bdi>
                      </Link>
                    </th>
                    <td>{item.title}</td>
                    <td>{t.statuses[item.status] ?? item.status}</td>
                    <td>
                      <time dateTime={item.updatedAt}>{formatDateTime(item.updatedAt, language)}</time>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )
      ) : null}
      {list.state === 'ready' && list.nextCursor ? (
        <div>
          <button type="button" className="button button-quiet" onClick={() => void loadMore(list.nextCursor!)}>
            {t.loadMore}
          </button>
        </div>
      ) : null}

      <section className="card" aria-labelledby="open-case-heading">
        <h2 id="open-case-heading" className="card-title">
          {t.openTitle}
        </h2>
        <form noValidate onSubmit={(event) => void onOpen(event)} className="stack">
          <FormField label={t.caseTitle} value={title} onChange={(event) => setTitle(event.target.value)} maxLength={200} error={errors.title} />
          <TextAreaField label={t.description} value={description} onChange={(event) => setDescription(event.target.value)} maxLength={4000} error={errors.description} />
          <div>
            <button type="submit" className="button" disabled={busy}>
              {busy ? t.opening : t.open}
            </button>
          </div>
          {openError ? <Alert tone="error">{openError}</Alert> : null}
        </form>
      </section>
    </section>
  )
}
