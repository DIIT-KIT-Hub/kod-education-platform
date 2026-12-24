# Deadlines of the stages, reminders and the documents overview

Notes for merging into `CLAUDE.md`, `src/Modules/CLAUDE.md`, `src/ODC.Client/CLAUDE.md`, `docs/CONFIGURATION.md` and
`docs/threat-model.md`. Nothing here was built or run yet.

## What was added

All of it lives in the module Documents, under `Documents/Deadlines`; the notifications are in the module Notifications
(`DocumentDeadlineNotifications`).

| Address | What it does | Who |
| --- | --- | --- |
| `PUT /api/v1/documents/{id}/deadline` | gives the current stage another deadline, with a reason | the author (`documents.create`), whoever manages the document (`documents.manage` where a position grants it) |
| `GET /api/v1/documents/overview?days=30\|90\|365` | the documents one manages: in work, overdue, finished, times, the longest waiting, the people most behind | `documents.manage`, narrowed to the units where a position grants it |
| `GET /api/v1/documents` | new filter `Overdue`, new order `SortBy=due` (no deadline last) | as before |

No new permission. Both addresses are closed to API keys (`ApiKeySurface` lists what is open).

## Rules

- **A deadline decides nothing.** It blocks no signature, approval or refusal, and nothing is signed or refused by itself.
- A stage may have 1 to 365 **calendar** days, counted from the moment it opens. The deadline is 23:59:59 of the last Kyiv
  day (`DeadlineRules`). The days are kept with the route, a saved route and the sent version; the moment (`DueAt`) and the
  beginning (`WaitingSince`) with each participant of the open stage. A document sent again begins anew.
- **Moving** names the sending and the stage the person was shown; a document that went on meanwhile answers 409
  `document_changed`. The change is kept (`document_deadline_changes`), audited and shown in the history with its reason, to
  participants too. A stage without a deadline can be given one.
- **Reminders** (`DeadlineReminderService` → `DeadlineReminders` in every ready organization): ahead, on the last day, then
  daily. A mark per participant, deadline and day (`document_deadline_notices`, unique) is written in the save that writes
  the event `DocumentDeadlineDue` to the outbox, so several servers and a crash neither repeat nor lose a reminder. Nobody is
  reminded on the day the document reached them or its deadline was moved.
- The author hears only of overdue participants. A guest hears only of their own task, in the organization of the document.
  A notification is settled once the person acted, or the deadline moved.
- Documents sent before the migration have neither moment: they are never overdue, and the overview counts their waiting from
  the sending.

## Settings (`Documents:Deadlines`, checked at the start)

| Setting | Default | Allowed | What it does |
| --- | --- | --- | --- |
| `RemindBeforeDays` | 1 | 0–30 | days before the deadline of the first reminder (0: none ahead) |
| `MaxOverdueNotices` | 5 | 0–30 | the most daily notices once it has passed |
| `NotBeforeHour` | 8 | 0–23 | the hour in Kyiv before which nobody is reminded |
| `Period` | 00:15:00 | 1 min – 6 h | how often the server looks |

`RateLimits:DocumentDeadlines` (30): deadlines one person moves in an hour.

## The limits of sending (review asked by the brief)

All five were configurable already (`RateLimits`, `DocumentRateLimitOptions`), so the code did not change. An organization that
sends in large batches raises them there:

| Setting | Default | What it limits |
| --- | --- | --- |
| `DocumentSubmissions` | 5 | sendings of one document in an hour |
| `Submissions` | 60 | documents one person sends in an hour |
| `SubmissionsPerDay` | 300 | the same in a day |
| `SignatureRequests` | 30 | requests from one author to one participant in an hour |
| `SignatureRequestsPerDay` | 150 | the same in a day |

## Audit, events, notifications

- `documents.deadline-moved`. The marks of the reminders are not audited (`[AuditIgnore]`).
- Integration events: `documents.deadline-moved`, `documents.deadline-due` (identifiers only).
- Notification kinds: `DocumentDeadlineSoon`, `DocumentOverdue`, `DocumentOverdueForAuthor`, `DocumentDeadlineMoved`; `Code` is the
  Kyiv day of the deadline (`yyyy-MM-dd`).

## Database (a migration is needed; the organizations' only)

- `document_signers`: `days_limit`, `waiting_since`, `due_at`; check `ck_document_signers_days_limit`; partial index
  `ix_document_signers_due_at_pending`.
- `document_sent_version_signers`, `saved_route_signers`: `days_limit` with a check each.
- `document_deadline_changes`: index (`document_id`, `changed_at`), check `ck_document_deadline_changes_stage`.
- `document_deadline_notices`: unique (`signer_id`, `due_at`, `day`), goes with the participant.
- `documents`: an index on `completed_at`.
- `ck_notifications_kind` gets the four kinds.

## Client

- The route editor has a field per stage (`StageLimitField`); every member of a stage carries its days
  (`RouteMember.daysLimit`, changed only through `limitStage`).
- `shared/lib/deadlines.ts` counts Kyiv days; `shared/ui/DeadlineBadge` shows them in the register, the card, the home page and
  the overview.
- The menu marks `/documents/overview` alone, not the register above it (`NavLinks`).
- Client texts wait in `src/ODC.Client/src/locales/pending/deadlines.json`.
