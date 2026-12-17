# Data Sources: Israeli Supermarket Price-Transparency Files

Stage 0 exploration. Sample files were downloaded manually on 2026-12-16 from each chain's own
portal and inspected with `tools/Inspector` (`dotnet run --project tools/Inspector -- samples`).

Samples per chain: one store each, with that store's `PriceFull`, `PromoFull`, one or more `Price`
delta files, and the chain-wide `Stores` file.

| Chain | Store in samples |
|---|---|
| Shufersal | 609, "יש חסד אלעד-ניסים גאון" (sub-chain 6, "יש חסד") |
| Rami Levy | 001, "תלפיות" |
| Carrefour | 467, "אלעד קרפור מרקט" (see the store-ID mismatch in finding 2.6) |

**MVP city: Jerusalem** (CBS locality code `3000`; 38 stores across the three chains). Decided 2026-12-17.

---

## 1. Comparison table

| | Shufersal | Rami Levy | Carrefour |
|---|---|---|---|
| Portal | prices.shufersal.co.il | url.publishedprices.co.il (Cerberus) | prices.carrefour.co.il |
| Access | Public | **Login required** (session cookie) | Public |
| Chain ID | 7290027600007 | 7290058140886 | 7290055700007 |
| Price / Promo files | gzip, UTF-8 with BOM, no XML declaration | same | same |
| Stores file | **gzip**, UTF-8 with BOM, `<?xml encoding="UTF-8"?>`, root **`<Chain>`** | **plain XML, UTF-16 LE** with BOM, root `<Root>` | **plain XML, UTF-16 LE** with BOM, root `<Root>` |
| Price/PriceFull/PromoFull schema | identical | identical | identical |
| Stores in chain | 416 | 99 | 147 |
| Items in sample PriceFull | 6,479 | 12,834 | 7,531 |
| Promotions in sample PromoFull | 806 (1,881 promo items) | 2,652 (13,897 promo items) | 1,824 (8,907 promo items) |
| Price delta in sample | 29 items, 2 KB | **12,854 items, 788 KB** (a full snapshot) | 4–11 items, 0.7–1.1 KB, **repeats unchanged items and contains duplicates** |
| `PriceUpdateTime` format | `2016-11-13T08:33:00` | `2026-04-07T14:32:19.000` | `2025-03-11T10:11:04.000` |
| ItemCodes that aren't 13 digits | 406 (6.3%) | 441 (3.4%) | 398 (5.3%) |
| `ManufactureName = "לא ידוע"` | 0 | **6,228 (49%)** | 0 |
| Weighted items (`bIsWeighted=1`) | 300 | 461 | 427 |

---

## 2. Findings, with real examples

### 2.1 The portals differ in access method, but the XML schema is the same
This is the main finding. All three files were downloaded directly from each chain's own portal,
so the shared structure is real and not the result of an aggregator converting the files.
`Price`, `PriceFull` and `PromoFull` have exactly the same element tree in all three chains.
`Price` and `PriceFull` also share one schema.

```
Root
  ChainID, SubChainID, StoreID, BikoretNo
  Items
    Item
      PriceUpdateTime, ItemCode, LastSaleDateTime, ItemType, ItemName,
      ManufactureName, ManufactureCountry, ManufactureItemDescription,
      UnitQty, Quantity, UnitOfMeasure, bIsWeighted, QtyInPackage,
      ItemPrice, UnitOfMeasurePrice, AllowDiscount, ItemStatus
```

```
Root
  ChainID, SubChainID, StoreID, BikoretNo
  Promotions
    Promotion
      PromotionUpdateTime, AllowMultipleDiscounts, PromotionID, PromotionDescription,
      PromotionStartDateTime, PromotionEndDateTime, PromotionStartHour, PromotionEndHour,
      PromotionDays, RedemptionLimit, MinNoOfItemOffered, ClubID, IsGiftItem,
      AdditionalIsCoupon, AdditionalRestrictions, Remarks
      Groups
        Group
          GroupID, MinPurchaseAmount, DiscountType
          PromotionItems
            PromotionItem
              ItemCode, ItemType, RewardType, MinQty, MaxQty, DiscountRate,
              DiscountedPrice, DiscountedPricePerMida, bIsWeighted
```

**The published field names contain typos**, for example `ManufactureName` (not
`ManufacturerName`), `DiscountedPricePerMida` and `bIsWeighted`. The date field is
`PriceUpdateTime` (not `PriceUpdateDate`). We use the names exactly as published.

