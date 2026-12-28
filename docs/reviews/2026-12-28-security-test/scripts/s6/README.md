# Stream S6 scripts — authorization matrix

Node 24 scripts run beside the stack with `tools/run.sh` (image `node:24-bookworm-slim`, `--network host`, the site's CA
mounted, the demo password from a root-only env file). `/scripts` is this folder, `/state` is `/root/pen-state/s6`,
`/out` its `out/`. They print no secrets (`lib.mjs → say()` masks non-demo addresses; cookies/tokens are read from files,
never logged). Run one with `run.sh /root/pen-state/s6 <script.mjs> [args]`.

| File | What it does |
| --- | --- |
| `inventory.mjs` | Parses every endpoint in `src/`, resolves each address's required permission / step-up / anonymity from the endpoint policy **and** the request `[RequirePermission]`/`[NoPermission]`/`[RequiresStepUp]` attributes, cross-checks `docs/API.md`. → `inventory.json` (480 addresses). |
| `lib.mjs` | Shared: `enter(email, fresh)` (sign-in kept in `/state/cookies.json`), `ask()` (waits out 429/503), `stepUp()`, `say()` (masking logger), `read()`, `made()`. |
| `00-signin.mjs` | Signs in all 15 identities, prints their live permissions in ORG. |
| `01-prepare.mjs [restore-individual]` | Swaps the four employees to the holderless roles; sets / restores `s.demchenko`'s individual permissions. Former cards in `/state/cards.json`. |
| `fixtures.sh` | Read-only SQL → `fixtures.json` / `ids1.json` / `ids2.json`: one real identifier per path-parameter kind, plus one object the employee owns and one it does not, and the document-visibility grounds per role. |
| `03-matrix.mjs [names…]` | The core matrix: every address × every identity. `read` = GET with a real id; `gate` = a change **without** the `X-CSRF-TOKEN` (authorization answers 401/403 first, else the antiforgery/binding filter refuses — no handler runs); `handler` = a change on a non-existent id with a token (what the pipeline behind the gate says). Judges each cell against the permission the cabinet reports the identity holds. → `/out/matrix2.json` (copied here as `matrix.json`). With names it re-probes only those identities' un-judged cells. |
| `08-limited.mjs`, `08b-anon-ended.mjs` | Re-probe, slowly, the cells the matrix left `limited` (429 from the integrations/maintenance limiters when every identity hit the same address at once): `08` admin+employee, `08b` a fresh ended session + anonymous. |
| `04-verbs.mjs` | Method/shape tampering: HEAD, OPTIONS, PATCH, verb swap, `X-HTTP-Method-Override`, `_method`, trailing slash, upper-case path, `/o/ORG` vs plain, GET body. |
| `05-mass.mjs` | Mass assignment: privileged extras (`id`, `ownerId`, `authorId`, `createdAt`, `organizationId`, `revision`, `isShared`, `permissions`, `emailConfirmed`, `taxNumberConfirmedAt`) on counterparty / saved-route / profile, read back. |
| `06-crossorg.mjs` | FUND head against ORG; head-of-unit document-visibility boundary. |
| `09-escalation.mjs`, `09b-escalation-assign.mjs` | Privilege escalation as `hr@` (users.manage, no roles.manage): assign a stronger role, a platform-wide permission, a foreign position, edit an account that holds more / works elsewhere, own account, trial import — all refusal paths; `09b` isolates `CanAssignAsync` by sending a known `system-admin` role id directly on create and on hr's own card. |
| `07-freshness.mjs` | After a grant is revoked/granted (s.demchenko) and a block/unblock (n.vakulenko, once): how soon reads, changes and SignalR reflect it. |
| `matrix.json` | The full judged matrix (`permissions` per identity, `cells[method path].answers[identity][kind] = {status, code, verdict}`). No secrets. |

Verdicts: `ok` (observed matches the catalog), `handler rule` (permission granted but the object-level handler refuses with a
non-`permission_required` 403/404 — correct), `MISMATCH reached` / `MISMATCH refused` (a real defect), `limited` (429/503, re-probe).
