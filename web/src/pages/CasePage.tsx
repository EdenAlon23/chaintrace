import { useEffect, useRef, useState, type FormEvent } from 'react'
import { Link, useParams } from 'react-router'
import { Alert } from '../components/Alert'
import { CaseReports } from '../components/CaseReports'
import { FormField } from '../components/FormField'
import { HexValue } from '../components/HexValue'
import { SelectField } from '../components/SelectField'
import { TextAreaField } from '../components/TextAreaField'
import { useI18n } from '../i18n/useI18n'
import { CaseStatus, EvidenceKind, type CaseDto, type EvidenceDto, type NoteDto } from '../models'
import { addNote, downloadEvidence, getCase, listNotes, updateCase } from '../services/caseService'
import type { Result } from '../services/result'
import { formatDateTime } from '../utils/format'
import { caseSchema, fieldErrors, noteSchema } from '../utils/validation'

type Loaded = { id: string; result: Result<CaseDto> }

export function CasePage() {
  const { id = '' } = useParams()
  const { messages } = useI18n()
  const [loaded, setLoaded] = useState<Loaded | null>(null)
  const [stale, setStale] = useState(false)

  useEffect(() => {
    let live = true
    void getCase(id).then((result) => {
      if (live) setLoaded({ id, result })
    })
    return () => {
      live = false
    }
  }, [id])

  const current = loaded?.id === id ? loaded.result : null
  if (current === null) {
    return (
      <p role="status" className="muted">
        {messages.lookup.searching}
      </p>
    )
  }
  if (!current.ok) {
    return (
      <div className="stack">
        <Alert tone="error">{current.reason === 'notFound' || current.reason === 'invalid' ? messages.caseFile.notFound : messages.errors.generic}</Alert>
        <Link to="/cases">{messages.caseFile.backToCases}</Link>
      </div>
    )
  }

  const item = current.value
  const replace = (next: CaseDto) => setLoaded({ id, result: { ok: true, value: next } })

  async function reloadAfterConflict() {
    const fresh = await getCase(id)
    setLoaded({ id, result: fresh })
    setStale(true)
  }

  return (
    <article aria-labelledby="case-heading" className="stack">
      <CaseHeader
        item={item}
        stale={stale}
        onSaved={(next) => {
          setStale(false)
          replace(next)
        }}
        onConflict={() => void reloadAfterConflict()}
      />
      {item.status === CaseStatus.Closed ? <Alert tone="info">{messages.caseFile.closed}</Alert> : null}
      <Notes caseId={item.id} open={item.status === CaseStatus.Open} />
      <Evidence caseId={item.id} evidence={item.evidence} />
      <CaseReports caseId={item.id} />
    </article>
  )
}

