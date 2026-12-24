# Register filters, export, history, views and comments of documents

Notes for merging into `CLAUDE.md`, `src/Modules/CLAUDE.md`, `src/ODC.Client/CLAUDE.md`, `docs/CONFIGURATION.md`,
`docs/OBSERVABILITY.md` and `docs/threat-model.md`. Nothing here was built or run yet.

## What was added

All of it lives in the module Documents, under `Documents/` (`Register`, `History`, `Views`, `Comments`, and the shared
`Services/DocumentAccess`, `DocumentReading`, `DocumentCard`).

| Address | What it does | Permission |
| --- | --- | --- |
| `GET /api/v1/documents` | new filters `CreatedFrom`, `CreatedTo`, `AuthorId`, `UnitId`, `ParticipantId` | as before |
| `GET /api/v1/documents/filter-people?term=&personId=` | people of the documents the user sees, at most 10 | as the register |
| `GET /api/v1/documents/filter-units` | units of those documents with the units above them | as the register |
| `POST /api/v1/document-exports` | the register with its filters as XLSX or CSV | as the register, never a guest |
| `GET /api/v1/documents/{id}/history` | the history of a document | whoever sees the document |
| `POST /api/v1/documents/{id}/views` | the card was opened | whoever sees the document |
| `GET /api/v1/documents/{id}/views` | who opened it and who has not | its author and whoever manages it |
| `GET`, `POST /api/v1/documents/{id}/comments` | the comments, 20 a page; a new one | whoever sees the document |
| `PUT`, `DELETE /api/v1/documents/{id}/comments/{commentId}` | change one's own; delete one's own or, for a manager, any | as said |

No new permission.

## Rules

- **A filter only narrows.** `DocumentRegister` is the one place that filters and sorts, for the list and the export
  alike, on top of `DocumentVisibility.FilterVisibleAsync`. A document being corrected is filtered for its signers by
  what they were sent (`SentVersion`), never by the author's draft. A new filter goes there.
- The days are Kyiv days, both ends included. The unit takes the units under it, nested organizations too.
- **A guest** filters by the days alone (403 otherwise), is offered no people and no units, and exports nothing.
- **The export** holds at most 10 000 rows (400 `export_too_large`), is written by `RegisterSheet` as text cells with
  formulas neutralized in both formats, is limited by `ExpensiveReads`, and is audited with its filters. The details say that
  there was a search, never what was searched.
- **How much one reads** is `DocumentAccess.FindAsync`: the author and whoever sees the documents of the unit read
  everything; whoever sees a document only as its participant, and every guest, reads only what happened since their
  `AdmittedAt`. Anything new around a document asks it.
- **History** is worked out, not stored: the document (creation, last sending, signatures, annulments, refusals,
  completion) and the audit entries about it (`HistoryTimeline.Actions`). Only the kind, the moment and the actor of an
  event leave the server, never the details or the values changed. A participant is told of the sendings, signatures,
  refusals and the completion alone. The newest 200 entries of the trail are read; entries the operator archived are gone from it.
- **Views**: a row per person and document. The author's own are not counted. The audit trail names a download of the same
  kind of file by the same person once an hour; two at the same moment may both write one. The PDF viewer and
  the signing window read the same address as a download, so the label says "opened or downloaded". A record that fails
  is logged and never spoils the download.
- **Comments** are flat plain text of at most 2000 characters, written while the document is in signing, signed or
  refused; a draft and an archived document take none (409 `comments_closed`), and the archive keeps them readable. A
  deleted comment loses its text and keeps its place.
- **Notifications**: `DocumentCommentPosted` (`documents.comment-posted`) carries identifiers only.
  `DocumentCommentNotifications` tells the author and the participants, never the writer, without the text; unread ones
  of one document are gathered. Opening the card marks them read (`ItemSeen`).

## Settings (`RateLimits`, `DocumentCardRateLimitOptions`)

| Setting | Default | What it limits |
| --- | --- | --- |
| `DocumentComments` | 10 | new and changed comments per person and minute |
| `DocumentCommentsPerHour` | 100 | the same per hour |
| `DocumentViews` | 60 | recorded openings per person and minute |

## Audit actions

`documents.exported`, `documents.downloaded`, `documents.comment-added`, `documents.comment-edited`,
`documents.comment-deleted`. The text of a comment is masked in the record of changes; views are not audited.

## Database (a migration is needed)

Organization:

- `document_views`: key (`document_id`, `member_id`), first and last opening, their number, last download, their number;
  check `ck_document_views_counts`; goes with the document.
- `document_comments`: document (cascade), author (restrict), `body` (2000), `edited_at`, `deleted_at`, `xmin`; check
  `ck_document_comments_body`; index (`document_id`, `created_at`).
- `documents`: the indexes on `author_id` and on `organization_unit_id` become (`author_id`, `created_at`) and
  (`organization_unit_id`, `created_at`); a new one on `created_at`.
- `ck_notifications_kind` gets `DocumentComment`.

Both databases: the partial index `ix_audit_entries_document` on (`entity_id`, `occurred_at`) where
`entity_type = 'Document'`.

No background service.

## Pitfalls

- Erasing a person (`ErasedAccounts`): views and comments hold only the member's identifier, so the name goes with the member's
  copy; the texts of the comments stay, like those of the chats.
- A first request for a list of people or units reads every document the person sees; the client keeps it for minutes.
- Test contexts have no `AuditableEntityInterceptor`: tests that depend on the moment of creation use
  `DocumentCardTestBase`.
- The client sends the opening once per visit of the card (`useRecordedView`), never on a refetch, and not for the author.
- Client texts wait in `src/ODC.Client/src/locales/pending/document-card.json`.
