# ADR 0001: The store ID comes from the file name, not the XML header

- **Status:** Accepted
- **Date:** 2026-12-17
- **Stage:** 0 (data exploration)

## Context

Every price-transparency file identifies its store in two places:

1. **The file name:** `<Type><ChainId>-<SubChainId>-<StoreId>-<yyyyMMdd>-<HHmmss>.gz`
2. **The XML header:** `<Root><ChainID/><SubChainID/><StoreID/>...`

For Shufersal and Rami Levy the two always agree. For Carrefour they don't:

| File | Store ID in file name | `StoreID` in XML header |
|---|---|---|
| `PriceFull7290055700007-001-467-…` | 467 | 427 |
| `PriceFull7290055700007-001-427-…` | 427 | 233 |
| `PromoFull7290055700007-001-467-…` | 467 | 467 |

Investigation (details in [data-sources.md §2.6](../data-sources.md)):
- Stores 467 and 427 are really different stores. Their `PriceFull` files have 7,531 vs. 8,621
  items and 5,077 shared codes, and only 334 of those have the same price. A file named 467 is
  not a mislabeled copy of store 427's data.
- The portal and the `Stores` file show store 467 as "אלעד קרפור מרקט (4270)" and store 427 as
  "... (2330)". The header `StoreID` in Carrefour price files is that internal code with the last
  digit dropped: 4270 → 427, 2330 → 233.
- The file name's store ID matches the `Stores` file and the portal. The header ID matches only an
  internal code, and Carrefour does not even use it consistently (`PromoFull` uses the real ID).

If we trusted the header, store 467's prices (Elad) would be attached to store 427 (Ashdod),
and the basket comparison would be silently wrong for both stores.

## Decision

1. **The store ID from the file name is the source of truth.** It becomes `stores.store_code` and
   is used for every link between files, the `Stores` file and the `prices` table.
2. **The XML header `StoreID` is stored, but separately**, in a `stores.internal_code` column. It is
   for information and debugging only, and is **never used for linking**.
3. **Every mismatch is logged in `ingest_runs`** with the file name, both IDs and the chain. A
   mismatch is a warning, not a failure: the file is still ingested under the file-name ID. The
   exact shape (a warnings column or a child table) is decided in stage 2.
4. IDs are compared as integers after parsing, so `006` and `6` are equal (Shufersal's `Stores`
   file does not zero-pad `SubChainID`).

## Alternatives considered

| Alternative | Why not chosen |
|---|---|
| **Trust the XML header** (the "official" content of the file) | Wrong for Carrefour price files. It would merge different stores' prices without any error. |
| **Reject files where the IDs disagree** | Safe, but it would drop all Carrefour price data. That's one of our three chains. |
| **Per-chain rule** (file name for Carrefour, header for the others) | More code paths for no gain. The file name is correct for all three chains, and a per-chain rule would hide the mismatch instead of logging it. |
| **Map header → real ID with a lookup table** (427 → 467) | Fragile. It depends on reverse-engineering an undocumented internal code, and the "dropped digit" rule could change at any time. |

## Trade-offs

- **We depend on file-naming conventions.** If a chain renames its files, the parser breaks
  loudly, because no ID can be parsed. That is better than breaking quietly with wrong data.
  Parsing the file name is covered by unit tests.
- **Small extra storage:** one more column on `stores`.
- **Mismatch logs will be noisy for Carrefour** (every price file). That is acceptable: the noise
  documents a known issue. The admin health screen (stage 7) can group these warnings by chain.
- If a chain ever publishes a file name with a wrong store ID while the header is right, this rule
  will choose wrong. The mismatch log is what lets us notice that.
