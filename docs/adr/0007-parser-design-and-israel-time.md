# ADR 0007: Parser design, file-name parsing and Israel local time

- **Status:** Accepted
- **Date:** 2026-12-18
- **Stage:** 2 (data pipeline)
- **Related:** [ADR 0001](0001-store-id-from-file-name.md) (store ID), [ADR 0002](0002-staleness-from-publication-time.md) (publication time), [ADR 0003](0003-solution-structure.md) (package-free Core), [ADR 0004](0004-schema-management.md) (files processed in `published_at` order)

## Context

- The three chains publish **one XML schema** for price files. They differ only in small quirks:
  Carrefour's header `StoreID` is an internal code, Rami Levy fills fields with "לא ידוע", and
  Shufersal's `Stores` file has a `<Chain>` root and is gzipped (data-sources.md §2.1–2.2, §2.6, §2.10).
- CLAUDE.md requires **one parser per chain behind a single `IChainParser` interface**, and
  **streaming** (`GZipStream` + `XmlReader`). The production host may have only **1 GB of RAM**
  (ADR 0006).
- File names carry the store and the publication time (ADR 0001, 0002). The time is **Israel local
  time without an offset**, confirmed for all three chains (data-sources.md §2.13). Israel changes
  its clocks twice a year, so two local hours per year don't map to exactly one instant:

  | 2026 | What happens (tzdata 2026f) | Local hour affected |
  |---|---|---|
  | Fri 27 Mar, 02:00 | Clocks go forward, UTC+2 → UTC+3 | 02:00–02:59:59 **never happens** |
  | Sun 25 Oct, 02:00 | Clocks go back, UTC+3 → UTC+2 | 01:00–01:59:59 **happens twice** |

- Files are processed in `published_at` order per store, and an older file is skipped (ADR 0004).
  So the rule for those two hours decides the **processing order**, and it must be explicit.
- Development runs on Windows; CI and the production Worker run on Linux. Both must convert the same
  way.

## Decision

### 1. One small parser class per chain, built from shared readers
- `IChainParser` is defined in Core (`SmartBasket.Core.Ingestion`). Each chain gets its own
  implementation in Infrastructure, selected by `ChainCode`.
- The XML reading is shared: one price-file reader and one `Stores` reader. A chain's class holds
  **only that chain's quirks** (placeholder values, its `Stores` root element, header checks), so
  every quirk has exactly one place in the code.

### 2. A parser returns an open file: the header first, then the items one at a time
```csharp
Task<IPriceFileReader> OpenPriceFileAsync(Stream content, PublishedFileName fileName, CancellationToken ct);

interface IPriceFileReader : IAsyncDisposable
{
    PriceFileHeader Header { get; }                       // read when the file is opened
    IAsyncEnumerable<PriceItem> ReadItemsAsync(CancellationToken ct);   // streamed, once
}
```
- Memory stays flat whatever the file size (a Rami Levy delta can be a full 12,000-item snapshot).
- The reader owns the stream. Compression and encoding are detected from the content.
- **A file with no items is valid** and yields nothing. Duplicate removal is not the reader's job;
  where it happens is decided with the first parser (stage 2c).
- `Stores` files use the same shape (`IStoresFileReader`). Their publication time comes from the
  XML header, not the file name (Shufersal truncates it there).
- The returned records (`PriceItem`, `StoreRecord`) keep the chains' field names as published
  (`ManufactureName`), with placeholder values already turned into null.

### 3. File names are parsed strictly
- `FileNameParser.Parse` accepts
  `<Type><13-digit ChainId>-<SubChainId>-<StoreId>-<yyyyMMdd>-<HHmmss>[.gz|.xml|.zip]` for
  `Price`, `PriceFull`, `Promo` and `PromoFull`, and `Stores<ChainId>-<SubChainId>-<yyyyMMdd>-<time>`
  (any time digits, since Shufersal truncates them). Anything else throws a `FormatException`
  that says what was expected.
