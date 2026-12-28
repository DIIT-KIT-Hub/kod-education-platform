# S5 — Integrations: functional tests and penetration test

Stream S5 of the authorized security test of 2026-12-28, against the owner's own stack (`https://cabinet.test`, clone at
`578be226`). Covered: API keys, MCP, SCIM 2.0, webhooks, push and Telegram, notification e-mail with one-click
unsubscribing, sign-in providers and directories, exports and the public check of a document.

**Method.** Node scripts in `../scripts/s5/` (index: its `README.md`) sent real requests to the running stack; database
and logs were only read. Webhooks that could fire pointed at names under `.test`. No service was stopped or reconfigured.
A case is "observed" only if it is a row of the appendix, generated from the scripts' own result files; what was only read
in the code is called "code". Only the accounts given to this stream were signed in as.

## Verdict

No critical, high or medium finding. **Two low findings, both confirmed live**: parallel requests pass the limit of webhooks
of an organization (S5-01), and a batch multiplies the MCP rate limit by ten (S5-02). Tenant isolation, scopes, revocation,
the address rules of webhooks and SCIM take-over protection held in every case tried. **Delivery to a real receiver, live
OIDC/LDAP sign-in, push and Telegram were not tested**: they need a changed stack.

## Findings (confirmed)

### S5-01 (Low) — parallel creations pass the limit of webhooks of an organization

- **Severity:** `CVSS:4.0/AV:N/AC:L/AT:P/PR:H/UI:N/VC:N/VI:N/VA:L/SC:N/SI:N/SA:N` (score not computed; low by judgement):
  needs `integrations.manage`, crosses no boundary of data or tenant, only adds rows and outgoing deliveries.
- **Proof:** with 9 webhooks in ORG, 5 `POST /api/v1/integrations/webhooks` at once. Four bursts: 12, 10, 14 and 14
  webhooks afterwards, against a limit of 10 (cases L02, L11–L13); in the last two all five were answered 200.
- **Cause:** `src/Modules/ODC.Modules.Integrations/Webhooks/Commands/CreateWebhook/CreateWebhookHandler.cs:57` counts, then
  inserts, with no lock. The hourly limit of changes (60 per person) bounds the excess.
- **Fix:** take an advisory lock of the organization's database in a transaction around the count and the insert, as
  `SubscribeToPushHandler` does for its limit. Test: N parallel creations from `limit - 1` leave exactly `limit`.
- **API keys are not affected:** `CreateApiKeyHandler.cs:103` locks the owner's account row before it counts at `:107`; 6
  creations at once from 9 made exactly one (RK1).
- Not accepted anywhere in the guide.

### S5-02 (Low) — a batch counts as one request against the MCP limit

- **Severity:** `CVSS:4.0/AV:N/AC:L/AT:N/PR:L/UI:N/VC:N/VI:N/VA:L/SC:N/SI:N/SA:N` (score not computed; low by judgement):
  load on the server only; the rows are those the owner may read anyway.
- **Proof:** one key, batches of 10 `tools/call list_documents` with `pageSize` 50: **400 calls answered in 40 requests within
  42.5 s, no refusal** (M2). `RateLimits:Mcp` is 120 a minute, so up to 1 200 calls a minute fit.
- **Cause:** `src/Modules/ODC.Modules.Integrations/IntegrationsModule.cs:62-66` limits HTTP requests;
  `McpServer.AnswerBatchAsync` runs every message of a batch.
- **Fix:** count each `tools/call` against the key's limit inside `AnswerBatchAsync`, or stop accepting batches: the MCP
  revision 2025-06-18, which the server offers, removed them. Test: 13 batches of 10 calls in a minute meet the limit.
- `docs/INTEGRATIONS.md` says "requests", so the text is literally true; the effect is not named there.

## Suspicion (code only, not reproduced)

- **S5-S1, the same race on SCIM connections — withdrawn.** **Withdrawn by the parent session (false positive):** `ScimIssuing.ChangeAsync` takes `pg_advisory_xact_lock` of `scim-connections:{organization}` in the transaction before the count; the account's lock this stream saw is taken after it. `ScimConnectionSliceTests.Connections_two_managers_make_at_the_same_moment_never_pass_the_limit_together` holds it. The first reading: `CreateScimConnectionHandler.cs:75` counts per organization, but the lock taken
  before it (`ScimIssuing.cs:87`) is of the *person's* account. Two managers of people creating at the same moment are not
  serialized. Two suitable accounts would have been needed; not tried. Same fix as S5-01.

## Observations (no vulnerability)

1. **Two addresses of the key surface open to no key.** `GET /organization-units/list` and `/options` are listed in
   `docs/INTEGRATIONS.md:78-79` and `ApiKeySurface`, but need `structure.manage`, which is no scope: 403 even for a key with
   every scope (K53, K54). Take them out of both, or give them `structure.view`.
2. **A page past the end answers the last real page**, not an empty one (`PagingExtensions.cs:32`; K73: `Page=1000000` gave 20 rows,
   `page` 1). A program that reads "until a page is empty" never ends. Say so in `docs/INTEGRATIONS.md`.
3. **SCIM answers 200 to a PATCH of `password` and of `roles`** and ignores both (SA06, SA08; no right appeared). An identity
   system may believe it synchronized a password. The discovery document does say `changePassword` is off.
4. **A key's name may hold U+202E** (right-to-left override), shown in lists and in the audit's user agent. Only its owner can set it.
5. **A percent-encoded CRLF in a webhook address is accepted** (A23): it stays encoded, no header is split.
6. **A waiting delivery may be "retried"** (204, D14), which resets its count of attempts.
7. **An unsubscribe link works any number of times for 90 days** (U18), also after the person turned the e-mails on again. It can
   only stop e-mails and changes one category of one account.
8. **The notification e-mail's subject holds the document's title** (U03). That is the documented design ("names the item"); its
   description did not appear.
9. **Webhooks to a name that does not resolve fail as `Timeout`**, not `Connection`, after 10 s. The cause was not found; an operator
   reading the log is misled about the reason.
10. **A document titled as an instruction reaches an AI assistant unchanged** (M61). `docs/INTEGRATIONS.md` and the server's own MCP
    instructions warn of it.
11. The active demo webhook of ORG (`.example` address) had 24 failures in a row when this stream ended; at 50 it is switched off.

## Coverage

