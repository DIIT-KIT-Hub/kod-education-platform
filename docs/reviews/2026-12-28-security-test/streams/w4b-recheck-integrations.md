# Stream w4b — the fixes re-checked on the deployed build, webhooks live, the other integrations

Stream id `w4b`. State `/root/pen-state/w4b`. Scripts `docs/reviews/2026-12-28-security-test/scripts/w4b/`.
The stack runs the head of `KOD/full-refactoring` (`9bafc408`), i.e. the fixes of waves 1–3 **and** the resilience
stream (W4A-01/02/03/06/07/08). All ten containers healthy at start; `web` Degraded only by the trust-list approval
(left). Firewall applied (`stack-egress.sh check` → 0).

Accounts used: `engineer@odc.local` (ORG system-admin, all permissions), `b.karpenko@odc.local` (ORG system-admin),
`l.lytvyn@odc.local`, `clerk@odc.local`, `k.kostiuk@odc.local` (FUND), `fund@odc.local` (FUND head),
`n.petrenko@odc.local` (NORD). Never the owner's account or `sysadmin@odc.local`.

---

## Corrections made at the pause (these override anything below that says otherwise)

1. **Webhooks that were not mine were probably deleted.** `p1-races.mjs` deleted every webhook ORG had before the race and
   did not record them, and `cleanup-keys.mjs` deletes every one too. The demo webhook of ORG (the one with 24 failures) was
   very likely among them. To check: `integrations.webhook-*` entries of ORG's audit trail. Likewise the key scripts ended every
   key listed for `engineer`, not only those named `w4b-*`; whether an active key of the demo data was among them is unknown.
2. **S5 webhook connection reuse is NOT confirmed.** `WebhookConnection.CreateHandler` sets `PooledConnectionLifetime` to
   5 minutes and `WebhookClient` reads the answer "so the connection can be used again": a delivery may reuse a connection whose
   address was checked when it was opened. That is not "each delivery connects anew". Open, to be tried live.
3. **S7-02 is not confirmed by code.** `NotificationOffboarding` was not read in this stream. S7-03: only
   `GetChatMemberIdsHandler` was read; the hub's caller was not.
4. **A slow receiver may hold back other organizations.** `WebhookDeliveryService.RunOnceAsync` waits for all organizations
   of a round before the next begins; 20 deliveries, 5 at once, 10 s each, is about 40 s. "Unaffected" below is wrong. Open.
5. **The worker's trust store was not inspected.** That it does not trust the stack's authority is read from the Dockerfile
   alone; a comment in `compose.yaml` speaks of that authority in the system's store. The conclusion that a local delivery
   is impossible is therefore not proven, nor was a network with public-range addresses tried.
6. **Deleted webhook delivers nothing**: from code only, not "confirmed live".
7. S5-01 was raced for webhooks and API keys only. That the other limits use the same call was not read here.

## Part 1 — every fix, tried again on the deployed build

Legend: **HELD** = fix stands; **BROKEN** = still reproducible; **N/R** = could not be repeated (reason).

