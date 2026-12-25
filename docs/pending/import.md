# Import of documents signed outside the cabinet

Notes for merging into `CLAUDE.md`, `src/Modules/CLAUDE.md`, `src/ODC.Client/CLAUDE.md`, `docs/API.md`,
`docs/CONFIGURATION.md`, `docs/DEPLOYMENT.md`, `docs/SIGNING.md` and `docs/threat-model.md`. Nothing here was built, run or
tested yet.

## What was added

A document that was signed in another service is brought in with its signatures (`Documents/Import` of the module Documents,
the page `/documents/import`). The server checks every signature, a person sees the verdicts, and only then the document is
created: `Origin` is `Imported`, the status `Signed`, the author is whoever imported it. It has no route and is never sent,
signed, edited or deleted, only archived. The received file is kept byte for byte.

| Address | What it does |
| --- | --- |
| `POST /api/v1/document-imports` | checks the files (nothing is stored); with `commit=true` creates the documents. Multipart: `commit`, `organizationUnitId`, `typeId`, `items[n].*`, `files` |
| `GET /api/v1/documents/{id}/import` | how the document came in, with the verdicts of the last check |
| `GET /api/v1/documents/{id}/import/file` | the received file |
| `POST /api/v1/documents/{id}/import/checks` | checks the signatures again (204) |

- Permission: `documents.import`, counted where a position grants it. New cabinets give it to the head of the organization and
  the records clerk; an existing cabinet gives it by hand.
- Error codes, for a file in the report or for the request: `document_already_imported` (409), `import_too_many_files`,
  `import_file_too_large`, `import_unconfirmed`, `import_pairing`, `import_busy` (503), `import_original_missing`,
  `import_no_signatures`, `import_too_many_signatures`; beside them those of the verifier (`signature_invalid`,
  `signature_unreadable`, `signature_unverifiable`) and `too_many_requests`.
- Audit: `documents.imported`, `documents.import-refused` (codes and numbers, no file names), `documents.import-rechecked`.
- The register has the filter `Origin`; the public verification answers `isImported` and `importedSignatures`.

## Migration (organizations' databases only)

- `documents.origin` (16 characters, `Created` for every existing row) and the check `ck_documents_imported`.
- `document_imports`: one row per imported document, `xmin` as its version, unique by document and by
  `ix_document_imports_container_sha256`.
- `document_imported_signatures`: unique by import and order; the checks `ck_document_imported_signatures_order`,
  `ck_document_imported_signatures_tax_id` and those of the enums.

The master does not change.

## Rules

- **An imported signature is never shown as one the cabinet accepted.** The words are those of `lib/importVerdicts.ts`, never
  «Перевірено».
- The verdicts: `Valid` (a trusted time-stamp proves that the certificate was in force), `ValidNoTimeProof` (in force at the
  check, the time unproven), `Indeterminate` with a reason (expired without proof, unknown issuer, revoked, status unknown, not
  qualified, not for signing, not confirmed, changed later), `Invalid`.
- A file is accepted when at least one signature is confirmed to belong to it by its key. One that does not match, or that no
  library confirms, is refused; an unreadable signature refuses the whole file.
- The checks are the verifier's own (`DocumentSignatureVerifier.Import.cs` over the same readers, limits, trust list and IIT
  library). The rules for signatures made in the cabinet did not change.
- A separate signature needs its original. The names pair them (`contract.pdf` with `contract.pdf.p7s` or `contract.p7s`); a
  person corrects the pairs. The server and the client follow the same rule (`ImportPairing`, `lib/importFiles.ts`).
- The same received file is imported once per database. The refusal does not name the document that has it.
- What is stored passes the malware scan and the storage quota like an upload. A trial stores nothing and takes nothing from the
  day's limit.
- A check again records new verdicts. When the server cannot check, the former ones stay.

## Settings

| Setting | Meaning | Default |
| --- | --- | --- |
| `Documents:Import:FilesPerDay` | documents one person imports a day | 500 |
| `Documents:Import:MaxRequestMegabytes` | the largest request; the proxy in front must allow as much | 120 |
| `Documents:Import:ConcurrentChecks` | files a server checks at once | 2 |
| `Documents:Import:CheckWaitSeconds` | how long a request waits for its turn | 15 |
| `RateLimits:DocumentImports` | imports and trials per hour and person | 20 |
| `RateLimits:DocumentImportChecks` | checks again per hour and person | 30 |

At most 20 files and 100 signatures per file (in the code).

## Threat model

- New entry point: files made elsewhere, read by the CMS, PDF, XML and ZIP readers and by the IIT library. They keep their
  limits, and a lane of its own bounds the checks at once.
- A person may import a forgery made with a certificate of an authority of their own. It is shown as `Indeterminate`, unknown
  issuer, in every place, the public page included.
- The import trusts no time a file states by itself.

## Limits to decide on

- A signature of the national algorithms whose certificate has expired and which has no time-stamp is not confirmed by the IIT
  library, so a file with only such signatures is refused.
- Validation data inside a file (B-LT, XL) is not taken as proof of the past state of a certificate.
- A XAdES signature over several files beside it cannot be imported; ASiC-E and CAdES can.
- The page does not offer counterparties, though the API takes them. The type's own fields stay empty.

## To test after the merge

`ImportPairingTests`, `DocumentImportTests` (unit and integration), `SignatureInspectionTests`, `SignatureSampleTests`,
`DocumentVerificationTests`; in the client `importFiles`, `ImportDocumentsPage`, `DocumentPage`, `VerifyDocumentPage`,
`RegisterFilters`, `DocumentsPage`. `messages.po` and `schema.d.ts` are to be generated; the English texts are in
`src/locales/pending/import.json`.
