# Smart Basket IL

[![CI](https://github.com/Tehila-Hoizman/smart-basket-il/actions/workflows/ci.yml/badge.svg)](https://github.com/Tehila-Hoizman/smart-basket-il/actions/workflows/ci.yml)

Compare the price of a whole grocery basket across Israeli supermarket chains, using the price
files that chains are legally required to publish.

> **Status: early.** Stages 0 (data exploration) and 1 (solution skeleton) are complete: the
> solution, the database schema with its first migration, integration tests and CI exist. Price
> ingestion, AI matching and the web app described below are still the **plan**, not working code.

## What it will do

1. You type a free-text shopping list, usually in Hebrew ("חלב, 2 ק"ג עגבניות, פסטה"), and pick a
   city.
2. Each line is matched to a real product in each chain's catalog. Every match has a confidence
   score, and low-confidence lines offer 3 alternatives to choose from.
3. You get a table of stores sorted by total basket price. Each price shows when it was last
   published, and missing items are listed.

**Data:** only the official price-transparency files (Israel's Food Act, 2014): `PriceFull`,
`Price`, `PromoFull`, `Promo` and `Stores` XML files. No scraping of shopping websites.

**MVP scope:** three chains (Shufersal, Rami Levy, Carrefour) and one city (Jerusalem).

## Current status

| Stage | Description | Status |
|---|---|---|
| 0 | Data exploration: sample files, format analysis, chain selection | ✅ Done |
| 1 | Solution skeleton, local Postgres + pgvector, first migration, CI | ✅ Done |
| 2 | Data pipeline: per-chain parsers, bulk loading, ingest runs | In progress (portal probe, file-name parsing and parser contracts done) |
| 3 | Catalog unification: barcode linking, embeddings, model-based matching | Not started |
| 4 | List matching + evaluation (parse → retrieve → rank), baseline measurement | Not started |
| 5 | Angular UI (RTL, streaming) | Not started |
| 6 | Deployment (free tiers) | Not started |
| 7 | Users, saved lists, feedback, admin, promotions, provider comparison | Not started |

What exists today:
- **The solution skeleton** (`SmartBasket.slnx`, [ADR 0003](docs/adr/0003-solution-structure.md)):
  - `src/Core`: domain entities, the parser contracts (`IChainParser`) and file-name parsing with
    Israel-time conversion, with no package dependencies;
  - `src/Infrastructure`: EF Core + Npgsql + pgvector, entity mappings, and the `InitialSchema`
    migration ([ADR 0004](docs/adr/0004-schema-management.md));
  - `src/Api`: ASP.NET Core minimal API, currently only `GET /health`;
  - `src/Worker`: the ingestion console app, currently only a database check;
  - `tests/IntegrationTests`: 7 tests against a real PostgreSQL. They cover the schema,
    the pgvector round trip, price idempotency and `/health`.
  - `tests/UnitTests`: fast tests with no database: file names and the Israel-time rules
    (including both clock-change hours), on Windows and Linux.
- **CI** ([`.github/workflows/ci.yml`](.github/workflows/ci.yml)): build with warnings as errors,
  a check for missing migrations, and the tests against a PostgreSQL 18 + pgvector container.
- **[`tools/Inspector`](tools/Inspector/Program.cs)**: a .NET console tool that streams each price
  file and reports:
  - its compression (gzip / ZIP / plain) and encoding;
  - its element tree;
  - its repeating item element (auto-detected vs. expected), with sample items;
  - how many barcodes are not 13 digits.
- **[Data source analysis](docs/data-sources.md)**: what the real files look like, and what will
  make ingestion tricky.
- **Architecture decision records** (below).

## Key findings so far

From [docs/data-sources.md](docs/data-sources.md):
- The three chains share **one XML schema** for prices and promotions. Only the access method
  differs: two public portals and one that requires a login.
- `Price` "delta" files are **not reliable change sets**:
  - they can be full snapshots;
  - they repeat unchanged items;
  - they can contain duplicates.

  Every price is compared with the last stored one before insert.
- Carrefour's XML `StoreID` is an internal code that doesn't match the real store ID
  ([ADR 0001](docs/adr/0001-store-id-from-file-name.md)).
- Item-level `PriceUpdateTime` goes back to 2013, so freshness comes from the file's publication
  time instead ([ADR 0002](docs/adr/0002-staleness-from-publication-time.md)).

## Planned tech stack

| Layer | Technology |
|---|---|
| Frontend | Angular + Angular Material, full RTL / Hebrew |
| API | ASP.NET Core Web API (.NET) |
| Ingestion Worker | .NET console app (`GZipStream` + `XmlReader`, streaming), run on a host in Israel, because one portal blocks foreign addresses ([ADR 0006](docs/adr/0006-worker-location.md)) |
| Database | PostgreSQL + pgvector + pg_trgm, EF Core + Npgsql, binary COPY for bulk loads |
| AI | `Microsoft.Extensions.AI` (`IChatClient`, `IEmbeddingGenerator`), starting with Gemini; the provider is selected per task in configuration |
| Hosting | Free tiers: Neon (Postgres), static hosting (Angular), Render / Azure App Service (API) |

## Design decisions

| ADR | Decision |
|---|---|
| [0001](docs/adr/0001-store-id-from-file-name.md) | The store ID comes from the file name, not the XML header |
| [0002](docs/adr/0002-staleness-from-publication-time.md) | Price staleness is based on the file's publication time |
| [0003](docs/adr/0003-solution-structure.md) | Four layers with a package-free Core, minimal APIs, central package versions |
| [0004](docs/adr/0004-schema-management.md) | EF Core migrations with snake_case names; the first schema's rules (store key, idempotent prices) |
| [0005](docs/adr/0005-local-database-setup.md) | Local PostgreSQL 18 + pgvector in WSL 2 (Docker Desktop is not available); a service container in CI |
| [0006](docs/adr/0006-worker-location.md) | The Worker runs in Israel, on one host for all chains (Carrefour blocks foreign addresses); WSL timer in development, production host in stage 6 |
| [0007](docs/adr/0007-parser-design-and-israel-time.md) | One parser per chain from shared streaming readers; strict file-name parsing; explicit rules for Israel's clock-change hours |

Each ADR records the context, the decision, the alternatives considered and the trade-offs.

## Local setup

Prerequisites:
- the .NET SDK 11.0.100 or later in the 11.0 line (pinned in `global.json`);
- PostgreSQL 18 with the `vector` and `pg_trgm` extensions. This machine runs it in WSL 2; the
  full setup and the reasons are in [docs/dev-setup.md §4](docs/dev-setup.md#4-local-postgresql-in-wsl-2)
  and [ADR 0005](docs/adr/0005-local-database-setup.md).

1. **Connection strings** go in User Secrets, never in git. See
   [dev-setup.md §4.7](docs/dev-setup.md#47-connection-strings).
2. **Create the schema:**
   ```bash
   dotnet tool restore
   dotnet ef database update --project src/Infrastructure --startup-project src/Api
   ```
3. **Build, test and run:**
   ```bash
   dotnet build                          # warnings are errors
   dotnet test                           # integration tests, against the "_test" database
   dotnet run --project src/Api          # then: GET http://localhost:5227/health
   dotnet run --project src/Worker       # logs "Database reachable. Pending migrations: 0"
   ```

## Running the Inspector

Requires the .NET SDK (the project targets `net11.0`). Sample files are **not** in the repository
(`samples/` is git-ignored). Download them from the chains' official portals into
`samples/<chain>/` first.

```bash
dotnet run --project tools/Inspector -- samples
```

Behind a TLS-intercepting network? See [docs/dev-setup.md](docs/dev-setup.md).
