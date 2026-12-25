# Resolutions on documents and the control of their execution

Notes for merging into `CLAUDE.md`, `docs/ARCHITECTURE.md`, `docs/CONFIGURATION.md` and `docs/API.md` (generated). Nothing here
was built, run or tested when it was written; the migration of the organizations' database is still to be generated.

## What was added

`src/Modules/ODC.Modules.Documents/Resolutions`: a resolution (in the interface «доручення») says what is to be done about a
document, by whom and until when. Its people report, its author accepts or returns the reports, the responsible person hands
parts of it on. The client: the card «Резолюції» of a document (`DocumentResolutions`), the lists `/documents/resolutions`, the
control board `/documents/control`, a figure on the home page, a filter of the register, nine events of the history.

## Rules

- **Where**: on a main document (never an annex: `resolution_on_main`) that is in signing, signed or approved
  (409 `resolutions_closed` otherwise). At most 100 per document, 5 levels, 20 people each.
- **People** (`ResolutionPart`): exactly one `Responsible`, any `CoExecutor` and `ForInformation`; nobody twice, never the
  author; only people who work in the organization and may view documents. A guest neither gives nor gets one.
- **Who gives one**: `documents.resolve` where a position grants it over the document's unit. The responsible person hands a
  part on (`delegations`) without that permission.
- **Days**: from today up to 365 days ahead; a part handed on ends no later than the resolution above it, and takes its day
  when none is given. A deadline decides nothing: it reminds and is counted. Overdue means: open, not reported by the
  responsible person, the last Kyiv day passed. Late is judged by the day of the accepted report, not of its acceptance.
- **Reports**: a text (4 000) and up to 10 documents the person reporting sees; the reader is shown only those they see
  themselves. A returned report (the reason is required) is corrected and sent again.
- **Decisions** are the author's alone. Accepting the responsible person's report completes the resolution, and is refused while
  a part handed on is open (409 `resolution_children_open`), like a cancellation.
- **Changes** (day, people, control, cancellation): the author, the author of a resolution above it, or whoever manages the
  document (`documents.manage` where a position grants it). Whoever has reported is neither removed nor given another part.
- **Revision**: every change of an existing resolution carries the `revision` the person was shown; another one, or a lost race
  on `xmin`, answers 409 `concurrency`.
- **Absence**: a substitute sees the resolution and its document, is notified, and may report in the absent person's place; the
  report names them (`ReportedBy`). Accepting, returning and handing on are never a substitute's.

## Who sees what

- `DocumentVisibility`: whoever a resolution names sees its sent document with the sent annexes, until it is called off or they
  are taken off it; a completed one keeps the access. They see the document as a participant does (the version sent, the
  history since then). A guest gets nothing by a resolution.
- `ResolutionReader`: the author of the document and whoever sees it by a unit or an organization read the whole tree; anybody
  else the resolutions that concern them, with those handed on from these.
- A list, the board and the export go through `ResolutionRegister`, which asks `DocumentVisibility` for the documents. A new
  read of resolutions uses one of these two.

## Permissions

| Permission | Gives | In a new cabinet |
| --- | --- | --- |
| `documents.resolve` | giving resolutions on the documents of the units of the position | head and deputy head of the organization, heads and deputies of units |
| `documents.control` | the list «На контролі», the board and their export | head and deputy head of the organization, records clerk |

`documents.manage` opens the board too. The seeding adds nothing to the roles of an existing cabinet: an administrator does.

## Settings

| Setting | Default | Meaning |
| --- | --- | --- |
| `RateLimits:Resolutions` | 120 | changes of resolutions of one person in an hour |

The reminders follow `Documents:Deadlines:*` (`RemindBeforeDays`, `NotBeforeHour`, `MaxOverdueNotices`).

## Error codes

`resolution_person`, `resolution_limit` (400), `resolutions_closed`, `resolution_on_main`, `resolution_children_open`,
`concurrency` (409), `export_too_large` (400).

## Audit

`resolutions.created`, `.delegated`, `.reported`, `.accepted`, `.returned`, `.cancelled`, `.due-moved`, `.control-changed`,
`.assignees-changed`, `.exported`. The entity is the document, so its history finds them. Texts, reports and reasons are masked;
an export is audited with its filters, of a search only that there was one.

## Tables (the organization's database)

`resolutions`, `resolution_assignees`, `resolution_answers`, `resolution_due_changes`, `resolution_notices`; the check of
`notifications.kind` gets eight values. A deleted document takes its resolutions with it.

## Background work and notifications

`DeadlineReminderService` also runs `ResolutionReminders`: once ahead, on the last day, then daily up to the limit, never on the
day the resolution was given or its day moved. A mark per person, day of the deadline and day (`resolution_notices`, unique) is
written in the save that raises `ResolutionDue`, so several servers remind once. The author is told of an overdue resolution
only while it is under control.

`ResolutionProgressed` and `ResolutionDue` carry identifiers; `ResolutionNotifications` reads the facts as they are at the
delivery (`IResolutionFacts`) and settles what is no longer asked. A notification never quotes the text or a report, only the
reason of a moved day.

## Pitfalls

- The board counts a resolution for its responsible person and their primary position **now**, not that of the time.
- When the author leaves the organization nobody can accept the reports: whoever manages the document can only cancel it.
- An API key reaches no address of the resolutions, and there are no webhook events of them yet.
- The keys of the client's queries begin with `"documents"`, so `refreshDocuments` and the notifications read them again.
