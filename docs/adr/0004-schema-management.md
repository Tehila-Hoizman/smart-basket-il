# ADR 0004: Schema management with EF Core migrations, and the first schema's key rules

- **Status:** Accepted
- **Date:** 2026-12-17
- **Stage:** 1 (solution skeleton)
- **Related:** [ADR 0001](0001-store-id-from-file-name.md) (store ID), [ADR 0002](0002-staleness-from-publication-time.md) (publication time), [ADR 0003](0003-solution-structure.md) (structure), [ADR 0005](0005-local-database-setup.md) (local database)

## Context

The database is PostgreSQL 18 with `vector` (pgvector) and `pg_trgm`, accessed through EF Core 11
and Npgsql. The schema has to be versioned, reviewable, and identical in three places: the local
database, CI, and Neon. The first migration (`InitialSchema`) also fixes several rules that the
stage 2 ingestion must follow, so they are recorded here.

## Decision

### How the schema is managed
1. **EF Core code-first migrations**, in `src/Infrastructure/Persistence/Migrations`. The generated
   SQL is reviewed (`dotnet ef migrations script`) before it is applied.
2. **Who applies migrations:**
   - **Locally:** the developer, with `dotnet ef database update` (the pinned local tool).
   - **Tests:** the test fixture applies them to the test database, once per run.
   - **Production:** decided in stage 6 (most likely a migration bundle run by CI).
   - **Never the app at startup.** The schema should not change as a side effect of a deploy, and the
     runtime role should not need DDL rights.
3. **CI fails on a forgotten migration:** `dotnet ef migrations has-pending-model-changes`.
4. **snake_case names** through `EFCore.NamingConventions` (`UseSnakeCaseNamingConvention()`):
   `chain_items.raw_name`, `pk_prices`, `ix_stores_city_code`. EF's own table keeps its quoted name,
   `"__EFMigrationsHistory"`.
5. **Extensions** are declared in the model (`HasPostgresExtension`) and emitted as
   `CREATE EXTENSION IF NOT EXISTS`. `vector` needs a superuser, so locally an admin creates it once
   and the statement is a no-op (ADR 0005); in CI and on Neon the migration creates it.
6. **Embeddings are `float[]?` in Core**, converted to pgvector's `Vector` in Infrastructure with a
   value converter and an element-by-element value comparer (arrays are compared by reference by
   default, so EF would miss changes). Core stays free of database packages (ADR 0003).
7. **Enums are stored as text** (`'PriceFull'`, `'Succeeded'`), with check constraints generated from
   the C# enums so the two cannot drift.
8. **Design-time:** `AddInfrastructure` accepts a missing connection string only when EF's design
   tools are running (`EF.IsDesignTime`), so migrations can be created and scripted without a
   database. Everywhere else a missing connection string fails at startup.

### Rules fixed by the first schema
| Rule | Why |
|---|---|
| **`stores` is unique on `(chain_id, store_code)`.** `sub_chain_code` is stored for information only. | In the samples, store codes are unique per chain even across sub-chains: Shufersal has 10 sub-chains and 416 stores, with no store ID reused. Chains also move stores between sub-chains (rebranding); a three-part key would turn that into a "new" store and break its price history. **Stage 2:** log a warning when a store's sub-chain changes. If a future chain reuses store codes across sub-chains, the unique key makes that import fail loudly. |
| **`chains.chain_code`**: the 13-digit ChainId, unique, checked by `^[0-9]{13}$`. | Maps an incoming file to its chain. |
| **`prices.valid_from` = the `published_at` of the file in which the price was first seen.** | ADR 0002. On the first load it means "observed since", not "changed at". |
| **`prices` is unique on `(chain_item_id, store_id, valid_from)`.** | A file ingested twice (a retry after a failure) cannot create duplicate price rows: ingestion is idempotent. **Stage 2:** bulk loading must handle conflicts (e.g. COPY into a staging table, then `INSERT … ON CONFLICT DO NOTHING`), because one duplicate would abort a plain COPY. |
| **Files are processed in `published_at` order per store.** | Otherwise an older file processed later would store an old price as the newest. **Stage 2:** an older file than the newest processed for that store is skipped and logged (`IngestStatus.Skipped`). |
| **`prices.price_update_time`** stores the item's `PriceUpdateTime`. | Displayed only, never used for freshness (ADR 0002). |
| **`ingest_runs`** has `file_type`, a nullable `store_id` (NULL for chain-level `Stores` files) and `finished_at`. | Staleness per store is "newest `published_at` among the store's `Price`/`PriceFull` files" (ADR 0002), backed by the index `(store_id, file_type, published_at DESC)`. `finished_at - started_at` is the ingest duration. |
| **No cascading deletes of price history:** `RESTRICT` on every foreign key into `prices`, `stores` and `chains`. Deleting a product sets `chain_items.product_id` to NULL. | History is the product's core data. |
| **`products.embedding` is `vector(768)`**, with a check that the embedding, `embedding_model` and `embedding_dimensions` are all set or all NULL. | CLAUDE.md: every vector is stored with its model and dimensions. The HNSW index comes in stage 3, with the first embeddings. |
| **`products.barcode` has no unique index yet.** | It waits for the barcode normalization ADR in stage 3: short internal codes are chain-specific and may collide. |
| **`item_code` and `chain_code` are text.** | Identifiers, not numbers: leading zeros matter, and nothing is calculated with them. Store and sub-chain codes are integers: chains pad them inconsistently (sub-chain `6` vs. `001`), so data-sources §2.2 compares IDs as integers. |

### pgvector on EF Core 11
`Pgvector.EntityFrameworkCore` 0.3.0, the newest version, was built for .NET 8 and EF Core 9.
Plugins like this can break between EF major versions, and compiling proves nothing about that. It
was verified by an integration test: a 768-value embedding and a Hebrew name are saved and read back
unchanged, locally and in CI. Similarity queries (cosine distance) are not tested yet; that happens
in stage 3.

## Alternatives considered

| Alternative | Why not chosen |
|---|---|
| **Hand-written SQL scripts (e.g. DbUp), EF only for queries** | Full control, but two sources of truth (scripts and EF model) that can drift. EF migrations still allow raw SQL where needed. |
| **The API migrates itself at startup** | Simple, but risky with several instances, and gives the runtime role DDL rights in production. |
| **Explicit `ToTable` / `HasColumnName` everywhere** | Every name visible in code, but ~50 lines of mapping and easy to miss one. |
| **`Pgvector.Vector` directly in Core** | No converter, but Core would depend on a database library. |
| **Enums as integers** | Smaller, but unreadable in SQL and in the admin screen; the text columns are tiny. |
| **Three-part store key `(chain_id, sub_chain_code, store_code)`** | Not needed by the data, and it breaks history on rebranding (above). |

## Trade-offs

- **The migration class is named `_20261217153659_InitialSchema`** by EF 11's scaffolder (earlier
  versions used `InitialSchema`). Cosmetic; left as generated.
- **`valid_from` on the first load is not the real change time.** Price history before our first
  ingest is unknown; `price_update_time` is shown as context.
- **A unique price index costs a little write speed**, and it makes conflict handling a must in the
  stage 2 bulk loader. In exchange, retries are safe at the database level, not only in code.
- **Sample-based decisions** (store-key uniqueness) rest on one day of three chains. They fail
  loudly, not silently, if a chain behaves differently.
