# Stream S3b — uploads, parsers and structured formats

Authorized security test of the owner's own local stack. This stream covers what S3 deferred: every upload path and the
parsers behind it. It finds and proves; it does not fix. **Status: finished with gaps**; what was not run is listed at the end. Runs: 2026-12-27
23:30 to 2026-12-28 00:35 UTC, against the deployed build, without the fixes now in the working tree.

Accounts: `b.vasylenko` (platform administrator), `h.humeniuk` (records clerk), `a.semeniuk` (head of a unit),
`i.ivanenko` (employee), all `@odc.local`. No permission was granted to anybody. Scripts: `scripts/s3b/`; raw logs:
`/root/pen-state/s3b/out/`.

## Findings

### S3B-01 — a template whose `word/document.xml` has a DTD answers 500 (Low)

Request, as `b.vasylenko` (needs `documents.types`): `POST /o/ORG/api/v1/document-templates`, `multipart/form-data`:

| Part | Value |
| --- | --- |
| `TypeId` | `d0c70000-0000-7000-8000-000000000001` (any active type) |
| `Name` | `s3b-<8 hex>` (any free name) |
| `file` | filename `t.docx`, the OOXML word-processing content type, a ZIP of three entries |

The three entries: a normal `[Content_Types].xml` (Override of `/word/document.xml` to `…document.main+xml`), a normal
`_rels/.rels`, and `word/document.xml`:

```xml
<?xml version="1.0"?><!DOCTYPE w [<!ENTITY x SYSTEM "file:///etc/passwd">]><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p><w:r><w:t>&x;</w:t></w:r></w:p></w:body></w:document>
```

Answer: `500 internal_error`, 167 ms; the parent saw `XmlException` "DTD is prohibited" in the log. Expected: 400
`validation` ("could not be read as a Word document"). The same DTD in `[Content_Types].xml` does answer 400.

Why: `DocxPackage.Read` turns `XmlException` into a `DomainException`, but reads only the relationships and the content
types. `TemplateFiller.FindPlaceholders` then calls `package.ReadXml(part)` on the text parts, outside that `try`, and
`DocumentTemplateService.InspectAsync` catches only `DomainException`. Impact: an error in the log per request. The entity
is not resolved, nothing is stored.

### S3B-02 — an import whose `Items` entry names no counterparties answers 500 (Low as security; breaks the ordinary import)

Request, as `b.vasylenko` (needs `documents.import`): `POST /o/ORG/api/v1/document-imports`, `multipart/form-data`,
exactly four parts:

| Part | Value |
| --- | --- |
| `Commit` | `false` |
| `OrganizationUnitId` | an author unit of the caller |
| `Items[0].File` | `0` |
| `files` | any one file (`s.pdf`, `a.asice`, `c.p7s`, `s.xml` alike) |

Answer: `500 internal_error`, 17–39 ms (319 ms the first), **eleven of eleven** requests: one per file of the corpus, so
the content is irrelevant. Log: `ArgumentNullException: Value cannot be null. (Parameter 'chosen')` from
`ImportDocumentsHandler.CheckAsync`. The control: the same request **without** `Items[0].File` answers 200 with a report.

Why: `CheckAsync` passes `item.CounterpartyIds` to `CounterpartyDesk.CheckForDocumentAsync(chosen, …)`, which throws on
null (`CounterpartyDesk.cs:84`). The property's initializer is `[]`, yet it arrives null when the form names no value.
When no `Items` are sent, `ReadItems` constructs the item itself and the initializer stands. `Commit=true` was not sent; `CheckAsync` runs before
the flag is looked at, so by reading it fails alike.

**The page itself sends this shape** (by reading, not tried in a browser): `documentImportApi.ts` always sends `items`
with `counterpartyIds` as an array, and `toFormData` (`shared/api/formData.ts`) adds no part for an empty array. So
every check or import of a document without a counterparty should fail.

For the tests: `Items[0].File=0` alone; the same with `Items[0].Tags` and one own field but no `CounterpartyIds`; and
with `CounterpartyIds` but no `Tags`. Only the first was sent live. Other nested forms of document creation were tried and
are sound: `Stages[0].DaysLimit` without participants, and `Fields[0].Value` without a key, answer 400 naming the
missing field; `Tags[5]` alone answers 201.

## Coverage: path × corpus item → answer

"No 500" below means exactly that; where the reason of a refusal was not recorded, it says so.

