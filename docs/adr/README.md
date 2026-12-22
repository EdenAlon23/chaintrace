# Architecture decision records

One file per decision that would be expensive to reverse. Each says what we chose, what we
rejected and why, and what it costs us. Format: context, decision, consequences.

| # | Decision | Status |
|---|---|---|
| [0001](0001-clean-architecture-and-schema-ownership.md) | Clean Architecture in .NET; .NET owns the schema; analytics is stateless | Accepted |
| [0002](0002-graph-in-postgres.md) | Store the fund-flow graph in PostgreSQL and query it with a recursive CTE | Accepted |
| [0003](0003-job-queue-in-postgres.md) | Run traces as jobs in a PostgreSQL table with `SKIP LOCKED` | Accepted |
| [0004](0004-canonical-json-evidence.md) | Freeze evidence as RFC 8785 canonical JSON with SHA-256, append-only | Accepted |
| [0005](0005-recorded-responses-for-tests.md) | Test against recorded real Etherscan responses (cassettes) | Accepted |
| [0006](0006-deterministic-pdf-reports.md) | Deterministic PDF reports with QuestPDF, verified by hash | Accepted, licence caveat |
