# ChainTrace interview notes

Running file. Each entry: what it is, why it matters to an investigator, how ChainTrace handles it, and a 2-minute "say it out loud" answer. Legal and case facts get verified against primary sources on the day they come up in the learning track; anything marked (to verify) is not yet checked.

---

## 1. Account model vs UTXO model

**What.** Ethereum keeps a global state: every address has a balance, and a transaction moves value from one account to another. Bitcoin has no balances; it has unspent transaction outputs (UTXOs). A transaction consumes whole UTXOs as inputs and creates new outputs, usually one to the recipient and one "change" output back to the sender.

**Why it matters.** On Ethereum, sender and recipient are explicit, so tracing is a graph walk over transfers. On Bitcoin, one transaction can have many inputs and outputs, so you must infer which output is payment and which is change (change heuristics), and which inputs belong to the same person (common-input-ownership heuristic).

**In ChainTrace.** `chains.ledger_model` = `account` or `utxo`, so Services pick the right tracing strategy. Phase 1 is account-model only.

**Say it.** "Ethereum is a bank-ledger model with balances; Bitcoin is a cash model where you spend whole notes and get change. That is why Bitcoin tracing needs heuristics to tell payment from change, and Ethereum mostly does not."

## 2. Peel chain

**What.** A large balance moves through a long sequence of addresses. At each hop a small amount is "peeled" off to a destination (often an exchange deposit address) and the large remainder moves to a fresh address.

**Why it matters.** Classic layering pattern after hacks and ransomware. The small peels are where cash-out happens, so they point to exchanges you can send a records request to.

**Detect.** Long chain of 1-in / 2-out hops, one output much larger than the other, fresh addresses used once, short time between hops. (Phase 2 heuristic.)

**Say it.** "A peel chain is like slicing a salami: the big piece keeps moving to new wallets, the thin slices go to cash-out points. I follow the big piece to see the pattern and the slices to find the exchange."

## 3. Structuring (smurfing)

**What.** Splitting a large amount into many smaller transfers to stay under reporting thresholds or avoid attention.

**Detect.** Many transfers of similar size just under a round threshold, in a short window, from one source or converging on one destination. Distinguish from payroll or exchange batch payouts by regularity and counterparty labels. (Phase 2 heuristic.)

## 4. Mixers

**What.** Services that pool funds from many users and pay out to fresh addresses so the on-chain link between deposit and withdrawal is broken. Custodial mixers hold funds; non-custodial ones (e.g. Tornado Cash) use smart contracts and zero-knowledge proofs.

**Why it matters.** A deposit into a mixer is a strong laundering indicator. Tracing through it relies on timing and amount correlation (fixed denominations, deposit-withdrawal timing), which gives probabilities, not proof.

**Legal note.** Tornado Cash was sanctioned by US OFAC in 2022 and later removed from the SDN list in 2025 (to verify exact dates on day 8).

**Say it.** "A mixer breaks the direct link. I can show funds went in, and I can show candidate withdrawals by amount and timing, but I must present those as likelihoods, not certainties."

## 5. Bridges and chain hopping

**What.** A bridge locks or burns an asset on one chain and releases or mints it on another. Chain hopping = moving funds across chains to break single-chain tracing.

**Why it matters.** The trail continues on another chain; you need the bridge's event logs to pair the deposit on chain A with the release on chain B. Large hacks have also targeted bridges themselves (e.g. Ronin, 2022).

**In ChainTrace.** Phase 2 flags known bridge contracts; Etherscan V2's `chainid` lets the same client follow EVM chains.

## 6. OTC desks and money changers

**What.** Over-the-counter brokers trade crypto for fiat or other crypto outside order books, often for large amounts. Money changers (in Hebrew, roughly נותני שירותי מטבע) convert between cash and crypto.

**Why it matters.** They are the bridge between the blockchain and real-world cash. Unlicensed or non-compliant OTC desks are a key laundering channel; licensed ones hold KYC records.

**Israel context.** Crypto service providers are regulated as financial asset service providers (נותן שירות בנכס פיננסי) and are subject to AML obligations; IMPA is the financial intelligence unit (to verify the exact statute names and obligations on day 4).

## 7. KYC exchange attribution

**What.** Regulated exchanges know their customers (KYC). If funds reach an exchange deposit address, the exchange can link it to an identified account, through a lawful records request or court order.

