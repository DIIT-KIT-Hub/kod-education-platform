# S5 integration test scripts

Node (ESM) harness for stream S5 of the 2026-12-28 security test. Run each through the stream runner, which wraps
`tools/run.sh` (Node 24 container, `--network host`, `cabinet.test`→127.0.0.1, stack CA trusted, `/state` writable,
`/data` = cabinet volume read-only, `/out` = `/root/pen-state/s5/out`):

```
MSYS_NO_PATHCONV=1 wsl.exe -d Ubuntu-24.04 -u root -- bash <runner> <script>.mjs 2>&1 | tr -d '\0'
```

Secrets (key/connection/webhook tokens) live only in `/state/secrets.json` and never reach the output; the table lines
mask them. Each suite writes `/out/<suite>.jsonl` (one JSON row per case).

| File | What it does |
| --- | --- |
| `db.sh` | read-only `psql` helper (`db.sh <database>` with SQL on stdin). |
| `00-look.sh` | baseline counts (keys, connections, webhooks, providers) before testing. |
| `lib.mjs` | shared: accounts, cached sign-ins, `raw`/`probe` requests, the case table (`note`/`check`), masking. |
| `mail.mjs` | reads and decodes the pickup-folder `.eml` files (headers, text/HTML parts). |
| `01-setup.mjs` | verifies the admin and grants the test permissions (listed in the report to undo). |
| `02-apikeys.mjs` | API keys: options, refusals, every scope, org binding, paging, e2e draft→send, audit (K*). |
| `addresses.mjs` | (run on the dev machine) writes `addresses.json` — every address+method of `docs/API.md`. |
| `03-surface.mjs` | sweeps every `docs/API.md` address with three keys; off-surface must be `api_key_not_allowed` (F*). |
| `04-scim.mjs` | SCIM: connection, discovery, Entra/Okta sequences, PUT/PATCH forms, filters, lifecycle, renew (C*/D*/E*/P*/V*/B*/X*/R*). |
| `05-webhooks.mjs` | webhooks: manage permission, address/SSRF gate, events, the limit race, secret, sorting, tenancy (W*/A*/L*/S*/CH*). |
| `06-delivery.mjs` | a live `document.submitted` → queued delivery, payload shape, sorting, retry; the API-key count race (D*/RK*). |
| `07-races.mjs` | step-up on key creation + the API-key per-person limit race (SU*/RK*). |
| `look-keys.sh` | reads `api_keys` columns and the audit entries of key/SCIM work (shapes only, no secrets). |
| `08-mcp.mjs` | MCP: handshake, versions, tools, each tool, scope, batch, caps, Origin/verb, left-out fields, injection, audit (M*). |
| `09-push-telegram.mjs` | push/Telegram off-state, address/key validation, link flow, API-key exclusion (PT*). |
| `10-email.mjs` | notification settings + revision, forged/altered unsubscribe tokens, content-leak check (EM*). |
| `12-unsub.mjs` | triggers a real notification e-mail, then the one-click unsubscribe happy path + replay/alter (U*). |
| `11-providers.mjs` | sign-in providers & directories: CRUD, validation, secret masking, LDAP allowed-hosts, OIDC discovery guard (SP*). |
| `13-scim-attack.mjs` | SCIM as an attack tool: take-over, unmanaged access, role/entitlement escalation, filter oracle, deep paging (SA*). |
| `14-key-lifecycle.mjs` | keys in the wrong place, beside cookies, revoked, the owner losing permissions, sessions, being blocked (L*/C*/R*/P*/E*/B*). Ends the sign-ins of the key's owner. |
| `15-webhooks2.mjs` | address rules at a change, ports, the limit race three times, the failing sink (L1*/CA*/SK*). |
| `16-misc.mjs` | one unit and its staff, a FUND key at ORG identifiers, MCP batches against the limit, the public check, health. |
| `17-exports.mjs` | the export of the register, with a formula for a title. |
| `20-webhook-receiver.mjs` | a receiver of webhooks for a later pass; `--self-test` needs no cabinet. |
| `look-trail.sh` | tokens in the trails and the output (counts only), payloads and pauses of the queue. |
| `report-tables.mjs` | prints the report's appendix from the result files. |
| `99-cleanup.mjs` | removes the keys, webhooks, SCIM connection and documents of this stream and the permissions of `01-setup.mjs`. |

Suites 12 to 16 need the keys of `02` and the connection of `04`; `14` goes last, since it ends every key of its owner.
Scripts for sign-in through OIDC and LDAP are not written: the report lists their cases.
