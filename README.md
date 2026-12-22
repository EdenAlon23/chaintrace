# ChainTrace

Crypto AML investigation platform. Takes a wallet address or transaction hash, traces fund flows across hops, and exports a court-style case file with chain of custody. Uses public blockchain data only.

Status: phase 1 (Ethereum MVP), day 2: chain-data schema.

## Architecture

| Component | Stack | Path |
| --- | --- | --- |
| API | .NET 10 LTS, ASP.NET Core, EF Core, PostgreSQL | `src/` |
| Analytics | Python, FastAPI | `analytics/` |
| Web | React, Vite, strict TypeScript | `web/` |

The .NET solution follows Clean Architecture:

- `ChainTrace.Core`: domain entities and interfaces. No dependencies.
- `ChainTrace.Data`: EF Core `DbContext`, repositories, migrations. The only schema owner.
- `ChainTrace.Services`: business logic against Core interfaces. No direct DB access.
- `ChainTrace.Api`: thin controllers, DI composition root.

`tests/ChainTrace.UnitTests/ArchitectureTests.cs` fails the build if a layer takes a forbidden dependency.

## Run locally

Requirements: Docker with Compose.

```bash
cp .env.example .env        # then fill in the values
docker compose up --build
```

Open http://localhost:8080. Only the web container is published, and only on localhost.

## Develop without Docker

```bash
# API
dotnet test tests/ChainTrace.UnitTests
dotnet test tests/ChainTrace.IntegrationTests   # needs Docker (Testcontainers)

# Analytics
cd analytics && python -m venv .venv && . .venv/bin/activate
pip install -e ".[dev]" && pytest

# Web (the dev server forwards /api to CHAINTRACE_API, default http://localhost:8080)
cd web && npm ci && npm test && npm run dev
```

## Analytics service (Etherscan)

Internal only: reachable from the API on the Compose backend network, every chain endpoint needs `X-Internal-Token`.

| Endpoint | Body | Returns |
|---|---|---|
| `POST /internal/v1/eth/address-activity` | `{ address, fromBlock?, toBlock?, maxRecords?, knownTokenContracts? }` | normalized `transactions`, `transfers`, `assets`, the `snapshots` they came from, `truncated` |
| `POST /internal/v1/eth/transaction` | `{ txHash }` | the same shape for one transaction (tx, receipt logs, internal calls) |

- **Sources:** `txlist` (ETH), `txlistinternal` (ETH moved by contracts), `getLogs` with the ERC-20 `Transfer` topic, once with the address as sender and once as receiver. Logs are used instead of `tokentx` because only logs carry the log index, the stable position of a transfer inside its transaction.
- **Rate limit:** one token bucket per process, 3 calls/s with capacity 1, so no one-second window exceeds the free tier. Rate-limit replies, 429 and 5xx are retried with exponential backoff and jitter (5 attempts).
- **Paging:** 1,000 records per page; past Etherscan's 10,000-record window the query restarts from the last block seen and drops duplicates. `maxRecords` caps each source and sets `truncated: true`, so a report can say the data is incomplete.
- **Evidence:** every response becomes a snapshot: exact bytes (base64), SHA-256 of those bytes, SHA-256 of their RFC 8785 canonical form, the canonical request without the API key, HTTP status and fetch time. Every transaction, transfer and asset lists the snapshots that prove it.
- **Secrets:** the API key is sent only as Etherscan's `apikey` query parameter. It is stripped from snapshots and cassettes, kept out of error messages, and httpx request logging is turned down so the URL never reaches logs.

### Recording real Etherscan responses (cassettes)

Tests replay recorded responses byte for byte, so they need no network, key or quota. To record one (pin `--to-block` so history cannot change):

```bash
cd analytics
export ANALYTICS_INTERNAL_TOKEN=unused ANALYTICS_ETHERSCAN_API_KEY=...   # from your .env, not the command line
python -m app.tools.record_cassette address 0x... --to-block 19000000 --out tests/cassettes/<name>.json
```

## Database

EF Core code-first, PostgreSQL. The schema lives in `src/ChainTrace.Data/Configurations`, migrations in `src/ChainTrace.Data/Migrations`.

```bash
dotnet tool restore
dotnet ef migrations add <Name> --project src/ChainTrace.Data --startup-project src/ChainTrace.Data
dotnet ef migrations script --idempotent --project src/ChainTrace.Data --startup-project src/ChainTrace.Data
```

Compose applies migrations on API startup (`Database__MigrateOnStartup=true`). Production will run them as a separate step.

Integration tests start a Postgres container. Without Docker, point them at any Postgres server and they create and drop their own database:

```bash
CHAINTRACE_TEST_POSTGRES="Host=localhost;Username=postgres;Password=..." dotnet test tests/ChainTrace.IntegrationTests
```

## Authentication