**Why it matters.** This is usually the point where a pseudonymous trail becomes a named person. Deposit addresses are typically unique per customer and get swept to the exchange's hot wallet, which is how they are recognised on-chain.

**Say it.** "My goal in a trace is to reach a regulated exchange. The blockchain gives me the deposit address and time; the exchange, via a lawful request, gives me the identity."

## 8. Chain of custody (שרשרת משמורת)

**What.** A documented record of who collected each piece of evidence, when, how, and every handling since, so the court can trust it was not altered.

**In ChainTrace.** Every API response is stored raw with SHA-256 of the raw bytes and of an RFC 8785 canonical form, plus timestamp, endpoint and collector version. Every graph edge links to the snapshot that proves it. Reports hash their canonical data, and `verify` recomputes it. Phase 3 adds a hash-chained, append-only audit log.

**Say it.** "A hash proves the data has not changed since I hashed it. It does not prove the data was true when I received it. That is why I store the raw response and can re-check any transaction against an independent node."

## 9. Reproducibility of hashes

**Why canonical JSON.** The same data can be serialised in many byte forms (key order, whitespace, number format). RFC 8785 defines one canonical form, so the same inputs always give the same hash, which is what makes a report reproducible.

## 10. Taint analysis methods

FIFO (first in, first out), LIFO, haircut (proportional share of every outgoing transfer), poison (everything touched is tainted). Each gives different answers for the same graph. Pick one, state it in the report, and be able to defend it. (Day 6.)

---

## 11. Integrity rules live in the database too

The C# domain validates addresses, hashes and amounts, and PostgreSQL enforces the same rules with CHECK and UNIQUE constraints (address format, uint256 range, 32-byte digests, one edge per transaction position). Evidence must stay valid even if someone bypasses the application with raw SQL, a migration bug or a future service. Integration tests prove each constraint by attacking it with raw SQL.

**Say it.** "Validation in code is for good errors; constraints in the database are for guarantees."

---

## Architecture answers

- **Why Postgres, not Neo4j, for the graph?** A capped 2-hop trace is thousands of edges; indexed edge tables plus recursive CTEs answer in milliseconds, with one database to secure and back up, and evidence committing atomically with the graph. Neo4j becomes worth it for deep path algorithms over millions of edges.
- **Why amounts as `numeric(78,0)` and strings in JSON?** uint256 has up to 78 decimal digits; `double`, C# `decimal` and JavaScript `number` lose precision.
- **Why `202 Accepted` for traces?** A trace takes tens of seconds under the 3 calls/s limit; long HTTP requests break and show no progress.
- **Why surrogate bigint keys plus a unique natural key?** Joins on 8-byte integers are smaller and faster than on 42-character strings; the unique (chain, address) index still blocks duplicates.
- **Why store the raw response as bytea, not jsonb?** jsonb reorders keys and drops whitespace, so the stored bytes would no longer match the hash of what was received.
- **Why refresh-token rotation with families?** A stolen refresh token used after the real one is detected as reuse, and the whole family is revoked.

---

## 12. Authentication (day 3)

- **Why Argon2id?** It is memory-hard: each guess costs 64 MiB of RAM, so GPU farms lose most of their advantage. OWASP's first choice for password storage. The PHC string stores the parameters, so they can be raised later and old hashes rehashed on the next login.
- **Why short access tokens plus refresh tokens?** A JWT cannot be revoked before it expires, so it lives 10 minutes. The refresh token is revocable because the server stores its hash.
- **Why rotation with families?** Each refresh issues a new token and retires the old one. If a retired token comes back, someone copied it: the whole family is revoked and both the thief and the user must sign in again.
- **Why the access token in memory and the refresh token in an HttpOnly cookie?** XSS cannot read an HttpOnly cookie, and an in-memory token disappears with the tab. SameSite=Strict plus a custom header blocks CSRF on the cookie endpoints.
- **Why identical login errors and a dummy hash for unknown users?** Different messages or response times let an attacker enumerate which emails have accounts.
- **Why a fallback authorization policy?** Secure by default: a new endpoint someone forgets to annotate is closed, not open. A test lists every anonymous endpoint, so opening one is a visible, reviewed change.
- **Why trust X-Forwarded-For only from known networks?** The rate limiter keys on client IP; if anyone could set the header, an attacker would rotate fake IPs to escape the limit.

**Say it.** "A JWT is a signed claim, not a session. I keep it short-lived and put revocation in the refresh layer, where the server keeps state."

---