**Implication:** one shared parser can handle the item and promotion XML for all three chains.
The per-chain parts are the downloader (access method), the `Stores` file reader, and small
normalizations such as zero-padding and date formats.

### 2.2 The Stores files are the exception
| | Shufersal | Rami Levy / Carrefour |
|---|---|---|
| Compression | gzip | none (`.xml`) |
| Encoding | UTF-8 with BOM | UTF-16 LE with BOM |
| XML declaration | `<?xml version="1.0" encoding="UTF-8"?>` | none |
| Root element | `<Chain>` | `<Root>` |
| `SubChainID` | `6` (not zero-padded) | `001` |

The tree below the root is identical:
`SubChains/SubChain/Stores/Store/{StoreID, BikoretNo, StoreType, StoreName, Address, City, ZIPCode}`.

Real examples:
```xml
<!-- Rami Levy -->
<Store><StoreID>001</StoreID><BikoretNo>6</BikoretNo><StoreType>1</StoreType>
  <StoreName>תלפיות</StoreName><Address>האומן,15</Address><City>3000</City><ZIPCode>9342110</ZIPCode></Store>
<!-- Carrefour (note the double space and the internal code in parentheses) -->
<Store><StoreID>467</StoreID><BikoretNo>8</BikoretNo><StoreType>1</StoreType>
  <StoreName>אלעד קרפור מרקט (4270)</StoreName><Address>בן זכאי 32</Address><City>1309</City><ZIPCode>4080041</ZIPCode></Store>
```

**Implication:** detect compression and encoding from the file content (magic bytes and BOM), never
from the extension. Match the root element by position, not by name. Compare IDs as integers.

### 2.3 `City` is a numeric code, not a name
The `City` field holds the **official CBS locality codes (סמל יישוב)**, for example `3000`, `5000`,
`1309` and `70`:
- Rami Levy "תלפיות" → `3000` (Jerusalem)
- Carrefour "אלעד" → `1309` (Elad)
- Carrefour "אשדוד" → `70` (Ashdod)

The "pick a city" feature needs code → name resolution. **We will import the official CBS
locality list instead of building a manual lookup table.**

Stores per city in the sample `Stores` files:

| City code | Shufersal | Rami Levy | Carrefour |
|---|---|---|---|
| 3000 (Jerusalem) | 23 | 11 | 4 |
| 5000 (Tel Aviv) | 32 | 6 | 23 |
| 4000 (Haifa) | 26 | 4 | 7 |
| 70 (Ashdod) | 13 | 2 | 4 |

### 2.4 File naming
Pattern: `<Type><ChainId>-<SubChainId>-<StoreId>-<yyyyMMdd>-<HHmmss>.gz`

I confirmed against the `Stores` file and the XML header that the **third group is the store ID** and
the second is the sub-chain:
- `PriceFull7290027600007-006-609-20261216-030111.gz` → Shufersal sub-chain `6` ("יש חסד"), store
  `609` ("יש חסד אלעד-ניסים גאון"). The header has `<SubChainID>006</SubChainID><StoreID>609</StoreID>`.
- `PriceFull7290058140886-001-001-20261216-001002.gz` → Rami Levy store `001` ("תלפיות").

Exceptions:
- `Stores` files have no store group: `Stores<ChainId>-000-<yyyyMMdd>-<HHmmss>`. Shufersal's
  time group is truncated: `Stores7290027600007-000-20261216-020.gz` (see 2.13).
- **Carrefour: the file name and the XML header can disagree.** The file name wins (see 2.6).

### 2.5 Store IDs are not sequential
Rami Levy's store IDs start `001 002 003 005 006 ...`, so `004` is missing. Code must never
assume a sequence or derive one ID from another.

### 2.6 Carrefour store-ID mismatch (resolved)
All five Carrefour `Price`/`PriceFull` files are named `...-001-467-...`, but the header says
`<StoreID>427</StoreID>`. The `PromoFull` file for the same name says `<StoreID>467</StoreID>`.
In the `Stores` file, 427 is "קרפור סיטי אשדוד י"ב" and 467 is "אלעד קרפור מרקט", which are two
different stores in different cities.

Resolved by comparing Carrefour's `PriceFull` files for stores 467 and 427 (manual exploration):
- The file named `467` has header `StoreID` 427. The file named `427` has header `StoreID` 233.
- They are really different stores: 7,531 vs. 8,621 items, 5,077 shared codes, and only 334 of
  those have the same price.