function CaseHeader({ item, stale, onSaved, onConflict }: { item: CaseDto; stale: boolean; onSaved: (next: CaseDto) => void; onConflict: () => void }) {
  const { messages, language } = useI18n()
  const t = messages.caseFile
  const c = messages.cases
  const [editing, setEditing] = useState(false)
  const [title, setTitle] = useState(item.title)
  const [description, setDescription] = useState(item.description)
  const [status, setStatus] = useState<string>(item.status)
  const [errors, setErrors] = useState<{ title?: string; description?: string }>({})
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  function startEditing() {
    setTitle(item.title)
    setDescription(item.description)
    setStatus(item.status)
    setError(null)
    setEditing(true)
  }

  async function onSave(event: FormEvent<HTMLFormElement>) {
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
    // The version the user started editing from: if anyone saved since, the server refuses.
    const result = await updateCase(item.id, item.version, { ...parsed.data, status: status as CaseDto['status'] })
    setBusy(false)
    if (result.ok) {
      setEditing(false)
      onSaved(result.value)
    } else if (result.reason === 'stale') {
      setEditing(false)
      onConflict()
    } else {
      setError(result.problem ?? (result.reason === 'network' ? messages.errors.network : messages.errors.generic))
    }
  }

  return (
    <header className="stack">
      <p className="muted">
        <Link to="/cases">{t.backToCases}</Link>
      </p>
      <h1 id="case-heading">
        <bdi dir="ltr">{item.number}</bdi> · {item.title}
      </h1>
      <p className="status-line">
        <span className={`badge ${item.status === CaseStatus.Open ? 'badge-done' : ''}`}>{c.statuses[item.status]}</span>
        <span className="muted small">
          {t.created} <time dateTime={item.createdAt}>{formatDateTime(item.createdAt, language)}</time>
        </span>
      </p>
      {stale ? <Alert tone="error">{t.stale}</Alert> : null}
      {item.description ? <p className="note-body">{item.description}</p> : null}
      {editing ? (
        <form noValidate onSubmit={(event) => void onSave(event)} className="card stack" aria-label={t.edit}>
          <FormField label={c.caseTitle} value={title} onChange={(event) => setTitle(event.target.value)} maxLength={200} error={errors.title} />
          <TextAreaField label={c.description} value={description} onChange={(event) => setDescription(event.target.value)} maxLength={4000} error={errors.description} />
          <SelectField
            label={c.status}
            value={status}
            onChange={(event) => setStatus(event.target.value)}
            options={[
              { value: CaseStatus.Open, label: c.statuses.Open },
              { value: CaseStatus.Closed, label: c.statuses.Closed },
            ]}
          />
          <div className="row-actions">
            <button type="submit" className="button" disabled={busy}>
              {busy ? t.saving : t.save}
            </button>
            <button type="button" className="button button-quiet" onClick={() => setEditing(false)}>
              {t.cancel}
            </button>
          </div>
          {error ? <Alert tone="error">{error}</Alert> : null}
        </form>
      ) : (
        <div>
          <button type="button" className="button button-quiet" onClick={startEditing}>
            {t.edit}
          </button>
        </div>
      )}
    </header>
  )
}

function Notes({ caseId, open }: { caseId: string; open: boolean }) {
  const { messages, language } = useI18n()
  const t = messages.caseFile
  const [notes, setNotes] = useState<{ caseId: string; result: Result<NoteDto[]> } | null>(null)
  const [body, setBody] = useState('')
  const [correcting, setCorrecting] = useState<NoteDto | null>(null)
  const [error, setError] = useState<string | undefined>(undefined)
  const [busy, setBusy] = useState(false)
  const editor = useRef<HTMLDivElement>(null)

  useEffect(() => {
    let live = true
    void listNotes(caseId).then((page) => {
      if (live) setNotes({ caseId, result: page.ok ? { ok: true, value: page.value.items } : page })
    })
    return () => {
      live = false
    }
  }, [caseId])

  const list = notes?.caseId === caseId && notes.result.ok ? notes.result.value : null
  const correctedIds = new Set((list ?? []).map((note) => note.correctsNoteId).filter((value): value is string => value !== null))

  async function onAdd(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const parsed = noteSchema.safeParse({ body })
    if (!parsed.success) {
      const keys = fieldErrors<'body'>(parsed.error)
      setError(keys.body ? messages.validation[keys.body] : undefined)
      return
    }
    setError(undefined)
    setBusy(true)
    const added = await addNote(caseId, parsed.data.body, correcting?.id)
    setBusy(false)
    if (added.ok) {
      setNotes((previous) => ({ caseId, result: { ok: true, value: [...(previous?.result.ok ? previous.result.value : []), added.value] } }))
      setBody('')
      setCorrecting(null)
    } else {
      setError(added.problem ?? messages.errors.generic)
    }
  }

  function startCorrection(note: NoteDto) {
    setCorrecting(note)
    editor.current?.querySelector('textarea')?.focus()
  }

  return (
    <section className="card stack" aria-labelledby="notes-heading">
      <h2 id="notes-heading" className="card-title">
        {t.notes}
      </h2>
      {notes?.caseId === caseId && !notes.result.ok ? <Alert tone="error">{messages.errors.generic}</Alert> : null}
      {list && list.length === 0 ? <p className="muted">{t.noNotes}</p> : null}
      {list && list.length > 0 ? (
        <ol className="note-list">
          {list.map((note) => (
            <li key={note.id} id={`note-${note.id}`} className={`note ${note.correctsNoteId ? 'note-correction' : ''}`}>
              <p className="note-meta">
                <time dateTime={note.createdAt}>{formatDateTime(note.createdAt, language)}</time>
                {note.correctsNoteId ? (
                  <>
                    {' · '}
                    <a href={`#note-${note.correctsNoteId}`}>{t.correctionOf}</a>
                  </>
                ) : null}
                {correctedIds.has(note.id) ? ` · ${t.corrected}` : null}
              </p>
              <p className="note-body">{note.body}</p>
              {open ? (
                <button type="button" className="button button-quiet" onClick={() => startCorrection(note)}>
                  {t.correct}
                </button>
              ) : null}
            </li>
          ))}
        </ol>
      ) : null}
      {open ? (
        <form noValidate onSubmit={(event) => void onAdd(event)} className="stack">
          <div ref={editor}>
            <TextAreaField
              label={correcting ? t.correctionLabel : t.noteLabel}
              value={body}
              onChange={(event) => setBody(event.target.value)}
              maxLength={10_000}
              error={error}
            />
          </div>
          {correcting ? <blockquote className="note muted small note-body">{correcting.body}</blockquote> : null}
          <div className="row-actions">
            <button type="submit" className="button" disabled={busy}>
              {busy ? t.adding : t.addNote}
            </button>
            {correcting ? (
              <button type="button" className="button button-quiet" onClick={() => setCorrecting(null)}>
                {t.cancel}
              </button>
            ) : null}
          </div>
        </form>
      ) : null}
    </section>
  )
}

