# Routes with stages and roles

Notes for the guides (`CLAUDE.md`, `src/ODC.Client/CLAUDE.md`, `docs/SIGNING.md`, `docs/API.md` after its regeneration,
`docs/threat-model.md`). Nothing here has been built or run by its author.

## What a route is

- A route is a list of ordered **stages** (from 1); the participants of a stage act in any order, and the next stage opens
  when every blocking participant of the one before has acted. The former "sequential" order is a stage per person, the
  former "parallel" one a single stage; `SigningMode` is gone.
- Every participant has a `ParticipantRole`:

  | Role | What they do | Blocks the route | Permission they need |
  | --- | --- | --- | --- |
  | `Sign` | sign with a key, or refuse with a reason; every rule of signing as before | yes | `documents.sign` |
  | `Approve` | approve with an optional comment, or decline with a reason | yes | `documents.view` |
  | `Acknowledge` | confirm that they have read the document | yes | `documents.view` |
  | `Inform` | nothing: told once the stage opens (`SignerStatus.Informed`) | no | `documents.view` |

- `RouteRules.Lay` leaves empty stages out, numbers the others and refuses more than `Document.MaxSigners` (50) people, a
  person twice and an unknown role. A draft may lack a blocking participant; sending it and saving a route may not.
- A finished route gives `DocumentStatus.Signed` when it has a signer, else `DocumentStatus.Approved`. An approved document
  can only be archived, never deleted or changed.
- The entities keep their names (`DocumentSigner`, `SentVersionSigner`, `SavedRouteSigner`) with `Role` and `Stage`.

## Decisions without a signature

- `POST /api/v1/documents/{id}/approval`, `/approval-refusal`, `/acknowledgement` (`RouteDecisions`). Nothing of the
  document is signed, so the request carries `submittedAt`, the sending the person was shown: a document withdrawn,
  corrected and sent again since answers 409 `document_changed`. A decision that is not awaited answers 409; a document the
  person does not see answers 404 (`IsolationMatrixTests`).
- Rate limit policy `document-decisions`: one at a time per person. No new setting or permission.
- Declining an approval refuses the document like a signer's refusal (`DocumentRefusal` keeps it when the document is sent
  again). When a document is sent again, signatures on the unchanged file stay; approvals and acknowledgements are asked
  for anew.
- No taxpayer number and no key are asked of anybody but the signers.
- Audit actions: `documents.approved`, `documents.approval-declined`, `documents.acknowledged`. They raise
  `DocumentSigningProgressed`, as signatures do.

## What did not change

- **Visibility** (audit finding OBJ-09): a sent document opens to everyone on its route at once, those of later stages
  too; the opening of a stage decides only whom the document waits for and who is told. `SentVersion`, `AdmittedAt` and
  `LeftAt` count for every role. A guest is let in the same way whatever the role.
- **The signature chain**: signers of one stage take turns by the signing turn, and a next signature is added to the newest
  version. A person who signed and is no longer a `Sign` participant (taken off, or given another role) is annulled as
  one taken off the route was: the whole chain in the cumulative formats.
- An author withdraws a document until its first signature, approvals notwithstanding.

## Notifications and lists

- New kinds, after the existing ones: `DocumentToApprove`, `DocumentToAcknowledge`, `DocumentForInformation`,
  `DocumentApproved` (to the author of a route without signers).
- The list's first tab and the home page count what waits for the person in any blocking role; a list item carries
  `awaitedRole`.

## Database (organization)

`document_signers`, `document_sent_version_signers`, `saved_route_signers`: `role` and `stage` (`>= 1`).
`documents`, `document_sent_versions`, `saved_routes`: `signing_mode` removed. The migration must fill the new columns
**before** it drops the old one: role `Sign`; stage = `"order"` where the parent was `Sequential`, `1` where `Parallel`.
The checks of `documents.status`, `documents.archived_from`, both signers' `status` and `notifications.kind` take new values.

## Client

- `features/documents/lib/route.ts` holds the plain logic of a route being edited (add, move, change a role, take off);
  `components/RouteField.tsx` is the editor of a document and of a saved route. It works by buttons and selects alone
  (no dragging) and announces every move.
- `components/DecisionDialog.tsx` asks for the comment or the reason; an acknowledgement is a plain confirmation.
- `toFormData` (`shared/api/formData.ts`) writes nested values as `stages[0].participants[0].userId`: the form of a
  document is bound by those names.
- Words: «підписати» only for a signature, «погодити» for an approval, «ознайомитися» for an acknowledgement. The status
  `InSigning` reads «На розгляді», since a route may hold no signer.
- The manual has a new topic, `documents-decide`; the screenshots of the document's page, the list, the saved routes and
  the home page must be taken again (`scripts/help-screenshots`).

## Pitfalls

- An enum of a request contract is nullable: a participant without a role is refused, never taken for a signer.
- Before asking `IsAwaiting(userId)` decide for which role: a person who is to approve must not be let to the signing turn.
