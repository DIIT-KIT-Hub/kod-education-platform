# Citizens' appeals and requests for public information

Notes for merging into `CLAUDE.md`, `docs/ARCHITECTURE.md`, `docs/CONFIGURATION.md` and `docs/API.md` (generated). Nothing here
was built, run or tested when it was written; the migration of the organizations' database is still to be generated.

## What was added

`src/Modules/ODC.Modules.Documents/Appeals`: a register of citizens' appeals (proposals, statements, complaints) and requests for
public information with their legal deadlines. The client: `features/appeals` (`/appeals`, `/appeals/new`, `/appeals/report`,
`/appeals/:id`, `/admin/appeal-topics`, `/admin/non-working-days`). It has nothing to do with the requests to the platform's
support (`Tickets`). The menu says «Звернення громадян» here and «Підтримка» there; the administration says «Тематики звернень»
and «Неробочі дні» here and «Звернення до підтримки» there.

## Deadlines and their basis

The rules follow the laws of Ukraine on citizens' appeals and on access to public information. **The organization must check them
against the law in force**; the cabinet only counts days (`AppealDeadlines`).

| What | Counted from | Deadline | Longest, extended |
| --- | --- | --- | --- |
| Proposal, statement, complaint | the day of registration | one calendar month | 45 days |
| The same, no additional study | the day of registration | 15 days | 45 days |
| Request for information | the day after its receipt | 5 working days | 20 working days |
| Urgent request | the moment of receipt | 48 hours | 20 working days |

- Another body: an appeal is sent on within 5 days of its receipt, a request within 5 working days. Later the cabinet refuses
  it: answer the applicant and close the appeal with the outcome «Переслано за належністю».
- An extension needs a reason and the day the applicant was told, and is refused once the deadline has passed.
- An unsigned appeal is registered and becomes `NotConsidered` at once.
- Working days leave out Saturdays, Sundays and the organization's `non_working_days`. A change of the calendar moves only the
  deadlines counted after it. A deadline in calendar days is never moved off a day off.
- Reopening keeps the deadline. A deadline decides nothing else: it reminds and is counted.

## Rules

- **States**: `Registered`, `InWork`, `Extended`, then `Redirected`, `Answered`, `NotConsidered`, `Closed`. `AppealActionKind` is the
  appeal's own history, stored by name. No value of `DocumentHistoryEventType` was added, so nothing there needed the numbers
  from 50.
- **Answer**: a document of the organization (never an incoming one), signed the usual way. `AnswersOfAppeals` (a reaction to
  `DocumentSigningProgressed`) settles the appeal, and every round of the reminders does it again. Without a document, closing
  needs the day of the answer and how it was given. While a chosen answer is unsigned the appeal is neither closed nor sent on.
- **Documents of an appeal**: at most 20 registered incoming documents. The package stores no upload of its own: a scan enters
  as an incoming document, through its malware scan, quota and signature checks.
- **Index**: `JournalRegistrar` with a journal per kind. **Revision**: every change carries the `revision` shown; another one
  answers 409 `concurrency`.

## Who sees what (`AppealReader`)

- `appeals.manage`, where a position grants it (the unit and those under it): reads and changes the appeals the unit registers
  or answers.
- `appeals.view`: reads them; the applicant, the content and the notes only of the appeals its unit answers.
- The executor, and a substitute of an absent one while the appeal is open, reads their own whole without either permission.
  Its documents open to them (`DocumentVisibility.AppealFilesOf`) until the data is erased.
- A search by the applicant's name finds only the appeals the person manages. A guest gets nothing; an appeal that is not theirs
  is 404. No API key reaches these addresses, and there are no webhook events.
- Notifications name the index and the subject, never the applicant.

## Personal data

Erased by hand after closing (step-up) or by `AppealRetentionService` `RetentionYears` after closing: name, contacts, social
category, content and notes. **The subject stays** (the form asks to keep personal data out of it), and so do the linked
documents. The audit trail masks these fields.

## API

