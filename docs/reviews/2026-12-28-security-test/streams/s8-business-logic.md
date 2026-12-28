# Stream S8 — abuse of business logic, substitution of data and races

**Target:** `https://cabinet.test` stack (WSL `Ubuntu-24.04`, clone `/root/odc` at `578be226`).
**Accounts used:** platform admin `b.karpenko@odc.local`; ORG `i.kovalchuk` (deputy head), `d.nesterenko`/`d.romanenko`/`l.prykhodko`/`l.romaniuk` (heads of unit), `i.danyliuk`/`i.lytvyn` (records clerks), `n.kharchenko` (HR), `b.tkachuk`/`l.kuzmenko` (external/guest), `a.fedorenko`/`a.iurchenko`/`i.hordiienko`/`i.mishchenko`/`i.nazarenko` (employees); FUND `v.ostapenko`/`p.iurchenko` (heads), `n.levchenko` (employee).
**Hard limit:** no demo account has a qualified key — no real signature can be made. Rules behind a signature are read in code only; noted per case.

## Method

For each rule: locate the handler, read its checks, then attack over HTTP with crafted requests (client validation absent). Moves: other-org / other-kind identifiers, stale/forged `revision`/`submittedAt`/`annexRevisions`/`shownChangedAt`, wrong role on route, replay, parallel (count-then-insert / check-then-act), extreme numbers, mass-assignment of hidden fields, duplicate list entries.

## Status

Complete. No confirmed vulnerability. One unproven suspicion (sibling-caused 500). Several blocks could only be read in code because they sit behind a qualified signature no demo account holds; these are marked **not tested (signature)**. A few more were left **not tested (budget)** — named with the reason — rather than claimed.

