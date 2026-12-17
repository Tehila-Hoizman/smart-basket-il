# Project: Smart Grocery Basket Comparison

I'm a full-stack developer building this project to learn and to showcase in job interviews.
It's important that I understand every line, so:
- Work in small stages. At the end of each stage, STOP, explain what you did and why,
  and wait for my approval before continuing.
- Before any significant architectural decision, present 2–3 options with pros and cons
  and let me choose.
- Before executing a stage, show me a short plan for it and wait for my approval.
- Write all code, names, comments and docs in English. Talk to me in English.

## Current status
- Current stage: 2 (data pipeline), in progress. Sub-stages: 2a portal probe (done 2026-12-17),
  2b Core contracts + file-name parsing (done and merged 2026-12-18), 2c Shufersal
  parser (next; plan awaiting approval), 2d database loader, 2e Shufersal downloader + Worker wiring (--chains, WSL
  timer), 2f Carrefour, 2g Rami Levy (Cerberus), 2h CBS locality import.
- Completed in stage 2b (ADR 0007):
  - src/Core/Ingestion: IChainParser, IPriceFileReader / IStoresFileReader (header first, then
    items streamed as IAsyncEnumerable), PriceItem / PriceFileHeader / StoreRecord,
    FileNameParser (strict; Stores time from the header), IsraelTime (Asia/Jerusalem on every OS).
  - Clock-change rules: skipped spring hour → winter time UTC+2 (SkippedHour); repeated autumn
    hour → first occurrence, summer time UTC+3 (RepeatedHour). Core reports the issue in
    PublishedFileName.PublishedAtIssue; the Worker must log it and record it with the ingest run
    (2d/2e).
  - tests/UnitTests (xUnit v3, Core only): 54 tests, pass on Windows and Linux (CI).
  - WSL has no .NET yet; the Worker timer in 2e needs it.
- Completed in stage 2a (portal probe, data-sources.md §2.13–2.15, ADR 0006):
  - .github/workflows/portal-probe.yml (manual only) + .github/scripts/portal-probe.sh. No
    credentials, no TLS bypass.
  - From GitHub Actions: Shufersal and Cerberus reachable; Carrefour blocked (TCP dropped).
  - File-name time zone: Israel local time for all three chains (live check with an explicit
    decision rule: Israel local / UTC / inconclusive).
  - WSL is not intercepted by Netspark: all three portals return 200 with full TLS validation.
  - Carrefour lists files as JS (`const path`, `const files`); download URL
    https://prices.carrefour.co.il/<path>/<name>.
- ADR 0006: one host in Israel runs the Worker for ALL chains (not split by chain); the Worker
  gets a --chains option so a chain can move hosts by configuration only. Development: WSL
  systemd timer, no self-hosted runner. Production host: stage 6, preferred candidate Oracle
  Cloud Always Free in il-jerusalem-1, checks first (Carrefour from Israeli cloud IPs, idle
  reclamation, capacity, home region, card). GitHub Actions keeps CI and the manual probe.
- Stage 1 (solution skeleton) — completed 2026-12-17.
- Completed in stage 1:
  - Local PostgreSQL 18.7 + pgvector 1.0.0 + pg_trgm in WSL 2 Ubuntu (disk on D:), on
    127.0.0.1:5433; databases smartbasket_dev and smartbasket_test; app role smartbasket
    (not a superuser). Docker Desktop does not install on Windows 10 build 19045 (ADR 0005;
    commands, changed WSL settings and how to revert them: docs/dev-setup.md §4).
  - SmartBasket.slnx: src/Core (entities, no packages), src/Infrastructure (EF Core 11 +
    Npgsql + Pgvector.EntityFrameworkCore 0.3.0, mappings, InitialSchema migration),
    src/Api (minimal API, GET /health), src/Worker (database check, exit 0/1),
    tests/IntegrationTests (xUnit v3, 7 tests), tools/Inspector. Central package versions
    with transitive pinning; warnings as errors (ADR 0003).
  - Schema rules (ADR 0004): stores unique on (chain_id, store_code), sub_chain_code
    informational; chains.chain_code (13 digits, unique); prices unique on (chain_item_id,
    store_id, valid_from) for idempotent ingestion; valid_from = file published_at;
    prices.price_update_time display only; ingest_runs has file_type, store_id, finished_at.
  - pgvector 0.3.0 verified on EF Core 11 by a round-trip test (similarity queries: stage 3).
  - Connection strings in User Secrets (Api, Worker, IntegrationTests); tests refuse any
    database whose name does not end in "_test".
  - CI (.github/workflows/ci.yml): pgvector/pgvector:pg18-trixie service container,
    Release build, migrations check, tests. Green on main.