- Passwords: Argon2id (64 MiB, 3 iterations), stored as a PHC string. 12–128 characters.
- Access token: JWT (HS256), 10 minutes, kept in memory by the SPA, sent as `Authorization: Bearer`.
- Refresh token: 32 random bytes in an `HttpOnly; Secure; SameSite=Strict` cookie scoped to `/api/v1/auth`. Only its SHA-256 is stored. Every refresh rotates it; replaying an old one revokes the whole family.
- CSRF: cookie endpoints also require `X-Requested-With: ChainTrace`, which a cross-site form cannot send.
- Login errors are identical for unknown users and wrong passwords; 5 failures lock the account for 15 minutes; auth endpoints are rate-limited per IP.
- Every endpoint requires authentication unless marked `[AllowAnonymous]`; a test pins that list. Creating users is Admin-only.
- The first admin comes from `BOOTSTRAP_ADMIN_EMAIL` / `BOOTSTRAP_ADMIN_PASSWORD` and is created only when no users exist.

## Traces

`POST /api/v1/traces` (Investigator or Admin) takes a seed address or transaction hash, a depth of 1–2 hops, a fan-out cap of 1–25 and an optional block range. It answers `202 Accepted` at once; a background worker does the work.

- **Queue.** Jobs live in `trace_jobs`. A worker claims one with `FOR UPDATE SKIP LOCKED`, so several API instances never run the same job, and holds a 15-minute lease. A crashed worker's job is claimed again when the lease runs out. A job is tried 3 times, then marked failed with a message that never contains upstream detail beyond the analytics service's own error.
- **Expansion.** Breadth-first from the seed. Each address's counterparties are ranked by number of transfers, then most recent transfer, then address, and only the top 25 are expanded. When anything is cut (fan-out cap, a truncated Etherscan window), the trace is marked `isPartial`, which the report must show.
- **Idempotent ingestion.** Every collected record is upserted in one database transaction: re-running a trace reuses the same transfer rows and adds the new snapshot as extra evidence. A transfer that comes back with different data is refused as a conflict instead of being overwritten.
- **Evidence.** Each graph edge is one transfer and lists the snapshots (raw response + SHA-256) it was read from.
- **Privacy.** `GET /api/v1/traces/{id}` and `/graph` answer 404, not 403, for someone else's trace, so ids cannot be probed. Admins see all traces. Creating traces is rate-limited per user (`RateLimiting__TracesPerHour`, default 30).
- Set `Tracing__WorkerEnabled=false` to run an API instance that only serves requests.

## Cases and chain views

Chain views read only data ChainTrace has already collected; a trace is what fetches new data.

- `GET /api/v1/lookup/{address-or-tx}`: one search box. 404 means nothing stored yet.
- `GET /api/v1/addresses/{address}`: activity window and per-asset totals over stored data.
- `GET /api/v1/addresses/{address}/transfers?direction=&asset=&from=&to=&cursor=&limit=`: newest first, keyset-paged (an opaque cursor, stable while new data arrives).
- `GET /api/v1/addresses/{address}/neighborhood?depth=1|2`: a recursive CTE over stored transfers in both directions, capped at 500 nodes and 2000 edges (`truncated` says when).
- `GET /api/v1/transactions/{hash}`: the transaction and every transfer in it. `hasDetails: false` means it is known only from a token event.

Cases (`/api/v1/cases`) belong to whoever opened them; admins see all, others get 404.

- Numbered `CT-<year>-<sequence>` from a database sequence.
- `PATCH` needs `If-Match` with the ETag from `GET`: 428 without it, 412 if someone changed the case since.
- Notes are append-only. A correction is a new note with `correctsNoteId`. Database triggers refuse `UPDATE`, `DELETE` and `TRUNCATE` on notes and evidence.
- `POST /cases/{id}/evidence` pins a completed trace, an address or a transaction. The item is frozen as RFC 8785 canonical JSON and its SHA-256 stored; a check constraint makes PostgreSQL recompute that hash on insert. `GET .../evidence/{id}/content` returns the exact bytes, so `sha256sum` of the download equals `X-Content-SHA256`.
- Closed cases take no new notes or evidence (409) until reopened.

## Web client

React + strict TypeScript, Hebrew (RTL) and English. Folders: `components/` (reusable UI), `pages/`, `services/` (all HTTP and session logic), `models/` (types generated from the API), `i18n/`, `utils/`.

