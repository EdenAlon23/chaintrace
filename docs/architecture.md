# ChainTrace architecture

ChainTrace helps an investigator follow money on a public blockchain and hand a court a report
that anyone can check. It reads only public chain data (Ethereum, through the Etherscan API).

## Components

```
 Browser (React, strict TS)          ASP.NET Core API (.NET 10)                 PostgreSQL
 ─────────────────────────           ──────────────────────────                 ──────────
 Lookup, trace graph, cases,  HTTPS   Controllers (thin) ── Services ── Data ── chain data, traces,
 reports, verify-a-PDF  ───────────▶  JWT + refresh cookie, RBAC     (EF Core)  cases, evidence,
 Web Crypto hashes files              Trace worker (SKIP LOCKED jobs)           reports (append-only)
                                                │ internal token
                                                ▼
                                      Analytics (Python FastAPI) ── Etherscan API V2
                                      rate limit, normalise, raw snapshots + SHA-256
```

| Part | Owns | Why it is separate |
|---|---|---|
| `ChainTrace.Core` | Entities, rules, interfaces. No dependencies. | Rules (append-only notes, evidence hashing) are testable without a database. |
| `ChainTrace.Data` | EF Core context, migrations, repositories, DB triggers. | The schema is code-first and owned by .NET only. |
| `ChainTrace.Services` | Use cases: auth, tracing, cases, reports, PDF rendering. | Business logic never touches `DbContext`. |
| `ChainTrace.Api` | HTTP, auth policies, rate limits, problem details, the trace worker. | Controllers stay thin and are easy to review for access control. |
| `analytics/` | Etherscan client, normalisation, canonical hashing, cassettes. | Python is the better fit for chain-data work; it is stateless and has no database. |
| `web/` | The UI, in Hebrew (RTL) and English. | Types are generated from the API's OpenAPI document, so drift is a compile error. |

## The main flows

1. **Lookup.** The API reads what has been collected for an address or a transaction.
2. **Trace.** `POST /traces` queues a job. The worker claims it with `FOR UPDATE SKIP LOCKED`, asks
   analytics for each address's activity (at most 25 counterparties per address), stores transfers
   and their raw source responses, and marks the trace partial if it hit a limit.
3. **Case.** An investigator opens a case, writes notes (append-only; a correction is a new note) and
   pins evidence. Pinning freezes the data as RFC 8785 canonical JSON with its SHA-256.
4. **Report.** `POST /cases/{id}/reports` builds canonical report data from the case's notes,
   evidence and cited source responses, renders a PDF with QuestPDF, and stores both with their
   SHA-256s. Same data and template give the same bytes.
5. **Verify.** `POST /reports/{id}/verify` re-checks both hashes, re-renders the PDF, and rebuilds the
   data from today's records, naming any note, evidence or source that changed. A received PDF is
   checked by hashing it in the browser and calling `GET /reports/by-pdf-hash/{sha256}`.

## Integrity, layer by layer

| Layer | Mechanism |
|---|---|
| Source response | Raw bytes kept with `sha256` and fetch time (`fetch_snapshots`). |
| Evidence | Canonical JSON frozen at pin time; a DB check constraint enforces `content_sha256 = sha256(content)`. |
| Notes, evidence, reports | DB triggers refuse UPDATE, DELETE and TRUNCATE, whatever code path tries. |
| Report | Data hash and PDF hash stored and checked by the DB; deterministic rendering (embedded fonts, fixed metadata dates). |
| Concurrent edits | `xmin` as ETag with `If-Match`: 428 without it, 412 if stale. |

Phase 3 adds a hash-chained audit log, so that even an administrator who disables the triggers
leaves a trace.

## Decisions

See [`docs/adr`](adr/) and the [threat model](threat-model.md).