- The portal shows store 467 as `(4270)` and store 427 as `(2330)`. These codes also appear in the
  `Stores` file names, for example "אלעד קרפור מרקט (4270)".
- So **Carrefour's header `StoreID` in price files is the portal's internal code with the last
  digit dropped** (4270 → 427, 2330 → 233). It is not the store ID used in file names and in the
  `Stores` file. The overlap with real store IDs is a coincidence.

**Decision** ([ADR 0001](adr/0001-store-id-from-file-name.md)): the store ID from the file name wins.
The header `StoreID` is kept as `internal_code` and never used for linking. Every mismatch is logged
in `ingest_runs`.

### 2.7 Publishing frequency (from manual portal exploration)
- `Price` delta files are published about every hour. The Carrefour samples are from 08:00, 09:00,
  11:00 and 12:00.
- Several `PriceFull` files are published per store per day (around 00:10, 06:00 and 12:00).
  The Worker must pick the latest one.

### 2.8 `Price` "delta" files are not reliable change sets
Two separate patterns:

**a. Rami Levy: the delta can be a full snapshot.** The Rami Levy `Price` file (17:00) has 12,854
items, more than its `PriceFull` (12,834).

**b. Carrefour: deltas repeat unchanged items.** The 08:00 and 09:00 files hold almost the same
items at the same prices:

| ItemCode | Item | 08:00 | 09:00 | 11:00 | 12:00 |
|---|---|---|---|---|---|
| 7290112007131 | פיניש אולטימייט קפסו | 39.90 | 39.90 | **44.30** | 44.30 |
| 1502 | מלפפון | 8.90 | 8.90 | **9.90** | 9.90 |
| 1510 | קישוא | 9.90 | 9.90 | **11.90** | 11.90 |
| 1632 | זוקיני | 9.90 | 9.90 | **12.90** | 12.90 |
| 8005110170300 | שלישיית עגבניות MUTT | — | 19.90 | **21.90** | 21.90 |

The real change (`PriceUpdateTime` = `2026-12-16T10:30:20`) appears only from the 11:00 file on.
After that, the 12:00 file repeats it.

**Implication:** together, these patterns confirm that **we must always compare each price with
the last stored price for that (chain item, store) before inserting**. A new `prices` row is
inserted only when the price actually changed. Being in a `Price` file means nothing by itself.

### 2.9 `PriceUpdateTime` is not a freshness signal
The oldest `PriceUpdateTime` values are `2013-09-30` (Rami Levy), `2013-11-19` (Shufersal) and
`2020-02-17` (Carrefour). It records when the price last changed, not when the file was published.

**Decision** ([ADR 0002](adr/0002-staleness-from-publication-time.md)): the **48-hour staleness
warning uses the file's publication time**, taken from the file-name timestamp
(`yyyyMMdd-HHmmss`, see 2.13). It does **not** use fetch time or `PriceUpdateTime`:
- **Not `PriceUpdateTime`:** a price unchanged since 2013 is perfectly fresh if the chain
  republished it this morning.
- **Not fetch time:** if a chain stops publishing, the Worker keeps downloading the same old
  file. Fetch time would look fresh while the data is stale.

Two times are stored for every ingested file:
- `published_at`: from the file name. Drives the user-facing warning.
- `fetched_at`: when the Worker downloaded it. Used to monitor the Worker itself.

`PriceUpdateTime` is stored only as information.

### 2.10 Placeholder values and formatting noise
- `"לא ידוע"` ("unknown") stands in for missing values. In Rami Levy it appears in
  `ManufactureName` (49% of items), `UnitQty` and `QtyInPackage`. It must be normalized to `null`.
  Otherwise "לא ידוע" would look like a brand shared by 6,000 products.
- Unit fields are free Hebrew text: `UnitQty = "גרם"`, `UnitOfMeasure = "100 גרם"`.
- `ManufactureCountry` mixes Hebrew names and ISO codes: `ספרד` vs. `US`.
- `ItemStatus` is usually empty (`<ItemStatus/>` or `<ItemStatus />`). In Carrefour deltas it
  is sometimes `1` (see 2.12).
- Store names contain double spaces and internal codes: `"קרפור מרקט  אשקלון חאן"`, `"(4270)"`.

Real item examples (one per chain):

