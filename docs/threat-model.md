# Threat model v1 (STRIDE)

Scope: phase 1 (Ethereum lookup, traces, cases, reports). Method: STRIDE per element of the
[architecture](architecture.md). Each row names the threat, what stops it today, and what is still
open. Reviewed: 22 December 2026.

## Assets

1. Case files: notes, evidence, reports. They are sensitive (they name suspects) and must be
   trustworthy in court.
2. Accounts and sessions: an investigator's identity is part of chain of custody.
3. Secrets: JWT signing key, Etherscan API key, analytics internal token, database password.
4. Availability of the Etherscan quota (100k calls per day on the free tier).

## Trust boundaries

Browser ⇄ API (internet), API ⇄ analytics (internal network, shared token), analytics ⇄ Etherscan
(internet), API ⇄ PostgreSQL (internal), CI ⇄ repository (public).

## Threats

| # | STRIDE | Threat | Mitigation now | Open / next |
|---|---|---|---|---|
| S1 | Spoofing | Password guessing or credential stuffing on `/auth/login`. | Argon2id hashes; lockout after repeated failures; per-IP rate limit on auth; same response and timing for unknown users. | MFA (phase 3). |
| S2 | Spoofing | Stolen access token reused. | 10-minute JWT kept in memory only (not localStorage); refresh token in an HttpOnly, Secure, SameSite=Strict cookie, rotated on use, with reuse detection that revokes the family. | Bind tokens to device (DPoP) if deployed widely. |
| S3 | Spoofing | Someone calls analytics directly, posing as the API. | Shared internal token (16+ chars) on every request; analytics is not published by Compose. | mTLS on Azure (phase 4). |
| T1 | Tampering | A database user edits a note or evidence to change the story. | Triggers refuse UPDATE/DELETE/TRUNCATE; evidence hash check constraint. | An admin can disable triggers. Verify detects it and names the record; phase 3 adds a hash-chained audit log anchored outside the DB. |
| T2 | Tampering | A PDF is edited after it leaves the system. | PDF SHA-256 stored; "Verify a PDF" hashes the file in the browser and looks it up. One changed byte gives no match. | Sign PDFs (PAdES) with an organisational certificate. |
| T3 | Tampering | A lost update: two investigators edit a case at once. | `If-Match` on `xmin`; 412 instead of overwrite. | — |
| T4 | Tampering | Supply-chain: a compromised dependency or Action. | Lock files, Dependabot, Actions pinned by SHA, CodeQL, Trivy, gitleaks. | SBOM and provenance in phase 4. |
| R1 | Repudiation | "I never wrote that note" or "I never issued that report". | Author and time on every note, evidence item and report; reports print who issued them and when. | Hash-chained audit log of every request (phase 3). |
| I1 | Information disclosure | An investigator reads another's case by guessing an id. | Every case route checks visibility and answers 404, not 403; ids are UUIDv7. Integration tests cover it for cases and reports. | Case membership and roles per case (phase 3). |
| I2 | Information disclosure | The Etherscan key leaks through the repo or a cassette. | Key only in `.env`, Actions secrets or a network secret; cassettes strip `apikey` and refuse to save if one remains; gitleaks in CI. | — |
| I3 | Information disclosure | XSS steals data from the page. | React escaping; strict CSP (`script-src 'self'`, no inline styles), checked by the e2e test on every run. | — |
| I4 | Information disclosure | A PDF that someone uploads to check leaks to the server. | Only the SHA-256 is sent; the file never leaves the browser. | — |
| D1 | Denial of service | A huge trace exhausts the Etherscan quota or the database. | Fan-out cap 25 per address, depth ≤ 2, record limits per address, token-bucket rate limit (3 calls/s); results marked partial, not silently cut. | Per-user daily quota. |
| D2 | Denial of service | Report generation used as a CPU amplifier. | Requires an authenticated investigator and a case they can see; 60 reports per user per hour. | — |
| E1 | Elevation of privilege | An endpoint is accidentally left public. | Fallback policy requires authentication; a test pins the exact list of anonymous routes. | — |
| E2 | Elevation of privilege | SQL injection. | EF Core with parameters; the few raw queries use interpolated parameters only. | — |

## The threat that worries me most

**T1 by an insider with database rights.** Every application control can be bypassed by someone
who can run `ALTER TABLE ... DISABLE TRIGGER`. Today that is *detected*, not *prevented*: verify
rebuilds the report data and names the record that changed, and the integration test proves it
with exactly this attack. The fix is to keep an append-only hash chain of every write and
publish its head outside the database (for example, to a write-once store), so a rewrite would
have to forge history in two places.

## OWASP ASVS L2: where phase 1 stands

| Chapter | Status |
|---|---|
| V2 Authentication | Argon2id, lockout, generic errors, rate limit. MFA missing (phase 3). |
| V3 Session management | Short JWT, rotating HttpOnly refresh cookie, CSRF header on refresh, logout revokes. |
| V4 Access control | Deny by default, per-case checks, 404 on others' cases, tested. |
| V5 Validation and encoding | Server-side validation on every DTO, client-side with zod, output escaped. |
| V7 Errors and logging | RFC 9457 problem details, no stack traces in production. Security event log is phase 3. |
| V8 Data protection | No secrets in the repo; HTTPS and HSTS outside development. |
| V12 Files | Only server-generated files are served; uploads are hashed in the browser, not sent. |
| V14 Configuration | Hardened CI, pinned Actions, CSP and security headers in nginx. |
