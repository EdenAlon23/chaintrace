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

# Web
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

## Security in CI

Every pull request runs build and tests for all three services, CodeQL (C#, Python, TypeScript), a Trivy scan of each container image, dependency vulnerability audits (NuGet, pip-audit, npm audit), and a gitleaks secret scan. Dependabot proposes weekly updates. Third-party actions with a history of tag compromise are pinned to a full commit SHA.

## Docs

- [Interview notes](docs/interview-notes.md): concepts behind the project, kept up to date as features land.
