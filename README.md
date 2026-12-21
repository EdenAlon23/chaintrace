# ChainTrace

Crypto AML investigation platform. Takes a wallet address or transaction hash, traces fund flows across hops, and exports a court-style case file with chain of custody. Uses public blockchain data only.

Status: phase 1 (Ethereum MVP), day 1 scaffold.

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

## Security in CI

Every pull request runs build and tests for all three services, CodeQL (C#, Python, TypeScript), a Trivy scan of each container image, dependency vulnerability audits (NuGet, pip-audit, npm audit), and a gitleaks secret scan. Dependabot proposes weekly updates. Third-party actions with a history of tag compromise are pinned to a full commit SHA.

## Docs

- [Interview notes](docs/interview-notes.md): concepts behind the project, kept up to date as features land.