## 13. Collecting chain data as evidence (days 4–5)

- **Why a raw hash and a canonical hash?** The raw SHA-256 proves exactly which bytes Etherscan sent. The RFC 8785 canonical hash proves which *data* was analysed: re-fetching the same history later gives different bytes (key order, whitespace) but the same canonical hash. Duplicate JSON keys are rejected, because two parsers could read `{"value":"1","value":"999"}` differently.
- **Why ERC-20 from event logs, not `tokentx`?** `tokentx` has no log index. Without the position of a transfer inside its transaction, the same transfer seen from the sender's side and the receiver's side cannot be matched, and the graph would double count it.
- **Why ERC-721 is filtered out?** NFTs emit the same `Transfer` event signature. ERC-20 has three topics and a 32-byte amount in data; ERC-721 indexes the token id as a fourth topic. Mixing them would turn an NFT id into a "token amount".
- **Why `truncated`?** An investigator must never present partial data as complete. If a record cap stops collection, the output says so, and the report will too.
- **Token names are attacker-controlled.** Anyone can deploy a token called "USDT". Identify tokens by contract address, strip control and bidi characters (a right-to-left override can disguise text), and let the UI escape the rest.
- **Rate limiting.** A token bucket of capacity 3 at 3/s still allows 5 calls in one second, so capacity is 1. Writing the tests found a real bug: float rounding left 0.9999999 tokens and a wait too small to move the clock, an infinite loop. Fixed with a tolerance.
- **Secrets in URLs.** Etherscan takes the key only as a query parameter, so any logged URL or exception text leaks it. The client never logs URLs, never chains transport exceptions, and strips the key from every stored request.

**Say it.** "The raw hash proves what I received; the canonical hash proves what I analysed. If someone re-collects the same history, the canonical hash must match mine."

## 14. The trace pipeline (day 6)

**What it does.** An investigator asks for a 2-hop trace from an address or a transaction. The API stores a job and answers 202; a worker collects each address's history through the analytics service, stores it with its evidence, and builds the graph.

**Decisions worth defending.**
- **A Postgres job table, not a message broker.** `SELECT ... FOR UPDATE SKIP LOCKED` lets many workers each take a different row without blocking each other. A lease (`locked_until`) handles crashes: a dead worker's job becomes claimable again. One fewer service to run and secure, and the job and its results commit in the same database.
- **At-least-once means idempotent.** A job can run twice (lease expired mid-run). So every write is `INSERT ... ON CONFLICT`, keyed by the transfer's natural identity (transaction, kind, position), and all of a batch goes in one transaction. Inputs are sorted so concurrent batches take row locks in the same order and cannot deadlock.
- **Conflicts are refused, not overwritten.** If the same transfer comes back with a different amount, something is wrong (a reorg, a bug, tampering). Silently overwriting would destroy the earlier evidence. The batch fails and is retried; the old record stays.
- **Bounded fan-out, honestly reported.** A big exchange wallet has millions of counterparties. Expanding all of them is impossible on a free API, so the top 25 by transfer count are expanded and the graph is flagged partial. A deterministic ranking (count, recency, then address) means the same data always gives the same graph, which a court report needs.
- **404, not 403, for someone else's trace.** 403 would confirm that the id exists. Ids are random GUIDs, and the answer gives nothing away.
- **Retry the transient, stop on the permanent.** An unavailable upstream is retried up to 3 times; an unknown transaction hash will never succeed, so it fails at once.
- **Testing concurrency for real.** A test starts several workers claiming at once on a real PostgreSQL and checks that exactly one gets the job. In-memory databases cannot test locking.

**Say it.** "Every edge in the graph is one transfer, and every transfer points at the raw response it was read from and that response's hash. Run the trace again and you get the same rows plus a second, independent piece of evidence."

## 15. Cases, evidence and the neighbourhood query (day 7)

**What it does.** Investigators search what has been collected, look at an address's 1- or 2-hop neighbourhood, open cases, write notes and pin evidence. Each pinned item is a frozen copy with a SHA-256.