- Completed in stage 0:
  - Sample files from Shufersal, Rami Levy and Carrefour in /samples (one store each).
  - tools/Inspector: console tool that reports container, encoding, element tree, item
    element (auto-detected vs. by file type), sample items and non-13-digit ItemCodes.
  - /docs/data-sources.md: comparison, findings, barcode analysis, size estimate, risks,
    and the recommendation to start with Shufersal, Rami Levy and Carrefour.
  - ADR 0001: the store ID comes from the file name; the XML header StoreID goes to
    stores.internal_code; mismatches are logged in ingest_runs.
  - ADR 0002: staleness is based on published_at from the file name; fetched_at is kept
    for Worker monitoring.
- Decisions:
  - Starting chains: Shufersal, Rami Levy, Carrefour. Netiv Hesed excluded (Cloudflare).
  - MVP city: Jerusalem (CBS locality code 3000; 38 stores).
  - City codes: import the official CBS locality list, no manual lookup.
  - Always compare with the last stored price before inserting (deltas repeat unchanged
    items or are full snapshots); deduplicate items by ItemCode within each file.
  - The 48-hour staleness warning uses published_at, the file-name timestamp
    (yyyyMMdd-HHmmss, Israel local time → converted from Asia/Jerusalem to UTC), not fetch
    time and not PriceUpdateTime. fetched_at is stored too, for Worker monitoring (ADR 0002).
  - PostgreSQL 18 everywhere (WSL, CI image, Neon). Migrations are applied by the developer
    (dotnet ef), by the test fixture, and in production by CI (stage 6), never by the app.
- Open issues (details in /docs/data-sources.md, section 5):
  - Sunday 2026-12-20 morning: re-run of the portal probe (run 50107148332) to recheck Cerberus
    DNS from abroad (informational only; the Worker runs in Israel anyway).
  - Parser tests (2c onward): a Price file with very few items or none must parse cleanly;
    fixtures are small cuts of the real samples, with a README naming each source file.
  - Stage 2 ingestion rules from ADR 0004: process each store's files in published_at order
    (skip and log older files); bulk load must handle the unique price index (e.g. COPY into
    a staging table, then INSERT … ON CONFLICT DO NOTHING); log a warning when a store's
    sub_chain_code changes; import the CBS locality list.
  - Cerberus (Rami Levy) needs login + session cookie; credentials via User Secrets.
  - Barcode normalization (8/12 → 13 digits, short internal codes): ADR in stage 3.
    products.barcode deliberately has no unique index until that ADR decides the rules.
- Update this section at the end of every stage: stage number, what was completed,
  and any open issues.

## What the system does
The user types a free-text shopping list ("milk, 2 kg tomatoes, pasta" – usually in Hebrew)
and picks a city. The system matches each line to a real product in each supermarket
chain's catalog, and shows a table of stores sorted by total basket price.
Each match shows the selected product and a confidence score; low-confidence lines
show 3 alternatives to choose from. Every price shows when it was last updated.

## Data source
Israel's supermarket price-transparency files, which food chains are legally required
to publish (Food Act, 2014):
- File types: PriceFull (full snapshot, several per store per day), Price ("delta"),
  PromoFull, Promo, and Stores (one per chain).
- Price "deltas" are NOT reliable change sets: they can be full snapshots (Rami Levy),
  repeat unchanged items (Carrefour), and contain duplicate items. Always deduplicate by
  ItemCode and compare with the last stored price before inserting.
- All three chains (Shufersal, Rami Levy, Carrefour) share the same XML schema for price
  and promo files. Only the access methods differ: Shufersal and Carrefour are public;
  Rami Levy (Cerberus, url.publishedprices.co.il) requires a login and a session cookie.
  Stores files differ slightly (gzip vs. plain XML, UTF-8 vs. UTF-16, root element).
