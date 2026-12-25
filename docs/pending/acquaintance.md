# Acquaintance of employees with completed documents

Notes for merging into `CLAUDE.md`, `src/Modules/CLAUDE.md`, `src/ODC.Client/CLAUDE.md`, `docs/API.md`,
`docs/CONFIGURATION.md`, `docs/INTEGRATIONS.md` and `docs/threat-model.md`. Nothing here was built, run or tested yet.

## What was added

A completed (signed or approved) main document may be sent to up to 2,000 employees of the organization to be read: a **round**.
It has recipients (units with or without those under them, positions, groups, people), a last day, a note and, if wanted, a
signed form. A document may have several rounds. The feature folder is `Acquaintance` of the module Documents.

| Address (under `/api/v1/documents/{id}/acquaintance`) | What it does |
| --- | --- |
| `GET` | what is asked of the person, and the rounds for whoever keeps them |
| `POST` | confirms the acquaintance: the round and the SHA-256 of the file shown |
| `POST /statement`, `POST /signature` | issues the statement of a signed round, takes its signature |
| `POST /recipient-counts` | how many people a choice comes to |
| `POST /rounds` | starts a round |
| `GET /rounds/{roundId}`, `/entries`, `/entries/{entryId}/signature` | the sheet, its people by 100, a signed statement |
| `POST /rounds/{roundId}/recipients`, `/reminders`, `/closure`, `/exports` | new employees, reminder, closing, XLSX or CSV |

`GET /api/v1/acquaintance-recipients?term=` searches the recipients. `DocumentListItemDto` has a new `acquaintance`.

- Permission `documents.acquaint`: starts and keeps rounds of the documents of the units where a position grants it. The author
  and `documents.manage` need no other. New cabinets give it to the head of the organization and the records clerk; the roles
  of an existing cabinet are not changed.
- Setting `RateLimits:DocumentAcquaintance` (30 an hour per person).
- Error codes: `acquaintance_not_completed`, `acquaintance_too_many`, `acquaintance_closed`, `acquaintance_reminded`,
  `acquaintance_signature_required`, `acquaintance_statement_invalid`; another file is `document_changed`.
- Audit: `acquaintance.started`, `.recipients-added`, `.reminded`, `.closed`, `.exported` and `documents.acquainted`.
- Webhook event `document.acquaintance-completed`. Notification kinds `DocumentToAcquaint` and `AcquaintanceOverdue`.

## Migration (organizations' databases only)

The tables `acquaintance_rounds`, `acquaintance_sources`, `acquaintance_entries`, `acquaintance_signatures` and
`acquaintance_notices`; the check `ck_notifications_kind` takes the two new kinds. The master does not change.

## Rules

- **Visibility stays in `DocumentVisibility` and `DocumentAccess`.** A round opens that document with its annexes and nothing
  else, while the person is pending in an open round or has acknowledged it. Closing takes the access from whoever did not.
- A guest of another organization is never put into a round, nor found by the search of recipients.
- An acknowledgement names the file. Repeating it changes nothing. An absent person's substitute does not acknowledge for them.
- **The signed form signs a statement, not the document**: UTF-8 text from the server, shown whole, signed as an enveloped CAdES
  and verified like the taxpayer-number statement. It never joins the signatures of the document.
- One integration event per round; notifications and their e-mails go out in batches of 200, a minute apart, and through the
  usual limits and digests. A round is reminded of at most once a day, by hand or by itself.
- API keys do not reach these addresses.

## Client

- `DocumentAcquaintance` is the one section on the card. The button is active once the file was opened or downloaded in this
  tab (`lib/openedFiles.ts`): a guide for the person, not evidence, and the server does not rely on it.
- A round without a signature can be confirmed from the window of several decisions; a signed one only on the card.
- The sheet prints the page on the screen; the export holds everybody.
