# ADR 0002: Price staleness is based on the file's publication time

- **Status:** Accepted
- **Date:** 2026-12-17
- **Stage:** 0 (data exploration)
- **Related:** [ADR 0001](0001-store-id-from-file-name.md) (the file name is also the source of the store ID)

## Context

The product must flag prices "not updated for more than 48 hours" and show "when each price was
last updated". Three timestamps are available:

| Timestamp | Source | What it really means |
|---|---|---|
| `PriceUpdateTime` | Per item, inside the XML | When this item's price last **changed**. Values go back to 2013. |
| Fetch time | Our Worker's clock | When **we downloaded** a file. |
| File-name timestamp | `…-<yyyyMMdd>-<HHmmss>.gz` | When the **chain published** the file. |

- `PriceUpdateTime` cannot measure freshness. A price that hasn't changed since 2013 is still
  current if the chain republished it today.
- Fetch time hides the failure we most need to detect. If a chain stops publishing, the newest
  file on the portal stays the same. The Worker keeps downloading it, so fetch time looks fresh
  while the data gets older.

Verification of the file-name timestamp ([data-sources.md §2.13](../data-sources.md)):
- **Format:** `yyyyMMdd-HHmmss` in all three chains for `Price`, `PriceFull` and `PromoFull`.
  Shufersal's `Stores` file name is truncated (`20261216-020`).
- **Time zone:** Israel local time with no offset. This is confirmed for Rami Levy: the name time
  read as UTC would be later than the download. It is very likely for Carrefour and consistent
  for Shufersal. A live check of both is still open.
  - **Update 2026-12-17:** the live check confirmed **Israel local time for all three chains**
    (Shufersal from GitHub Actions, Carrefour from WSL; [data-sources.md §2.13](../data-sources.md)).
    The decision below is unchanged.

## Decision

1. **The 48-hour staleness warning uses `published_at`**, the publication time parsed from the file
   name. Per store, staleness = now − the newest `published_at` among that store's ingested `Price`
   or `PriceFull` files.
2. **Two times are stored for every ingested file** (in `ingest_runs`):
   - `published_at`: from the file name. User-facing: the warning and "prices as of …".
   - `fetched_at`: from the Worker's clock. Operational: Worker health, download latency, and
     the admin screen.
3. **Parsing:** price and promo file names must match `yyyyMMdd-HHmmss` exactly, otherwise the
   file fails loudly. The value is interpreted in **`Asia/Jerusalem`** (with daylight saving
   time) and stored in UTC (`timestamptz`). An ambiguous time at the autumn clock change is
   treated as the earlier instant.
4. `Stores` files take their time from the header (`LastUpdateDate` + `LastUpdateTime`), not
   from the file name.
5. `PriceUpdateTime` is stored for information only. It never drives freshness.

## Alternatives considered

| Alternative | Why not chosen |
|---|---|
| **Fetch time** (`chains.last_fetch_at`) | Looks fresh when a chain stops publishing and we keep re-downloading the old file. This is the exact case the warning exists for. |
| **`PriceUpdateTime`** | Measures when a price changed, not whether the data is current. Most prices would look years "stale". |
| **Time inside the XML** (header or item fields) | Price files have no publication time in their header. Using the latest `LastSaleDateTime` is indirect, and it is empty for items with no recent sales. |
| **HTTP `Last-Modified` from the portal** | Not available from every portal, and it changes if a portal re-uploads or moves files. |

## Trade-offs

- **We depend on the naming convention** (already true for the store ID, ADR 0001). A format
  change fails loudly instead of silently producing wrong times.
- **Time-zone handling is required:** the name has no offset, so a wrong assumption would shift
  every `published_at` by 2–3 hours. That is small against a 48-hour threshold, but visible in
  "prices as of …". The live check in the GitHub Actions test closes this.
- **A chain could publish a file with an up-to-date name but old content.** The rule would call it
  fresh. We accept this risk: nothing in the samples suggests it, and detecting it would mean
  comparing content between files.
- **Storing two timestamps per file** costs almost nothing, and it separates "is the data fresh?"
  (users) from "is the Worker healthy?" (operations).