| Field | Shufersal | Rami Levy | Carrefour |
|---|---|---|---|
| ItemCode | 11182700954 | 7290017325453 | 3560071488765 |
| ItemName | שעועית שחורה 439 גרם | משקה שקדים ללא סוכר | כדוריות הבושם לכביסה |
| ManufactureName | האנאובר פודס קורפורשיין | לא ידוע | Incasa |
| ManufactureCountry | US | ספרד | ספרד |
| UnitQty / Quantity / UnitOfMeasure | גרם / 439.00 / 100 גרם | לא ידוע / 1.00 / ליטר | גרם / 275.00 / 100 גרם |
| QtyInPackage | 1 | לא ידוע | לא ידוע |
| ItemPrice / UnitOfMeasurePrice | 9.90 / 2.26 | 14.90 / 14.90 | 16.90 / 6.15 |
| PriceUpdateTime | 2016-11-13T08:33:00 | 2026-04-07T14:32:19.000 | 2025-03-11T10:11:04.000 |

### 2.11 The "item" element in promotion files
Automatic detection (the most frequent element that has children) picks `PromotionItem`. The
business unit is `Promotion`. The promotion parser must use an explicit mapping, not detection.

### 2.12 Duplicate items inside one file (Carrefour)
In Carrefour's 12:00 `Price` file, most items appear twice: once with `ItemStatus=1` and once with
an empty `ItemStatus`. Both copies have the same price and `PriceUpdateTime`:

```
1502 | מלפפון | 9.90 | 2026-12-16T10:30:20 | ItemStatus=1
1502 | מלפפון | 9.90 | 2026-12-16T10:30:20 | ItemStatus=
```

The file has 11 `<Item>` elements but only 6 distinct `ItemCode` values. Only "מילקי TRIO"
appears once.

**Implication:** the parser must **deduplicate by `ItemCode` within each file** before comparing
with stored prices. If two copies of the same code disagree on price, log it as a warning in
`ingest_runs` rather than picking one silently. The meaning of `ItemStatus` is not documented. Do
not rely on it.

### 2.13 File-name timestamp: format and time zone
The file-name timestamp is the source of `published_at` (2.9), so both its format and its time zone
were checked.

**Format.** All 15 sample file names were checked:

| File types | Shufersal | Rami Levy | Carrefour |
|---|---|---|---|
| `Price`, `PriceFull`, `PromoFull` | `yyyyMMdd-HHmmss` ✔ | `yyyyMMdd-HHmmss` ✔ | `yyyyMMdd-HHmmss` ✔ |
| `Stores` | **`20261216-020`** ✘ (3 digits) | `yyyyMMdd-HHmmss` ✔ | `yyyyMMdd-HHmmss` ✔ |

- For **price and promo files**, the format is the same in all three chains.
- **Shufersal's `Stores` file name is truncated.** Its header says `LastUpdateTime` 02:01:02, so
  `020` looks like `HHm`, and the minutes and seconds are cut off.
- For Carrefour and Rami Levy, the `Stores` header `LastUpdateDate`/`LastUpdateTime` matches the
  file name exactly (`000100` ↔ `00:01:00.143`, `050500` ↔ `05:05:00.120`).
- **Rule:** parse price and promo timestamps strictly as `yyyyMMdd-HHmmss` and fail loudly on
  anything else. For `Stores` files, use the header `LastUpdateDate` + `LastUpdateTime` instead.
  Staleness only matters for prices, so this exception has no user-facing effect.

**Time zone: Israel local time, no offset in the name.** The evidence compares the file-name time
with the download time (file mtime on a machine set to `Israel Standard Time`, UTC+2 in December)
and with the latest `LastSaleDateTime` inside each file:

| File | Name time | Downloaded (IST) | Latest `LastSaleDateTime` inside |
|---|---|---|---|
| Rami Levy `Price` | 16 Dec 17:00:19 | 16 Dec 17:47:40 | 16 Dec 16:59:49 |
| Carrefour `Price` | 16 Dec 11:00:08 | 16 Dec 17:34:52 | 16 Dec 10:52:18 |
| Carrefour `Price` | 16 Dec 12:00:14 | 16 Dec 17:34:56 | 16 Dec 11:59:11 |
| Shufersal `Price` | 16 Dec 02:00:00 | 16 Dec 17:27:34 | 15 Dec 23:19:21 |
| Shufersal `PriceFull` | 16 Dec 03:01:11 | 16 Dec 17:27:23 | 15 Dec 23:33:26 |