- Only ASCII digits (`[0-9]`, not `\d`, which also matches other scripts' digits). The match must end
  at the end of the string (`\z`, not `$`, which also accepts a trailing newline). The type is
  case-sensitive; the extension is optional, case-insensitive and ignored.
- Sub-chain and store codes become integers (`006` = `6`, ADR 0001). Impossible dates (month 13,
  29 Feb 2027) fail loudly.

### 4. Israel local time → UTC: one answer for every local time
Converted with the IANA zone **`Asia/Jerusalem`** on every OS (`IsraelTime.ToUtc`):

| Local time | Rule | Offset | Reported as |
|---|---|---|---|
| Exists once (all but two hours a year) | Its own offset | +2 winter, +3 summer | `None` |
| **In the skipped spring hour** (27 Mar 2026, 02:00–02:59:59) | **Winter time** | **UTC+2** | `SkippedHour` |
| **In the repeated autumn hour** (25 Oct 2026, 01:00–01:59:59) | **The first occurrence, summer time** | **UTC+3** | `RepeatedHour` |

- **Why winter time in spring:** a name in an hour that doesn't exist most likely comes from a
  publishing server whose clock has not switched yet, which is still on winter time, so +2 is the
  most likely true offset. No real file is dropped.
- **Why the first occurrence in autumn:** names sorted in order across the repeated hour then give
  strictly increasing instants (tested minute by minute, 00:00–03:00). Processing order follows name
  order, as it does on every other day.
- **Every non-`None` result is a warning.** Core has no logging package (ADR 0003), so it does not
  log: it **reports** the issue in `PublishedFileName.PublishedAtIssue`. The Worker logs it
  (Serilog, with the file name) and records it with the ingest run. The shape of ingest warnings is
  decided in stage 2d, together with the store-ID mismatch warning (ADR 0001).
- The same conversion is used for `PriceUpdateTime` inside files (display only).

### 5. The same answers on Windows and Linux
- Linux reads the IANA tz database. Windows maps `Asia/Jerusalem` through ICU to its own
  `Israel Standard Time` rules. ICU is available because `InvariantGlobalization` is off (ADR 0003).
- The unit tests pin the exact 2026 instants, taken from tzdata (`zdump`), including both
  clock-change hours and their edges. The same tests run on Windows (locally) and Linux (CI), so
  each platform is checked against the same expected values.

## Alternatives considered

| Alternative | Why not chosen |
|---|---|
| **One generic parser + a settings record per chain** | The least code, but every quirk becomes a flag in shared code, and it isn't "one parser per chain". |
| **An abstract base parser with overridable steps** | Less repetition, but the chains get coupled through the base class, and they're harder to test one at a time. Composition gives the same reuse. |
| **Return the whole file as a list** | Simpler to test (about 13,000 items is about 10 MB), but it gives up streaming, which CLAUDE.md requires and a 1 GB host needs. |
| **Reject files whose name is in the skipped spring hour** | Strict, but it drops real data over a clock oddity worth at most one hour against a 48-hour threshold. |
| **The second occurrence (winter time) in autumn** | What `TimeZoneInfo.ConvertTimeToUtc` does by default, silently. It keeps name order too, but implicitly; the rule here is explicit, tested and reported. The first occurrence also agrees with ADR 0002's original "earlier instant". |
| **`TimeZoneInfo.ConvertTimeToUtc` as is** | It throws on skipped times and silently picks winter time for repeated ones: no warning, and the behavior is hidden in the framework. |
| **A fixed +02:00 offset** | Wrong for half the year (summer time is +03:00). |
| **NodaTime** (its own embedded tz database) | Identical results on every OS by construction, but Core would need a package (ADR 0003), and BCL `TimeZoneInfo` gives the same answers here, as the tests show. Reconsider if the platforms ever disagree. |

## Trade-offs

- **Autumn: a file from the second 01:xx can be ordered too early.** If a chain publishes at the
  second 01:10 (truly 23:10 UTC), it gets 22:10 UTC. A file from the first 01:50 (22:50 UTC) then
  counts as newer, and the 01:10 file is skipped as older (ADR 0004) and logged. That is one hour a
  year, and the next file corrects the prices.
- **Spring: order can invert across the gap.** Gap names map to 00:00–00:59 UTC, the same range as
  the real 03:00–03:59 that follows. If both exist for one store, a later file can be skipped as
  older. Also one hour a year, also logged.
- **The platforms' time-zone data can drift.** Windows updates its rules through Windows Update and
  Linux through tzdata, possibly at different times. Tests pin past dates, so they don't catch a
  future change in Israel's law. Acceptable: the production Worker runs on Linux only, and Windows
  is a development machine.
- **The contracts are defined before their first implementation.** They may change slightly in 2c,
  when the Shufersal parser is written against them.