**Decisions worth defending.**
- **Freeze a copy; don't point at live rows.** An address keeps gaining transfers as more data is collected. If evidence were only a reference, the report would change after the fact. So evidence stores the canonical JSON it was hashed from. The copy holds data only, no pin time or user, so the same unchanged data always gives the same hash, and a different hash later proves something changed.
- **One canonical form across two languages.** Python's analytics service and .NET both hash JSON. Both use RFC 8785, and a unit test pins the .NET output to bytes produced by the reference Python library. Key order is by UTF-16 code units: an emoji sorts before a full-width "A", which a naive code-point sort gets wrong.
- **Append-only enforced by the database.** The code never edits notes. Triggers make sure nothing else can either: a bug, a migration or a hand-typed `UPDATE` gets an error. A correction is a new note pointing at the old one, so the history shows both.
- **The database checks the hash.** `CHECK (content_sha256 = sha256(content))` means a row whose content and hash disagree cannot exist.
- **Optimistic concurrency with If-Match.** PostgreSQL's `xmin` changes on every update. GET returns it as an ETag, PATCH must send it back, and EF adds `WHERE xmin = …` to the UPDATE. Two investigators editing at once: the second gets 412 instead of silently overwriting the first. Missing If-Match is 428, so a client cannot skip the check by forgetting it.
- **Neighbourhood CTE: UNION, not CYCLE.** The plan said to use the `CYCLE` clause. In practice `CYCLE` tracks a path per row, so it enumerates every path: a hub with 1,000 counterparties blows up at hop 2. `UNION` (not `UNION ALL`) drops an (address, depth) row already found, so the work is per distinct address per hop, and the depth limit alone ends cycles like A → B → A. Edges between two nodes on the outer ring are left out, because they lie one hop further than asked.
- **Keyset pagination.** `WHERE (block_time, id) < (last_time, last_id)` instead of `OFFSET`. Page 1,000 is as fast as page 1, and rows arriving mid-browse do not shift pages. The cursor is opaque base64, validated on the way in.
- **Hostile text.** Titles and notes are stored without control characters and bidirectional overrides. U+202E can make "gpj.exe" display as "exe.jpg"; in a mixed Hebrew/English UI that matters. HTML escaping is the UI's job at output.

**Say it.** "Evidence is the canonical bytes plus their hash. Download it, run sha256sum, and you get the number printed in the report. The database will not accept a row where those two disagree, and it will not let anyone edit one afterwards."

## 16. The web client: session, contract, RTL (day 8)

**What it does.** Sign in, search for an address or transaction, see what has been collected, in Hebrew or English.

**Decisions worth defending.**
- **Access token in memory, not localStorage.** Any script running on the page can read localStorage, so one XSS bug would leak every session. A memory variable dies with the tab; the HttpOnly refresh cookie, which JavaScript cannot read at all, brings the session back after a reload.
- **Single-flight refresh.** Every refresh rotates the cookie, and the server revokes the whole session if an old cookie is reused (day 3). If ten requests got 401 at once and each refreshed, nine would present a cookie that was already rotated, and the server would treat that as theft and log the user out. One shared refresh promise avoids it.
- **The contract is a file in the repo.** The API's OpenAPI document is committed and the TypeScript types are generated from it. A test compares the running API with the file, so a backend change that would break the frontend fails CI instead of failing in a browser. Making JSON numbers strict on the server also removed "integer or string" from every numeric field in the contract.
- **Open-redirect check.** After sign-in the app returns to `?next=`. Only same-site paths are accepted: `//evil.example` and `https://…` go to the default page instead.
- **The URL holds the search.** `/lookup?q=0x…` can be bookmarked or sent to a colleague, and back/forward works. The page derives what to show from the URL; the only effect is the fetch, guarded so a slow old answer cannot overwrite a newer one.
- **RTL details.** Flipping `dir` is the easy part. Hex strings inside Hebrew text get reordered by the Unicode bidi algorithm unless isolated, so every address and hash is in `<bdi dir="ltr">`. Layout uses `margin-inline-start` etc., so no mirrored CSS is needed.
- **Amounts with BigInt.** uint256 needs 78 digits; a JavaScript number is exact to about 16. Formatting uses BigInt and never shows a non-zero dust amount as "0".

**Say it.** "A stolen localStorage token is a full session; a memory token plus an HttpOnly cookie means XSS can act while the tab is open but cannot walk away with the credentials."

## 17. Trace graph, case pages and end-to-end tests (day 9)

**What it does.** Start a trace from a lookup, watch it run, explore the fund flow as a graph and a table, pin a trace, address or transaction to a case, keep notes with corrections, and download evidence after checking its hash.

