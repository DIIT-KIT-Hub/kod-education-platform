# Registration journals and numbers fixed at registration

Notes for merging into `CLAUDE.md`, `docs/API.md` (generated), `docs/INTEGRATIONS.md`, `docs/CONFIGURATION.md` and
`docs/DEPLOYMENT.md`. Nothing here was built, run or tried yet.

## What was added

Module Documents, feature `Registration`. A document has a flow (`Internal`, `Incoming`, `Outgoing`); a journal registers
documents of one flow and gives each an index and a day. Built in: `IN`, `OUT`, `INT` (never deleted, code, name and flow
fixed; the template, order, units and activity are the organization's).

- **Index**: a template with `{n}` once and a year, and `{yy}`, `{mm}`, `{code}`, `{unit}`, `{j}` (the journal's code). The
  counter is a row per journal and Kyiv year, moved in the transaction that registers the document: no gaps, one after
  another. An index another document has is passed over. No template equals another journal's or type's.
- **Registering by hand**: `documents.register`, where a position grants it, a document the registrar sees, any status but
  archived. A number given at the creation is replaced by the index; the former one stays in the audit entry. A document
  composed in the cabinet with its number printed refuses a different one.
- **Annexes** are registered with their main document: `<index>/<k>`, no line of their own.
- **Received documents** (`POST /api/v1/incoming-documents`): the file passes the type and content checks, the quota and the
  malware scan like every document; a draft with a number is created.
- **Duplicates**: the same correspondent, number and date (in the organization's database, whatever the journal) are refused
  with 409 `registration_duplicate`; two partial unique indexes decide a race. The answer names the index and the day; the
  document only to whoever sees it.
- **Types numbered at registration** (`numberedAt: OnRegistration`, `journalId`): the number is null until then («Проєкт»). When
  the route ends the type's journal registers the document; one that cannot take it never blocks the signature: the document
  waits in `GET /registration-journals/awaiting` and a warning is logged.
- **The book** shows every index and day; whatever the reader does not see is withheld, from the filters and the export too.
  Read by `documents.register` and `documents.manage`, never by a guest.
- A registered document is never deleted. Audit: `documents.registered`, `documents.registration-changed`,
  `registration.journal-created|updated|deleted`, `registration.book-exported`. Webhook event `document.registered`.

## Endpoints

| Address | Permission |
| --- | --- |
| `GET /api/v1/registration-journals` | `documents.register`, `documents.manage`, `documents.journals`, `documents.types` |
| `GET /api/v1/registration-journals/units`, `POST`, `PUT`/`DELETE …/{id}` | `documents.journals` |
| `GET /api/v1/registration-journals/awaiting` | `documents.register` |
| `GET …/{id}/entries`, `POST …/{id}/exports` | `documents.register` or `documents.manage` |
| `GET /api/v1/documents/{id}/registration` | whoever sees the document |
| `POST`, `PUT /api/v1/documents/{id}/registration` | `documents.register` |
| `GET /api/v1/incoming-documents/options`, `POST /api/v1/incoming-documents`, `POST …/duplicate-checks` | `documents.register` |

API keys reach none of them. `registrationNumber` is nullable in every answer now, in the API of the keys and the webhooks too:
an integration has to bear a document without a number.

Error codes: `registration_duplicate`, `registration_journal_taken`, `registration_journal_template_taken`,
`registration_journal_in_use`, `registration_journal_limit`.

Settings: `RateLimits:Registrations` (600 an hour per person), `RateLimits:RegistrationJournals` (60).

## The migration (the organizations' database; nothing in the master)

- New tables `registration_journals` (with its three rows, `HasData`), `registration_journal_units`,
  `registration_journal_counters`, `document_registrations`.
- `documents`: `flow` (existing rows `Internal`), `registered_on`; `registration_number` becomes nullable.
- `document_types`: `numbered_at` (existing rows `OnCreation`), `journal_id`.
- Like the document types, the built-in journals are written once: no later migration may write them again.

## Existing installations

The seeding adds nothing to the roles that exist. Grant `documents.register` to the clerks and `documents.journals` to whoever
sets the journals up (in a new cabinet the predefined roles "head of the organization" and "records clerk" have both).

## Worth telling the users

A file made from a template is signed before the registration, so of a type numbered at registration the places of the number and
the date stay empty in it.

## Registering something else (the package `appeals`)

Inside the module: `JournalRegistrar.TakeAsync(journal, typeCode, unitCode, ct)` within the caller's transaction gives the next
index of a journal without gaps; the caller keeps the stamp with its item. From another module this needs a service in
`ODC.Modules.Documents.Contracts` that does the same. The book lists `document_registrations` only, whose key is a document: an
item that is no document needs lines of its own there, and its index is checked against the documents' numbers alone.
