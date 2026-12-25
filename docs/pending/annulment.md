# Annulment of a document by agreement of its parties

Notes for merging into `CLAUDE.md`, `src/Modules/CLAUDE.md`, `src/ODC.Client/CLAUDE.md`, `docs/API.md`,
`docs/CONFIGURATION.md`, `docs/INTEGRATIONS.md` and `docs/threat-model.md`. Nothing here was built, run or tested yet; the
migration is not generated, and nothing was tried with a real key.

## What was added

A completed document is never changed or deleted. Its author, or whoever manages the document, begins the annulment: the
cabinet writes an **act** (a document of its own, a text file in Ukrainian with the details of the original, the SHA-256 of its
file, its signatures and the reason) and sends it to the **parties**: everybody who signed the original, people without an account
too, or everybody who approved a document that nobody signed. They act in one stage, in any order. The save of the last
signature also makes the original and all its annexes `Annulled`; a refusal or a withdrawal of the act leaves it in force.

The code: `Documents/Annulment` and `Document.Annulment.cs` of the module Documents; on the client `AnnulDocument`,
`AnnulmentNotes`, `annulmentApi`, `PaperAnnulment` and the help topic `documents-annulment`.

`AnnulmentOutcome.SettleAsync` is called before the save by every path that may end a route: a signature, an approval, a refusal, a
withdrawal, the path of invited people. **A new path that ends a route must call it.**

## API

`POST /api/v1/documents/{id}/annulment`, body `{ "reason": "…" }` (at most 2000 characters), answers 201 `{ "id" }`: the act.
Permission `documents.create`, and in the handler the author or a manager of the document; never a guest. Closed to API keys. An
annex answers 409: the main document is annulled whole.

| Code (409) | When |
| --- | --- |
| `annulment_in_progress` | the parties are deciding on an act already |
| `annulment_parties_unavailable` | a party left, lost the permission, or there is none; the message names the people |
| `annulment_limit` | the document has had as many acts as it may |

| Setting | Default | |
| --- | --- | --- |
| `Documents:Annulment:AttemptsPerDocument` | 5 (1–100) | acts per document, refused and withdrawn ones included |
| `RateLimits:DocumentAnnulments` | 20 | an hour per person (policy `document-annulments`) |

`SubmissionLimits`, the quota of files, the malware scan and the limits of invitations apply as to any sent document.

Audit actions: `documents.annulment-started`, `documents.annulment-declined`, `documents.annulled`. Webhook: `document.annulled`
(identifiers, number and state only). Notification: `DocumentAnnulled` (category of the progress of documents).

### Expected in `schema.d.ts`

- `DocumentDetailsDto.annulment`: null or `{ annulledAt, actId, actNumber, reason, startedAt, agreed, parties }`; `actId` only for
  whoever may open the act. `DocumentDetailsDto.annuls`: null or `{ id, registrationNumber, isAnnulled }`.
- `DocumentActionsDto.canAnnul`; `DocumentVerificationDto.annulledAt`, `annulmentActNumber`; `VerifiedDocumentDto.annulledAt`.
- `StartAnnulmentRequestDto`; new values: `DocumentStatus` and `VerifiedDocumentState` `Annulled`; `DocumentLinkKind` `Annuls`;
  `DocumentHistoryEventType` `AnnulmentStarted`, `AnnulmentDeclined`, `Annulled`; `NotificationKind` `DocumentAnnulled`.

## Migration (organizations' databases only)

Table `documents`:

| Column | Definition |
| --- | --- |
| `annulment_act_id` | `uuid`, null, foreign key to `documents`, `ON DELETE SET NULL`, unique index `ix_documents_annulment_act_id` |
| `annulled_at` | `timestamptz`, null |
| `annuls_document_id` | `uuid`, null, foreign key to `documents`, `ON DELETE SET NULL`, index `ix_documents_annuls_document_id` |
| `annulment_grounds` | `varchar(2000)`, null |

Checks: `ck_documents_annulled` (the status, or the one before the archive, is `Annulled` exactly when `annulled_at` is set) and
`ck_documents_annulment_act` (a pointer to the original needs the grounds; an act is itself neither annulled nor a package).
The generated checks of these enums change everywhere they are stored: `documents.status` and `archived_from`, the kinds of
links (living and destroyed) and of notifications. No data is rewritten. The way back must refuse while an annulled document exists.

The new values have fixed numbers so that packages do not collide: 60–62 for history events, 60 for the notification, 10 for the
link. The database stores the names.

## How the rest behaves

| Area | An annulled document and its act |
| --- | --- |
| Archive | an archived document is restored first; it is not archived while the parties decide. Its acts go to the archive and back with it |
| Cases | an annulled document may be filed; a pending annulment counts as unfinished; none begins once the case is in a destruction act; a legal hold does not prevent it |
| Destruction of the act | the document stays annulled; the act's number is no longer shown |
| Destruction of the document | the act stays, without a pointer, and can be archived by itself |
| Registration | an unnumbered document may be annulled and is not registered afterwards |
| Imported documents | refused: their parties are unknown to the cabinet |
| Invited signers | get the act by e-mail with a new code; annulment is refused while the feature is off |
| Acquaintance | no new round; an open one asks nobody any more; people keep seeing the document |
| Resolutions | open ones stay, no new ones |
| Links | `Annuls` is made only by the cabinet, once everybody agreed; an annulled document cannot be replaced |
| Substitutes | may sign the act for a party; a party of an act is not reassigned |
| The act itself | cannot be edited, sent again, deleted or annulled |

**What the destruction of cases on the main branch must do**: nothing new, as long as it deletes the rows of `documents` through
the database (`ExecuteDelete`), so that the foreign key empties `annuls_document_id` and `annulment_act_id`. Code that deletes
tracked entities, or adds a foreign key without `SET NULL`, would break it. The act is not a part of the package and is not
destroyed with it. `DestructionTests` holds this.

## Threat model

- One party cannot end a document alone: the act needs the signature of each, verified like any other.
- The race of two beginnings, or of the last signature and a withdrawal, is decided by the row version of the original.
- The public page tells anybody with the code that the document was annulled and since when (`annulledAt`), never the reason, the
  act or its number. A paper copy otherwise passes for one in force.
- The reason is shown to everybody who sees the document. It is masked in the audit trail.

Residual risks: a paper printed before the annulment looks valid until its code is opened; a copy of the signed file given
to somebody says nothing of the annulment; a party that is unreachable keeps the document in force.

## For the owner to decide

1. The act is a text file. A PDF would read better on paper, but the server makes no PDF today.
2. A document whose party has left cannot be annulled here. Should the head of the organization agree in their place?
3. The parties of an approved document approve the act without a signature. Is that enough?
4. The wording of the act, and whether annulment by agreement suits every type (an order is usually revoked by another order),
   should be read by a lawyer. The cabinet offers it for every type.
5. The reason is signed evidence, so erasing a person does not touch it: names typed there stay.

## Left out

- Annulment by one side, partial annulment, annulment of an annex alone.
- An English version of the act.
- The administrator cannot undo an annulment.

## After merging

- Generate the migration, `schema.d.ts` and `docs/API.md`; merge `locales/pending/annulment.json` into the catalogs.
- Try with a real key: two signers of the act, a refusal, an invited signer, a document with annexes, a PDF original (PAdES: the act
  gets the default cumulative format of a text file).
- The numbers of the enum values against those of the packages merged beside this one.