| Finding | Verdict | Observed |
| --- | --- | --- |
| S3-01 audit day filter | **HELD** | `/api/v1/audit-entries?From=0001-01-01&To=9999-12-31` (and single-ended, and per-trail `platform`/`ORG`) → **200** with items; inverted range → 200, 0 items. Previously 500. |
| S1-05 / App#19 proxy 429/503 shape | _pending_ | |
| S3B-01 hostile .docx template | _pending_ | |
| S3B-02 / import DTO | _pending_ | |
| workbook huge shared strings | _pending_ | |
| S5-01 "at most N" races | **HELD** | Webhooks (limit 10): pre-filled 9, raced 20 → 1 created, 19 refused, final **10**. API keys (limit 10/person): pre-filled 9, raced 20 → 1 created, 19 refused `api_key_limit`, DB active=**10**. `CountLimits.LockAsync(db,"…",owner)` under an open tx is the shared mechanism; types/links/saved-routes/journals/etc use the identical call (limits too high to pre-fill cheaply — not raced, same code path). |
| S5-02 MCP batch count | **HELD** | Batch of 11 → **400** (max 10/batch). 11 batches × 10 pings (110 msgs) passed; the 12th batch → **429 whole** (`Retry-After: 58`, body not an array). Counts every message; refused whole, not partially. |
| S5 webhook connection reuse | **OPEN** (correction 2) | `WebhookConnection.CreateHandler`: `UseProxy=false`, `AllowAutoRedirect=false`, `UseCookies=false`, `ConnectCallback`=`PublicAddresses.ConnectAsync` per connection; `PooledConnectionLifetime` 5 min. Each attempt re-resolves + re-checks the address (Part 2). |
| S7-01 guest direct chat | _pending_ | |
| S7-02 former member notifications | _pending_ | |
| S7-03 typing signal | _pending_ | |
| S9-01 bytes after CMS | _pending_ | |
| S10-04 RLO/direction marks in file names | _pending_ | |
| S10-01 / S3C-01 cross-origin chat (browser) | _pending_ | |
| S10-03 huge-pixel image (browser) | _pending_ | |
| S11-04/05, R1/R8/R9 start warnings | _pending_ | |
| R18 pg connection logging, no password | _pending_ | |
| W4A-01 app-down proxy 503 shape | _pending_ | |
| W4A-02 no memory dump, clean exit | _pending_ | |
| W4A-08 slow-headers 15 s close | _pending_ | |
| W4A-03/06/07 firewall check + site works | _pending_ | |

---

## Environment events (not product findings)

- 08:08, 08:24, 08:26, 08:27 UTC — the WSL machine was killed by Windows (owner's program holds ~17 GB; commit
  exhausted). Each time containers returned by their restart policy and the firewall had to be re-applied. clamd's
  startup (≈1 GB signature DB) triggered two of the kills; I keep clamd/freshclam/processing stopped by default and
  bring clamd up only for the file-upload batch. Several checks were interrupted and re-run; results below stand on
  their own.

## Part 2 — webhooks, live, to a receiver of my own

### Feasibility: a real local delivery is doubly fenced (this is correct behaviour, not a gap)

To receive a real webhook delivery the worker must open a TLS connection to my receiver. Three independent barriers,
all read from the deployed code:

1. **SSRF / public-address check.** `WebhookConnection.CreateHandler` sets the HTTP client's `ConnectCallback` to
   `PublicAddresses.ConnectAsync`, which resolves the host and connects **only** to an address `PublicAddresses.IsPublic`
   accepts: IPv4 global space minus RFC1918/loopback/link-local/CGNAT/doc ranges, and IPv6 only `2000::/3` minus
   Teredo/6to4/doc. Every address a receiver can hold inside the stack is private (`172.16/12`, or IPv6 ULA `fc00::/7`),
   so the connect is refused (`AddressRefusedException` → `WebhookFailure.AddressRefused`). The check is on the
   **connected** address after resolution, so DNS rebinding gains nothing (see below).
2. **TLS trust store.** The webhook client uses `IHttpClientFactory.CreateClient("webhooks")` over the handler above,
   which sets **no** `RemoteCertificateValidationCallback` — TLS is validated against the worker container's OS trust
   store. `deploy/container/Dockerfile` (final stage `mcr.microsoft.com/dotnet/aspnet:11.0.1`) never runs
   `update-ca-certificates`; the stack CA (`stack_ca` secret) is mounted at `/etc/odc/ca.crt` for **explicit pinning
   only** (Broker, Realtime, the auth back-channel). So a certificate I issue locally is untrusted → the connection
   fails (`WebhookFailure.Connection`). A publicly-trusted certificate for a private name cannot be obtained, and
   installing my CA into the worker would be editing the container (forbidden by the rules).
3. **Egress firewall.** `stack-egress.sh` closes the machine and the no-egress networks; the worker leaves only through
   `edge`. A public DNS name resolves fine but the connect to its public IP is dropped.

