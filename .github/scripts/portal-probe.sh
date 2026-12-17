#!/usr/bin/env bash
# Stage 2a diagnostic (docs/data-sources.md §5, item 1). Run by .github/workflows/portal-probe.yml.
#
# Answers two questions from a GitHub-hosted runner (outside Israel):
#   1. Geo-blocking: can we reach the portals and download a price file?
#   2. Time zone: are file-name timestamps Israel local time or UTC? (data-sources.md §2.13)
#
# Usage: portal-probe.sh shufersal | carrefour | cerberus
#
# TLS rule (data-sources.md §2.14): certificate and revocation checks are never disabled.
# No -k, no --insecure, no --ssl-no-revoke. A TLS error is a finding, not something to work around.
set -euo pipefail

OUT_DIR="${PROBE_OUT_DIR:-probe-output}"
mkdir -p "$OUT_DIR"
USER_AGENT="smart-basket-probe/1.0"

# Prints to the log and, on GitHub Actions, to the job summary page.
report() {
  echo "$*"
  if [[ -n "${GITHUB_STEP_SUMMARY:-}" ]]; then echo "$*" >> "$GITHUB_STEP_SUMMARY"; fi
}

# fetch URL OUTPUT_FILE: prints the HTTP status, or "curl-exit-N" if the request itself failed
# (DNS, TCP, TLS, timeout). curl's own error message goes to stderr, so it shows in the log.
fetch() {
  local url="$1" out="$2" code rc=0
  code=$(curl --silent --show-error --location --max-time 60 --retry 2 --retry-delay 5 \
    --user-agent "$USER_AGENT" --output "$out" --write-out '%{http_code}' "$url") || rc=$?
  if (( rc != 0 )); then echo "curl-exit-$rc"; else echo "$code"; fi
}

# newest_price_name FILE CHAIN_CODE [STORE_CODE]: the newest "Price" (delta) file name in a
# listing page, without extension. Sorted by the date and time groups of the name. "PriceFull…"
# names never match, because the pattern needs the chain code right after "Price".
newest_price_name() {
  local file="$1" chain="$2" store="${3:-}"
  [[ -n "$store" ]] || store='[0-9]{1,4}'
  grep -oE "Price${chain}-[0-9]{1,3}-${store}-[0-9]{8}-[0-9]{6}" "$file" \
    | sort -u -t- -k4,4 -k5,5 | tail -n 1 || true
}

# check_gzip FILE LABEL: reports size, gzip magic bytes and the number of <Item> elements.
# Returns 1 if the file is not gzip.
check_gzip() {
  local file="$1" label="$2" size magic items
  size=$(stat -c %s "$file")
  magic=$(head -c 2 "$file" | od -An -tx1 | tr -d ' \n')
  if [[ "$magic" != "1f8b" ]]; then
    report "- ❌ $label: downloaded $size bytes, but it is not gzip (first bytes: \`$magic\`)"
    return 1
  fi
  items=$(gzip -dc "$file" | grep -o '<Item>' | wc -l || true)
  report "- ✅ $label: $size bytes, gzip, $items \`<Item>\` elements"
}

# tz_verdict NAME CHAIN_LABEL: applies the time-zone decision rule to the newest file-name time.
#
# The rule (also in data-sources.md §2.13):
#   gap = (file-name time read as if it were UTC) - UtcNow
#   Israel offset now = +2 h in winter (+3 h in summer), read from the tz database.
#   - Israel local time: the newest file is at most ~1 h old, so the gap is about +offset,
#     i.e. AHEAD of UtcNow:              offset - 60 min <= gap <= offset + 15 min
#   - UTC: the gap is at or slightly BEHIND UtcNow:   -75 min <= gap <= +15 min
#   - Anything else (no recent file, gap over 3 hours, or between the two bands) is INCONCLUSIVE:
#     report it and do not guess. Nights and weekends (Shabbat) may have no fresh files.
# The +15 min margins allow for clock differences between the portal and the runner.
tz_verdict() {
  local name="$1" label="$2" ts as_utc now gap_min offset_min verdict
  if [[ -z "$name" ]]; then
    report "- ⚠️ $label time zone: **INCONCLUSIVE**, no Price file name found in the listing"
    return 0
  fi
  ts="${name: -15}"   # yyyyMMdd-HHmmss
  as_utc=$(date -u -d "${ts:0:4}-${ts:4:2}-${ts:6:2} ${ts:9:2}:${ts:11:2}:${ts:13:2}" +%s)
  now=$(date -u +%s)
  gap_min=$(( (as_utc - now) / 60 ))
  offset_min=$(( $(TZ=Asia/Jerusalem date +%z | sed -E 's/^([+-])0?([0-9]+)([0-9]{2})$/\1(\2*60+\3)/') ))
  # Local testing only, on machines without a tz database (e.g. Git Bash on Windows).
  offset_min="${PROBE_ISRAEL_OFFSET_MIN:-$offset_min}"

  # Without a tz database, Asia/Jerusalem silently becomes +0 and the two bands would overlap.
  if (( offset_min != 120 && offset_min != 180 )); then
    verdict="**INCONCLUSIVE** (Israel offset is +${offset_min} min, not +2 h or +3 h: tz database missing?)"
  elif (( gap_min >= offset_min - 60 && gap_min <= offset_min + 15 )); then
    verdict="**ISRAEL LOCAL TIME** (gap is about +$((offset_min / 60)) h: the name is ahead of UtcNow)"
  elif (( gap_min >= -75 && gap_min <= 15 )); then
    verdict="**UTC** (gap is at or slightly behind UtcNow)"
  else
    verdict="**INCONCLUSIVE** (gap outside both bands; maybe no recent file)"
  fi
  report "- 🕒 $label time zone: newest Price file \`$ts\`, UtcNow \`$(date -u +%Y%m%d-%H%M%S)\`," \
    "Israel now \`$(TZ=Asia/Jerusalem date +%Y%m%d-%H%M%S)\`, gap **${gap_min} min**" \
    "(Israel offset +${offset_min} min) → $verdict"
}

