# Signed resolutions, working days and the control report

Module `ODC.Modules.Documents`, feature `Resolutions`. No new permission, setting or package.

## Signed resolutions

- The author signs a **statement** (text, people, last day, document), never the document: `POST /resolutions/{id}/statement`
  answers the bytes and a Data Protection token (purpose `ODC.Documents.ResolutionStatement.v1`, 10 minutes), the browser
  signs exactly those bytes as an enveloped CAdES, and `POST /resolutions/{id}/signature` verifies it like any signature of
  the cabinet: the certificate must carry the author's confirmed taxpayer number. Only the author signs, never a substitute.
- `Resolution.Wording` grows with every change of the people or the day; `SignedWording` is the one last signed. Signed and
  different means "changed after signing" until the author signs again. Every signature stays in `resolution_signatures` with
  its statement and certificate; the rows go with the document.
- `document_types.requires_signed_resolutions` makes new resolutions of the type (delegated ones too) drafts: nobody is told
  and nobody reports until the author signs. Resolutions already given are not touched. A draft whose parent was closed can
  only be cancelled.
- The signed statements, signatures and reasons of control are the organization's evidence: erasing a person keeps them.

## Working days

- One calendar (weekends and `non_working_days`) serves the appeals and the resolutions. A deadline is a day or 1 to 250
  working days counted from the next day; the server turns the number into a day as it saves, and only the day is kept. Those of
  a draft count from the day it is written.
- Lists, the board, the export and the reminders tell the working days left or passed. A notification's `Code` is
  `yyyy-MM-dd;N` for the three deadline kinds; the day alone (older rows) is still read.

## Control

- Taking a resolution off control needs a reason; both directions are kept in `resolution_control_changes`.
- `GET /resolutions/control` also counts what was not executed (the last day fell in the period, passed, and a report is still awaited)
  and what was taken off; `GET /resolutions/control/removals` lists the latter. Units follow the same scope as the board.

## Error codes and tables

- 400 `resolution_due` (both a day and working days, or a number outside 1–250), 400 `resolution_statement_invalid`
  (a token changed, expired, of another person or of an earlier wording); the signature checks answer their usual codes.
- Organization's database: new `resolution_signatures` and `resolution_control_changes`; `resolutions.requires_signature`,
  `wording`, `signed_wording` and the state `Draft`; `document_types.requires_signed_resolutions`. Nothing in the master.

## Audit

`resolutions.drafted`, `documents.resolution-signed`, `resolutions.signature-downloaded`.

## Not verified

Nothing here was compiled or run by its author. The signing itself needs a try with a real qualified key.