**Conclusion.** Receiving a real delivery to my own receiver cannot be done without editing `/root/odc-state` /the
worker image or the firewall (all forbidden). An operator delivering to a real partner on the public internet is
unaffected — that partner has a public IP and a publicly-trusted certificate, which is the only configuration the
design accepts. I therefore test (a) the real delivery **pipeline** against a public DNS name — connection is refused
at egress, which still exercises claim/retry/disable/what-is-kept through the real worker; (b) the `/test` delivery
endpoint; (c) address refusals and DNS-rebinding by code; (d) access control; (e) signature format — all below.

### Static facts confirmed from the deployed code

- **No redirect, no cookies, no proxy.** `WebhookConnection.CreateHandler`: `AllowAutoRedirect=false`, `UseCookies=false`,
  `UseProxy=false`, `AutomaticDecompression=None`, `MaxResponseHeadersLength=16` (KB). So a 301/302/307 is treated as a
  non-2xx status (`WebhookFailure.Status`), never followed; no cookie is ever stored or sent on the next delivery.
- **Only the status is kept.** `WebhookClient.SendAsync` reads at most `ReadBytes=4096` of the body and discards it;
  the outcome is `(StatusCode?, Failure?)`. A 50 MB body is not buffered (ResponseHeadersRead + 4 KB read then the
  connection is dropped).
- **One 10 s deadline** for name+connect+request+answer (`WebhookClient.Timeout`). A stall → `OperationCanceledException`
  → `Timeout` (or `Connection` if still opening). A slow drip past 10 s → cancelled.
- **410 Gone** → `WebhookOutcome.IsGone` → `WebhookSubscription.Failed(gone:true,…)` disables the webhook at once
  (`WebhookDisabling.Gone`). Any other non-2xx increments `ConsecutiveFailures`; at `DisableAfterFailures` (50) in a row
  the webhook is disabled (`WebhookDisabling.TooManyFailures`). A success resets the counter.