# link_for NAME FILE BASE_URL: the download URL for NAME as linked in the listing page.
# Absolute links are used as they are, root-relative links get BASE_URL. HTML-escaped "&amp;" in
# query strings (signed blob URLs) is unescaped.
link_for() {
  local name="$1" file="$2" base="$3" href
  href=$(grep -oE "(href|src)=[\"'][^\"']*${name}\.gz[^\"']*[\"']" "$file" | head -n 1 \
    | sed -E "s/^(href|src)=[\"']//; s/[\"']$//; s/&amp;/\&/g" || true)
  if [[ -z "$href" ]]; then
    href=$(grep -oE "https?://[^\"' <>]*${name}\.gz[^\"' <>]*" "$file" | head -n 1 \
      | sed -E 's/&amp;/\&/g' || true)
  fi
  case "$href" in
    "") echo "" ;;
    http*) echo "$href" ;;
    /*) echo "${base}${href}" ;;
    *) echo "${base}/${href}" ;;
  esac
}

probe_shufersal() {
  local chain=7290027600007 base="https://prices.shufersal.co.il" status name url
  report "### Shufersal ($base)"

  # catID=1 is "Prices" (delta files). storeId=609 is the store in our samples.
  status=$(fetch "$base/FileObject/UpdateCategory?catID=1&storeId=609" "$OUT_DIR/shufersal-609.html")
  report "- Listing for store 609: HTTP \`$status\`"
  [[ "$status" == "200" ]] || return 1

  name=$(newest_price_name "$OUT_DIR/shufersal-609.html" "$chain" "609")
  url=$(link_for "${name:-none}" "$OUT_DIR/shufersal-609.html" "$base")
  if [[ -z "$name" || -z "$url" ]]; then
    report "- ❌ No Price file link for store 609 in the listing (saved as an artifact)"
    return 1
  fi
  report "- Newest Price file for store 609: \`$name.gz\` (host: \`$(echo "$url" | cut -d/ -f3)\`)"
  status=$(fetch "$url" "$OUT_DIR/$name.gz")
  report "- Download: HTTP \`$status\`"
  [[ "$status" == "200" ]] || return 1
  check_gzip "$OUT_DIR/$name.gz" "Shufersal $name.gz"

  # Time zone: the newest Price file of any store (storeId=0 = all stores) is the freshest signal.
  status=$(fetch "$base/FileObject/UpdateCategory?catID=1&storeId=0" "$OUT_DIR/shufersal-all.html")
  report "- Listing for all stores: HTTP \`$status\`"
  tz_verdict "$(newest_price_name "$OUT_DIR/shufersal-all.html" "$chain")" "Shufersal"
}

probe_carrefour() {
  local chain=7290055700007 base="https://prices.carrefour.co.il" status name url ts
  report "### Carrefour ($base)"

  status=$(fetch "$base/" "$OUT_DIR/carrefour.html")
  report "- Listing (home page): HTTP \`$status\`"
  [[ "$status" == "200" ]] || return 1

  # Time zone first: it only needs the listing.
  tz_verdict "$(newest_price_name "$OUT_DIR/carrefour.html" "$chain")" "Carrefour"

  name=$(newest_price_name "$OUT_DIR/carrefour.html" "$chain" "467")
  if [[ -z "$name" ]]; then
    report "- ❌ No Price file name for store 467 in the listing (saved as an artifact)"
    return 1
  fi
  url=$(link_for "$name" "$OUT_DIR/carrefour.html" "$base")
  if [[ -z "$url" ]]; then
    # The name is in the page but not as a link (e.g. built by JavaScript). Try the date folder.
    ts="${name: -15}"
    url="$base/${ts:0:8}/$name.gz"
    report "- No direct link in the page; trying \`$url\`"
  fi
  report "- Newest Price file for store 467: \`$name.gz\`"
  status=$(fetch "$url" "$OUT_DIR/$name.gz")
  report "- Download: HTTP \`$status\`"
  [[ "$status" == "200" ]] || return 1
  check_gzip "$OUT_DIR/$name.gz" "Carrefour $name.gz"
}

probe_cerberus() {
  local base="https://url.publishedprices.co.il" status form user_field
  report "### Cerberus / Rami Levy ($base)"
  report "- Reachability only. No credentials are sent."

  status=$(fetch "$base/login" "$OUT_DIR/cerberus-login.html")
  report "- \`GET /login\`: HTTP \`$status\`"
  [[ "$status" == "200" ]] || return 1
  form=$(grep -ciE '<form' "$OUT_DIR/cerberus-login.html" || true)
  user_field=$(grep -ciE 'name="username"' "$OUT_DIR/cerberus-login.html" || true)
  report "- Login form present: $([[ $form -gt 0 ]] && echo yes || echo no)," \
    "username field: $([[ $user_field -gt 0 ]] && echo yes || echo no)"
}

case "${1:-}" in
  shufersal) probe_shufersal ;;
  carrefour) probe_carrefour ;;
  cerberus) probe_cerberus ;;
  *) echo "usage: $0 shufersal|carrefour|cerberus" >&2; exit 2 ;;
esac
