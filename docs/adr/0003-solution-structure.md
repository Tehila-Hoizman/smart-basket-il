# ADR 0003: Solution structure: four layers, a package-free Core, minimal APIs

- **Status:** Accepted
- **Date:** 2026-12-17
- **Stage:** 1 (solution skeleton)
- **Related:** [ADR 0004](0004-schema-management.md) (database schema), [ADR 0005](0005-local-database-setup.md) (local database)

## Context

The system has two entry points, an HTTP API and a scheduled ingestion Worker, that share the same
domain and the same database. CLAUDE.md sets two hard requirements that shape the structure:
- **Every external provider is swappable without code changes.** Business logic must not reference
  a provider SDK (AI or otherwise); it depends only on `Microsoft.Extensions.AI` abstractions and
  on our own interfaces.
- **The code must be explainable line by line** in an interview, so the structure should be
  conventional and the build should be strict.

## Decision

1. **Four projects, references in one direction only:**
   ```
   Api ──┐
         ├──► Infrastructure ──► Core
   Worker┘
   ```
   | Project | Holds | May reference |
   |---|---|---|
   | `src/Core` | Entities (`Chain`, `Store`, `Product`, `ChainItem`, `PriceRecord`, `IngestRun`), and later the interfaces (`IChainParser`, `IProductRetriever`, …) and business logic | **No packages at all** |
   | `src/Infrastructure` | EF Core `DbContext`, entity mappings, migrations; later the chain parsers and AI adapters | Core, EF Core, Npgsql, pgvector |
   | `src/Api` | ASP.NET Core host: endpoints, health checks, logging | Infrastructure |
   | `src/Worker` | Console host for ingestion, run by GitHub Actions | Infrastructure |

   Core is kept package-free on purpose. Entities have no EF attributes (mappings are
   `IEntityTypeConfiguration` classes in Infrastructure), and embeddings are `float[]`, not
   pgvector's type (ADR 0004). If Core ever needs a package, that is a design discussion, not a
   reflex. Hosts wire everything through one method, `AddInfrastructure(connectionString)`.
2. **Minimal APIs, grouped by feature** (`MapGroup("/api/...")`), not controllers. .NET's
   `TypedResults.ServerSentEvents` fits the streamed `/api/match` directly. Stage 1 has only
   `GET /health`.
3. **Strict, shared build settings** in `Directory.Build.props`: `net11.0`, nullable reference
   types, **warnings as errors**, latest analyzers, full ICU globalization (Hebrew).
   `global.json` pins the SDK (11.0.100, newer feature bands allowed).
4. **Central package management** (`Directory.Packages.props`): every NuGet version is set once.
   **Transitive pinning** is on, and EF Core is pinned to 11.0.1: without it, the Npgsql provider
   pulled EF Core 11.0.0 while the Design and health-check packages pulled 11.0.1, so projects ran
   different EF builds.
5. **Tools as local tools:** `dotnet-ef` 11.0.1 is pinned in `dotnet-tools.json`
   (`dotnet tool restore`), so every machine and CI use the same version.
6. **Tests:** xUnit v3 on **Microsoft.Testing.Platform**, opted in via `global.json`. The .NET 11
   SDK no longer runs xUnit v3 through the old VSTest runner. Stage 1 has one integration test
   project; a unit test project arrives in stage 2 with the parsers.
7. **Logging:** Serilog in both hosts, levels from configuration. The Worker uses a bootstrap
   logger so that even startup failures (e.g. a missing connection string) are logged and end
   with exit code 1.

## Alternatives considered

| Alternative | Why not chosen |
|---|---|
| **One project** (API + Worker + data in one) | Fastest start, but nothing would stop business code from calling the database or a provider SDK directly, which is exactly what the swappability requirement forbids. |
| **Full Clean Architecture** (separate Application and Domain projects, MediatR, CQRS) | More ceremony than this domain needs. Core can be split later if it grows; merging projects is harder to explain than splitting them. |
| **Controllers** instead of minimal APIs | Familiar to many reviewers, but more boilerplate, and SSE streaming is more manual. |
| **Package versions in each `.csproj`** | Versions drift between projects; the EF Core mismatch above is the concrete example. |
| **Warnings as errors only in CI** | Then the local build and CI disagree, and warnings pile up locally. |

## Trade-offs

- **Infrastructure will grow large** (EF, parsers, AI adapters). Acceptable for now; it can be split
  by concern later (e.g. `Infrastructure.Ai`) without touching Core.
- **Both hosts reference all of Infrastructure**, so the Worker carries code it does not use, and
  vice versa. A small cost for one registration method and one place to look.
- **Warnings as errors** occasionally blocks a build over something harmless. The fix is to address
  the warning or suppress it with a written reason, never to turn the setting off.
- **Transitive pinning** means pinned packages must be bumped by hand when a direct dependency needs
  a newer version. Restore fails loudly in that case, so it cannot go unnoticed.
