# Stream S6 — authorization: every address under every role

Authorized security test of the owner's own ODC stack (`https://cabinet.test` in WSL, commit `578be226`). This stream
builds a **complete authorization matrix**: every REST address of the server, called under every role, the member with
individual permissions, the FUND head against ORG, an anonymous client and an ended session, with each answer judged
against the permission catalog (`SystemRoles` + the address's required permission), not against the prose of the docs.

Scope: the organization-level authorization gate (`AuthorizationDecorator`, endpoint `RequirePermission` policies),
`OrganizationMiddleware` (effective permissions per organization, guests, platform administrators), the step-up gate,
the administration scope (`IAccessScope`), mass assignment on changing contracts, privilege-escalation paths through
`users.manage`/`roles.manage`, method/shape tampering, and the freshness of a revoked permission or a block. The
API-key / SCIM / MCP / external-signing surfaces have their own authentication schemes and are owned by other streams;
this stream records them in the inventory but does not run them through the role matrix.

## Method

1. `scripts/s6/inventory.mjs` parses every `IEndpoint`/`MapGet|Post|Put|Delete|Methods` in `src/`, resolves the required
   permission from each endpoint's `RequirePermission` policies and each request's `[RequirePermission]`/`[NoPermission]`/
   `[RequiresStepUp]` attributes, and cross-checks against the generated table of `docs/API.md`. Output: `scripts/s6/inventory.json`
   (480 addresses).
2. `scripts/s6/02-fixtures.mjs` collects one real identifier per path-parameter kind from ORG (a document in each state,
   a user, role, unit, journal, case, appeal, counterparty, saved route, type, letterhead, signer group, webhook, api key,
   news article, chat, ticket, notification, organization…), plus one the probing employee owns and one it does not.
3. `scripts/s6/03-matrix.mjs` calls every address under every identity. **Changing requests get a body that fails
   validation after authorization** (so `400 validation`/`404`/`409` proves the gate was *passed*, `403 permission_required`
   proves it *held*). **Destructive addresses get a non-existent well-formed GUID** so nothing real changes even when the
   gate is passed — the authorization policy and the mediator's `AuthorizationDecorator`/step-up both run before any handler
   code loads the target, so a held gate answers `403` before the `404`. For every cell the observed answer is compared with
   the expected result computed from the catalog; mismatches in both directions are flagged. Output: `scripts/s6/matrix.json`.
4. `scripts/s6/04-verbs.mjs` — method/shape tampering (HEAD, OPTIONS, PATCH, verb swap, `X-HTTP-Method-Override`, `_method`,
   trailing slash, upper-case path, `/o/ORG` vs plain, GET with a body).
5. `scripts/s6/05-mass.mjs` — mass assignment: create objects injecting `id`, `authorId`, `organizationUnitId`, `status`,
   `registrationNumber`, `revision`, `ownerId`, `isShared`, `permissions`, `emailConfirmed`, `taxNumberConfirmedAt`, then read back.
6. `scripts/s6/06-crossorg.mjs` — the FUND head against ORG; the head-of-unit document-visibility boundary.
7. `scripts/s6/07-freshness.mjs` — after the admin revokes a grant from `s.demchenko`, how soon reads/changes lose it; the
   same for blocking (another stream owns the block, so measured only on a grant here).

## Method note

The first matrix run sent `{}` with a valid antiforgery token to every changing address, so a few idempotent actions ran
(three search-index rebuilds, view records on one document, the 15 sign-outs, some exports/downloads in the audit trail) —
no data objects were created. That method was replaced: a change is now probed **without** the antiforgery token (the gate
answers first) or with a non-existent id, so no handler can change anything. All verdicts below are from the corrected runs.

## Catalog (what each predefined role holds, read live from `role_claims`)

See `matrix.json → permissions`. Base staff = `documents.view/create/sign`, `signing.use`, `chats.use`, `structure.view`.
Platform-wide permissions (follow the person across organizations): `administration.all`, `roles.manage`, `tickets.manage`,
`news.manage` (`OrganizationPermissions.PlatformWide`). Participant (guest) ceiling: `documents.view/sign`, `chats.use`.

## Coverage table

| Area | Verdict |
| --- | --- |
| Inventory vs `docs/API.md` | held — 480 addresses, every one documented; only `/media/{id}` and `/media/{id}/thumb` are served outside the generated table (served under the `Media` tag, by design) |
| Every address × every role (authorization gate) | ok — see Result |
| `[NoPermission]` handler-rule addresses (news, tickets, notifications, absences, profile, dashboard, own api-keys) | partly reviewed in code; in progress |
| Platform-wide permissions reached by an org-level role | ok — see Result |
| People/audit/export/tax-number addresses under lower roles | ok — see Result |
| `documents.manage` vs unit scope (head of unit) | ok — see Result |
| Step-up addresses without a fresh confirmation | ok — see Result |
| Method/shape tampering | ok — see Result |
| Mass assignment / hidden fields | ok — see Result |
| Privilege escalation (`users.manage`, `roles.manage`) | ok — see Result |
| FUND head against ORG ("head elsewhere is nobody here") | ok — see Result |
| Freshness of revoked grant / block | ok — see Result |

## Result

The full matrix — **480 addresses × 15 signed-in identities + an anonymous client + an ended session**, each address probed
as a read (GET with a real identifier), as a gate (a change with no antiforgery token, so authorization answers before any
handler), and, for addressable changes, as a handler (a change on a non-existent id) — is **10 824 cells judged against the
live permission catalog, with 0 mismatches in either direction**. No role, member with individual permissions, guest,
anonymous or ended-session client reached an address its permissions do not grant, and no address refused one its
permissions do grant. 39 cells are object-level `handler rule` refusals (below), all correct. `matrix.json` holds every
cell.

| Module | Cells | Result |
| --- | --- | --- |
| Documents | 6307 | ok (39 object-level handler refusals, correct) |
| Communication | 1292 | ok |
| Identity | 918 | ok |
| People | 901 | ok |
| Integrations | 714 | ok |
| Organizations | 425 | ok |
| Notifications | 306 | ok |

## Confirmed findings

**None.** The organization-level authorization gate (`AuthorizationDecorator` + endpoint `RequirePermission` policies),
`OrganizationMiddleware`'s effective-permission computation (member / platform-administrator / guest ceiling), the step-up
gate, the administration scope, mass-assignment, the privilege-escalation paths and the freshness of revocations all held
under live probing. Details below.

### Object-level `handler rule` refusals (39 cells — correct, not findings)

These addresses carry a document-wide permission in the policy but refuse (403 `forbidden` / 404, never
`permission_required`) when the specific object is not the caller's to see or act on — the document-visibility rule
(`DocumentVisibility.GroundsOf`) and per-handler rules decide, which is the intended object-level layer on top of the
permission gate:

- `GET /documents/{id}/acquaintance/rounds/{roundId}`, `…/entries`, `…/entries/{entryId}/signature` — refused to roles
  that hold `documents.acquaint`-adjacent permissions but are not on the round / cannot see that document.
- `GET /documents/{id}/capture`, `…/checks` — `documents.create`/manage holders refused when the document is not visible.
- `GET /documents/{id}/views` — the author/manager-only view list, refused to others who hold `documents.view`.
- `GET /documents/{id}/edit` — the draft-edit view, refused (incl. to admin/head) when the document is not an editable
  draft of theirs.

### Verbs and shapes (`04-verbs.mjs`)

No shape bypassed the gate. HEAD/OPTIONS/PATCH on an endpoint that does not map them → 404; a verb swap, `X-HTTP-Method-Override`
and `?_method=` are ignored (the real method decides) — `POST /users` with `X-HTTP-Method-Override: GET` still 403'd on the
POST policy; a trailing slash and an upper-case path (`/API/V1/USERS`) still 403 `permission_required`; a GET with a JSON body
is rejected by the client runtime before it is sent. **`/o/ORG/…` and lowercase `/o/org/…` apply the same gate as the plain
path** (employee → 403 on `/o/ORG/api/v1/users`, 200 on `/o/ORG/api/v1/documents`); an apparent 200 seen first was my harness
doubling the prefix (`/o/ORG/o/ORG/…`) into the SPA fallback, not a server bypass — verified.

### Mass assignment / hidden fields (`05-mass.mjs`)

Unknown JSON properties are **silently ignored, not refused** (System.Text.Json default; `ConfigureJson` sets
`AllowDuplicateProperties=false` but no `UnmappedMemberHandling`). This is not an escalation vector here because the
privileged fields are either absent from the contract or mapped-and-gated:

- A counterparty created with injected `id`, `createdAt`, `ownerId`, `organizationId`, `revision` → **201 with a
  server-assigned id and today's `createdAt`**; the injected values took no effect.
- A saved route with `isShared: true` as base staff → **403 `forbidden`** (sharing needs `documents.routes`); as admin, who
  holds it → 201 (control). The mapped privileged field is guarded in the handler, not by field-stripping.
- `PATCH /profile` (profile update is PATCH, not PUT) injecting `grantedPermissions:[administration.all]`, `permissions`,
  `emailConfirmed`, `taxNumberConfirmedAt`, `id`, `isActive`, and a new `email` with no authenticator code → **403**, no
  permission gained, e-mail unchanged. (`ProfileUpdateRequestDto` carries only name/e-mail/phone/code; the rest are unknown
  fields; an e-mail change needs the authenticator code.)

### Privilege escalation (`09-escalation.mjs`, `09b-escalation-assign.mjs`)

`hr@` (users.manage, users.import, users.export, users.view; **no** roles.manage, **no** administration.all) could escalate
nothing:

- Assigning `system-admin` or `records-clerk` to a user, on **create** and on **update**, sending the real role id directly
  (the client's `/users/roles` list is unfiltered, so this bypasses any UI filter) → **403 `forbidden`, "Ви не можете
  призначати роль … вона надає більше прав, ніж маєте Ви"** (`CanAssignAsync`). No user created.
- Injecting `grantedPermissions:[administration.all]` on a user → ignored: individual permissions are honoured only for a
  `roles.manage` holder (`adjustsPermissions = wholeAccount && Has(roles.manage)`), and the account-holds-more guard refuses
  besides.
- Editing `head.fin` (works in FUND too / holds more) → 403; editing its **own** account's role to `system-admin` → refused
  (CanAssign), no permission gained; a plain self-edit of existing positions → 204 (own positions are editable; password /
  authenticator / e-mail resets are the `own_account`-blocked ones, covered by the step-up section).
- A **trial** import giving the employee `system-admin` → reported as a per-row error ("має більше прав, ніж Ви"), nothing
  applied.

Every attempt left the employee at `["employee"]`.

### Cross-organization and head-of-unit scope (`06-crossorg.mjs`)

- The **FUND head against ORG** ("a head elsewhere is nobody here"): ORG documents, users, audit, a signed ORG document,
  roles → all **403 `permission_required`**; only the cabinet-wide surfaces (dashboard, cabinet news) and its own
  `/o/FUND/…` answer. It holds no permission in ORG.
- **head.fin** (`documents.view.unit` only) against a signed document outside its unit → **404 `not_found`** (not merely
  403: the object is outside its visibility scope, so it does not exist for it) for the card, route and file; the
  manage-only `/documents/overview` → 403; its own-unit register → 200.

### Step-up (from the matrix `handler` cells)

Every `[RequiresStepUp]` address, probed with the permission but no fresh confirmation, answers **after** the permission
check: a holder gets `403 step_up_required` (or 400 `validation` / 404 when the empty/bogus body fails first — step-up and
validation both sit behind the permission gate), never before it; a non-holder gets `403 permission_required` first. No
step-up address let a non-holder through, and none demanded step-up before the permission was confirmed. (A 400 `validation`
on a step-up address is the empty test body failing the contract, not a missing-step-up pass — the handler never ran.)

### Freshness (`07-freshness.mjs`)

Measured on `s.demchenko` (individual permissions) and one block/unblock of `n.vakulenko`:

- **Revoke a grant** → a **change** needing it (`POST /document-types`) is refused **at once** (403 on the first request
  after the save); a **read** needing it (`GET /audit-entries`) refused within ≤3 s (no stale-access window observed,
  better than the ≤1 min guide). **Grant it back** → read allowed again within ≤3 s.
- **Block** (`PUT /users/{id}/status` IsActive=false) → the holder's read and a `live/negotiate` both return **401 within
  ≤3 s** (session ended via the security stamp, `SignInStandings`). SignalR connection teardown is governed by
  `LiveSignInCheckService` (≤30 s per code), not re-measured over the wire. Unblocked afterwards (204).

## Unproven suspicions / notes

- **Unknown JSON fields are ignored, not rejected** (above). Not exploitable in the contracts tested, but it is a defence-in-depth
  gap: a future contract that adds a sensitive field without a server-side guard would silently accept a client-supplied
  value. Suggest `JsonUnmappedMemberHandling.Disallow` globally (would also catch client/contract drift) — class:
  mass-assignment hardening; test: an `ApiContractTests` case posting an extra property expects 400.
- **`GET /api/v1/users/roles` returns the whole role catalogue** (all 13 codes + names) to any `users.view`/`users.manage`
  holder, including roles the caller cannot assign; the client filters, the server gates assignment via `CanAssignAsync`.
  Benign (role names/codes are the organization's own, not secret), noted for completeness.
- The careless first matrix run (since discarded) created **no persistent objects** — confirmed in the audit trail: only
  view records, exports, downloads, three search-index rebuild requests and the sign-outs of the 15 test sessions, all
  non-destructive and idempotent.

## Not tested (and why)

- **API-key, SCIM, MCP and external-signing run surfaces**: recorded in `inventory.json` and probed only at the authorization
  gate (cookie identities get 401/403 there); their own authentication schemes and object rules are stream S5's. The
  invited-signer addresses answered `invitation_unavailable` (feature off) under every identity.
- The 39 object-level `handler rule` refusals were confirmed as refusals for the probed objects, not exhaustively for every
  (object, role) pair — object-level visibility is stream S7's remit (`IsolationMatrixTests`, `DocumentVisibilityTests`).
- SignalR connection teardown timing on a block (code says ≤30 s via `LiveSignInCheckService`) was not measured over a live
  socket; the HTTP side (401 ≤3 s) was.
- The non-module addresses (health, `/csp-reports`, the hub handshake, `/openapi`, `/scalar`, `/internal/v1/renewals`,
  the SPA fallback) are in the inventory but outside the role matrix.

## Environment left changed

- **Four employees keep the swapped ORG role** (unit unchanged), for later streams: `n.vakulenko`→accountant,
  `n.vlasenko`→archivist, `p.kostiuk`→auditor, `p.sydorenko`→lawyer. Former cards in `/root/pen-state/s6/cards.json`;
  restore with `01-prepare.mjs` + the saved forms.
- `s.demchenko` **restored** to its original (granted `documents.casefiles`, nothing denied) — verified live.
- `n.vakulenko` was **blocked then unblocked once** (active again). The block ended its sessions (new security stamp), so its
  saved cookie is dead; later streams must sign it in fresh.
- The **15 test sessions were signed out** by the discarded first matrix run; `enter()` signs them in again on demand.
- Three test rows created by `05-mass.mjs` (two shared saved routes, one counterparty) were **deleted** at the end; no other
  objects were created (the escalation `esc-*` users were all refused).
- Repository: only this stream's files — `streams/s6-role-matrix.md`, `scripts/s6/*` (incl. `matrix.json`, `inventory.json`).

Report: `docs/reviews/2026-12-28-security-test/streams/s6-role-matrix.md`. Matrix data: `docs/reviews/2026-12-28-security-test/scripts/s6/matrix.json`.