- Detect compression (gzip / ZIP / plain) and encoding (BOM) from file content, never from
  the extension.
- File names: <Type><ChainId>-<SubChainId>-<StoreId>-<yyyyMMdd>-<HHmmss>.gz (Israel local
  time). The file name is the source of truth for the store ID (ADR 0001) and the
  publication time (ADR 0002).
- Key fields: ItemCode (barcode), ItemName, ManufactureName, Quantity, UnitQty,
  ItemPrice, UnitOfMeasurePrice, PriceUpdateTime.
- The chains' field names contain typos (e.g. ManufactureName, DiscountedPricePerMida,
  bIsWeighted). Use them exactly as published; never "correct" them in parsers.
- Details, real examples and open items: /docs/data-sources.md.
- Do NOT scrape shopping websites. Use only the official transparency files.

## Tech stack (required)
- Frontend: Angular + Angular Material, full RTL and Hebrew support.
- Backend: ASP.NET Core Web API (latest stable .NET).
- Worker: a separate .NET console app that streams and parses the files
  (GZipStream + XmlReader). It runs hourly on one host in Israel for all chains, because
  Carrefour blocks foreign IPs (ADR 0006): a WSL systemd timer during development, the
  production host chosen in stage 6. A --chains option lets a chain move hosts by configuration.
- Database: PostgreSQL + pgvector + pg_trgm, accessed via EF Core + Npgsql +
  Pgvector.EntityFrameworkCore. Use Npgsql binary COPY for bulk loading.
- AI: Microsoft.Extensions.AI (IChatClient / IEmbeddingGenerator), starting with Gemini.
- Everything must run on free tiers: Neon (1 GB), Gemini API free tier, static hosting
  for Angular, Render or Azure App Service free tier for the API.
  Therefore: store price changes only, one city for the MVP, cache AI calls, and handle
  429 errors with retry + exponential backoff.
- Secrets only in User Secrets / environment variables. Never in git.
  Never ask me to paste API keys into the chat; tell me which command to run myself.
- Never disable TLS certificate or revocation checks in code, scripts or CI (no validation
  callbacks returning true, no -k / --insecure / --ssl-no-revoke). Fix the environment instead.
  See /docs/data-sources.md §2.14.

## Core requirement: every external provider is swappable without code changes
- Business logic (Core) never references a provider SDK. It depends only on IChatClient
  and IEmbeddingGenerator from Microsoft.Extensions.AI, and on our own interfaces
  (IProductRetriever, IChainParser, etc.).
- Provider and model are selected in configuration, per task, via the Options pattern:
  "AI": {
    "Parse":        { "Provider": "Gemini", "Model": "...", "Temperature": 0 },
    "Rank":         { "Provider": "Gemini", "Model": "..." },
    "CatalogMatch": { "Provider": "Gemini", "Model": "..." },
    "Embeddings":   { "Provider": "Gemini", "Model": "...", "Dimensions": 768 }
  }
  A single factory builds clients from config. Adding Claude (or any provider) means
  writing one adapter and changing appsettings — no changes to business code.
- Prompts live in versioned files (e.g. /prompts/parse.v1.txt), not as strings in code.
  Every AI result is stored with provider, model and prompt version.
- Structured output: we define and validate the JSON schema in our own code, not by
  relying on a provider-specific feature. Invalid output gets one retry, then is logged
  as a failure.
- Caching, retry/backoff for 429, and cost + latency logging are implemented as
  middleware around IChatClient, so they apply to every provider.
- Embeddings: store model name and dimensions with every vector. Switching embedding
  models is a data migration: compute new vectors side by side, compare with the eval,
  then cut over and drop the old ones.
- The eval tool takes provider and model as parameters, so comparing providers is
  one command.
- Every architectural decision is recorded as a short ADR in /docs/adr
  (context, decision, alternatives considered, trade-offs).

## Suggested solution structure
/src/Api, /src/Worker, /src/Core (domain + interfaces),
/src/Infrastructure (EF, AI adapters, chain parsers),
/web (Angular), /tests, /eval (labeled dataset + runner), /prompts, /docs/adr