| Path | Corpus item | Answer |
| --- | --- | --- |
| document create | PDF; `.PDF`; `a.exe.pdf`; HTML as `.txt`; non-Office ZIP as `.docx` | 201 (type and first bytes agree) |
| document create | PNG, .docx or `MZ` bytes as `.pdf`; PDF or SVG as `.png`; zero bytes | 400 `file_content_mismatch` |
| document create | `.exe`, `.pdf.exe`, `.pdf.`, `.pdf␠`, no extension, empty name, 300 characters, RTL before `.exe` | 400 `validation` |
| document create | `filename*` with `../../../etc/passwd.pdf` | 201, kept as `passwd.pdf` |
| document create | name with `..\\` segments, markup, `CON.pdf`, 250 characters | 201, name kept as given; download `attachment`, quoted and encoded |
| document create | NUL in the name | 400 `invalid_characters` |
| document create | encoded CR/LF in the name | 400 `bad_request` |
| document create | encoded quote and `; filename=evil.html` in the name | 201; the download escapes the quote, one file name results |
| document create | no file; file in another field; field without a file name | 400 `validation` |
| document create | two files in one field | 201 without a word about the second (which one was kept was not checked) |
| document create | 25 MB exactly; one byte more | 201; 400 `validation` naming the limit |
| document create | chunked body; length 200 bytes short; length 5 000 too long, then closed | 201; 400; connection closed, no answer |
| document create | test string as `.txt`; in a PDF stream | 400 `file_infected` |
| document create | 26 MB | 413 |
| document download | RTL and Cyrillic names | `attachment`, ASCII fallback plus encoded `filename*`, `nosniff`, `no-store`, strict CSP |
| document download | range `0-9`; last 5; past the end | 206; 206; 416, each with a right `Content-Range` |
| document download | several ranges, 1 001 ranges, reversed, overflowing | 200, the whole file once |
| document download | conditional request | 200: the answer has no entity tag, so nothing is revalidated (`no-store`) |
| annex | test string in a PDF stream; PNG as `.pdf`; PDF | `file_infected`; `file_content_mismatch`; 201 |
| chat | test string raw, in ZIP (deflated, stored), .docx part, PDF stream | 400 `file_infected` |
| chat | test string inside XLSX shared strings; after 4 096 other bytes in a ZIP | **200, accepted** (see below) |
| ticket | test string in ZIP; `MZ` as `.pdf`; `.html` | `file_infected`; `file_content_mismatch`; `validation` |
| photo | 30000×30000 PNG | 400 `image_too_complex` |
| photo | hand-made 60000×1000 JPEG header, broken GIF, short PNG, SVG as PNG | 400 `validation` (unreadable) |
| photo | test string as `.png` | 400 `file_infected` |
| photo | crop out of range, `NaN`, `Infinity`, `1e9` | 200, no 500 (the resulting picture was not compared) |
| news media | PNG, CMYK JPEG, animated GIF, JPEG polyglot | 200; image and thumbnail are AVIF |
| news media | JPEG with marked EXIF, XMP, comment and bytes after its end | 200; the mark is in neither output |
| news media | 9.8 MB of JPEG comments | 200 in 1.2 s, 382 bytes out |
| news media | 24.9 MP PNG; 25.1 MP PNG; header claiming too many pixels | 200 in 4.6 s; 400 `image_too_complex`; same |
| news media | PDF as JPEG, TIFF, SVG, empty, short PNG | 400 `validation` |
| news media | unattached image read by another person; own with its entity tag | 404; 304 |
| news media | one person, two 24 MP pictures at once | 200 and 200, 2.7 and 3.6 s |
| chat | photo with the marked metadata | made again as AVIF, mark gone |
| chat | GIF, GIF header followed by a script, CSV, JSON, Markdown | kept as received (same length); `attachment`, `nosniff`; 404 once the message is deleted |
| counterparty import (trial) | valid control; code given as a number | 200 with the row's own remark; 200 clean |
| counterparty import (trial) | formula, array formula over the whole sheet | 400, names cell B3 |
| counterparty import (trial) | value in the last cell of the sheet | 400, sheet too large |
| counterparty import (trial) | false dimension with whole-sheet merge and hidden row; empty far cell; external link part | 200, ignored; a hidden row is read like any other |
| counterparty import (trial) | row number out of range, DTD, `../` and repeated part names, CSV as XLSX | 400, not a correct workbook |
| counterparty import (trial) | absurd style, shared index or number | 200, no 500 |
| counterparty import (trial) | part of 24 MB; 2 100 parts | 400, too much data, 0.2–0.4 s |
| user import (trial) | nine hostile workbooks of the first run | 400 `validation`, up to 5.4 s; reasons not recorded, no valid control |
| template | external relationship (http, file), attached template, altChunk, OLE, macro part, nested entities in content types, 210 parts, 24 MB part, 260 levels, `../` name, non-ZIP, no main part | 400 `validation` |
| template | DTD in `word/document.xml` | **500, S3B-01** |
| document import (trial) | with `Items[0].File` | **500, S3B-02** |
| document import (trial) | ASiC with DTD; garbage `.p7s`; unsigned PDF | 200, line refused `signature_unreadable` |
| document import (trial) | ASiC: nested entities, 150 entries, 24 MB part; short CMS; 2 000 nested CMS sequences | 200, line refused (code not recorded) |
| document import (trial) | PDF with an absurd `/ByteRange`; bare XML with DTD | not judged: 429, the import limit |
| signing tool | any | 409 `tax_number_unconfirmed`, before anything is parsed |