`/api/v1/appeals`: `POST` (201 `CreatedIdDto`), `GET {id}`, `PUT {id}/assignment`, `POST {id}/extension`, `POST {id}/redirection`,
`PUT` / `DELETE {id}/answer`, `POST {id}/closing`, `POST {id}/reopening`, `POST {id}/erasure` (step-up), `POST {id}/files`,
`DELETE {id}/files/{documentId}`, `POST searches`, `POST duplicate-searches`, `GET deadline`, `GET options`, `GET people`, `GET report`,
`POST report-exports`. The two `DELETE`s take `?revision=`. Names travel only in bodies, never in an address, but for
`GET people?term=` (a colleague's name).

`/api/v1/appeal-topics` and `/api/v1/non-working-days`: `GET`, `POST`, `PUT {id}`, `DELETE {id}`.

The client expects in `schema.d.ts` the DTOs of `Appeals/**/*Dto.cs` and the enums `AppealKind`, `AppealWay`, `AppealState`,
`AppealOutcome`, `AppealActionKind`, `AppealListView`, `AppealReportDimension`; `NotificationKind` with the three kinds below;
`RegisterFormat`, `UnitOptionDto`, `UserLookupItemDto`, `CreatedIdDto` as they are.

Error codes: `appeal_executor`, `appeal_topic_taken`, `appeal_topic_in_use`, `appeal_topic_limit`, `non_working_day_taken`,
`concurrency`, `step_up_required`.

## Permissions and settings

`appeals.manage` and `appeals.view` (module Documents). The predefined roles get them only in a new cabinet; in an existing one an
administrator adds them.

| Setting | Default | Meaning |
| --- | --- | --- |
| `Documents:Appeals:RetentionYears` | 5 | years after closing when the personal data is erased (1–75) |
| `Documents:Appeals:RemindBeforeDays` | 3 | how early the deadline is reminded of (1–30) |
| `RateLimits:Appeals` | 240 | changes and exports of one person in an hour |
| `RateLimits:AppealSearches` | 120 | searches of one person in a minute |

## Audit and notifications

`appeals.registered`, `.assigned`, `.extended`, `.redirected`, `.answer-linked`, `.answer-unlinked`, `.answered`, `.closed`, `.reopened`,
`.file-linked`, `.file-unlinked`, `.applicant-erased`, `.report-exported`, `.topic-created`, `.topic-updated`, `.topic-deleted`,
`.non-working-day-created`, `.non-working-day-updated`, `.non-working-day-deleted`.

`NotificationKind`: `AppealAssigned = 50`, `AppealDueSoon = 51`, `AppealOverdue = 52`. `DeadlineReminderService` also runs
`AppealReminders`; a mark per appeal, deadline and day (`appeal_notices`, unique) keeps several servers from reminding twice.

## The migration (the organizations' database)

New tables `appeals`, `appeal_actions`, `appeal_files`, `appeal_notices`, `appeal_topics`, `non_working_days`;
`ck_notifications_kind` gets the three kinds.

The journals of the appeals must not collide with a journal an organization already has under the same code or name. The
migration writes them **in this order**; check the generated one, since EF may order it otherwise:

1. drop the unique indexes `ix_registration_journals_code` and `ix_registration_journals_name`;
2. add `registration_journals.is_for_appeals boolean NOT NULL DEFAULT false`;
3. create both unique indexes again, under the same names, on `(code, is_for_appeals)` and `(name, is_for_appeals)`;
4. insert the four rows with `is_for_appeals = true`: `d0c70001-0000-7000-8000-000000000004` `AP-PRO`, `…0005` `AP-STM`, `…0006`
   `AP-CMP`, `…0007` `AP-INF` (templates `ПР-`, `ЗА-`, `СК-`, `ЗІ-{yyyy}/{n}`, order 110–140).

Steps 3 and 4 may change places; what matters is that the old indexes are gone and the column is there before the rows. No
`ON CONFLICT`: a conflict would mean a wrong order and must fail. The way back deletes the four rows before it restores the
old indexes; it loses the appeals.

An own journal with the same **template** as one of these goes on working: appeals and documents are separate registers, so
both may hold an equal index. That journal cannot be saved again until its template changes.

## After merging

Generate the migration and append it to the pinned lists; `pnpm api:types`; `pnpm i18n:extract` with
`locales/pending/appeals.json`; `ODC_UPDATE_DOCS=1` for `docs/API.md`; then the tests of the changed parts.

## Decisions for the owner

- The month of an appeal is counted from its **registration**. If the organization's lawyers count from the receipt, change
  `AppealDeadlines.Of` before the first use.
- A calendar deadline on a day off is not moved to the next working day.
- The indexes of the four journals cannot be changed in the interface.
- Whether five years is the right time to keep applicants' data.
- Whether erasing an applicant should also reach the linked incoming documents.

## Left out

- The state statistical form: the report gives counts by kind, topic, way, outcome and unit, and does not reproduce the form.
- Correcting the facts of a registered appeal (a wrong name or day); a public form for citizens; a filter by executor in the
  register (the server takes `executorId`).
- A menu entry for an executor without `appeals.view`: they come by the notification, and `/appeals` opens to them by address.

## Residual risks

- Linked incoming documents keep the applicant's data after an erasure, and so do the subject if somebody wrote a name there and
  every backup made earlier.
- An answer linked to an appeal opens to nobody by that: the executor sees it only by the usual rules of documents.
- Without the holidays entered, the deadlines of requests come too early, never too late. A moved working Saturday is not known
  to the calendar either.