- **Rami Levy: confirmed Israel local time.** If the name were UTC, 17:00 UTC would be 19:00 IST,
  which is after the file was downloaded (17:47 IST). That is impossible.
- **Carrefour: very likely local, but not proven.** The download time alone fits either
  reading. However, every file contains sales up to a minute or so before its name time
  (11:59:11 → 12:00:14, 10:52:18 → 11:00:08). That is the same pattern as Rami Levy
  (16:59:49 → 17:00:19), whose file names are proven local. So the name and the in-file times
  use the same clock. The two chains also share the exact same XML format, including
  millisecond timestamps.
- **Shufersal: consistent with local, not proven.** No in-file time is later than the name time,
  and the latest sales (23:19, 23:33) fit store closing hours in local time. In UTC they would
  be 01:19 and 01:33 IST. But nothing in the samples rules out UTC.
- In all 15 files, no in-file timestamp is later than the file-name timestamp.

**Implications:**
- The name has no offset, so the parser must convert it from **`Asia/Jerusalem`** to UTC before
  storing `published_at` as `timestamptz`. Israel has daylight saving time (UTC+2 in winter,
  UTC+3 in summer), so a fixed `+02:00` offset would be wrong half the year.
- At the autumn clock change, one local hour occurs twice, so a name time in that hour is
  ambiguous. Treat it as the earlier (daylight-time) instant. The effect is at most one hour on a
  48-hour threshold.
- ~~Open item: confirm Carrefour and Shufersal live.~~ **Resolved on 2026-12-17**, see below.

**Live check (2026-12-17): all three chains use Israel local time.** The newest `Price` file name on
each portal was compared with the current time, using this decision rule (implemented in
[`.github/scripts/portal-probe.sh`](../.github/scripts/portal-probe.sh)):

> **gap = (file-name time read as if it were UTC) − UtcNow.** Israel is UTC+2 in December.
> - **Israel local time:** the newest file is at most about an hour old, so the name is about
>   **2 hours AHEAD** of UtcNow: `offset − 60 min ≤ gap ≤ offset + 15 min` (+60 to +135 min in
>   winter).
> - **UTC:** the name is **at or slightly BEHIND** UtcNow, within about an hour:
>   `−75 min ≤ gap ≤ +15 min`.
> - **Anything else is INCONCLUSIVE** (no recent file, a gap over 3 hours, or a gap between the two
>   bands). Report it, don't guess. Nights and weekends (Shabbat) may have no fresh files.
> - The Israel offset is read from the tz database. If it isn't +2 h or +3 h (for example, Git Bash
>   on Windows has no tz database and silently uses +0, which makes the bands overlap), the result
>   is INCONCLUSIVE.
> - The ±15 min margins allow for clock differences between the portal and the machine running the check.

| Chain | Where checked | Newest `Price` name | UtcNow | Gap | Verdict |
|---|---|---|---|---|---|
| Shufersal | GitHub Actions run 1 | 17 Dec 18:00:00 | 16:39:53 | +80 min | **Israel local time** |
| Shufersal | GitHub Actions run 2 | 17 Dec 18:00:00 | 16:54:31 | +65 min | **Israel local time** |
| Shufersal | GitHub Actions run 3 | 17 Dec 18:00:00 | 16:55:57 | +64 min | **Israel local time** |
| Carrefour | WSL in Israel (the portal blocks the runner, 2.15) | 17 Dec 19:00:20 | 17:04:10 | +116 min | **Israel local time** |
| Rami Levy | (stage 0 evidence above) | | | | **Israel local time** |

A name time 64–116 minutes **after** UtcNow cannot be UTC: those files would not exist yet. The
Carrefour listing also shows each file's `modified` time (`18:01 17-12-2026` for the name
`…-20261217-180003`), in the same local clock.

### 2.14 Network access from Israel (checked 2026-12-17)
All three portals were tested from the development machine in Israel:

| Portal | `curl` (Windows, default) | `curl --ssl-no-revoke` (diagnostic only) |
|---|---|---|
| prices.shufersal.co.il | ✘ `CRYPT_E_NO_REVOCATION_CHECK (0x80092012)` | HTTP 200 |
| prices.carrefour.co.il | ✘ `CRYPT_E_NO_REVOCATION_CHECK (0x80092012)` | HTTP 200 |
| url.publishedprices.co.il/login (Cerberus) | ✘ `CRYPT_E_NO_REVOCATION_CHECK (0x80092012)` | HTTP 200 |

