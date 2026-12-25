# Substitutes, replacing a participant, positions and groups on a route

Notes for merging into `CLAUDE.md`, `src/Modules/CLAUDE.md`, `src/ODC.Client/CLAUDE.md`, `docs/CONFIGURATION.md`,
`docs/API.md` (generated) and `docs/threat-model.md`. Nothing here was built or run yet.

## What was added

Everything lives in the module Documents (`Substitution`, `SignerGroups`, `Documents/Reassignment`, `Documents/Domain/DocumentRouteAddress`);
the notifications are in the module Notifications (`DocumentTaskNotifications`).

| Address | What it does | Who |
| --- | --- | --- |
| `GET`, `POST /api/v1/members/{memberId}/absences`, `DELETE …/{id}` | the absences of a person with their substitutes, and whom they stand in for; records one; ends one | the person, or a holder of `users.manage` who manages them |
| `GET /api/v1/members/{memberId}/absences/substitutes?term=` | who may stand in | the same |
| `GET`, `POST /api/v1/signer-groups`, `PUT`, `DELETE …/{id}`, `GET …/people?term=` | the groups a step may be addressed to | `documents.routes` |
| `GET /api/v1/route-addressees?term=` | positions and groups for the route editor | `documents.create` |
| `GET /api/v1/document-reassignments/preview`, `…/people`, `POST /api/v1/document-reassignments` | shows and replaces a participant in every document waiting for them | `documents.manage` where a position grants it; the change asks for the step-up |

No new permission. All of them are closed to API keys.

## Rules

- **An absence** names Kyiv days, both included (366 at most), one substitute of the same organization and an optional note, which
  the substitute is not shown. Absences of one person do not overlap (409 `absence_overlap`), the substitute is not away on those
  days (409 `substitute_absent`), and nobody who stands in for others records an absence over it (409 `absence_of_substitute`), so
  there are no chains. Guests neither have nor are substitutes.
- **A substitute acts as themselves**: their own account, key and taxpayer number. The server checks the certificate against the
  substitute, as for every signer; only the place on the route is the absent person's. Both may act, the first action wins. The
  permission of the role is asked of the substitute. The card, the sheet, the protocol, the history and the audit trail name both.
- **An addressed step** (`DocumentRouteAddress`) becomes participants when its stage opens: whoever holds the position or is in the
  group then, with the permission of the role, 50 at most. One of them acts, the others become `Superseded` and are told. Nobody found:
  the stage waits, the author and those who manage the document are told once, and the background work looks again.
- **A replacement** changes one document per save, keeps the stage, the role and the deadline, and takes 500 documents a run. It leaves
  out documents where the new person is on the route, lacks the permission, or somebody is signing right now. Done steps and
  signatures never change.
- A guest sees no group, no absence and finds nobody through the new searches.

- **A document with annexes is one**: a substitute and the people of an addressed step act on the main document and on every
  annex; a step is filled on all of them or on none, and a replacement changes all of them or none. A person who signed a part
  of the package is not replaced (`PartlySigned`). A substitute sees what the absent person sees of that package.

## Settings

| Setting | Default | What it does |
| --- | --- | --- |
| `Documents:Substitution:Period` | 00:05:00 | how often the server announces absences and looks for the people of waiting steps |
| `RateLimits:MemberAbsences` | 30 | absences one person records or ends in an hour |
| `RateLimits:SignerGroups` | 60 | changes of groups by one person in an hour |
| `RateLimits:DocumentReassignments` | 20 | replacements by one person in an hour |

Error codes: `absence_overlap`, `substitute_absent`, `absence_of_substitute`, `signer_group_name_taken`, `signer_group_limit`,
`signer_group_in_use`.

Audit: `documents.absence-recorded`, `documents.absence-ended`, `documents.reassigned`, `documents.signer-group-created`,
`documents.signer-group-updated`, `documents.signer-group-deleted`.

## Schema (the organization's database only)

- New tables `member_absences`, `signer_groups`, `signer_group_members`, `document_route_addresses`.
- `document_signers`: `address_id`, `acted_by_id`. `document_signatures`, `annulled_signatures`, `document_refusals`:
  `acted_for_user_id`. `document_sent_version_signers`: `acted_by_id`, `address_name`.
- `saved_route_signers`: `source_kind` (default `Person`), `source_id`, `role_id`, `source_name`, the check
  `ck_saved_route_signers_source`, the index `ix_saved_route_signers_source_id`.
- The checks of enums change: the status of a participant (`Superseded`) and the kind of a notification (`DocumentTaskDone`,
  `DocumentStepUnfilled`).

## Client

`/documents/groups` (`documents.routes`, from «Збережені маршрути»), `/documents/reassignment` (`documents.manage`, from «Огляд
документів»), the card «Відсутність і заступник» in the profile and on the user card (`shared/absences`), the choice «Людину» /
«Посаду або групу» in the route editor. `shared/ui/PersonSearch` is the common search of one person. The translations are in
`src/locales/pending/substitution.json`; `schema.d.ts` has to be generated before anything of the client compiles.

## For the threat model

- A person may let another act on what waits for them. The substitute gets no right they do not hold, only the turn; every action
  names both, so repudiation is not possible for either.
- A holder of `users.manage` can point an absent colleague's documents at an accomplice. It is audited, shown in the person's own
  profile, and refused to an administrator who would name themselves.
- A mass replacement moves up to 500 documents: the step-up, the scope of the permission, the limit per hour and an audit entry per
  document bound it.

## Known limits

- A vacant position is not offered in the search. A role's name inside an addressee's name is kept as it was, untranslated.
- The public verification page says nothing about a substitution.
- Erasing a person erases the notes of their absences and of those they stood in for, also in an organization restored from a
  backup (the port `IMemberTraces` of the platform, `AbsenceTraces`; for `src/ODC.Platform/CLAUDE.md`, beside `IAccountTraces`).
  The notes others wrote of absences without that person are not searched for the name.
- In a package the card of an annex offers a signature only; approving, acknowledging and refusing is on the main document.
- A person who signed a part of a package and left cannot be replaced: only a substitute can sign the rest, or somebody on
  the open stage refuse it.
