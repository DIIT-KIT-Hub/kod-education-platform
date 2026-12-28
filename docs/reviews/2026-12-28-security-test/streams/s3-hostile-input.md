# Stream S3 — hostile input: injection, XSS, uploads, SSRF

Authorized security test of the owner's own ODC stack (local WSL Docker). Target: `https://cabinet.test` only. This
stream looks for injection (SQL/order-by/ILIKE/FTS, headers, logs, formulas), stored/reflected XSS, upload abuse and
SSRF. It finds and proves; it does not fix.

Accounts used: `b.vasylenko@odc.local` (platform administrator — news, webhooks, imports, audit, administration). The
employee/clerk/head accounts were not needed: every probe here is hostile *input*, and the administrator reaches the
widest input surface. Concurrent streams were running (seen: webhooks named `s5 *`); 429/503 were waited out, never
read as "broken".

Method: a Node client beside the stack (`scripts/s3/`, run through the repo's `tools/DemoData` client in a
memory-capped container), plus reading the server code to explain every result. Scripts and raw logs:
`docs/reviews/2026-12-28-security-test/scripts/s3/` and `/root/pen-state/s3/out/` (state folder, root-only).

## Coverage

| Area / flow | Verdict | How |
| --- | --- | --- |
| `SortBy` injection (every list) | **held** | code: every `SortBy` is an allow-list `switch` → strongly-typed `OrderBy` lambda + `.ThenById()` (e.g. `ListAuditEntriesHandler.InOrder`, `ColumnOrder.OrderByColumn`); no dynamic SQL anywhere. Live: on `users`, `documents*`, `audit-entries` every hostile key (`PasswordHash`, `TaxNumber`, `SecurityStamp`, quotes, `;pg_sleep`, 5 000-char) collapses to the default order. |
| Text filters / `Search` (trigram ILIKE) | **held** | `SearchPattern.Containing` escapes `\ % _` with `ILIKE … ESCAPE '\'`. Live: 102/102 hostile terms (quotes, `' OR '1'='1`, `;pg_sleep(5)`, `%`×2000, lone surrogates) → 200/400, no 500, none > 3 s, no wildcard-matches-everything. |
| Full-text search (`Content=true`) | **held** | `SearchTerms.Parse` keeps only letters/digits, ≤10 words ≤64 chars, joined ` & ` into a `ToTsQuery` **parameter**. Live clean (above). |
| Paging / page size bounds | **held** | `PageRequest` clamps Page 1..1 000 000, PageSize 1..100; merge limit → 400 `page_too_far`. Live: `PageSize=100000` → ≤100 rows; negative/huge/non-numeric → 400 or clamp. |
| Information leak by order/filter | **held (code)** | counterparty code sort only `whenShowsCodes`; seal journal sorts by registration number (shown to all); taxpayer-number filter only for `administration.all` (POST body, not GET); register honours the withheld sent-version. Not separately leak-tested live. |
| Date-range filters | **1 finding** | `appeals/report`, `appeals/deadline`, `resolutions/due-day`, `case-files Year`, journal/seal date filters → clean (400 or 200). **`audit-entries From/To` → HTTP 500** (S3-01). |
| SSRF — webhooks | **held** | 12 malicious URLs (loopback, `169.254.169.254`, `[::1]`, decimal/hex IP, `metadata.google.internal`, no-dot host, userinfo, fragment, bad port) all refused 400 at create; rebinding name created+tested+deleted. Connect-time `PublicAddresses.ConnectAsync` + `AllowAutoRedirect=false` + `UseProxy=false` (code). |
| SSRF — push / relay / OIDC / LDAP / breach / processing | **held (code)** | every outbound `HttpClient` uses `ConnectCallback=PublicAddresses.ConnectAsync`, `AllowAutoRedirect=false`, `UseProxy=false` (webhooks, SSO, push, case-preservation TSA, EuSign relay, processing mTLS). Push allow-list of DNS hosts, re-checked each send. Not each fired live. |
| Egress isolation | **noted** | Docker network isolation in force (FORWARD policy DROP; DOCKER-INTERNAL cross-subnet drops); `deploy/stack/stack-egress.sh` present. No cloud-metadata target exists in this local stack. |
| Uploads — images (photo, news media) | **held** | EICAR → 400 `file_infected`, malware name **not** disclosed, on both paths (clamd wired). 900 MP PNG header → 400 `image_too_complex` in <170 ms (no allocation). SVG-as-PNG → 400. |
| Uploads — signature/scan layering | **held (code)** | `FileSignatures.Matches` (magic vs extension) before processing; `UploadScan.RefuseAsync` before store, outside any transaction/lane; `WorkbookGuard` (parts/ratio/size) + streaming `WorkbookReader`; `SafeZip` (100 entries/50 MB, declared-length check). Not all fired live. |
| CSV/XLSX formula injection (every export) | **held** | `RegisterSheet.Neutralize` prefixes `'` before `= + - @` and full-width twins after any separator; every CSV field quoted; XLSX written as `inlineStr`. Live: document export CSV = BOM+quoted, XLSX = real zip. |
| Stored/reflected XSS (news, chat, document text, comments, names, snippets) | **held (code)** | `RichTextSanitizer` = Ganss allow-list: no `on*`, no `script/svg/style/iframe` tags, schemes `http/https/mailto/tel`, news CSS limited to `text-align/width/min-width`, img `src`/`data-full` forced to `/media`. Strict CSP (`style-src 'self'`, no inline script). Two `dangerouslySetInnerHTML` sinks (ArticleBody, MessageItem) consume server-sanitized HTML; snippet `U+E000/E001` markers are React-escaped (`<mark>{piece}</mark>`). **Not re-confirmed in a live browser this session** (relied on code + the earlier smoke run's ~15 sanitized payloads). |
| Write-path injectors: number templates, tags, field keys, stage conditions | **held (code)** | number templates = fixed-token `.Replace`, SQL is EF-parameterized; field key `KeyPattern` allow-list ≤32; tags ≤40 compared case-insensitively. **Not fuzzed live** (needs document-type creation). |
| Header / log injection (.eml CRLF, Content-Disposition), NUL/control, Unicode org-code collision | **held (code), not live** | `NulCharacters` 400 `invalid_characters`; `OrganizationCodes` rejects two codes giving one database name; `SingleLineSink` escapes control chars; `LogThrottle` for anonymous lines. Not exercised live this session. |
| XML resilience (XAdES/ASiC, .docx XXE), document import, signed-file save, scans | **not tested (deferred)** | large effort needing signing/import permissions and crafted containers; the processing-service isolation (no DB, no keys, mTLS, `ConverterProcess --infilter`) and `XadesLimits`/`PdfLimits` were read, not fuzzed. See "Not tested". |
| ReDoS in parsers/regexes | **held/suspicion** | all `[GeneratedRegex]` carry match timeouts. `FormulaStartPattern` (1 s timeout) is a theoretical quadratic → export 500 (S3-02, unproven). |

## Confirmed findings

### S3-01 — `GET /api/v1/audit-entries` returns HTTP 500 on boundary dates (unclamped date conversion)

- **Severity: Low.** CVSS 4.0 `AV:N/AC:L/AT:N/PR:H/UI:N/VC:N/VI:N/VA:L` → Low. Authenticated, privileged (`audit.view`
  / `administration.all`), single unhandled exception per request, fast, no amplification, no data leak (the client gets
  a generic `internal_error` problem+json with only a `traceId`).
- **Where:** `src/Modules/ODC.Modules.People/Audit/Queries/ListAuditEntries/ListAuditEntriesHandler.cs`, `Filter`,
  lines ~299–307, via `src/ODC.Platform/.../KyivTime.cs` `StartOfDay` (lines 18–22).
- **Reproduction (observed):**
  - `GET /api/v1/audit-entries?From=0001-01-01` → **500** `internal_error` (trace `a19bb966…`, ~9 ms).
  - `GET /api/v1/audit-entries?To=9999-12-31` → **500** `internal_error` (trace `55e4df65…`).
  - Contrast: `From=9999-12-31` and `To=0001-01-01` → 200; `From=0001-01-01T00:00:00Z` → 400 `bad_request`.
- **Root cause:** `From=0001-01-01` → `StartOfDay` builds `new DateTimeOffset(0001-01-01 00:00 local, +02:00).ToUniversalTime()`
  which underflows below `DateTimeOffset.MinValue` (01-01-0001T00:00Z). `To=9999-12-31` → `StartOfDay(to.AddDays(1))`
  overflows `DateOnly`/`DateTime.MaxValue`. Both throw `ArgumentOutOfRangeException`, caught only by the global handler
  as a 500. The sibling date endpoints (`appeals/report`, `appeals/deadline`) validate the range and answer 400 instead.
- **Fix:** validate/clamp `From`/`To` in the query contract (as appeals do), or guard `KyivTime.StartOfDay` against the
  `DateOnly` extremes (clamp the `AddDays(1)` and the offset conversion to `DateTimeOffset.Min/MaxValue`). A unit test
  on `KyivTime.StartOfDay(DateOnly.MinValue/MaxValue)` and an `ApiContractTests`/integration case for the two boundary
  requests should hold it. Not a currently-accepted residual risk in the audit docs.

## Suspicions (not proven)

### S3-02 — possible ReDoS / export 500 via `FormulaStartPattern`

- `src/Modules/ODC.Modules.Documents/Documents/Register/Services/RegisterSheet.cs:272` and
  `src/Modules/ODC.Modules.People/Users/Services/UserSpreadsheet.cs:285`:
  `(^|[,;|\t\r\n])[\s"]*(?=[=+\-@…])` with a **1 s** `matchTimeoutMilliseconds`. On a long run of leading
  separators/whitespace it is quadratic; a cell whose stored value (e.g. a 4 000-char multiline field, a long title)
  reaches the neutralizer could hit the 1 s timeout → `RegexMatchTimeoutException` → export **500**.
- **Not proven:** the default document export ran clean (CSV 1.16 s / XLSX 0.62 s) with no crafted long field. Proving
  it needs a document whose exported field is a long separator/whitespace run within the field's length limit — a
  write-path setup not completed this session. Worth a targeted unit test on `Neutralize` with a pathological input; if
  it times out, anchor the regex or cap the scanned prefix.

## Held — notable positives (proven live)

- **`SortBy` is not injectable.** Live on `users`/`documents*`/`audit`: `PasswordHash`, `TaxNumber`, `SecurityStamp`,
  `title'`, `(CASE WHEN…)`, `;pg_sleep`, `__proto__`, 5 000-char keys all produce the default order. Code confirms
  allow-list switches + `.ThenById()`. (Earlier "SORT changes order" lines in the first fuzz pass were artifacts: the
  session token expired mid-run — 58 `401`s — and `audit`'s tie-heavy default order makes the top-100 window
  non-deterministic between calls. Re-run after adding refresh-on-401 was clean.)
- **Search/ILIKE/FTS clean:** 102/102 hostile terms → no 500, none slow, no over-broad match.
- **Webhook SSRF filter:** all 12 malicious create attempts → 400 `validation`, nothing created; code adds connect-time
  `PublicAddresses.ConnectAsync` (DNS resolved then filtered, so rebinding is closed), `AllowAutoRedirect=false`,
  `UseProxy=false`, re-checked each delivery.
- **Antivirus layering:** EICAR → `file_infected` with the malware name withheld, on both image upload paths; oversized
  pixels rejected by the declared header before any decode.
- **Formula neutralization** present in every export sheet writer.

## Not tested, and why

- A fresh Playwright/Edge pass to visually confirm XSS was **not** run this session (token budget); the sanitizer is a
  strict allow-list library with CSP behind it and the earlier smoke run already saw ~15 payloads neutralized, so the
  code-level verdict is high-confidence but unconfirmed in a live DOM.
- Per-endpoint live fuzzing covered `audit-entries`, `users`, the whole `documents` module, `backups`,
  `maintenance/windows`, `counterparties/people` live; the remaining ~30 list endpoints (contracts, resolutions,
  cases, destruction, integrity, inventory, news, tickets, chats, appeals, journals, webhooks, roles, units, saved
  routes, document types, templates, notifications, sessions) were **code-reviewed** (identical allow-list pattern),
  not each fuzzed live.
- XAdES/ASiC/XXE, `.docx` converter fetches, document import, signed-file save and scan recognition: boundaries read
  (`PdfLimits`, `XadesLimits`, processing-service isolation) but not fuzzed live — they need signing/import permissions
  and crafted containers (a large effort of its own).
- Write-path injectors (number templates, tags, field keys, stage conditions) and header/log/NUL/Unicode injection:
  code-reviewed, not exercised live.

## State left behind

- Created and **deleted** one webhook in ORG (`01a2b9cd-215b-7993-a21a-f2f34c3729a2`, name `s3-rebind`) for the SSRF
  connect test. Verified gone; no other `s3-*` objects exist. No documents, news, chats, files, roles or accounts were
  created or changed. No locks held. (Webhooks named `s5 *` belong to a concurrent stream, not this one.)
- No repository files changed outside this stream's folder. No builds or test suites run. Stack left up and untouched.
