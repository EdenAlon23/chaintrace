# 0001. Clean Architecture in .NET; .NET owns the schema; analytics is stateless

Date: 2026-12-21. Status: accepted.

## Context
Two languages touch the data: C# for the API and Python for chain analytics. If both wrote to the
database, two migration tools would race for one schema, and access rules would live in two places.

## Decision
- .NET is split into Core (entities, rules, interfaces, no dependencies), Data (EF Core and
  repositories), Services (use cases) and Api (thin controllers). Dependencies point inwards.
- Only .NET writes the schema, through EF Core code-first migrations.
- The Python service holds no state. It fetches from Etherscan, normalises and hashes, and returns
  results over HTTP to the API with an internal token.

## Consequences
- Business rules are unit-tested without a database; controllers are short enough to review for
  access control.
- One migration history, one place for authorisation.
- Cost: an HTTP hop between API and analytics, and DTOs on both sides. The hop is internal and
  cheap next to Etherscan's own latency.