## Data model
- chains (id, name, portal_url, last_fetch_at, last_fetch_status)
- stores (id, chain_id, store_code, internal_code, name, city, address, lat, lng)
  — store_code comes from the file name; internal_code is the XML header StoreID,
  informational only (ADR 0001).
- products — the canonical product (id, barcode nullable, canonical_name, brand, unit,
  unit_size, category, embedding vector, embedding_model)
- chain_items (id, chain_id, item_code, raw_name, manufacturer, product_id)
- prices (chain_item_id, store_id, price, unit_price, valid_from, source_file)
  — insert a new row only when the price changes.
- ingest_runs (id, chain_id, file_name, published_at, fetched_at, started_at, rows_read,
  rows_failed, status) — published_at comes from the file-name timestamp and drives the
  48-hour staleness warning; fetched_at is for Worker monitoring (ADR 0002).
- users, shopping_lists, list_items (raw_text, quantity, unit, chosen_product_id)
- match_feedback (raw_text, suggested_product_id, chosen_product_id, created_at)

## AI pipeline
Offline path (after each ingest):
1. Items with the same barcode across chains are linked to one canonical product — no AI.
2. Items without a barcode: embedding → retrieve close candidates → the model decides
   whether it's the same product and returns structured JSON. Each item goes through
   the model only once (results are persisted).

Online path (per shopping list):
1. Parse: the model returns JSON per line (item, quantity, unit, attributes),
   validated against a schema.
2. Retrieve: hybrid search (pg_trgm + pgvector) returns the top 20 candidates.
3. Rank: the model picks the top 3 with a confidence score. The returned IDs are
   verified to exist in the candidate list.
4. Above the confidence threshold the match is auto-selected; below it, the user chooses.
5. Cache frequent lines ("milk", "bread"). Process list lines in parallel.
User free text is passed to the model as data only, separated from instructions,
with protection against prompt injection.

## Evaluation
/eval holds ~150 real, manually labeled lines, plus a CLI runner that reports:
Top-1 accuracy (target 80%), Top-3 recall (target 95%), precision above the confidence
threshold (calibration), cost per list, and p95 latency (target < 10 s for a 15-item list).
Results are saved to a file (with provider, model, prompt version) so runs can be compared.

## API
- POST /api/match — free-text list → per line: match + 3 alternatives + confidence
  (streamed via SSE).
- POST /api/compare — matched products + city → basket price per store + last-updated
  time + missing items.
- GET /api/stores?city=
- GET /api/products/search?q=          (stage 7)
- POST /api/feedback                    (stage 7)
- /api/lists CRUD                       (stage 7)
- GET /api/admin/health — ingest status per chain + matching metrics (stage 7)

## Work stages — STOP at the end of each stage
0. Exploration: download sample files from 3 large chains, document the differences
   in /docs/data-sources.md, and recommend which 3 chains to start with.
1. Solution skeleton: projects, docker-compose for local Postgres with pgvector,
   first migration, basic CI (build + tests). Write the first ADRs.
2. Data pipeline: one parser per chain behind a single IChainParser interface,
   bulk loading, ingest_runs, unit tests against sample files.
3. Catalog unification: barcode linking, then embeddings + model-based matching.
4. List matching + eval: parse, retrieve, rank, the configurable AI layer, and the
   eval runner. First baseline measurement.
5. Angular: input screen, matches screen (with choosing alternatives), results screen.
   RTL and streaming.
6. Deployment: Neon, API hosting, Angular hosting, and the Worker's production host in Israel
   (hourly; ADR 0006: Oracle Cloud Jerusalem preferred, its checks first).
7. Improvements: users, saved lists, feedback, admin screen, simple promotions,
   price-history chart, and a Gemini vs. Claude comparison using the eval.

## Non-functional requirements
- A failed ingest for one chain doesn't block the others. Prices not updated for more
  than 48 hours are flagged with a warning.
- Structured logging (Serilog). Every model call logs provider, model, cost and duration.
- English README with: overview, architecture diagram, local setup, eval results, and a
  "Design decisions & trade-offs" section that links to the ADRs. This is what I'll
  present in interviews.
- Unit tests for parsers and price calculation; integration tests for the API.