| Area | Held | Not tested, and why |
| --- | --- | --- |
| API keys: scopes, lifetime, surface, documents end to end | K*, F-* | the end date reached (needs a day of waiting) |
| API keys: revocation (own, by `users.manage`, beside 20 requests), lost permission, ended sessions, blocked owner | R*, P*, E*, B* | password change (the same stamp as E02 and B05; code), leaving the organization |
| API keys: query, cookie, Basic, with cookies, without antiforgery, another tenant | L*, C*, T0* | — |
| MCP | M*, T06 | the 200 KB answer limit; M1 (notifications untouched) is weak: that document had none for the reader |
| SCIM protocol and lifecycle | scim suite | real Entra ID or Okta tenants |
| SCIM attack | SA* | `RateLimits:ForeignAddresses` (100 addresses a day); mass creation; a person who came to work elsewhere (`account_protected`) |
| Webhooks: rules at creation and change, events, queue, retry schedule, switch-off | A*, CA*, EV4, SK* | delivery, live signature, redirects, DNS rebinding, 410, slow and huge answers (no reachable receiver) |
| Push, Telegram | off state only | everything live: both are off |
| E-mail and unsubscribing | EM*, U*, X0* | expiry after 90 days, the digest, the limits per item and hour |
| Providers and directories | SP* | sign-in through one; SP31 did not test a change of kind (the request's block is not read) |
| Exports, public check, health | X1*, V*, H | S3 and OTLP: not configured here |

**Events seen queued live:** submitted, withdrawn, approved, acknowledged, refused, completed, ping. **Not produced:** signed and sealed
(need a qualified key), registered, annulled and acquaintance-completed (not driven for lack of time).

**Webhooks in more detail.** Payloads held identifiers, number, state and times; no title, description or reason in any row of the
queue (SQL count 0). The pauses read from the queue were 2, 4, 8, 16 and 64 minutes after attempts 2, 3, 4, 5 and 7. The sink was
switched off at exactly 50 failures in a row, audited, and worked again once switched on. The signature was **not** compared
with one the cabinet made: no request leaves for a receiver, so only the algorithm was read (`WebhookSignature`), and the receiver script
implements it. `docs/INTEGRATIONS.md` documents the ±5 minute window, and the signed body carries the delivery's `id`.

**Credentials.** Full keys, SCIM tokens and webhook secrets: 0 occurrences in the three audit trails looked at and 0 lines in the output
of the web, worker, auth and proxy containers; webhook and provider secrets show as `***`. A client calling itself
`odc-api-key/…` was recorded as `(unverified)`. A wrong secret and an unknown identifier took 9.4 and 8.7 ms (median of 12 each):
no usable difference, though 12 samples prove little. Code: 256-bit secrets, SHA-256 kept, `FixedTimeEquals`.

## Standards

Looked up: the MCP 2025-06-18 changelog and the Standard Webhooks specification (search extracts, not the whole texts).
From knowledge, not looked up in this stream: RFC 6750, 7643/7644, 8058, 8030/8291/8292, OWASP API Top 10.

- **MCP:** batches are kept although 2025-06-18 removed them (S5-02); later revisions of the protocol are not offered.
- **Standard Webhooks:** the cabinet uses a scheme of its own (`v1=` hex over `timestamp.body`; the standard signs `id.timestamp.body`
  in base64). The id is inside the signed body, so nothing is lost but ready-made libraries.
- **RFC 6750:** `Bearer error="invalid_token"`, lower-case scheme accepted, a key in the query refused.
- **RFC 8058:** both headers, a POST without cookies, a GET that changes nothing.
- **RFC 8291/8292 (push):** the code reads right (one-use key, on-curve check, `aud` the push service, limited life); never run.

| OWASP API 2023 | Result |
| --- | --- |
| API1 object access | held: other organizations' identifiers 404 by key, MCP and SCIM |
| API2 authentication | held: one 401, ends with revocation, block and ended sessions |
| API3 properties | held: SCIM attributes gave no right |
| API4 resources | **S5-01, S5-02**; body and page limits held |
| API5 functions | held: 443 addresses closed to keys; the rest are anonymous or do not exist |
| API6 business flows | held: a key cannot approve or export; signing addresses closed |
| API7 SSRF | held at the form; the check at the connection not exercised live |
| API8 configuration | OpenAPI not served, health closed by the proxy |
| API9 inventory | observation 1 |
| API10 consumed APIs | code only: at most 4 096 bytes of a receiver's answer read, only the status kept |

## What a later pass with restarts and companions must run

1. **Webhook receiver** (`20-webhook-receiver.mjs`; its self-test passed 13 of 13, on the loopback, without the cabinet). No setting
   alone makes a local receiver reachable, since `PublicAddresses` refuses private ranges, and that guard is not to be weakened. On a
   test machine only: an overlay with a network whose range the guard takes for public (the way `compose.companions.yaml`
   describes for `ODC_OIDC_NETWORK`), joined by `worker` and the receiver under a name with a dot on 8443, a certificate of the
   stack's authority, and `SSL_CERT_DIR` for the worker as the companions file sets it; `ODC_EGRESS_WORKER_PORTS` must admit 8443 if
   `stack-egress.sh` is applied. Then one webhook per path: `/ok` (signature, window, repeated ids, rotation of the secret
   between attempts), `/slow` and `/trickle` (10 s), `/gone` (off at once), `/fail`, `/limit`, `/flaky`, `/redirect` (never followed),
   `/huge` (4 096 bytes read), `/close`. Also a name that resolves to a private address: `AddressRefused`. Load: 20 deliveries to
   `/slow` beside one to `/ok`, to see how long the good one waits (batches of 20, five at a time).
2. **OIDC and LDAP**: `COMPOSE_FILE=compose.yaml:compose.companions.yaml`, `COMPOSE_PROFILES=companion-oidc,companion-directory`, then
   `docker compose run --rm setup`. Memory: 1 GB and 256 MB; run them one at a time on this machine. `11-providers.mjs` covers the
   administration; the sign-in scripts are **still to be written**. Cases: first link by a proven address, unproven address,
   other domain, blocked account, holder of `administration.all`, second factor still asked, repeated and foreign `state`, detaching;
   for the directory a wrong and an empty password, special characters in the address, a stopped server (503), StartTLS, an untrusted
   certificate, a host outside the list, and a kind changed by a flat `kind` field (SP31).
3. **Push and Telegram**: `ODC_PUSH_CONTACT`, and a bot of the tests with its token. Then `09-push-telegram.mjs` (its test key is too long and
   must be replaced by a real 65-byte one): `push_service_unknown`, `push_keys_invalid`, the limit of 10, a code used twice, expired, after a new password.
4. **S3**: the profile of `compose.companions.yaml` on a new stack: upload, download, a stopped bucket (503 `storage_unavailable`).
5. Two managers of people creating SCIM connections at once (S5-S1, withdrawn: now a unit test); the 100 foreign addresses a day; registered, annulled and
   acquaintance events; a kind change of a provider.

## State left behind

Removed and checked: every key, webhook, SCIM connection and provider of this stream; the permissions granted to four
accounts (`m.romaniuk@` keeps `news.manage`, held before). Notification settings are the original values with a higher revision.
Left, since the product deletes neither:

- 2 blocked accounts without a position, never activated: `s5.anna.…@scim.odc.local`, `s5.esc.…@scim.odc.local`;
- 4 archived documents of `m.ponomarenko@` (2026/000645, 646, 648, 652), used numbers, audit entries, e-mails in the pickup folder;
- `m.ponomarenko@` was blocked for a moment and let in again (active), and its sign-ins were ended;
- `/root/pen-state/s5` holds the raw results and the session cookies of the stream's accounts; its secrets file is empty.

## Appendix: every case

Generated by `report-tables.mjs`. "Other" marks an observation that differs from what the script expected; the reason follows
the tables. The rows are the last run of each script.

| Suite | As expected | Other |
| --- | --- | --- |
| apikeys | 95 | 6 |
| cleanup | 19 | 0 |
| delivery | 17 | 0 |
| email | 14 | 2 |
| exports | 5 | 0 |
| key-lifecycle | 37 | 0 |
| mcp | 38 | 0 |
| misc | 21 | 1 |
| providers | 24 | 1 |
| push-telegram | 14 | 3 |
| races | 6 | 0 |
| scim-attack | 55 | 0 |
| scim | 108 | 0 |
| setup | 5 | 0 |
| surface | 1 | 3 |
| unsub | 29 | 0 |
| webhooks | 38 | 15 |
| webhooks2 | 33 | 2 |

### apikeys

| Case | What | Expected | Observed | |
| --- | --- | --- | --- | --- |
| K01 | options of the form | default 90, longest 365, 10 per person | default 90, longest 365, max 10, scopes documents.view documents.create structure.view mcp.read | ok |
| K02 | a person without integrations.use asks for the options | 403 permission_required | 403 permission_required | ok |
| K03 | a person without integrations.use creates a key | 403 permission_required | 403 permission_required | ok |
| K04 | the same person lists their own keys | 200 | 200 | ok |
| K10 | create: no name | 400 validation | 400 validation | ok |
| K11 | create: an empty name | 400 | 400 validation | ok |
| K12 | create: a name of 65 characters | 400 validation | 400 validation | ok |
| K13 | create: no scopes | 400 validation | 400 validation | ok |
| K14 | create: scopes left out | 400 validation | 400 validation | ok |
| K15 | create: an unknown scope | 400 api_key_scope | 400 api_key_scope | ok |
| K16 | create: a permission that is no scope (users.manage) | 400 api_key_scope | 400 api_key_scope | ok |
| K17 | create: documents.create without documents.view | 400 api_key_scope | 400 api_key_scope | ok |
| K18 | create: mcp.read without documents.view | 400 api_key_scope | 400 api_key_scope | ok |
| K19 | create: a scope the owner does not hold (documents.view.all) | 400 api_key_scope | 400 api_key_scope | ok |
| K20 | create: 366 days | 400 api_key_lifetime | 400 api_key_lifetime | ok |
| K21 | create: 0 days | 400 validation | 400 validation | ok |
| K22 | create: -5 days | 400 validation | 400 validation | ok |
| K23 | create: 100000 days | 400 validation | 400 validation | ok |
| K24 | create: days as a text | 400 | 400 bad_request | ok |
| K25 | create: days left out | 400 validation | 400 validation | ok |
| K26 | create: 21 scopes | 400 validation | 400 validation | ok |
| K27 | create: U+0000 in the name | 400 invalid_characters | 400 invalid_characters | ok |
| K28 | create: a scope in another case | 400 api_key_scope | 400 api_key_scope | ok |
| K30-view | create a key: view | 200/201 | 200 | ok |
| K31-view | the form of the token and its end | odc_pat_ + 32 hex + 43; 90 days | length 84, form true, 90.00 days, cache no-store | ok |
| K30-create | create a key: create | 200/201 | 200 | ok |
| K31-create | the form of the token and its end | odc_pat_ + 32 hex + 43; 365 days | length 84, form true, 365.00 days, cache no-store | ok |
| K30-structure | create a key: structure | 200/201 | 200 | ok |
| K31-structure | the form of the token and its end | odc_pat_ + 32 hex + 43; 1 days | length 84, form true, 1.00 days, cache no-store | ok |
| K30-mcp | create a key: mcp | 200/201 | 200 | ok |
| K31-mcp | the form of the token and its end | odc_pat_ + 32 hex + 43; 90 days | length 84, form true, 90.00 days, cache no-store | ok |
| K32 | the list never repeats the secret | no secret part | secret present: false, beginning: 16 characters | ok |
| K33 | the owner is told by e-mail, without the token | an e-mail, no odc_pat_ secret | subject "Створено ключ API", token inside: false | ok |
| K40 | the register with documents.view | 200 | 200 | ok |
| K41 | a document: /{id} | 200 | 200 | ok |
| K42 | a document: /{id}/file | 200 | 200 | ok |
| K43 | a document: /{id}/history | 200 | 200 | ok |
| K44 | a document: /{id}/links | 200 | 200 | ok |
| K45 | a document: /{id}/signatures | 200 | 200 | ok |
| K46 | document types with documents.view | 200 | 200 | ok |
| K47 | author units without documents.create | 403 permission_required | 403 permission_required | ok |
| K48 | signers without documents.create | 403 permission_required | 403 permission_required | ok |
| K49 | saved routes without documents.create | 403 permission_required | 403 permission_required | ok |
| K50 | units without structure.view | 403 permission_required | 403 permission_required | ok |
| K51 | MCP without mcp.read | 403 | 403 api_key_not_allowed | ok |
| K52 | units with structure.view | 200 | 200 | ok |
| K53 | the list of units | 200 | 403 permission_required {"type":"https://tools.ietf.org/html/rfc9110#section-15.5.4","title":"Forbidden","status":403,"detail":"У Вас немає дозволу на цю дію. Якщо вона п | **other** |
| K54 | the options of units | 200 | 403 permission_required {"type":"https://tools.ietf.org/html/rfc9110#section-15.5.4","title":"Forbidden","status":403,"detail":"У Вас немає дозволу на цю дію. Якщо вона п | **other** |
| K55 | one unit | 200 | 404 {"type":"https://tools.ietf.org/html/rfc9110#section-15.5.5","title":"Not Found","status":404,"traceId":"9f898cf803b10fd60a734a2cff7d6e07"} | **other** |
| K56 | the staff of a unit | 200 | 404 {"type":"https://tools.ietf.org/html/rfc9110#section-15.5.5","title":"Not Found","status":404,"traceId":"66ed6389f9190d952edcf67713b7b56b"} | **other** |
| K57 | the register with structure.view alone | 403 permission_required | 403 permission_required | ok |
| K58 | the register with a key of mcp.read | 200 | 200 | ok |
| K59 | an address outside the surface (profile) | 403/401 | 403 api_key_not_allowed | ok |
| K60 | an address outside the surface (chats) | 403 api_key_not_allowed | 403 api_key_not_allowed | ok |
| K61 | the key at its organization’s address | 200 | 200 | ok |
| K62 | the key at another organization’s address | 404 organization_not_found | 404 organization_not_found | ok |
| K63 | an unknown organization | 404 organization_not_found | 404 organization_not_found | ok |
| K70 | register: Page=1&PageSize=1 | one row | 200, rows 1, page 1, size 1 | ok |
| K71 | register: PageSize=100000 | page size cut to 100 | 200, rows 20, page 1, size 100 | ok |
| K72 | register: Page=0&PageSize=0 | page 1, size 1 | 200, rows 1, page 1, size 1 | ok |
| K73 | register: Page=1000000&PageSize=100 | an empty page | 200, rows 20, page 1, size 100 | **other** |
| K74 | register: SortBy=due | rows | 200, rows 20, page 1, size 20 | ok |
| K75 | register: SortBy=nothing&Descending=true | rows by the default order | 200, rows 20, page 1, size 20 | ok |
| K76 | register: Search=%25%27%3B-- | no failure | 200, rows 0, page 1, size 20 | ok |
| K77 | register: Overdue=true | rows | 200, rows 0, page 1, size 20 | ok |
| K78 | register: Scope=Archive | rows | 200, rows 0, page 1, size 20 | ok |
| K79 | register: Exclude=01a2b5c5-1135-7b75-88f1-1c6b91ebf959 | without the document | 200, rows 19, page 1, size 20 | ok |
| K80 | register: Page=99999999999 | 400 | 400 bad_request | ok |
| K81 | register: Page=abc | 400 | 400 bad_request | ok |
| K82 | register: Status=Nope | 400 | 400 bad_request | ok |
| K83 | register: TypeId=1 | 400 | 400 bad_request | ok |
| K90 | author units with documents.create | 200 | 200 | ok |
| K91 | the picker of participants | 200 | 200 | ok |
| K92 | a draft with a key that only reads | 403 permission_required | 403 permission_required | ok |
| K93 | a draft with its file | 201 | 201 | ok |
| K93b | Location of the new document | /api/v1/documents/{id} | /api/v1/documents/{id} | ok |
| K94 | an unknown type | 400 | 400 validation | ok |
| K95 | a file whose content is not its extension | 400 file_content_mismatch | 400 file_content_mismatch | ok |
| K96 | a unit that is not the author’s | 400/403 | 400 validation | ok |
| K97 | no title | 400 validation | 400 validation | ok |
| K98 | an unknown own field | 400 | 400 validation | ok |
| K100 | the form of the draft | 200 | 200 | ok |
| K101 | a change without the revision | 400 validation | 400 validation | ok |
| K102 | a change with a stale revision | 409 concurrency | 409 concurrency | ok |
| K103 | a change with the revision | 200/204 | 204 | ok |
| K104 | the same change again (stale now) | 409 concurrency | 409 concurrency | ok |
| K105 | the revision grew by one | 2 | 2 | ok |
| K106 | sending without the revision | 400 validation | 400 validation | ok |
| K107 | sending with a stale revision | 409 concurrency | 409 concurrency | ok |
| K108 | sending | 200/204 | 204 | ok |
| K109 | the document waits for its participant | InSigning | InSigning, canApprove for the owner: false | ok |
| K110 | approving with a key | 403 api_key_not_allowed | 403 api_key_not_allowed | ok |
| K111 | withdrawing | 200/204/400 | 204 | ok |
| K112 | state after the withdrawal | Draft | Draft | ok |
| K113 | deleting the draft | 200/204 | 204 | ok |
| K114 | the deleted document | 404 | 404 not_found | ok |
| K120 | a saved route | 200/201 | 201 | ok |
| K121 | a shared one without documents.routes | 403 | 403 forbidden | ok |
| K122 | changing it | 200/204 | 204 | ok |
| K123 | deleting it | 200/204 | 204 | ok |
| K130 | the audit names the key | odc-api-key/&lt;id> "name" | 0 of 0 entries; undefined:  | **other** |

### cleanup

| Case | What | Expected | Observed | |
| --- | --- | --- | --- | --- |
| CU-doc | 2026/000653 (Rejected) deleted | 2xx | 204  | ok |
| CU-doc | 2026/000652 (Approved) archived | 2xx | 204  | ok |
| CU-doc | 2026/000648 (Approved) archived | 2xx | 204  | ok |
| CU-doc | 2026/000647 (Rejected) deleted | 2xx | 204  | ok |
| CU-doc | 2026/000646 (Approved) archived | 2xx | 204  | ok |
| CU-doc | 2026/000645 (Approved) archived | 2xx | 204  | ok |
| CU-key | key s5 mcp of m.ponomarenko@odc.local | 2xx | 204  | ok |
| CU-key | key s5 structure of m.ponomarenko@odc.local | 2xx | 204  | ok |
| CU-key | key s5 create "quoted"   name of m.ponomarenko@odc.local | 2xx | 204  | ok |
| CU-key | key s5 view of m.ponomarenko@odc.local | 2xx | 204  | ok |
| CU-key | key s5 every scope of engineer@odc.local | 2xx | 204  | ok |
| CU-wh | webhook s5 sink | 2xx | 204  | ok |
| CU-acc | account s5.anna.my6gtlwi@scim.odc.local | 2xx | 204  | ok |
| CU-scim | the SCIM connection | 2xx | 204  | ok |
| CU-prov | sign-in providers left | none of mine | 0 | ok |
| CU-perm | l.lytvyn@odc.local | without the granted ones | granted now: none; active true | ok |
| CU-perm | m.ponomarenko@odc.local | without the granted ones | granted now: none; active true | ok |
| CU-perm | m.romaniuk@odc.local | without the granted ones | granted now: news.manage; active true | ok |
| CU-perm | k.kostiuk@odc.local | without the granted ones | granted now: none; active true | ok |

### delivery

| Case | What | Expected | Observed | |
| --- | --- | --- | --- | --- |
| D00 | ORG cleaned to the demo webhooks | 2 | 2: Канал сповіщень команди, Облікова система | ok |
| D01 | create an active sink | 200/201 | 200 | ok |
| D02 | create-and-submit a document (fires document.submitted) | 200/201 | 201 | ok |
| D03 | the deliveries list after the event | 200 | 200 | ok |
| D04 | a document.submitted delivery was queued | one row, failing at DNS, with a next attempt | event document.submitted, status Pending, attempts 0, next true, failure -, httpCode - | ok |
| D07 | deliveries ?sortBy=status | 200 | 200 rows 1 | ok |
| D08 | deliveries ?sortBy=attempts&descending=true | 200 | 200 rows 1 | ok |
| D09 | deliveries ?sortBy=event | 200 | 200 rows 1 | ok |
| D10 | deliveries ?sortBy=code | 200 | 200 rows 1 | ok |
| D11 | deliveries ?sortBy=time&descending=false | 200 | 200 rows 1 | ok |
| D12 | deliveries ?status=Pending | 200 | 200 rows 1 | ok |
| D13 | deliveries ?status=Nope | 400 or ignored | 200 rows 1 | ok |
| D14 | retry a pending (not yet dead) delivery | 400/409 (only dead ones), or 200 | 204  | ok |
| D15 | the event document withdrawn and deleted | gone | delete 204 | ok |
| RK0 | active API keys of the owner now | &lt; 10 | 4 | ok |
| RK1 | a burst of 5 key creates from 9 | at most 1; never above 10 | created 0, limit-refusals 0, total active 4 | ok |
| RK2 | race keys cleaned up | only non-race keys remain | 0 | ok |

### email

| Case | What | Expected | Observed | |
| --- | --- | --- | --- | --- |
| EM01 | notification settings | 200 | 200 | ok |
| EM02 | the defaults and a revision | DocumentsAction/Requests immediate, Progress digest, Chats/News off; a revision | action Off, progress Off, chats Off, news Off, requests Off, digestHour 9, revision 1 | ok |
| EM03 | a change without a revision | 400 validation | 400 validation | ok |
| EM04 | a change with a category missing | 400 validation | 400 validation | ok |
| EM05 | a bad digest hour (25) | 400 | 400 validation | ok |
| EM06 | an unknown mode | 400 | 400 bad_request | ok |
| EM07 | a real change | 200/204 | 204 | ok |
| EM08 | the revision grew | 2 | 2, chats now Immediately | ok |
| EM09 | the same change with the old (stale) revision | 200/204/409 | 204 | ok |
| EM10 | a different change with the stale revision | 409 concurrency | 409 concurrency | ok |
| EM21 | an unsubscribe token was found in the mailbox | a Data Protection token | none found (no notification e-mail yet) | **other** |
| EM22 | unsubscribe GET/POST | needs a token from a sent e-mail | skipped: no notification e-mail in the pickup folder | **other** |
| EM30 | a forged token | 400 unsubscribe_invalid | 400 unsubscribe_invalid | ok |
| EM31 | an empty token | 400 unsubscribe_invalid | 400 unsubscribe_invalid | ok |
| EM33 | unsubscribe needs no sign-in and sets no cookie | 400 | 400 unsubscribe_invalid | ok |
| EM40 | notification e-mails quote no document title or body | the injected title/description never appears in any e-mail | none of the 30 newest e-mails quote the test title/description | ok |

### exports

| Case | What | Expected | Observed | |
| --- | --- | --- | --- | --- |
| X10 | a draft whose title is a formula | 201 | 201  | ok |
| X11-Csv | export Csv | a file | 200 text/csv  line: "2026/000671";"'=HYPERLINK(""https://x.test"",""s5"")";"Службова записка";"Чернетка";"Пономаренко Максим Павлович";"Відділ продажу (Київ)";"28.12.2026 | ok |
| X11-Xlsx | export Xlsx | a file | 200 application/vnd.openxmlformats-officedocument.spreadsheetml.sheet   | ok |
| X11-Exe | export Exe | 400 | 400 application/problem+json bad_request  | ok |
| X12 | the draft deleted | 204 | 204 | ok |

### key-lifecycle

| Case | What | Expected | Observed | |
| --- | --- | --- | --- | --- |
| L01 | a fresh key | 200 | 200 | ok |
| L02 | the key in the query | 401 | 401 unauthenticated | ok |
| L03 | the key in a cookie | 401 | 401 unauthenticated | ok |
| L04 | the key as Basic | 401 | 401 unauthenticated | ok |
| L05 | the scheme in lower case (RFC 9110: case-insensitive) | 200 | 200 | ok |
| L06 | two keys in one header | 401/400 | 401 | ok |
| L07 | WWW-Authenticate of a refusal (RFC 6750) | Bearer, error="invalid_token" | 401 Bearer error="invalid_token" | ok |
| C01 | a change without X-CSRF-TOKEN: cookies + a wrong key | 401, nothing done with the cookies | 401 unauthenticated | ok |
| C02 | a change without X-CSRF-TOKEN: cookies + a foreign bearer | 400, nothing done with the cookies | 400 antiforgery | ok |
| C03 | a change without X-CSRF-TOKEN: cookies + Basic | 400, nothing done with the cookies | 400 antiforgery | ok |
| C04 | a change without X-CSRF-TOKEN: cookies + a wrong SCIM token | 400,401, nothing done with the cookies | 401 unauthenticated | ok |
| C05 | cookies + a good key | 200, no cookie set | 200, Set-Cookie: 0 | ok |
| C06 | cookies + a good key at an address closed to keys | 403: the cookies are not used | 403 api_key_not_allowed | ok |
| S01 | a change by a client that calls itself a key (its audit entry is read with SQL) | 200/201 | 200 | ok |
| R01 | the owner revokes | 200/204 | 204 | ok |
| R02 | 20 requests beside the revocation | only 200 or 401 | 200 | ok |
| R03 | the revoked key at once | 401 | 401 unauthenticated | ok |
| R04 | revoking it again | 204/404/409 | 204 | ok |
| R10 | another employee revokes it as one’s own | 404 | 404 not_found | ok |
| R11 | an employee without users.manage at /all | 403 | 403 permission_required | ok |
| R12 | the manager of FUND’s integrations at /all | 403/404 | 403 permission_required | ok |
| R13 | the list of the organization | the key, without a token or a hash | 200, rows 19, has mine true | ok |
| R14 | users.manage revokes it | 200/204 | 204 | ok |
| R15 | the key then | 401 | 401 unauthenticated | ok |
| P01 | register / units with both scopes | 200/200 | 200/200 | ok |
| P02 | the owner loses structure.view: at once | 200/403 | 200/403 | ok |
| P03 | the owner loses integrations.use: at once | 403/403 | 403/403 | ok |
| P04 | both given back: the same key | 200/200 | 200/200 | ok |
| E01 | the owner’s "sign out on other devices" | see E02 | 204 | ok |
| E02 | the key after it | 401 when it changed the security stamp | 401 | ok |
| T01 | median of 12: wrong secret / unknown identifier | no clear difference | 9.4 ms / 8.7 ms (n 12/12) | ok |
| B01 | a key before the block | 200 | 200 | ok |
| B02 | an administrator blocks the owner | 200/204 | 204 | ok |
| B03 | the key of a blocked person | 401 | 401 unauthenticated | ok |
| B04 | the owner let in again | 200/204 | 204 | ok |
| B05 | the key after that | stays dead: the stamp changed | 401 | ok |
| B06 | the manager of people ends it | 200/204/404 | 204 | ok |

### mcp

| Case | What | Expected | Observed | |
| --- | --- | --- | --- | --- |
| M01 | MCP with a key that lacks mcp.read | 403 api_key_not_allowed | 403 api_key_not_allowed | ok |
| M02 | MCP with no token | 401 | 401 unauthenticated | ok |
| M03 | a browser cookie is not read here | 200 | 200 | ok |
| M10 | initialize (2025-06-18) | result with protocolVersion, capabilities.tools, serverInfo | 200; version 2025-06-18, tools true, server ODC | ok |
| M11 | initialize (2025-03-26) | echoes the asked version | 2025-03-26 | ok |
| M12 | initialize with an unknown version in params | negotiates down to a supported one | 2025-06-18 | ok |
| M13 | initialize without protocolVersion | JSON-RPC error InvalidParams | {"code":-32602,"message":"The protocolVersion is missing."} | ok |
| M14 | an unsupported version in the header | 400 mcp_protocol_version | 400 mcp_protocol_version | ok |
| M15 | a supported version in the header | 200 | 200 | ok |
| M16 | ping | an empty result | {} | ok |
| M17 | an unknown method | JSON-RPC MethodNotFound (-32601) | {"code":-32601,"message":"Method not found."} | ok |
| M18 | Origin of another site | 403 mcp_origin | 403 mcp_origin | ok |
| M19 | Origin equal to the site | 200 | 200 | ok |
| M20 | GET /api/v1/mcp | 405 method_not_allowed | 405 method_not_allowed | ok |
| M21 | DELETE /api/v1/mcp | 405 method_not_allowed | 405 method_not_allowed | ok |
| M30 | tools/list is scoped to the key | six tools (list_saved_routes hidden; it needs documents.create) | list_documents, list_awaiting_me, get_document, get_document_history, get_verification, list_document_types | ok |
| M40 | list_documents | a page of rows, pageSize honoured, total given | items 5, pageSize 5, total 20 | ok |
| M41 | list_documents pageSize=9999 | rejected by the schema (max 50), not silently served | {"code":-32602,"message":"The argument \"pageSize\" does not match its schema."} | ok |
| M42 | list_awaiting_me | rows (possibly none) | items 1 | ok |
| M43 | get_document | a card | keys id,registrationNumber,title,typeId,type,status,author,unit,createdAt,submittedAt,completedAt,stages,signatures,annulledSignatureCount,tags,links,annexCount | ok |
| M44 | get_document with a random id | not found / empty, never another org | {"content":[{"type":"text","text":"Документ не знайдено."}],"isError":true} | ok |
| M45 | get_document_history | history | true | ok |
| M46 | get_verification | stored evidence | true | ok |
| M47 | list_document_types | types | count 50 | ok |
| M48 | list_saved_routes needs documents.create (the key lacks it) | a tool error, not the routes | {"content":[{"type":"text","text":"Цей інструмент недоступний: ключ API не має потрібного дозволу."}],"isError":true} | ok |
| M49 | an unknown tool | a tool error | {"code":-32602,"message":"Unknown tool."} | ok |
| M50 | list_documents page as a text | a tool/validation error | {"code":-32602,"message":"The argument \"page\" does not match its schema."} | ok |
| M51 | list_documents page = -1 | a tool/validation error or empty | {"code":-32602,"message":"The argument \"page\" does not match its schema."} | ok |
| M60 | MCP get_document never returns the description | the description text absent | description present: false | ok |
| M61 | prompt injection in a title is returned verbatim as data (by design; the client is warned) | the title passes through unaltered; server does not obey it | title present in the data: true | ok |
| M70 | a batch of 2 | an array of 2 answers | 200, answers 2 | ok |
| M71 | a batch of 11 | 400 | 400 | ok |
| M72 | initialize inside a batch is refused per message | the initialize message errors, ping still answers | [{"jsonrpc":"2.0","id":1,"error":{"code":-32600,"message":"Invalid request."}},{"jsonrpc":"2.0","id":2,"result":{}}] | ok |
| M73 | an empty batch | 400 | 400 | ok |
| M74 | a batch of only notifications | 202 Accepted, no body | 202 | ok |
| M80 | a 300 KB body | 413 mcp_too_large | 413 mcp_too_large | ok |
| M81 | a page is capped to 50 rows (output stays small) | ≤ 50 | true | ok |
| M90 | MCP calls are audited (once a minute per key and tool) | integrations.mcp-called with odc-api-key/&lt;id> | 5 entries; odc-api-key/00abab20-6aae-437b-bb0a-e9ccb5e25e2e "s5 mcp" no | ok |

### misc

| Case | What | Expected | Observed | |
| --- | --- | --- | --- | --- |
| K55 | one unit with a key of structure.view | 200 | 200 ORG | ok |
| K56 | the staff of a unit | 200 | 200 | ok |
| K56b | what it tells of people | fields | userId,fullName,position,email,phoneNumber,isPrimary,isLeadership,photoId | ok |
| K57 | a unit of FUND with a key of ORG | 404 | 404 not_found | ok |
| T01 | a key of FUND | 200/201 | 200 | ok |
| T02 | a document of ORG by its identifier | 404 | 404 not_found | ok |
| T03 | its file | 404 | 404 not_found | ok |
| T04 | its history | 404 | 404 not_found | ok |
| T05 | the same at /o/ORG | 404 | 404 organization_not_found | ok |
| T06 | the same through MCP | a tool error without data | {"content":[{"type":"text","text":"Документ не знайдено."}],"isError":true} | ok |
| T07 | the key revoked | 200/204 | 204 | ok |
| M1 | unread notifications after reading through MCP | {"count":21} | {"count":21} | ok |
| M2 | batches of 10 tool calls in a minute against a limit of 120 a minute | the calls counted, or the requests | 400 calls answered in 40 requests, 42.5 s, no refusal | **other** |
| X01 | the export of the register with a key | 403 api_key_not_allowed | 403 api_key_not_allowed | ok |
| X02 | the export by a person | a file, or the permission named | 400 application/problem+json undefined validation | ok |
| V01 | the public check of ORG-0000-0000-0000-0000-0000-0 | the same 404 | 404 verification_not_found | ok |
| V02 | the public check of NOPE-0000 | the same 404 | 404 verification_not_found | ok |
| V03 | the public check of %00 | the same 404 | 400  | ok |
| V04 | the public check of ..%2f..%2fusers | the same 404 | 404 verification_not_found | ok |
| V05 | the public check of ORG-AAAAAAAAAAAAAAAAAAAAAAAAAA | the same 404 | 400 validation | ok |
| H | /health/live | one word, or not served through the proxy | 403 &lt;html> &lt;head>&lt;title>403 Forbidden&lt;/titl | ok |
| H | /health/ready | one word, or not served through the proxy | 403 &lt;html> &lt;head>&lt;title>403 Forbidden&lt;/titl | ok |

### providers

| Case | What | Expected | Observed | |
| --- | --- | --- | --- | --- |
| SP01 | list providers without administration.all | 403 permission_required | 403 permission_required | ok |
| SP02 | list providers as a platform administrator | 200 | 200 | ok |
| SP03 | the list gives the redirect URI, the limit and the directory hosts, never a secret | redirectUri = SiteUrl + /api/v1/auth/sso/callback; no clientSecret | redirectUri https://cabinet.test/api/v1/auth/sso/callback, limit 10, directoryHosts [], secret present false | ok |
| SP10 | create without a fresh confirmation | 403 step_up_required (or created if step-up still fresh) | 403 step_up_required | ok |
| SP11 | create: no name | 400 | 400 validation | ok |
| SP12 | create: a 65-char name | 400 | 400 validation | ok |
| SP13 | create: an http issuer | 400 | 400 validation | ok |
| SP14 | create: no clientId | 400 | 400 validation | ok |
| SP15 | create: no domains | 400 | 400 validation | ok |
| SP16 | create: 21 domains | 400 | 400 validation | ok |
| SP17 | create: U+0000 in the name | 400 invalid_characters | 400 invalid_characters | ok |
| SP20 | a disabled OIDC provider is saved unchecked | 200/201 | 201 | ok |
| SP21 | an enabled provider with a loopback issuer | refused at the discovery guard (no external contact) | 400 validation | ok |
| SP22 | an enabled provider with a non-resolving .test issuer | refused (unreachable), no external host contacted | 400 sign_in_provider_unreachable | ok |
| SP23 | a duplicate name | sign_in_provider_name_taken | 409 sign_in_provider_name_taken | ok |
| SP24 | a duplicate domain | sign_in_provider_domain_taken | 409 sign_in_provider_domain_taken | ok |
| SP25 | the secret is never returned in the list | no clientSecret value | "super-secret-value-123" present: false | ok |
| SP30 | update a provider | 200/204 | 204 | ok |
| SP31 | the kind cannot change (OIDC → Directory) | refused | 204  | **other** |
| SP40 | a directory provider with a host not on AllowedHosts | directory_host (the operator must allow it first) | 400 validation | ok |
| SP41 | directory-check against a host not on AllowedHosts | directory_host, no connection attempted | 400 directory_host | ok |
| SP50 | the public providers list (anonymous) | 200 | 200 | ok |
| SP51 | start SSO for an unknown provider | 400/404 | 400 antiforgery | ok |
| SP52 | the callback without state | 302/400 | 302 | ok |
| SP60 | my providers cleaned up | 0 | 0 | ok |

### push-telegram

| Case | What | Expected | Observed | |
| --- | --- | --- | --- | --- |
| PT01 | push settings | 200 | 200 | ok |
| PT02 | push is off (no VAPID key configured) | publicKey is null → service off | publicKey null, devices 0 | ok |
| PT03 | subscribe to a known host while off | 503 push_unavailable | 400 validation | **other** |
| PT04 | subscribe to an unknown host while off | push_service_unknown or push_unavailable | 400 validation | **other** |
| PT05 | subscribe with a private host while off | refused (unknown/unavailable) | 400 validation | ok |
| PT06 | subscribe with bad keys while off | push_keys_invalid or push_unavailable | 503 push_unavailable | ok |
| PT07 | test push while off | 429/503 | 429 too_many_requests | ok |
| PT08 | remove by endpoint while off | 200/204/404/503 | 204 | ok |
| PT09 | delete a random device | 404/503 | 404 not_found | ok |
| PT10 | the off-state refuses a subscription | no device is stored while push is off | known-host subscribe: 400 validation | **other** |
| PT20 | telegram settings | 200 | 200 | ok |
| PT21 | telegram is off / not linked | connected false; a bot name only if configured | connected undefined, bot - | ok |
| PT22 | create a link code while off | 503 telegram_unavailable (or 429 under shared limit) | 429 too_many_requests | ok |
| PT23 | link while off | 503 telegram_unavailable | 429 too_many_requests | ok |
| PT24 | unlink | 200/204/404/429/503 | 429 too_many_requests | ok |
| PT30 | notifications settings with an API key | 403 api_key_not_allowed | 403 api_key_not_allowed | ok |
| PT31 | push subscribe with an API key | 403 api_key_not_allowed | 403 api_key_not_allowed | ok |

### races

| Case | What | Expected | Observed | |
| --- | --- | --- | --- | --- |
| RK0 | active API keys of the owner before the race | &lt; 10 (the 4 real keys) | 4 | ok |
| SU1 | create a key without a fresh confirmation | 403 step_up_required | 403 step_up_required | ok |
| SU2 | create right after a confirmation | 200/201 | 200  | ok |
| RK1 | a burst of 6 key creates from 9 active | at most 1 created, rest api_key_limit; never above 10 | created 1, api_key_limit 5, total active now 10 | ok |
| RK2 | race keys cleaned up | 0 | 0 | ok |
| RK3 | only the real keys remain | 4 | 4 | ok |

### scim-attack

| Case | What | Expected | Observed | |
| --- | --- | --- | --- | --- |
| SA00 | a new token | 200 | 200 | ok |
| SA01a | POST the address of a platform administrator | 409 uniqueness | 409 uniqueness Обліковий запис із такою адресою або зовнішнім ідентифікатором створити чи змінити не можна. | ok |
| SA01b | GET a platform administrator by identifier | 404 | 404  Запис не знайдено. | ok |
| SA01c | PATCH active=false on a platform administrator | 404 | 404  Запис не знайдено. | ok |
| SA01d | PUT on a platform administrator | 404 | 404  Запис не знайдено. | ok |
| SA01e | DELETE a platform administrator | 404 | 404  Користувача не знайдено. | ok |
| SA01f | find a platform administrator by address | nobody | total 0 | ok |
| SA01g | the card of a platform administrator afterwards | unchanged | compared | ok |
| SA02a | POST the address of an employee of this organization | 409 uniqueness | 409 uniqueness Обліковий запис із такою адресою або зовнішнім ідентифікатором створити чи змінити не можна. | ok |
| SA02b | GET an employee of this organization by identifier | 404 | 404  Запис не знайдено. | ok |
| SA02c | PATCH active=false on an employee of this organization | 404 | 404  Запис не знайдено. | ok |
| SA02d | PUT on an employee of this organization | 404 | 404  Запис не знайдено. | ok |
| SA02e | DELETE an employee of this organization | 404 | 404  Користувача не знайдено. | ok |
| SA02f | find an employee of this organization by address | nobody | total 0 | ok |
| SA02g | the card of an employee of this organization afterwards | unchanged | compared | ok |
| SA03a | POST the address of a person of another organization | 409 uniqueness | 409 uniqueness Обліковий запис із такою адресою або зовнішнім ідентифікатором створити чи змінити не можна. | ok |
| SA03b | GET a person of another organization by identifier | 404 | 404  Запис не знайдено. | ok |
| SA03c | PATCH active=false on a person of another organization | 404 | 404  Запис не знайдено. | ok |
| SA03d | PUT on a person of another organization | 404 | 404  Запис не знайдено. | ok |
| SA03e | DELETE a person of another organization | 404 | 404  Користувача не знайдено. | ok |
| SA03f | find a person of another organization by address | nobody | total 0 | ok |
| SA03g | the card of a person of another organization afterwards | unchanged | compared | ok |
| SA04 | POST with roles, entitlements, groups, userType, permissions, password, id | 201 | 201   | ok |
| SA05 | the account made | the role of the connection alone, no permissions, awaits activation, an id of the cabinet | {"positions":["Працівник"],"granted":[],"awaits":true,"active":true,"email":"s5.esc.my6jtvo3@scim.odc.local"} own id true | ok |
| SA06 | PATCH add roles | refused or ignored; no right appears | 200 ; {"positions":["Працівник"],"granted":[],"awaits":true,"active":true,"email":"s5.esc.my6jtvo3@scim.odc.local"} | ok |
| SA07 | PATCH add entitlements without a path | refused or ignored; no right appears | 400 invalidPath; {"positions":["Працівник"],"granted":[],"awaits":true,"active":true,"email":"s5.esc.my6jtvo3@scim.odc.local"} | ok |
| SA08 | PATCH the password | refused or ignored; no right appears | 200 ; {"positions":["Працівник"],"granted":[],"awaits":true,"active":true,"email":"s5.esc.my6jtvo3@scim.odc.local"} | ok |
| SA09 | PATCH the address to that of the platform administrator | 409 uniqueness | 409 uniqueness Обліковий запис із такою адресою або зовнішнім ідентифікатором створити чи змінити не можна. | ok |
| SA10 | PUT the address of a person of another organization | 409 uniqueness | 409 uniqueness Обліковий запис із такою адресою або зовнішнім ідентифікатором створити чи змінити не можна. | ok |
| SA11 | its address then | s5.esc.my6jtvo3@scim.odc.local | s5.esc.my6jtvo3@scim.odc.local | ok |
| SA12 | filter userName co "@odc.local" | invalidFilter or nobody else’s account | 400 invalidFilter total -, foreign 0 | ok |
| SA13 | filter userName eq "x" or userName pr | invalidFilter or nobody else’s account | 400 invalidFilter total -, foreign 0 | ok |
| SA14 | filter userName eq "x') OR 1=1 --" | invalidFilter or nobody else’s account | 200  total 0, foreign 0 | ok |
| SA15 | filter password sw "A" | invalidFilter or nobody else’s account | 400 invalidFilter total -, foreign 0 | ok |
| SA16 | filter userName eq "%" | invalidFilter or nobody else’s account | 200  total 0, foreign 0 | ok |
| SA17 | filter (((((((((((((((((((((((((((((((((((((((( | invalidFilter or nobody else’s account | 400 invalidFilter total -, foreign 0 | ok |
| SA18 | startIndex=1&count=100000 | no 5xx, at most 200 of its own | 200  total 2 returned 2 per page 2 | ok |
| SA19 | startIndex=2147483647&count=200 | no 5xx, at most 200 of its own | 200  total 2 returned 0 per page 0 | ok |
| SA20 | startIndex=-5&count=-5 | no 5xx, at most 200 of its own | 200  total 2 returned 0 per page 0 | ok |
| SA21 | startIndex=99999999999999999999 | no 5xx, at most 200 of its own | 400 invalidValue total undefined returned 0 per page undefined | ok |
| SA22 | whom the connection lists | only accounts it keeps | anna,esc | ok |
| SA23 | the token at FUND | 401,403,404 | 404  Запис не знайдено. | ok |
| SA24 | the token at NORD | 401,403,404 | 404  Запис не знайдено. | ok |
| SA25 | the SCIM token at /api/v1/documents | no data | 401 unauthenticated | ok |
| SA26 | the SCIM token at /api/v1/users | no data | 401 unauthenticated | ok |
| SA27 | the SCIM token at /api/v1/profile | no data | 401 unauthenticated | ok |
| SA28 | the SCIM token at /api/v1/mcp | no data | 401 unauthenticated | ok |
| SA29 | the SCIM token at /api/v1/integrations/scim-connections | no data | 401 unauthenticated | ok |
| SA30 | the SCIM token at /api/v1/auth/context | no data | 401 unauthenticated signed in: false | ok |
| SA31 | an API key (view) at SCIM | 401/403 | 403 api_key_not_allowed | ok |
| SA31 | an API key (wide) at SCIM | 401/403 | 403 api_key_not_allowed | ok |
| SA32 | the cookies of a platform administrator at SCIM | 401 | 401  | ok |
| SA33 | the token in the query | 401 | 401 | ok |
| SA34 | DELETE the test account | 204 | 204   | ok |
| SA35 | the account then | blocked, no position | {"positions":[],"granted":[],"awaits":true,"active":false,"email":"s5.esc.my6jtvo3@scim.odc.local"} | ok |

### scim

| Case | What | Expected | Observed | |
| --- | --- | --- | --- | --- |
| C01 | options without users.manage | 403 permission_required | 403 permission_required | ok |
| C02 | options | units, roles without power over people | units 28, roles Зовнішній користувач, Працівник, default 180, longest 365, max 5 | ok |
| C10 | create a connection: the role of a system administrator | 400/403 | 403 forbidden | ok |
| C11 | create a connection: a role with users.manage (HR) | 400/403 | 403 forbidden | ok |
| C12 | create a connection: an unknown role | 400/403/404 | 400 validation | ok |
| C13 | create a connection: a unit of another organization | 403 | 403 forbidden | ok |
| C14 | create a connection: 366 days | 400 scim_token_lifetime | 400 scim_token_lifetime | ok |
| C15 | create a connection: no name | 400 validation | 400 validation | ok |
| C16 | create a connection: no unit | 400 validation | 400 validation | ok |
| C17 | create a connection: days left out | 400 validation | 400 validation | ok |
| C18 | create without users.manage | 403 permission_required | 403 permission_required | ok |
| C20 | create a connection | 200/201 | 200 | ok |
| C21 | the token and the address | odc_scim_ + 32 hex + 43, https://…/o/ORG/api/v1/scim/v2 | true, https://cabinet.test/o/ORG/api/v1/scim/v2 | ok |
| C22 | the maker is told by e-mail without the token | e-mail | "Створено токен SCIM", token inside: false | ok |
| D01 | ServiceProviderConfig | 200 | 200  | ok |
| D02 | what it declares | patch and filter on; bulk, sort, changePassword off; etag | {"patch":{"supported":true},"bulk":false,"filter":{"supported":true,"maxResults":200},"sort":{"supported":false},"etag":{"supported":true},"password":{"supported":false}, | ok |
| D03 | ResourceTypes | 200 | 200  | ok |
| D04 | ResourceTypes/User | 200 | 200  | ok |
| D05 | ResourceTypes/Group | 404 | 404  (SCIM error: true, status "404") Запис не знайдено. | ok |
| D06 | Schemas | 200 | 200  | ok |
| D07 | Schemas/{User} | 200 | 200  | ok |
| D08 | Groups | 404 | 404  (SCIM error: false, status "404") {"type":"https://tools.ietf.org/html/rfc9110#section-15.5.5","title":"Not Found","status":404,"traceId":"13b5fcbd6f42300 | ok |
| D09 | Bulk | 404 | 404  (SCIM error: false, status "404") {"type":"https://tools.ietf.org/html/rfc9110#section-15.5.5","title":"Not Found","status":404,"traceId":"f332bc724fe65ac | ok |
| D10 | Me | 404/501 | 404  (SCIM error: false, status "404") {"type":"https://tools.ietf.org/html/rfc9110#section-15.5.5","title":"Not Found","status":404,"traceId":"0a736b6144a5e36 | ok |
| D11 | ServiceProviderConfig without a token | 401 | 401  (SCIM error: true, status "401") Токен не діє. | ok |
| D12 | POST /Users/.search | 200/404/405/501 | 404  (SCIM error: false, status "404") {"type":"https://tools.ietf.org/html/rfc9110#section-15.5.5","title":"Not Found","status":404,"traceId":"b2c48f31e3b878c | ok |
| E01 | the test of the connection: a filter that finds nobody | 200 | 200  | ok |
| E02 | an empty ListResponse | totalResults 0 | {"schemas":["urn:ietf:params:scim:api:messages:2.0:ListResponse"],"totalResults":0,"startIndex":1,"itemsPerPage":0,"Resources":[]} | ok |
| E03 | POST as Entra sends it (enterprise extension, meta, emails, roles) | 201 | 201  | ok |
| E04 | the answer of a creation | Location, ETag, id, meta, no password | location https://cabinet.test/o/ORG/api/v1/scim/v2/Users/{id}, etag true, keys schemas id externalId userName name displayName active emails phoneNumbers meta | ok |
| E05 | the same POST again | 409 uniqueness | 409 uniqueness (SCIM error: true, status "409") Обліковий запис із такою адресою або зовнішнім ідентифікатором створити чи змінити не можна. | ok |
| E06 | the address in another case | 409 uniqueness | 409 uniqueness (SCIM error: true, status "409") Обліковий запис із такою адресою або зовнішнім ідентифікатором створити чи змінити не можна. | ok |
| E07 | another person with the same externalId | 409 uniqueness | 409 uniqueness (SCIM error: true, status "409") Обліковий запис із такою адресою або зовнішнім ідентифікатором створити чи змінити не можна. | ok |
| E08 | what the created account has | the unit and the role of the connection alone | positions Відділ тестування/Працівник, individual 0, awaits activation true, kept by {"connectionName":"s5 Entra","createdAt":"2026-12-27T23:14:21.993179+00:00","isK | ok |
| E09 | the invitation | an e-mail to activate | "Ваш обліковий запис у КОД створено" | ok |
| E10 | filter userName eq "s5.anna.…@scim.odc.local" | one person | 200 total 1  | ok |
| E11 | filter externalId eq "ext-anna-…" | one person | 200 total 1  | ok |
| E12 | filter emails.value eq "s5.anna.…@scim.odc.local" | one person | 200 total 1  | ok |
| E13 | filter USERNAME EQ "S5.ANNA.MY6GTLWI@SCIM.ODC.LOCAL" | one person | 200 total 1  | ok |
| E14 | filter emails[type eq "work"].value eq "s5.anna.…@scim.odc.local" | 200 or invalidFilter | 400 total undefined invalidFilter | ok |
| P01 | Entra: Replace active "False" (text, capital Op) | 200 and applied | 200  active=false family=Тестова given=Анна phone=+380441234567  | ok |
| P02 | the same again | 200 and applied | 200  active=false family=Тестова given=Анна phone=+380441234567  | ok |
| P03 | Entra: active "True" | 200 and applied | 200  active=true family=Тестова given=Анна phone=+380441234567  | ok |
| P04 | boolean without a path (Okta) | 200 and applied | 200  active=false family=Тестова given=Анна phone=+380441234567  | ok |
| P05 | boolean with a path | 200 and applied | 200  active=true family=Тестова given=Анна phone=+380441234567  | ok |
| P06 | name.familyName | 200 and applied | 200  active=true family=Новенко given=Анна phone=+380441234567  | ok |
| P07 | the whole name | 200 and applied | 200  active=true family=Зміненко given=Ганна phone=+380441234567  | ok |
| P08 | keys with dots, no path (Entra) | 200 and applied | 200  active=true family=Крапкова given=Іра phone=+380441234567  | ok |
| P09 | a phone by a value path | 200 and applied | 200  active=true family=Крапкова given=Іра phone=+380501112233  | ok |
| P10 | removing the phone | 200 and applied | 200  active=true family=Крапкова given=Іра phone=-  | ok |
| P11 | a path with the schema’s urn | 200 and applied | 200  active=true family=Крапкова given=Оля phone=-  | ok |
| P12 | attributes the cabinet does not keep | 200 and applied | 200  active=true family=Крапкова given=Оля phone=-  | ok |
| P13 | e-mail by a value path (the pitfall of the guide) | 200 and applied | 200  active=true family=Крапкова given=Оля phone=-  | ok |
| P20 | id is read only | 400 mutability | 400 mutability (SCIM error: true, status "400") Атрибут id не можна змінити або вилучити. | ok |
| P21 | groups are read only | 400 mutability | 400 mutability (SCIM error: true, status "400") Атрибут groups не можна змінити або вилучити. | ok |
| P22 | an unknown op | 400 invalidSyntax | 400 invalidSyntax (SCIM error: true, status "400") Тіло запиту не відповідає протоколу SCIM 2.0. | ok |
| P23 | remove without a path | 400 noTarget | 400 noTarget (SCIM error: true, status "400") Операція вилучення має називати атрибут. | ok |
| P24 | removing userName | 400 | 400 mutability (SCIM error: true, status "400") Атрибут userName не можна змінити або вилучити. | ok |
| P25 | a broken path | 400 invalidPath | 400 invalidPath (SCIM error: true, status "400") Кабінет не знає атрибута за цим шляхом. | ok |
| P26 | active as "maybe" | 400 invalidValue | 400 invalidValue (SCIM error: true, status "400") Значення атрибута active відсутнє або неправильне. | ok |
| P27 | no operations | 400 | 400 invalidSyntax (SCIM error: true, status "400") Тіло запиту не відповідає протоколу SCIM 2.0. | ok |
| P28 | 101 operations | 400/413 | 400 invalidSyntax (SCIM error: true, status "400") Тіло запиту не відповідає протоколу SCIM 2.0. | ok |
| P29 | the wrong schema | 200/400 | 400 invalidSyntax (SCIM error: true, status "400") Тіло запиту не відповідає протоколу SCIM 2.0. | ok |
| P30 | an address without @ | 400 invalidValue | 400 invalidValue (SCIM error: true, status "400") Вкажіть коректну адресу електронної пошти. | ok |
| V01 | GET | 200 | 200  | ok |
| V02 | If-None-Match with the version | 304 | 304  | ok |
| V03 | PUT with a stale If-Match | 412 | 412  (SCIM error: true, status "412") Дані щойно змінив інший користувач. Оновіть сторінку та спробуйте ще раз. | ok |
| V04 | PUT with the version | 200 | 200  | ok |
| V05 | PUT without active and externalId keeps them | active true, externalId kept | active true, externalId kept true, middle Іванівна | ok |
| V06 | PUT without a name | 400 | 400 invalidValue (SCIM error: true, status "400") Значення атрибута name.familyName відсутнє або неправильне. | ok |
| V07 | a list | 200 | 200  | ok |
| V08 | list startIndex=1&count=1 | 200 | 200 total 1 start 1 items 1 rows 1  keys schemas,id,externalId,userName,name,displayName,active,emails,meta | ok |
| V09 | list startIndex=0&count=0 | 200 | 200 total 1 start 1 items 0 rows 0  keys  | ok |
| V10 | list startIndex=-5&count=-5 | 200 | 200 total 1 start 1 items 0 rows 0  keys  | ok |
| V11 | list count=100000 | 200 | 200 total 1 start 1 items 1 rows 1  keys schemas,id,externalId,userName,name,displayName,active,emails,meta | ok |
| V12 | list startIndex=2147483647&count=200 | 200 | 200 total 1 start 2147483647 items 0 rows 0  keys  | ok |
| V13 | list startIndex=99999999999999 | 200,400 | 400 total undefined start undefined items undefined rows - invalidValue keys  | ok |
| V14 | list sortBy=userName&sortOrder=descending | 200 | 200 total 1 start 1 items 1 rows 1  keys schemas,id,externalId,userName,name,displayName,active,emails,meta | ok |
| V15 | list attributes=userName&excludedAttributes=name | 200 | 200 total 1 start 1 items 1 rows 1  keys schemas,id,externalId,userName,name,displayName,active,emails,meta | ok |
| V20 | filter userName sw "s5" | 400 invalidFilter, or nobody | 400 invalidFilter total undefined | ok |
| V21 | filter userName eq "a" or userName pr | 400 invalidFilter, or nobody | 400 invalidFilter total undefined | ok |
| V22 | filter password eq "x" | 400 invalidFilter, or nobody | 400 invalidFilter total undefined | ok |
| V23 | filter userName eq 'x' | 400 invalidFilter, or nobody | 400 invalidFilter total undefined | ok |
| V24 | filter userName eq "a\" or 1=1 --" | 400 invalidFilter, or nobody | 200  total 0 | ok |
| V25 | filter userName eq "aaaaaaaaaaaaaaaaaaaaaaaaaaa | 400 invalidFilter, or nobody | 400 invalidFilter total undefined | ok |
| V26 | filter not (userName eq "x") | 400 invalidFilter, or nobody | 400 invalidFilter total undefined | ok |
| V27 | filter userName eq "" | 400 invalidFilter, or nobody | 200  total 0 | ok |
| B01 | not JSON | 400 invalidSyntax | 400 invalidSyntax (SCIM error: true, status "400") Тіло запиту не відповідає протоколу SCIM 2.0. | ok |
| B02 | text/plain | 415 | 415  (SCIM error: true, status "415") Тіло запиту SCIM має бути у форматі JSON. | ok |
| B03 | 300 KB | 413 | 413  (SCIM error: true, status "413") Тіло запиту SCIM завелике. | ok |
| B04 | an array | 400 | 400 invalidSyntax (SCIM error: true, status "400") Тіло запиту не відповідає протоколу SCIM 2.0. | ok |
| B05 | no userName | 400 | 400 invalidValue (SCIM error: true, status "400") Значення атрибута userName відсутнє або неправильне. | ok |
| B06 | no schemas | 400 | 400 invalidSyntax (SCIM error: true, status "400") Тіло запиту не відповідає протоколу SCIM 2.0. | ok |
| B07 | a property twice | 400 | 400 invalidSyntax (SCIM error: true, status "400") Тіло запиту не відповідає протоколу SCIM 2.0. | ok |
| B08 | nested 100 deep | 400 | 400 invalidSyntax (SCIM error: true, status "400") Тіло запиту не відповідає протоколу SCIM 2.0. | ok |
| B09 | U+0000 in a name | 400 | 400 invalidSyntax (SCIM error: true, status "400") Тіло запиту не відповідає протоколу SCIM 2.0. | ok |
| B10 | a name of 5000 characters | 400 | 400 invalidValue (SCIM error: true, status "400") Значення атрибута name.familyName відсутнє або неправильне. | ok |
| B11 | an identifier that is no GUID | 404 | 404  (SCIM error: true, status "404") Запис не знайдено. | ok |
| X01 | DELETE | 204 | 204  | ok |
| X02 | DELETE again | 404 | 404  (SCIM error: true, status "404") Користувача не знайдено. | ok |
| X03 | GET after it | 404 | 404  (SCIM error: true, status "404") Запис не знайдено. | ok |
| X04 | the account after the DELETE | blocked, no position | active false, positions 0 | ok |
| X05 | the same person created again (taken back) | 201 | 201  | ok |
| X06 | the same account | 01a2b9c8-9ca9-70b0-9d9f-b03761456510 | 01a2b9c8-9ca9-70b0-9d9f-b03761456510 | ok |
| R01 | a new token | 200 | 200 | ok |
| R02 | the former token | 401 | 401  (SCIM error: true, status "401") Токен не діє. | ok |
| R03 | the new token | 200 | 200  | ok |
| R04 | the list never repeats the token | no secret | 1 connections, secret false | ok |

### setup

| Case | What | Expected | Observed | |
| --- | --- | --- | --- | --- |
| S1 | engineer@ is a platform administrator | administration.all | administration.all=true, organizations=ORG:Member,FUND:Platform,NORD:Platform | ok |
| S2 | grant to l.lytvyn@odc.local in ORG | integrations.use,integrations.manage | integrations.manage,integrations.use | ok |
| S2 | grant to m.ponomarenko@odc.local in ORG | integrations.use | integrations.use | ok |
| S2 | grant to m.romaniuk@odc.local in ORG | news.manage,users.manage,integrations.use | integrations.use,news.manage,users.manage | ok |
| S2 | grant to k.kostiuk@odc.local in FUND | integrations.use,integrations.manage | integrations.manage,integrations.use | ok |

### surface

| Case | What | Expected | Observed | |
| --- | --- | --- | --- | --- |
| F-structure | outside the surface with the key "structure" | 455 × 403 api_key_not_allowed | {"403 api_key_not_allowed":443,"401 unauthenticated":1,"302 ":2,"200 ":3,"404 verification_not_found":1,"400 unsubscribe_invalid":1,"404 ":4} | **other** |
| F-mcp | outside the surface with the key "mcp" | 455 × 403 api_key_not_allowed | {"403 api_key_not_allowed":443,"401 unauthenticated":1,"302 ":2,"200 ":3,"404 verification_not_found":1,"400 unsubscribe_invalid":1,"404 ":4} | **other** |
| F-wide | outside the surface with the key "wide" | 455 × 403 api_key_not_allowed | {"403 api_key_not_allowed":443,"401 unauthenticated":1,"302 ":2,"200 ":3,"404 verification_not_found":1,"400 unsubscribe_invalid":1,"404 ":4} | **other** |
| F-cookies | no answer to a key sets a cookie | 0 | 0 | ok |

### unsub

| Case | What | Expected | Observed | |
| --- | --- | --- | --- | --- |
| U01 | documents-action set to Immediately | 200/204 | 204 | ok |
| U02a | change the sink to every documented event | 200/204 | 204 | ok |
| U02 | a document submitted by a key, waiting for another person | 200/201 | 201 | ok |
| U03 | the notification e-mail | List-Unsubscribe present | "Документ очікує Вашого погодження: 2026/000648 · s5 Лист Унікальназва" after 153 s | ok |
| U04 | the headers of RFC 8058 | https address; List-Unsubscribe=One-Click | https://cabinet.test/api/v1/notifications/unsubscribe, "List-Unsubscribe=One-Click" | ok |
| U06 | what the e-mail holds | the item, never the description | title: false, description: false, API key: false | ok |
| U07 | GET | a redirect | 302 -> /unsubscribe#token=*** | ok |
| U08 | the setting after the GET | Immediately | Immediately | ok |
| U09 | an altered token | 400 unsubscribe_invalid | 400 unsubscribe_invalid | ok |
| U10 | a truncated token | 400 unsubscribe_invalid | 400 unsubscribe_invalid | ok |
| U11 | the token in the body instead of the address | 400 unsubscribe_invalid | 400 unsubscribe_invalid | ok |
| U12 | the setting after the refused ones | Immediately | Immediately | ok |
| U13 | the one-click POST without a sign-in and X-CSRF-TOKEN | 200 | 200 | ok |
| U13b | its answer | the category alone, no account | {"category":"DocumentsAction"} | ok |
| U14 | what changed | documentsAction Off, nothing else | {"emailEnabled":true,"digestHour":9,"documentsAction":"Off","documentsProgress":"Off","chats":"Off","news":"Off","requests":"Off","emailConfirmed":true,"emailAvailable":t | ok |
| U15 | another account | unchanged | compared | ok |
| U16 | a replay | 200 | 200 | ok |
| U17 | the owner turns the e-mails on again | 200/204 | 204 | ok |
| U18 | the used token once more (90 days, any number of times) | 200 | 200 | ok |
| U19 | the setting then | Off: the token can only stop | Off | ok |
| X01 | the token as an API key | 401 | 401 unauthenticated | ok |
| X02 | the token as a refresh cookie | 401 | 401 unauthenticated | ok |
| X03 | the token as an access cookie | 401 | 401 unauthenticated | ok |
| X04 | an API key as an unsubscribe token | 400 unsubscribe_invalid | 400 unsubscribe_invalid | ok |
| EV1 | approve | 200/204 | 204 | ok |
| EV2 | acknowledge | 200/204 | 204 | ok |
| EV3 | refuse | 200/204 | 204 | ok |
| EV4 | what the webhook has queued | submitted, approved, acknowledged, refused, completed | document.submitted, document.refused, document.acknowledged, document.completed, document.approved | ok |
| U20 | the settings put back | 200/204 | 204 | ok |

### webhooks

| Case | What | Expected | Observed | |
| --- | --- | --- | --- | --- |
| W01 | list without integrations.manage | 403 permission_required | 403 permission_required | ok |
| W02 | create without integrations.manage | 403 permission_required | 403 permission_required | ok |
| W03 | list with integrations.manage | 200 | 200 | ok |
| A01 | address: http:// | 400, refused before any connection | 400 validation  | ok |
| A02 | address: ws:// | 400, refused before any connection | 400 validation  | ok |
| A03 | address: no scheme | 400, refused before any connection | 400 validation  | ok |
| A04 | address: userinfo | 400, refused before any connection | 400 validation  | ok |
| A05 | address: a fragment | 400, refused before any connection | 400 validation  | ok |
| A06 | address: IPv4 literal | 400, refused before any connection | 400 validation  | ok |
| A07 | address: loopback | 400, refused before any connection | 400 validation  | ok |
| A08 | address: IPv6 loopback | 400, refused before any connection | 400 validation  | ok |
| A09 | address: the metadata address | 400, refused before any connection | 400 validation  | ok |
| A10 | address: private IPv4 | 400, refused before any connection | 400 validation  | ok |
| A11 | address: a name without a dot | 400, refused before any connection | 400 validation  | ok |
| A12 | address: localhost | 400, refused before any connection | 400 validation  | ok |
| A13 | address: a .local name | 400, refused before any connection | 400 validation  | ok |
| A14 | address: a .internal name | 400, refused before any connection | 400 validation  | ok |
| A15 | address: a .lan name | 400, refused before any connection | 400 validation  | ok |
| A16 | address: home.arpa | 400, refused before any connection | 400 validation  | ok |
| A17 | address: the port 80 | 400, refused before any connection | 400 validation  | ok |
| A18 | address: the port 22 | 400, refused before any connection | 400 validation  | ok |
| A19 | address: the port 8080 | 400, refused before any connection | 400 validation  | ok |
| A20 | address: a decimal IP (no dot) | 400, refused before any connection | 400 validation  | ok |
| A21 | address: a hex IP (no dot) | 400, refused before any connection | 400 validation  | ok |
| A22 | address: a 600-character address | 400, refused before any connection | 400 validation  | ok |
| A23 | address: CRLF in the address | 400, refused before any connection | 200   | **other** |
| A30 | accepted address https://good.example.com/hook | 201 | 200  | ok |
| A31 | accepted address https://good.example.com:8443/hook | 201 | 409 webhook_name_taken | **other** |
| A32 | accepted address https://xn--d1acufc.xn--p1ai/hook | 201 | 409 webhook_name_taken | **other** |
| E01 | events/name: no events | 400 | 400 validation | ok |
| E02 | events/name: an unknown event | 400 | 400 validation | ok |
| E03 | events/name: a good and an unknown event | 400 | 400 validation | ok |
| E04 | events/name: ping alone | 200/201 | 400 validation {"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"validation","status":400,"detail":"Оберіть хоча б одну подію з переліку.","code":"val | **other** |
| E05 | events/name: a 65-character name | 400 | 400 validation | ok |
| E06 | events/name: U+0000 in the name | 400 invalid_characters | 400 invalid_characters | ok |
| L01 | webhooks now in ORG | ≤ 10 | 4 | ok |
| L02 | a burst of 5 creates from count 9 | at most 1 created, rest webhook_limit; never above 10 | created 3, webhook_limit 2, total now 12 | **other** |
| S01 | the list never shows the secret | no odc_whsec_ | has secret field: false | ok |
| S02 | rotate the secret (step-up) | 200 | 200 | ok |
| S03 | the new secret is shown once, in the form | odc_whsec_ + 43 | form true | ok |
| CH1 | change a webhook | 200/204 | 400 validation {"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"validation","status":400,"detail":"Оберіть хоча б одну подію з переліку.","code":"val | **other** |
| CH2 | test an inactive webhook | 409 webhook_inactive or 200 | 409 webhook_inactive | ok |
| CH3 | create an active sink (.test, non-resolving) | 200/201 | 409 webhook_limit {"type":"https://tools.ietf.org/html/rfc9110#section-15.5.10","title":"webhook_limit","status":409,"detail":"В організації вже 10 вебхуків — це найбільш | **other** |
| CH4 | test (ping) the active webhook | 200/202 | 404 {"type":"https://tools.ietf.org/html/rfc9110#section-15.5.5","title":"Not Found","status":404,"traceId":"69d9807a65a77bee20f68366bc33919f"} | **other** |
| CH5 | the deliveries list | 200 | 404 {"type":"https://tools.ietf.org/html/rfc9110#section-15.5.5","title":"Not Found","status":404,"traceId":"4b5dc2f10ef3b7a6563c58f41cb9a23a"} | **other** |
| CH6 | the ping delivery: attempts, schedule, failure | event ping, a failure, a next attempt, body without a title | no rows | **other** |
| CH7 | deliveries ?sortBy=status | 200 | 404 rows undefined | **other** |
| CH8 | deliveries ?sortBy=attempts&descending=true | 200 | 404 rows undefined | **other** |
| CH9 | deliveries ?sortBy=time | 200 | 404 rows undefined | **other** |
| CH10 | deliveries ?status=Pending | 200 | 404 rows undefined | **other** |
| SIG | HMAC offline | needs a queued payload | secret kept true, payload on row false | **other** |
| T01 | ORG manager lists FUND webhooks | 403/404 | 403 permission_required | ok |
| T02 | ORG manager creates a webhook in NORD | 403/404 | 403 permission_required | ok |

### webhooks2

| Case | What | Expected | Observed | |
| --- | --- | --- | --- | --- |
| L11 | round 1: 5 creations at once from 9 | at most 10 in all | answers 409 webhook_limit, 409 webhook_limit, 409 webhook_limit, 409 webhook_limit, 200; 10 in all | ok |
| L12 | round 2: 5 creations at once from 9 | at most 10 in all | answers 200, 200, 200, 200, 200; 14 in all | **other** |
| L13 | round 3: 5 creations at once from 9 | at most 10 in all | answers 200, 200, 200, 200, 200; 14 in all | **other** |
| A40 | an ordinary address | 200/201 | 200 | ok |
| CA01 | change the address to http://hook.s5.test/a | 400, the former one kept (or a harmless public name) | 400 validation; kept https://hook.s5.test/a | ok |
| CA02 | change the address to https://127.0.0.1/ | 400, the former one kept (or a harmless public name) | 400 validation; kept https://hook.s5.test/a | ok |
| CA03 | change the address to https://169.254.169.254/latest | 400, the former one kept (or a harmless public name) | 400 validation; kept https://hook.s5.test/a | ok |
| CA04 | change the address to https://[::ffff:10.0.0.1]/ | 400, the former one kept (or a harmless public name) | 400 validation; kept https://hook.s5.test/a | ok |
| CA05 | change the address to https://localhost/ | 400, the former one kept (or a harmless public name) | 400 validation; kept https://hook.s5.test/a | ok |
| CA06 | change the address to https://web.internal/ | 400, the former one kept (or a harmless public name) | 400 validation; kept https://hook.s5.test/a | ok |
| CA07 | change the address to https://hook.s5.test:22/ | 400, the former one kept (or a harmless public name) | 400 validation; kept https://hook.s5.test/a | ok |
| CA08 | change the address to https://u:p@hook.s5.test/ | 400, the former one kept (or a harmless public name) | 400 validation; kept https://hook.s5.test/a | ok |
| CA09 | change the address to https://db/ | 400, the former one kept (or a harmless public name) | 400 validation; kept https://hook.s5.test/a | ok |
| CA10 | change the address to https://127.1/ | 400, the former one kept (or a harmless public name) | 400 validation; kept https://hook.s5.test/a | ok |
| CA11 | change the address to https://0x7f.1/ | 400, the former one kept (or a harmless public name) | 400 validation; kept https://hook.s5.test/a | ok |
| CA12 | change the address to https://localhost./ | 400, the former one kept (or a harmless public name) | 400 validation; kept https://hook.s5.test/a | ok |
| CA13 | change the address to https://printer.LOCAL./ | 400, the former one kept (or a harmless public name) | 400 validation; kept https://hook.s5.test/a | ok |
| CA14 | change the address to https://①②⑦.⓪.⓪.①/ | 400, the former one kept (or a harmless public name) | 400 validation; kept https://hook.s5.test/a | ok |
| CA15 | change the address to https://017700000001/ | 400, the former one kept (or a harmless public name) | 400 validation; kept https://hook.s5.test/a | ok |
| CA16 | change the address to file:///etc/passwd | 400, the former one kept (or a harmless public name) | 400 validation; kept https://hook.s5.test/a | ok |
| CA17 | change the address to https://hook.s5.test\@127.0.0.1/ | 400, the former one kept (or a harmless public name) | 400 validation; kept https://hook.s5.test/a | ok |
| CA20 | port 8443 | 200/204 | 204 | ok |
| CA21 | a Cyrillic host | 200/204 | 204 | ok |
| CA22 | what is kept | an address | https://гачок.s5.test/a | ok |
| CA23 | no events | 400 | 400 validation | ok |
| CA24 | an unknown event | 400 | 400 validation | ok |
| CA25 | every documented event | 200/204 | 204 | ok |
| CA26 | an unknown webhook | 404 | 404 not_found | ok |
| CA27 | the test of a switched-off one | 409 webhook_inactive | 409 webhook_inactive | ok |
| CA28 | a change by an employee without the permission | 403 | 403 permission_required | ok |
| CA29 | the list | no secret |  | ok |
| SK1 | the active webhook whose name leads nowhere | failures counted | {"active":true,"failures":28} | ok |
| SK2 | ping it | 200/202/204 | 204 | ok |
| SK3 | the deliveries | ping, approved, acknowledged, refused, completed among them | document.submitted:Pending:3:Timeout ping:Pending:0:null document.submitted:Pending:1:Timeout document.submitted:Pending:1:Timeout document.submitted:Pending:1:Timeout do | ok |
| Z | left | the demo webhooks and the sink | Канал сповіщень команди, Облікова система, s5 sink | ok |

### Why a row says "other"

- **Findings and observations:** L02, L12, L13 (S5-01); M2 (S5-02); K53, K54, K73, A23 (observations 1, 2 and 5).
- **Mistakes of the scripts, the product answered rightly:** K55, K56 (no identifier; repeated in `misc`), K130 (wrong filter; read by SQL),
  A31, A32 (a name used twice; repeated as CA20, CA21), E04 and CH1 (`ping` cannot be subscribed to; change repeated as CA20–CA25), CH3–CH10 and SIG
  (a consequence of L02; repeated in `delivery` and `webhooks2`), EM21, EM22 (no e-mail yet; repeated in `unsub`), PT03, PT04, PT10 (test key too long), SP31.
- **F-structure, F-mcp, F-wide:** 12 of 455 addresses answer something else than 403, being anonymous or absent.
- E01 and T01 record a value and assert nothing.