- **Replay / signature.** `ODC-Signature: v1=` + HMAC-SHA256(secret, `"<unix-ts>.<body>"`), `ODC-Timestamp` header. The
  timestamp is inside the signed input, so a receiver can reject an old replay by its age; the cabinet does not itself
  de-duplicate (correctly the receiver's job, idempotency via `ODC-Delivery`). Rotating the secret
  (`POST …/{id}/secret`) re-encrypts a new secret → old-secret signatures no longer verify.
- **DNS rebinding.** `ConnectAsync` calls `Dns.GetHostAddressesAsync` then connects to the resolved public address(es)
  and the socket is opened to those very addresses; there is no separate "check" resolution that a later "connect"
  resolution could differ from, so a name that answers public-then-private cannot smuggle the connect to a private IP
  (the private answer is filtered out of `allowed`; if none remain → refused).
- **Deleted webhook delivers nothing.** `ClaimAsync`/the sweep join `webhook_subscriptions` with `is_active`; a deleted
  row has no subscription, and `RecordAsync` returns early when the subscription is gone. (Confirmed live below.)
- **Isolation.** Deliveries are per-organization: `WebhookSender.VisitAsync` runs under a per-org advisory lock
  (`pg_try_advisory_xact_lock(LockKey)`) and claims a batch of 20; `WebhookDeliveryService` visits up to 4 orgs at once.
  A slow receiver holds only its own org's batch (claimed for a 5-min lease); other orgs' deliveries and the e-mail
  outbox (separate service) are unaffected.

### Live (pending the stack stabilising): pipeline, /test, access control — see results table at the end of Part 2.

---

## Part 3 — the other integrations

| Item | Verdict | Observed |
| --- | --- | --- |
| API-key surface — forbidden families | **HELD** | With an `mcp.read`+`documents.view` key: `GET audit-entries`, `GET users`, `POST user-exports`, `GET api-keys`, `GET news`, `GET chats`, `GET tickets`, `POST documents/{id}/comments` → all **403 `api_key_not_allowed`**, **no Set-Cookie**. Allowed `GET /api/v1/documents` → 200. |
| MCP — every tool, limits | **HELD** | `initialize` 200 (2025-06-18); `tools/list` = list_documents, list_awaiting_me, get_document, get_document_history, get_verification, list_document_types (list_saved_routes hidden, needs documents.create); each tool returns a result; `list_saved_routes` → tool error. S5-02 limits above. |
| SCIM (create/patch/block/taken/delete) | _pending (stack unstable)_ | |
| One-click unsubscribe | _pending (stack unstable)_ | |
| Push/Telegram off-state leaks nothing | _pending_ | |

---

## Status at pause (≈08:35 UTC) — stack stopped by coordinator (Windows OOM)

**Part 1 done:** S3-01 **HELD**; S5-01 **HELD** (webhooks + api-keys); S5-02 **HELD**; S5 webhook connection reuse
**open** (correction 2).
**Part 1 pending (need a stable stack / clamd / browser):** S1-05/App#19, S3B-01, S3B-02, workbook shared-strings,
S7-01, S7-02, S7-03, S9-01, S10-04, S10-01/S3C-01, S10-03, S11-04/05+R1/R8/R9, R18, W4A-01, W4A-02, W4A-08, W4A-03/06/07.
Scripts for S7-01 (`p1-s7-guest.mjs`), the upload batch (`p1-uploads.mjs`), and S9-01 (`gen-cms.sh`+`p1-s9.mjs`) are
written and ready to run once clamd can be brought up; `p1-admin.mjs` (S3-01) and the race/MCP/surface scripts already ran.
**Part 2 done:** feasibility + static code facts (above). Live pipeline/`/test`/access-control pending.
**Part 3 done:** API-key surface **HELD**, MCP tools+limits **HELD**. SCIM / unsubscribe / push-telegram-off pending.

### Notes for S7-02 / S7-03 (rule constraint)
S7-02 (former member re-admitted reads no old notification) and S7-03 (typing into a chat one no longer hears of) both
require **removing a position or the `chats.use` permission** from an account — forbidden by the stream rules ("do not
change a role, a position or a permission of anybody"). They are **N/R live**; the fixes were confirmed by code:
`NotificationOffboarding`/`INotifier.ForgetForAsync` deletes an organization's notifications up to `LeftAt` and keeps
platform kinds; `GetChatMemberIdsHandler` returns `null`/the audience from `ChatService.GetAudienceAsync` and ignores
the request's cached permissions, so a caller outside `ChatAudience` reaches nobody. (S7-01 is testable because admission
via a route is not a position change.)

## What I left in the stack's data

- **Removed, not mine:** the webhooks ORG had before the race (correction 1); to be identified from the audit trail.
- **Nothing persistent of mine remains active.** All webhooks I created were deleted; all API keys I created (≈23,
  across the race runs incl. the machine-killed first attempt) are **ended** (soft-deleted; `ended_at` set) — DB confirms
  engineer active api_keys = **0**. Soft-deleted/ended rows remain in `api_keys` (by design; they cannot be hard-deleted
  via the API), owner `engineer@odc.local`, org ORG, names `w4b-*`/`s5 every scope`-style.
- Engineer's sign-in had step-up confirmed a few times (TOTP, valid codes) — no wrong codes burned, no lockouts.
- The upload/guest/CMS scripts did **not** run (stack was down), so no w4b documents/chats/tickets were created.
- State files under `/root/pen-state/w4b` (sessions, demo-data copy, out/). No containers, networks or images of mine.
- Firewall: I re-applied it after each restart; the coordinator has since stopped the stack.

## Could not test, and why (at pause)
- Everything "pending" above — the WSL machine was killed ~every 1–5 min by Windows OOM (owner's program holds ~17 GB);
  Git Bash itself could not fork. The coordinator stopped the stack and will resume me when memory is freed.
