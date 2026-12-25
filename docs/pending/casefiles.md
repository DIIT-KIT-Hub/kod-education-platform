# The nomenclature of cases, retention, destruction and long-term keeping

Notes for merging into `CLAUDE.md`, `src/Modules/CLAUDE.md`, `src/ODC.Client/CLAUDE.md`, `docs/API.md`,
`docs/CONFIGURATION.md`, `docs/ORGANIZATION-DATABASES.md`, `docs/INCIDENT-RESPONSE.md` and `docs/threat-model.md`. Nothing
here was built, run or tested yet; the migration is not generated.

## What was added

`ODC.Modules.Documents/CaseFiles` (client: `features/casefiles`, and the filing in `features/documents`). A **case**
(`case_files`) belongs to a unit and a year, has an index unique in the year, a title and a retention period (years,
permanent, until no longer needed). Completed documents are filed into it, a package as a whole. The period runs from
1 January of the year after the case is closed. A case whose period is over is destroyed only by an **act**.

| Address (`/api/v1`) | What it does |
| --- | --- |
| `GET case-files`, `/years`, `/units`, `/{id}`, `/{id}/inventory` | the nomenclature, its years, the units one may give a case to, a case, its inventory |
| `POST case-files`, `PUT /{id}`, `POST /roll-over`, `/{id}/closure`, `/{id}/transfer` | adds, changes, copies to the next year, closes, marks as transferred |
| `GET case-files/{id}/archive` | the archive package (ZIP: files, signatures, inventory, checksums), streamed |
| `POST case-files/{id}/holds`, `POST documents/{id}/legal-holds`, `DELETE legal-holds/{id}` | legal holds (the lifting asks for the step-up) |
| `GET`, `PUT documents/{id}/case-file` | the case of a document; files or moves it |
| `GET`, `POST destruction-acts`, `GET /{id}` | the acts; draws one up |
| `POST destruction-acts/{id}/approvals`, `/refusal`, `/cancellation`, `/execution` | the decisions (approval and execution ask for the step-up) |
| `GET document-integrity`, `POST document-integrity/{id}/acknowledgement` | signatures that soon can no longer be verified, damaged files |

Changed: the register and its export filter by `caseFileId`; `GET documents/{id}/links` has `destroyed`. All new addresses
are closed to API keys.

Permissions: `documents.casefiles` (head of the organization, records clerk) and `documents.destroy` (head). A cabinet that
exists already gives them to nobody: an administrator adds them to the roles. Error codes: `casefile_index_taken`,
`casefile_limit`, `casefile_unfinished`, `casefile_documents_hidden`, `legal_hold`, `destruction_act_changed`.

| Setting | Default | |
| --- | --- | --- |
| `Documents:CaseFiles:ExecutionPeriod` | 5 min | how often an interrupted destruction is taken up again |
| `Documents:LongTerm:Enabled` | `false` | the periodic check of the kept files |
| `Documents:LongTerm:IntervalDays`, `Period`, `BatchSize` | 30, 10 min, 50 | how often each file is read, and how many at a time |
| `RateLimits:CaseFiles`, `DocumentFilings`, `DestructionActs` | 300, 1200, 60 | changes an hour per person |

Audit actions: `casefiles.*` (16) and `documents.integrity-failed`, `documents.integrity-acknowledged`.

## Migration (organizations' databases only)

New tables: `case_files`, `legal_holds`, `destruction_acts`, `destruction_act_cases`, `destroyed_documents`,
`destroyed_document_links`, `destroyed_files`, `document_integrity_checks`. `documents` gets `case_file_id`, `filed_at`,
`filed_by_id`. The master does not change.

## Destruction: the rules not to break

- **Three different people**: whoever draws the act up, the expert and the head. The aggregate, the handlers and the
  start of the execution each check it. Approvals and the execution ask for the second factor; the execution also asks
  for the number of the act to be typed, within 30 days of the second approval, by the preparer or the head.
- **A hold wins.** A hold on a case or on one document in it blocks the whole case: when the act is drawn up, approved
  and begun, and before every package is destroyed. A document of a held case cannot be moved out of it.
- Only a closed case whose period is over is destroyed; a permanent or transferred one never. A case that changed since
  the act was drawn up refuses the execution (409 `destruction_act_changed`).
- **It survives a crash.** `DocumentDestruction` works under an advisory lock of the organization's database. One
  transaction deletes a package, writes what remains of it (`destroyed_documents`, `destroyed_document_links`) and lists
  its files in `destroyed_files`; the files are deleted afterwards, and a row goes only when its file did. A file another
  document still names stays. `DestructionService` begins no act; it finishes those already begun.
- What cannot be decided stops the work with an error in the log, and the organization's other acts wait behind it until
  the cause is repaired.
- The act, the record of every document (number, title, dates, SHA-256) and the audit entries stay for ever.
- **New code**: a state that means unfinished work belongs into `Document.CanBeFiled` and `CaseFileDesk.FindUnfinishedAsync`;
  an entity that holds a file of a document into `DestroyedFiles.KeysOf` and `DocumentDestruction.FindUsedAsync`.
  `DestructionBoundaryTests` pins both lists.

## Backups and copies (for the operator)

A destroyed document **remains in every backup made before its destruction**, and in the noncurrent versions of an S3
bucket with versioning, until those are deleted. Restoring such a backup brings the documents back, and the act with the
state it had then: compare the acts of the archived trail and carry them out again. Set the retention of backups and of
the bucket's old versions accordingly. The audit entries keep numbers and titles.

## Long-term keeping

The check reads the files of the cases in turn and compares them with the registered SHA-256; a damaged one is audited,
shown on `/case-files/long-term` and degrades `/health/ready` until somebody notes it. The day until which a signature can
be verified is an **estimate** from the certificates and time-stamps kept in the evidence. An archive package with a
damaged file cannot be downloaded.

Not done, the next step: renewing time-stamps (ETSI EN 319 142-1, B-LTA) before the authority's certificate ends. The
cabinet only shows which documents need it.

## Client

- `/case-files`, `/case-files/:id` open with `documents.view` (the cases of the units one sees); the menu shows «Справи» to
  holders of either new permission. `/case-files/acts` and `/case-files/long-term` need one of them.
- The register files up to 50 completed documents at once, one request after another, like the several decisions.
- `features/documents` does not import `features/casefiles`: the search of a case and the filing have an API file of their own
  (`caseFilingApi.ts`); both use the key `["case-files"]`.

## Threat model

- Two accounts of one person defeat the rule of three people: the cabinet compares accounts.
- Holders of the owner's account of the database or of the storage can delete without an act; the chain of the audit trail
  and the check of files show it, they do not prevent it.
- The reasons of holds and refusals and the notes are free text, masked in the audit trail; `anonymize-account` does not
  look into them.

## Left out

- A QES on the act itself: an organization that needs a signed act registers it as a document.
- Opening a closed case again, taking a document out of a case without another one, a default case of a document type,
  notifications about acts (the page of the acts has «Очікують на мене»), sheet counts in the inventory.