function Evidence({ caseId, evidence }: { caseId: string; evidence: readonly EvidenceDto[] }) {
  const { messages, language, format } = useI18n()
  const t = messages.caseFile
  const [checks, setChecks] = useState<Record<string, { tone: 'info' | 'error'; text: string }>>({})

  async function onDownload(item: EvidenceDto) {
    const result = await downloadEvidence(caseId, item)
    let outcome: { tone: 'info' | 'error'; text: string }
    if (!result.ok) {
      outcome = { tone: 'error', text: result.reason === 'network' ? messages.errors.network : messages.errors.generic }
    } else if (!result.value.verified) {
      outcome = { tone: 'error', text: t.mismatch }
    } else {
      outcome = { tone: 'info', text: format(t.verified, { hash: item.contentSha256 }) }
      // Only a verified file is offered to save, named by its hash so copies can be matched later.
      const url = URL.createObjectURL(result.value.blob)
      const link = document.createElement('a')
      link.href = url
      link.download = `evidence-${item.contentSha256}.json`
      link.click()
      URL.revokeObjectURL(url)
    }
    setChecks((previous) => ({ ...previous, [item.id]: outcome }))
  }

  return (
    <section className="card stack" aria-labelledby="evidence-heading">
      <h2 id="evidence-heading" className="card-title">
        {t.evidence}
      </h2>
      {evidence.length === 0 ? (
        <p className="muted">{t.noEvidence}</p>
      ) : (
        <ul className="note-list">
          {evidence.map((item) => (
            <li key={item.id} className="note stack">
              <div>
                <strong>{item.label}</strong> <span className="badge">{t.kinds[item.kind] ?? item.kind}</span>
              </div>
              <dl className="facts">
                <div>
                  <dt>{t.reference}</dt>
                  <dd>
                    {item.kind === EvidenceKind.Trace ? (
                      <Link to={`/traces/${item.reference}`}>
                        <HexValue value={item.reference} />
                      </Link>
                    ) : (
                      <Link to={`/lookup?q=${item.reference}`}>
                        <HexValue value={item.reference} />
                      </Link>
                    )}
                  </dd>
                </div>
                <div>
                  <dt>{t.hash}</dt>
                  <dd>
                    <HexValue value={item.contentSha256} />
                  </dd>
                </div>
                <div>
                  <dt>{t.addedAt}</dt>
                  <dd>
                    <time dateTime={item.addedAt}>{formatDateTime(item.addedAt, language)}</time>
                  </dd>
                </div>
              </dl>
              <div>
                <button type="button" className="button button-quiet" onClick={() => void onDownload(item)}>
                  {t.download}
                </button>
              </div>
              {checks[item.id] ? <Alert tone={checks[item.id]!.tone}>{checks[item.id]!.text}</Alert> : null}
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}
