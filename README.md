# Smart Basket IL

Compare the price of a whole grocery basket across Israeli supermarket chains, using the price
files that chains are legally required to publish.

> **Status: early.** Stage 0 (data exploration) is complete. Nothing is built yet apart from a
> small exploration tool (`tools/Inspector`). The API, Worker, database, AI matching and web app
> described below are the **plan**, not working code.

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
| 1 | Solution skeleton, local Postgres + pgvector, first migration, CI | Not started |
| 2 | Data pipeline: per-chain parsers, bulk loading, ingest runs | Not started |
| 3 | Catalog unification: barcode linking, embeddings, model-based matching | Not started |
| 4 | List matching + evaluation (parse → retrieve → rank), baseline measurement | Not started |
| 5 | Angular UI (RTL, streaming) | Not started |
| 6 | Deployment (free tiers) | Not started |
| 7 | Users, saved lists, feedback, admin, promotions, provider comparison | Not started |

What exists today:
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
| Ingestion Worker | .NET console app (`GZipStream` + `XmlReader`, streaming), scheduled with GitHub Actions |
| Database | PostgreSQL + pgvector + pg_trgm, EF Core + Npgsql, binary COPY for bulk loads |
| AI | `Microsoft.Extensions.AI` (`IChatClient`, `IEmbeddingGenerator`), starting with Gemini; the provider is selected per task in configuration |
| Hosting | Free tiers: Neon (Postgres), static hosting (Angular), Render / Azure App Service (API) |

## Design decisions

| ADR | Decision |
|---|---|
| [0001](docs/adr/0001-store-id-from-file-name.md) | The store ID comes from the file name, not the XML header |
| [0002](docs/adr/0002-staleness-from-publication-time.md) | Price staleness is based on the file's publication time |

Each ADR records the context, the decision, the alternatives considered and the trade-offs.

## Running the Inspector

Requires the .NET SDK (the project targets `net11.0`). Sample files are **not** in the repository
(`samples/` is git-ignored). Download them from the chains' official portals into
`samples/<chain>/` first.

```bash
dotnet run --project tools/Inspector -- samples
```

Behind a TLS-intercepting network? See [docs/dev-setup.md](docs/dev-setup.md).