**Conclusion: the portals are reachable from Israel.** The failures come from the **local
network**, not from the portals:
- Windows (schannel) could not reach the certificate revocation (CRL/OCSP) servers, so it refused
  the TLS handshake. Skipping only the revocation check, for this diagnostic, returned 200 from
  all three.
- The Git Bash `curl` (OpenSSL with its own CA bundle) fails differently on all three:
  `self signed certificate in certificate chain`. That usually means a device on the local
  network intercepts TLS and re-signs certificates with a root that Windows trusts but OpenSSL's
  bundle does not.
- The same error on three unrelated hosts points to the network, not to any one portal.
- This also explains the `HTTP 000` in 2.13.

**Rule: never disable certificate checks in code.** That means no
`ServerCertificateCustomValidationCallback` that returns `true`, no
`CheckCertificateRevocationList = false` as a workaround, and no `--insecure` / `-k` /
`--ssl-no-revoke` in scripts or CI. `--ssl-no-revoke` was used once, by hand, only to diagnose
this. If a certificate problem shows up where the Worker runs, fix the environment (trust store,
proxy, network), not the validation.

**WSL 2 is not affected (checked 2026-12-17).** One `curl` per portal from the Ubuntu distro, with
full TLS validation (no `-k`): all three returned HTTP 200 with `ssl_verify_result=0`, and each
certificate was issued by the portal's real public CA, not Netspark:

| Portal | Issuer seen from WSL |
|---|---|
| prices.shufersal.co.il | DigiCert, `GeoTrust TLS RSA CA G1` |
| prices.carrefour.co.il | Let's Encrypt, `YR2` |
| url.publishedprices.co.il | `SSL.com TLS Issuing RSA CA R1` |

