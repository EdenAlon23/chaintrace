# 0003. Run traces as jobs in a PostgreSQL table with SKIP LOCKED

Date: 2026-12-21. Status: accepted.

## Context
A trace makes tens to hundreds of rate-limited Etherscan calls and takes seconds to minutes. It
cannot run inside an HTTP request. A message broker (RabbitMQ, Azure Service Bus) is the usual
answer, but it adds a service to run and a second place where state lives.

## Decision
`POST /traces` inserts a row. A hosted worker claims jobs with
`SELECT ... FOR UPDATE SKIP LOCKED`, so several workers never take the same job. Attempts and
errors are stored on the row; the client polls with back-off.

## Consequences
- The job and its results commit in the same database; no lost or duplicate messages between a
  broker and the DB.
- Scales to several API instances without coordination.
- Cost: polling the table. At phase 1 volumes this is negligible; at high volume `LISTEN/NOTIFY`
  or a broker can replace the claim step without changing the API.