**Decisions worth defending.**
- **Polling with back-off, not WebSockets.** A trace takes seconds to minutes and has four states. Polling every 1 s, growing to 5 s, is simple, works through any proxy, and stops by itself on Completed, Failed or a missing trace. A push channel would be justified only when many users watch long jobs at once.
- **Node size by transfer count, not by value.** Adding ETH and USDT needs prices, and a price feed brings in data that is not on the chain and changes over time, which a court report cannot reproduce. Count is exact and log-scaled so a hot wallet does not swallow the screen.
- **The canvas is a picture; the table is the data.** A canvas has no accessible content. The same transfers are in a keyboard-reachable table, and selecting a row or an edge shows the same details panel. The graph library (≈140 kB gzipped) is code-split and loads only on the trace page.
- **Optimistic concurrency, visible to the user.** The edit form sends the version it started from as `If-Match`. If a colleague saved first, the server answers 412, nothing is overwritten, and the page shows the colleague's version with a message. The end-to-end test does exactly this with two browser sessions.
- **Verify evidence in the browser.** The download is hashed with Web Crypto and compared with the hash the case recorded; only a match is offered as a file, named by its hash.
- **A strict CSP finds real problems.** Running the production build under `script-src 'self'; style-src 'self'` exposed two: zod probes `new Function` (turned off with `jitless`), and Cytoscape injects a `<style>` tag (pre-empted, and the one rule moved into our CSS). The test fails on any `securitypolicyviolation` event.
- **End-to-end tests found a contract bug unit tests could not.** The API sent enums as names (`"Open"`) but the OpenAPI document said integers, because the document generator reads a different JSON options object. Mocked component tests passed happily against the wrong types; only a browser talking to the real API showed an empty status badge. Fixed on the server, contract regenerated, and the TypeScript types now say `'Open' | 'Closed'`.
- **Measured, not assumed.** 150 addresses and 300 transfers: first render under 1 s, two frames after pan and zoom ≈20 ms, selecting a transfer ≈150 ms.

**Say it.** "Mocks prove the UI matches my assumptions about the API; an end-to-end test proves the assumptions are true. The first real run found an enum contract mismatch that every unit test had accepted."

## 18. Court reports, verification and the threat model (day 10)

**What it does.** From a case, issue a PDF report in Hebrew or English. Anyone can later check that a PDF is exactly the one issued, and that the case records behind it have not changed since.

**Decisions worth defending.**
- **Two hashes, not one.** The PDF's SHA-256 answers "is this our file?". The hash of the canonical *data* the PDF was drawn from answers "does it still match the records?". A PDF hash alone cannot show which fact changed; the data can be rebuilt from today's records and compared field by field.
- **Deterministic rendering is a feature, not an accident.** Embedded fonts (no system fonts, which differ per machine), fixed PDF dates (the issue time, not "now"), and a stored template version. The same data gives the same bytes, so "re-render and compare" is a real check. Tested in both languages.
- **Detection when prevention runs out.** Triggers stop the application from editing evidence, but a database admin can switch them off. The integration test does exactly that: disables the trigger, changes one transfer amount from 42 to 4200, and verify answers "not valid" and names the evidence item. Honest wording matters: this is *detected*, not *prevented*.
- **The file never leaves the browser.** "Verify a PDF" hashes the upload with Web Crypto and sends only the 64-character hash. A defence lawyer's copy is checked without the server ever seeing it.
- **Bidi is a correctness issue.** A Hebrew report printed "09:00:00 2026-12-01" until dates were wrapped in Unicode left-to-right isolates. In a court document a reversed date or amount is a wrong fact, not a style problem. Free text uses first-strong isolates so an English note keeps its full stop at the end.
- **Read the licence.** QuestPDF's Community licence excludes government agencies since July 2026. Fine for a portfolio; a police deployment needs a paid licence or another renderer behind the same interface. Recorded in ADR 0006.
- **STRIDE as a table, not an essay.** Each row: threat, what stops it today, what is still open. It made two gaps visible and one got fixed on the spot (a rate limit on report generation).

**Real data.** The first recorded Etherscan responses (the Ronin bridge exploiter, March 2022) now run in the tests: 173,600 ETH and 25.5M USDC out of the bridge, exact to the wei. Recording them also found a bug: the recorder decompressed gzip and then passed the gzip header on.

**Say it.** "Which threat in your own tool worries you most?" — "An insider with database rights. My controls detect a rewrite and name the record, and a test proves it; they don't prevent it. The next step is a hash-chained audit log whose head is kept outside the database."