So the development Worker can run in WSL with Ubuntu's normal trust store
([ADR 0006](adr/0006-worker-location.md), [dev-setup.md §4.4](dev-setup.md#4-local-postgresql-in-wsl-2)).

Access from **outside Israel**: see 2.15.

### 2.15 Access from outside Israel: GitHub Actions probe (2026-12-17)
The workflow [`portal-probe.yml`](../.github/workflows/portal-probe.yml) (manual, `workflow_dispatch`)
runs [`portal-probe.sh`](../.github/scripts/portal-probe.sh) on a GitHub-hosted `ubuntu-latest`
runner, outside Israel. It never sends credentials and never disables TLS checks. Three runs on
Thursday 17 Dec, 18:39–18:56 Israel time:

| Portal | Run 1 | Runs 2 and 3 (DNS and TCP checks added) | Conclusion |
|---|---|---|---|
| **Shufersal** | Listing 200, newest `Price` downloaded (gzip) | Same | **Reachable.** Hosted on Azure North Europe (`*.northeurope.cloudapp.azure.com`); files on Azure Blob Storage (`pricesprodpublic.blob.core.windows.net`) |
| **Carrefour** | HTTPS: `curl: (28) Connection timed out` (3 × 60 s) | DNS OK through the runner resolver, 8.8.8.8 and 1.1.1.1 (`193.108.195.180`). **TCP 443: timeout after 15 s, no reply.** Control: TCP to Shufersal opened in 80–128 ms | **Blocked outside Israel.** Packets are silently dropped: a geo-filtering firewall |
| **Cerberus** (Rami Levy) | `curl: (6) Could not resolve host` (3 tries) | DNS OK through all 4 resolvers, including the authoritative `park2.livedns.co.il`. TCP 443 open. `GET /login`: 200 pinned with `--resolve` to the IP seen from Israel, and 200 with normal DNS. Login form present | **Reachable.** Run 1's DNS failure looks transient. A Sunday-morning re-run checks it again. |

The fixed IP was used only in the probe, to separate DNS from reachability. **The real downloader
never uses a fixed IP.**

**Consequence:** Carrefour can only be fetched from an Israeli address, so the Worker runs in
Israel, for all chains ([ADR 0006](adr/0006-worker-location.md)).

**Carrefour file links (for the stage 2 downloader).** The home page has no `href` to the files.
It embeds the list as JavaScript: `const path = '20261217'` and
`const files = [{"name":"Price7290055700007-001-467-20261217-180003.gz","size":210913,"modified":"18:01 17-12-2026"}, …]`.
The download URL is `https://prices.carrefour.co.il/<path>/<name>` (verified: HTTP 200, gzip).

---

## 3. Barcode analysis

`ItemCode` length distribution in each sample `PriceFull`:

| Length | Shufersal | Rami Levy | Carrefour | Probable meaning |
|---|---|---|---|---|
| 3–7 | 0 | 0 | 160 | Internal codes (produce, weighed items, store-made products) |
| 8 | 48 | 119 | 73 | EAN-8 |
| 10 | 0 | 8 | 10 | Unclear |
| 11 | 80 | 143 | 53 | UPC-A without the leading zero, or truncated codes |
| 12 | 278 | 171 | 103 | UPC-A |
| 13 | 6,073 | 12,393 | 7,133 | EAN-13 (`729…` prefix = Israel: 5,532 / 10,072 / 5,868) |

Examples: `1632`, `3611` (Carrefour internal), `80083665` (EAN-8), `11182700954` (11 digits),
`712963004390` (UPC-A).

Cross-chain overlap of distinct `ItemCode` values (19,827 distinct codes in total):

| Pair | Shared codes, raw | Shared codes, left-padded to 13 digits | Shared codes shorter than 13 digits |
|---|---|---|---|
| Carrefour ∩ Rami Levy | 3,825 | 3,825 | 106 |
| Carrefour ∩ Shufersal | 2,550 | 2,550 | 79 |
| Rami Levy ∩ Shufersal | 2,446 | 2,446 | 69 |
| All three | 1,804 | 1,804 | — |

Observations:
- In this sample, **padding 8/11/12-digit codes to 13 digits adds no matches.** The chains already
  publish the same unpadded form for the same product. This was measured on only one store per
  chain.
- Short codes do match across chains: 69–106 codes per pair. For EAN-8 and UPC-A that is correct.
- Short internal codes (3–7 digits, Carrefour only here) are chain-specific. If two chains ever used
  the same internal code, linking by barcode would merge two unrelated products.

**Open decision, for an ADR in stage 3:** whether to normalize barcodes (padding 8/12 → 13
digits, a check-digit test) and whether codes shorter than 8 digits should be excluded from
barcode linking and sent to the embedding path instead. **Not decided now.**

---

## 4. Size estimate

Observed file sizes:

| File | Shufersal | Rami Levy | Carrefour |
|---|---|---|---|
| PriceFull, compressed → uncompressed | 0.32 MB → 5.5 MB | 0.99 MB → 11.1 MB | 0.53 MB → 6.6 MB |
| PromoFull, compressed → uncompressed | 0.05 MB → 1.8 MB | 0.37 MB → 9.3 MB | 0.26 MB → 6.1 MB |
| Price delta, compressed | 2 KB | 788 KB (full snapshot) | 0.7–1.1 KB |
| Stores, as published | 12.6 KB gzip | 38.6 KB XML | 61.4 KB XML |

From manual exploration of **Rami Levy's portal**: a compressed `PriceFull` is about 0.5–1.1 MB per
store, and a `Price` delta is usually about 25–55 KB. Both sets of numbers are correct. **File sizes
vary by chain**, and by time of day:
- Carrefour and Shufersal deltas are tiny (0.7–2 KB).
- Shufersal's `PriceFull` is smaller (0.32 MB).
- A Rami Levy delta can be 25–55 KB, or a full 788 KB snapshot (2.8).

The Worker must not assume a typical size. The live checks on 2026-12-17 confirm the spread:
Shufersal store 609's 18:00 delta had **1 item (494 bytes)**, while Carrefour store 467's 18:00 delta
had **3,290 items (210 KB)**, against 4–11 items in the 16 Dec samples. A delta with very few
items, or none, must parse cleanly.

Database estimate for the MVP city, Jerusalem: 38 stores (23 Shufersal + 11 Rami Levy +
4 Carrefour).

| Table | Assumption | Estimate |
|---|---|---|
| `prices`, first load | 38 stores × ~10,000 items × ~100 B (row + index) | ~40 MB |
| `prices`, daily growth | ~200 real changes per store per day (from the Carrefour deltas, extrapolated) × 38 | ~0.8 MB/day, ~280 MB/year |
| `chain_items` | ~20,000 distinct codes in 3 stores; maybe ~40,000 for a whole city | ~10 MB |
| `products.embedding` | ~30,000 products × 768 × 4 B (`vector`) | ~90 MB (~45 MB with `halfvec`) |

**Conclusion:** the MVP fits in Neon's 1 GB for the first year, with margin, provided that:
- only real price changes are stored (critical because of 2.8);
- raw files are never stored in the database;
- price history gets a retention or downsampling policy before year two.

These numbers are rough and should be replaced with measurements after the first week of ingest
in stage 2.

---

## 5. Risks and open items

| # | Item | Type | Next step |
|---|---|---|---|
| 1 | **Geo-blocking.** Some portals may block requests from outside Israel. | **Resolved** (2.15) | Tested from GitHub Actions on 2026-12-17: **Carrefour is blocked** (TCP dropped); Shufersal and Cerberus are reachable. [ADR 0006](adr/0006-worker-location.md): one host in Israel runs all chains: WSL during development, production host chosen in stage 6 (Oracle Cloud Jerusalem is the preferred candidate, with checks listed in the ADR). |
| 2 | **Cerberus login (Rami Levy).** It requires a username login, and downloads (`https://url.publishedprices.co.il/file/d/<file name>`) need the session cookie. | Design | The downloader must log in, keep the cookie (`CookieContainer`), and log in again when the session expires. The username goes in User Secrets / env vars. |
| 3 | **Netiv Hesed** (app.netiv-hesed.com) is behind Cloudflare and blocks automated or foreign traffic. | Excluded | Not suitable for the MVP. |
| 4 | **Carrefour store-ID mismatch** between the file name and the XML header (2.6). | **Resolved** | [ADR 0001](adr/0001-store-id-from-file-name.md): the file name wins. The header ID goes to `internal_code`. Mismatches are logged in `ingest_runs`. |
| 5 | **Picking the latest PriceFull.** There are several per store per day. | Design | List the portal's files, group by (chain, store), and take the newest timestamp from the file name. |
| 6 | **City codes.** `City` is an official CBS locality code (2.3). | Design (city **decided: Jerusalem**) | Import the official CBS locality list (stage 2). |
| 7 | **Barcode normalization** (padding 8/12 → 13, short internal codes). | Open decision | ADR in stage 3 (section 3). Until then, `products.barcode` deliberately has **no unique index**. |
| 8 | **Deltas aren't change sets:** full snapshots (Rami Levy) and repeated unchanged items (Carrefour), see 2.8. | Design | Always compare with the last stored price before inserting. |
| 8a | **Duplicate items within one file** (Carrefour, 2.12). | Design | Deduplicate by `ItemCode` per file. Log conflicting duplicates. |
| 8b | **Staleness** (2.9). | Decided | [ADR 0002](adr/0002-staleness-from-publication-time.md): the 48-hour warning uses `published_at` from the file name, not fetch time and not `PriceUpdateTime`. `fetched_at` is kept for Worker monitoring. |
| 8c | **File-name time zone** (2.13). | **Resolved** | All three chains use Israel local time (live check, 2.13). Convert from `Asia/Jerusalem`. |
| 8d | **Shufersal `Stores` file name** has a truncated time (2.13). | Design | For `Stores` files, take the time from the header, not the file name. |
| 9 | **Placeholder `"לא ידוע"`** and free-text units (2.10). | Data quality | Normalize to `null` in the parser. Unit normalization belongs in stage 3. |
| 10 | **Sample size.** One store per chain on one day. | Limitation | Recheck the counts in this document after the first full ingest. |

---

## 6. Recommendation: the 3 starting chains

**Shufersal, Rami Levy and Carrefour.**

1. **Market coverage.** They are among Israel's largest chains, and they cover the mainstream
   (Shufersal), discount (Rami Levy) and mid-range (Carrefour) segments. That makes basket
   comparisons meaningful.
2. **One schema.** Their price and promotion XML is identical (2.1), so stage 2 needs one item
   parser. Only the downloader and the `Stores` reader differ.
3. **Both access methods are covered.** Two public portals plus one Cerberus login. The Cerberus
   downloader we build for Rami Levy can be reused for other chains hosted there later.
4. **Real data-quality challenges, but manageable ones:** UTF-16 Stores files, unreliable
   deltas, duplicate items, a store-ID mismatch and placeholder values. Each makes a good interview story, and none
   blocks the MVP.
5. **They overlap in the major cities.** All three have several stores in Jerusalem, Tel Aviv,
   Haifa and Ashdod (2.3), so one MVP city can include all three chains.

Not recommended for the MVP: **Netiv Hesed** (Cloudflare blocking, see 5.3).

**MVP city: Jerusalem** (`3000`): 23 Shufersal, 11 Rami Levy and 4 Carrefour stores. It has a
better balance of Rami Levy stores than Tel Aviv, and a smaller database.
