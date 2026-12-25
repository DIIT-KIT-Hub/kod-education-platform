# Document templates and documents written in the cabinet

Notes for merging into `CLAUDE.md`, `src/Modules/CLAUDE.md`, `src/ODC.Client/CLAUDE.md`, `docs/API.md`,
`docs/CONFIGURATION.md`, `docs/DEPLOYMENT.md` and `docs/threat-model.md`. Nothing here was built, run or tested yet.

## What was added

The file of a document may be made by the cabinet: from a template (.docx) of the document's type, or from a text written in
the editor (a PDF the server writes itself). There is no office editor: a .docx is filled in, never edited here.

| Address | What it does |
| --- | --- |
| `GET /api/v1/document-templates?typeId=` | the templates an author may choose |
| `GET /api/v1/document-templates/all?typeId=` | all of a type with their unknown places (`documents.types`) |
| `GET /api/v1/document-templates/fields?typeId=` | the places a template of the type may hold |
| `GET /api/v1/document-templates/{id}/file` | the .docx |
| `POST`, `PUT /{id}`, `DELETE /{id}` `/api/v1/document-templates` | adds, changes, deletes one (`documents.types`) |
| `POST /api/v1/documents/{id}/composition` | makes the file of the author's draft |

The forms that create and change a document take `templateId` or `bodyHtml` instead of a file; the edit model answers
`templateId`, `bodyHtml` and `awaitsFile`. Error codes: `document_template_taken`, `document_template_in_use`,
`document_template_limit`, `conversion_busy`, `conversion_failed`. Audit actions: `documents.template-created`, `-updated`,
`-deleted`, `documents.composed`. No new permission.

## Migration (organizations' databases only)

The table `document_templates`; in `documents` the columns `template_id` (foreign key, restrict), `body_html`, `awaits_file`
(false) and `composed_from`, and the check `ck_documents_source`. The master does not change.

## Rules

- **Nothing is sent before its file was made from what is saved now.** Every save of such a document sets `AwaitsFile`; only
  the composition clears it, and `Document.Submit` refuses while it stands. The client follows: save, compose, show, send.
- The composition runs outside a transaction. The same content keeps the file and its signatures; another one annuls them.
- What the cabinet makes goes through the malware scan, the quota and `IFileStorage` like an upload.
- A template with an unknown place is kept and reported, but not offered. An own field of the type wins over a common key.
- A template documents were made from is switched off, not deleted. At most 20 per type, 5 MB each.
- The text is sanitized by `IRichTextSanitizer.SanitizeDocument` (paragraphs, three headings, bold, italic, underline, lists,
  alignment, tables); the client's `DocumentTextEditor` has exactly that schema. A new format needs both and the PDF writer.

## For the operator: conversion to PDF

Without a converter a template gives a .docx: the author downloads it to read, and it cannot be signed as PAdES. Texts written
in the cabinet are always PDF and need nothing.

| Setting | Meaning | Default |
| --- | --- | --- |
| `Documents:Conversion:Command` | the full path of LibreOffice (`soffice`), or of a wrapper that isolates it | none: no conversion |
| `Documents:Conversion:WorkFolder` | the folder for the temporary files | `App_Data/conversion` |
| `Documents:Conversion:TimeoutSeconds` | the longest conversion | 60 |
| `Documents:Conversion:Concurrent` | conversions at once per server | 2 |
| `RateLimits:DocumentTemplates` | changes of templates per hour and person | 60 |
| `RateLimits:DocumentCompositions` | files made per hour and person | 120 |

- **Isolate the converter.** LibreOffice parses a file a person uploaded. Name a wrapper as the command that runs it without the
  network, as an account that cannot read `App_Data`, the settings or the keys, with limits of memory and processes, and with
  only the work folder writable (a `systemd-run` scope, `bwrap` or a container). The cabinet gives each conversion a folder and
  a LibreOffice profile of its own, removes them afterwards and ends the process when its time is up; it does not isolate it.
- **Fonts.** LibreOffice replaces a font the server lacks, which moves lines and pages. Install the fonts your templates use
  and check one document of every template after a change of fonts or of LibreOffice.
- Keep LibreOffice up to date: its security fixes matter here as much as those of PostgreSQL.

## For users: preparing a template

The manual's page "Шаблони документів" (`documents-templates`) says it: write `{{key}}` where the data goes; the page of the
document type lists every key. A mark may be split by the word processor's formatting and is still found.

## Threat model

New entry points: the upload of a template (`documents.types`) and the text of a document (`documents.create`). New asset: the
work folder of the converter, which holds the content of documents for the time of a conversion. New trust boundary: the
converter's process.

## The font

The PDF writer embeds Manrope (SIL Open Font License, with its `OFL.txt`); `THIRD-PARTY-NOTICES.md` names it only for the client
and should name the server too.

## After merging

- Generate the migration, `schema.d.ts` and `docs/API.md`.
- Write the sample both sides read: `ODC_UPDATE_TEXT_PDF=1` on `TextDocumentPdfTests`, then commit
  `tests/fixtures/text-document/everything.pdf`. Until then the client's `textDocumentPdf.test.ts` skips.
