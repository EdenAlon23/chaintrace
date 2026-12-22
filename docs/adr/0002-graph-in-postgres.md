# 0002. Store the fund-flow graph in PostgreSQL and query it with a recursive CTE

Date: 2026-12-21. Status: accepted.

## Context
A trace is a graph: addresses are nodes, transfers are edges. Graph databases (Neo4j) are built for
this, but phase 1 needs at most 2 hops with a fan-out cap of 25, and every other table (cases,
evidence, users) is relational.

## Decision
Keep transfers in an edge table in PostgreSQL. The neighbourhood query is a recursive CTE that
deduplicates with `UNION`, not `UNION ALL` with `CYCLE`, because tracking whole paths made the
working set grow with the number of paths instead of the number of addresses.

## Consequences
- One database to run, back up and secure; transactions span graph and case data.
- Bounded queries (≤ 2 hops, ≤ 25 counterparties) stay fast with indexes on `(from_address_id, block_time)`
  and `(to_address_id, block_time)`.
- Cost: deep path-finding (6+ hops, shortest path across millions of edges) would be slow. If phase
  2 needs it, a read-only graph projection can be added without moving the source of truth.