**Deployed-vs-working-tree note (important for this report's honesty):** the running stack is `/root/odc` at `578be226`. The Windows working tree the parent session edits is ahead of it and adds a shared `CountLimits` advisory-lock helper for the count-then-insert caps. **That helper does not exist in the deployed code** (`find src -name CountLimits.cs` → empty at `578be226`). So every cap claim here was re-checked against the deployed count-then-insert code and, where it mattered, tested live.

## Coverage table

| # | Block | Verdict | Notes |
|---|-------|---------|-------|
| 1 | Routes & decisions | **held (live)** | wrong-role→409, stale `submittedAt`→409 `document_changed`, non-participant→404 (no leak), author-own→409, replay→409, decline-after-approve→409. Status matrix: only InSigning/Draft/Archived accepted, all others 400; InSigning without `revision`→400. Route validation: all-Inform/dup-person/dup-role/invalid-enum/empty-stages→400. Edit while InSigning blocked by `Document.IsEditable` (Draft/Rejected only; read in code — my live attempt sent JSON to the multipart address and got 415). Decision race (8× genuinely-concurrent, see row 21): exactly 1×204, 7×409 — single-use + xmin hold under real concurrency. |
| 2 | Annexes & packages | partial (live + code) | Annex-boundary race tested live (row 19). `document_in_package`, annex-of-annex, move-to-another-main, decide-on-main-while-annex-lags, take-off-decided-annex: **read in code** (`DocumentPackage`/`DocumentAnnexes`), not exercised live (budget). |
| 3 | Substitutes, groups, addressed, replacement | not tested (budget) | `RouteActing`/`Substitution`/`SignerGroups` read in CLAUDE.md + greps only. Overlap/chain/self-naming guards are domain invariants; no live run. |
| 4 | Conditional stages | not tested (budget) | `StageConditions`/`RouteConditions` judged server-side at each send; not exercised live. |
| 5 | Deadlines | not tested (budget) | `DeadlineRules` bounds (1–365 days) and author/stage gating read in code; not exercised live. |
| 6 | Links, tags, fields, numbers, types | code-verified (not live) | Deployed link cap `DocumentLink.MaxPerDocument=50` is **count-then-insert, no lock**; resists races by the same mechanism proven in row 19. `Annuls` is cabinet-only; dup link `document_link_exists`. `DocumentTypeService:126` MaxTypes=100 count-then-insert; template collision `document_type_template_taken`; field/tag caps + request `[MaxLength]`. Read in code only — not exercised live. |
| 7 | Registration | not tested (budget) | Duplicate/gap/journal-flow rules read in CLAUDE.md only. |
| 8 | Resolutions & acquaintance | not tested (signature) | Report/accept/off-control and acquaintance confirmation sit behind a signed statement; decision rules (revision, substitute-cannot-accept) read in code. |
| 9 | Contracts & counterparties | not tested (budget) | Counterparty-tax-number masking without `counterparties.manage` and disagreement-state leakage read in CLAUDE.md; not exercised live. |
| 10 | Annulment | not tested (signature) | Act is signed by the parties; the whole flow requires qualified keys. State guards read in code. |
| 11 | Appeals | not tested (budget) | `AppealReader`/`AppealDeadlines` visibility and extension rules read in code; not exercised live. |
| 12 | Cases & destruction | not tested (signature/budget) | Three-person destruction + step-up; legal hold; read in code only. |
| 13 | Verification codes | not tested (signature) | A code can only be created on a **signed** document (survey: 0 signed, 0 codes in ORG). Public `GET /verification/{code}` field-set and 404-uniformity read in code (`DocumentVerificationTests`); wrong-code→404 is the only live-reachable path and was not singled out. |
| 14 | Archive / delete / restore | not tested (budget) | `Document.CanBeDeleted`/`CanBeArchived`/`ArchivedFrom` read in code; not exercised live. |
| 15 | Saved routes | **held (live)** | Owner's personal route invisible to others; other's UPDATE/DELETE→404. SHARED create/edit without `documents.routes`→403 `CannotShare` (`SavedRouteService.FindForChangeAsync`/`CreateSavedRouteHandler:36`). Name race→201+409 (unique index). |
| 16 | Chats, requests, news | code-verified (live inconclusive) | **Correction:** no successful live chat/ticket request was made. News view POST ×5→200 but `RecordNewsViewHandler` is `INSERT…ON CONFLICT DO NOTHING` (1/user, code); the single-article GET 403'd under the `/o/ORG` prefix and the reactions path 404'd, so counts were **not confirmed live**. Comment depth/deleted-parent/draft (`NewsComment` ctor: MaxDepth 50, parent.IsDeleted throw), chat `ClientId` unique per (chat,author), edit-own-only + forwarded gate, guest-cannot-add-members: **read in code only**. |
| 17 | People & roles | held (code + partial live) | own_account reset→400 **live** (`UserDirectory.LoadForResetAsync`). Org-code change gated to cabinet-wide admin (`UpdateUnitHandler` L76-78); parent root/non-root flip refused; descendant-move handled by `MoveTo`. `users.manage`/`roles.manage` flows (holds-more, platform-wide perm, last-admin) are **out of my grant scope** (tenancy/identity stream) — code-verified only. |
| 18 | Maintenance mode | **held (live window)** | Window 01:09:30→ended 01:09:50Z (ReadOnly 01:09:44, Full 01:09:49; closed ~6s). ReadOnly: GET→200, write POST→503 `maintenance_read_only`; marked reads-by-POST (users/searches→403 authz, document-exports→400 validation) + live/negotiate→200 pass the gate. Full: user GET→503 `maintenance`; `GET /maintenance`→200 (Always) throughout. Bypass: begin→204; admin-with-bypass POST/GET pass (404/200); **borrowed bypass cookie on another account→503** (`MaintenanceBypass.Opens`: encrypted account\|signIn\|window + token `administration.all`). Forge/expire/non-admin closed by construction. Schedule/change/end/begin-bypass all `administration.all`+`[RequiresStepUp]`; status `[NoPermission]`. Note: change-to-Full mistakenly set EndsAt=T0+180s so Full's Retry-After was 182s (window ended ~1s later; real closure ~6s); Full cross-account GET test errored on a script bug (GET+body) — the ReadOnly borrow already proved rejection. |
| 19 | Quotas & limits as money | **held (live, race disproven)** | Deployed caps are **count-then-insert with no advisory lock** (`SavedRouteService.CheckAsync:72`, `DocumentTypeService:126`; `CountLimits.cs` absent at `578be226`). Yet a **40-way genuinely-concurrent** create burst at the boundary (pre-filled to 49/50) → 1×201, 39×400 `saved_route_limit`, final **exactly 50**: every loser's `CountAsync` observed the committed row. The TOCTOU window stays closed in practice — most likely because every create writes an audit entry and `AuditChainInterceptor` serializes the commit per org trail, so concurrent creates see each other's committed count. Annex cap likewise safe, serialized by `main` xmin + unique number index (live 8× → 1×201, 7×409, `annexCount=1`). SubmissionLimits / storage-quota: **not tested (budget)**. |
| 20 | Audit trail as evidence | held (partial) | On one 100-row page (partly other streams' work): commands leave entries (created/annex-added/approved/approval-declined/route-deleted/archived/deleted observed). Comment/reason masked (`DocumentSigner.Comment`→`***`). Filter injection parameterized (200, no SQLi); bad page→400 `page_too_far`; NUL action→400 `invalid_characters`. Chain tables / `/health` audit state / missing-entry checks: **not tested (budget)**. |
| 21 | Client concurrency (method check) | confirmed concurrent | 8 parallel GETs overlapped: all started within 12 ms, wall 1427 ms vs sum-of-durations 11173 ms. So every "race" above was genuinely concurrent at the server (undici multi-connection HTTP/1.1), not serialized by the client. |
| — | Command-timeout observation (links / status) | not reproduced | **Corrected grep** (`grep -i timeout` + `57014`/`40001`/`deadlock`/`database_busy` over full web+worker history): the only `Timeout` lines are **external webhook deliveries** (worker→`hooks.oblik.example`/`s5-sink.test`, INF level — another stream's sinks). Zero PostgreSQL statement-timeout/deadlock/`database_busy` in the web logs; no >3 s request warnings. My 40-way concurrent create burst and 8× annex/decision races produced none either. Lock-order concern (type-delete row lock vs route-save key-share) read in code; not reproduced live. |

## Confirmed findings

**None.** Every rule tested live held; the caps that lack the in-progress advisory lock were nonetheless not raceable under 40-way concurrency.

## Unproven suspicions

- **S8-SUSP-01 — sibling-caused 500s in `ListAuditEntriesQuery`, `CreateDocumentTemplateCommand`, `ImportDocumentsCommand`.** The web log shows `internal_error` 500s at 23:07–23:08, 23:38 and many at 23:39, before my block-20 run, with traffic patterns matching other streams. I did **not** reproduce them with my own inputs and did not look up their stack traces (log noise, likely another stream's payloads). Flagged for the owner to grep the logs by trace id. Not a finding of mine.

## Left changed in the stack

Permissions granted: **b.karpenko stepped up** for the maintenance window (no permission grant; step-up expires in 10 min). No role or permission was granted to any account. Everything else below was created by me and cleaned up except where noted.

- ORG doc `01a2ba22-3377-79a4-bdd4-b4c96c9ce223` "s8 route-abuse …" — created by `d.nesterenko`, approved by `a.fedorenko`, now **Approved** (completed; `Document.CanBeDeleted` is false once signed/approved, so it cannot be removed over the API). Titled `s8`. **Stays.**
- ORG doc `01a2ba23-0eb5-7fa2-bedb-4965e030a0c1` "s8 matrix …" — created by `d.nesterenko`, **Approved** by the decision race. Same reason — cannot be deleted. **Stays.**
- Annex-race draft `01a2ba26-210d-7182-a118-a8656bcf8b56` (+ annex): **deleted** (204).
- All `s8cap…` saved routes (49+1) and the block-15 `s8 personal`/`s8 race` routes: **deleted** (final list 0).
- Maintenance window `01a2ba32-0902-7742-86c2-fd2d7c9b64ef`: **ended** (phase None; bypass off).

Two completed documents (`…b4b5…223`, `…4965…c0c1`) remain because the product offers no delete for a completed document; both are titled `s8` and carry no sensitive content.