The two accepted test strings: the scanner was asked and answered clean. The likely reason is that the harmless test
signature matches only a file that *begins* with the string; this was not checked against the scanner itself.

Stack before and after: no restart, no out-of-memory; web 487 → 689 MiB of 1 GiB (other streams ran too);
`storage_reservations` and `signed_file_reservations` 0; the web process's temporary folder empty.

## Observations and suspicions

- **Suspicion, not proven:** `WorkbookReader.SharedStrings` reads the whole table before the character budget and the 20 s
  deadline apply, and `ReadCells` skips the budget for empty cells. A workbook just under the guard's 100 MB and ratio of
  200 could then cost memory and hold an import lane. The growing-size measurement was not run.
- **Disproved:** I suspected an unhandled 500 from `int.Parse` of row and style numbers. Both sheet readers turn every
  exception into a refusal, and the live answers agree.
- **By reading:** `.heic` and `.gif` attachments are kept as received, so a HEIC photo keeps its metadata, place included,
  while JPEG photos lose theirs. Live only with a GIF.
- **By reading:** names with `..\` stay in the register, but the case archive passes every name through `SafeName`, so no
  path reaches a ZIP entry. The other ZIP writers take no uploaded names, except the template package, whose reader refuses paths.
- **By reading:** `FilePreview` shows text in a `<pre>` and images through a `Blob` address; it has no frame. The two places
  that insert HTML are chat messages and news, both sanitized by the server (S3's area).
- Five hand-made PDFs without a cross-reference table were stored and the worker logged that it read them, without an
  error. The recorded state of their texts was not looked at.

## Not tested

- PDF: active content, encryption, compressed streams and deep nesting with a *correct* cross-reference; the parity files.
  The fixtures were staged but no run was made. Recognition of scans is off in this stack.
- .docx to PDF conversion, its deadline and whether the converter fetches anything. Templates with outside references are
  refused at the upload; the field check (`INCLUDEPICTURE` and others) was only read.
- Real signed samples, damaged; signature containers beyond the ten judged items; the signing tool's own parsing (needs a
  number confirmed by a qualified key; no such key here).
- Readings of a file for the card, incoming registration, appeals' scans, news cover, replacing a document's or template's
  file, external signer's upload. By reading they call the scan; no request was sent.
- `import_busy`, `image_busy` and the 20 s image deadline; two *different* people competing for the image lanes.
- ZIP64, encrypted ZIP entries, symbolic links, differing local and central headers.
- `storage_quota`, `storage_low` and `WhenUnavailable=Refuse`; the audit entry of a refused file (whether it holds a name).

Part of the plan was cut short when the testing tool's own safety check stopped a run; those cases were not retried.

## What was changed and what remains

- Every document, annex, template and chat message created was deleted (read-only count by title: 0). No ticket was made.
- **`i.ivanenko`'s profile photo was overwritten** by the photo cases and is now a 1×1 picture; the demo photo is gone.
- Ten unattached news images of `b.vasylenko` remain; the cabinet removes them after a day. Identifiers: `out/02-images.log`,
  `out/11-images-real.log` (the two of the parallel case are not logged).
- Audit entries of the refused and accepted uploads remain. In the state folder: cached sign-ins (`cookies-s3b.json`), copies
  of the repository's fixtures (`fx/`), logs.