- **Session:** the access token lives only in memory (never `localStorage`, which any injected script can read). The HttpOnly refresh cookie restores the session after a reload; refreshes are single-flight and send `X-Requested-With`.
- **Typed API:** `web/openapi/chaintrace-v1.json` is the API contract; `npm run gen:api` turns it into `src/models/api.generated.ts`, and `openapi-fetch` checks every call against it at compile time. An integration test fails when the API and the committed contract differ; refresh it with `CHAINTRACE_UPDATE_OPENAPI=1 dotnet test --filter OpenApiContractTests`, then `npm run gen:api`.
- **Validation:** zod schemas give instant feedback; the API validates again and is the authority.
- **RTL:** the document's `dir` and `lang` follow the language; CSS uses logical properties; addresses and hashes are wrapped in `<bdi dir="ltr">` so they never reorder inside Hebrew text. Times are shown in UTC and labelled.
- **Accessibility:** labelled fields with errors tied by `aria-describedby`, a skip link, visible focus, 44px touch targets. Tests run axe-core on each page in both languages.
- **Trace view:** `/traces/:id` polls the job (1 s, backing off to 5 s) until it completes, then draws the graph with Cytoscape: concentric rings by hop, node size by log2 of the transfer count (not value: ETH and tokens cannot be added up without prices), edges labelled with amount and asset. The graph library is code-split and loads only on this page. A table of every transfer sits next to the canvas, so keyboard and screen-reader users get the same data.
- **Case pages:** `/cases` lists and opens cases; `/cases/:id` edits with `If-Match` (a stale edit is refused and the latest version is shown), adds notes and corrections (originals never change), and downloads evidence after checking its SHA-256 in the browser.
- **Reports:** each case page issues a PDF report in Hebrew or English, lists issued reports, downloads a PDF only after its SHA-256 matches, and runs verify check by check. `/verify` takes a PDF someone handed you, hashes it in the browser and asks only by hash whether ChainTrace issued it.
- **CSP:** the build runs under `style-src 'self'; script-src 'self'` with no exceptions. Zod's JIT (`new Function`) is off, and Cytoscape's injected `<style>` is pre-empted, so the page reports no violations.

### End-to-end tests

`npm run test:e2e` builds the app, serves `dist/` with the exact headers from `nginx.conf`, proxies `/api` to a running API and drives Chromium through: open a case, add a note and a correction, a conflicting edit from a second session (refused), issue a Hebrew report, download it and verify the downloaded file on `/verify`, a 150-node graph under the real CSP with timing checks, and the Hebrew layout. axe-core runs with colour contrast on, in light and dark mode.

```bash
# API on 127.0.0.1:5099 with a bootstrap admin, and a looser sign-in limit for the test run:
RateLimiting__AuthPermitsPerMinute=200 ASPNETCORE_URLS=http://127.0.0.1:5099 dotnet run --no-launch-profile --project src/ChainTrace.Api
cd web && E2E_EMAIL=admin@local.test E2E_PASSWORD='…' npm run test:e2e
```

The API database must be migrated first (`dotnet ef database update --project src/ChainTrace.Data`). If Playwright's own browser is missing, point it at an installed Chromium with `PLAYWRIGHT_CHROMIUM_PATH`.

Not in CI yet (it needs the API and a database). The trace graph in that test is a synthetic 150-node fixture served by Playwright, because recorded Etherscan responses are not available yet; auth and cases use the real API.

## Reports

`POST /api/v1/cases/{id}/reports {"language": "he" | "en"}` issues a court-style PDF: case header, scope and method, notes with corrections, each evidence item with its hash (trace graph, transfer table, address totals, transaction details), the source responses it cites, chain of custody, and how to verify. Reports are append-only, and the database checks both hashes.

- **Deterministic.** The PDF is drawn from canonical report data (`GET /reports/{id}/data`). Fonts are embedded (Liberation, SIL OFL), system fonts are off and the PDF dates are the issue time, so the same data gives the same bytes.
- **Verifiable.** `POST /reports/{id}/verify` checks the stored data and PDF hashes, re-renders the PDF, and rebuilds the data from today's notes, evidence and sources, naming anything that changed. `GET /reports/by-pdf-hash/{sha256}` answers "did we issue this file?".
- **Licence.** QuestPDF Community covers this project. A government deployment needs a paid licence ([ADR 0006](docs/adr/0006-deterministic-pdf-reports.md)).

Try the whole flow with the [Bruno](https://www.usebruno.com/) collection in `bruno/` (put the password in `bruno/.env`, which git ignores).

## Security in CI

Every pull request runs build and tests for all three services, CodeQL (C#, Python, TypeScript), a Trivy scan of each container image, dependency vulnerability audits (NuGet, pip-audit, npm audit), and a gitleaks secret scan. Dependabot proposes weekly updates. Third-party actions with a history of tag compromise are pinned to a full commit SHA.

## Docs

- [Architecture](docs/architecture.md): components, flows and integrity layers.
- [Threat model](docs/threat-model.md): STRIDE per element, ASVS L2 status, and the threat that worries us most.
- [Architecture decisions](docs/adr/README.md): what we chose, what we rejected, and the cost.
- [Interview notes](docs/interview-notes.md): concepts behind the project, kept up to date as features land.
