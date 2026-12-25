# Letterheads (pending note)

A text written in the cabinet's editor becomes a PDF on the letterhead of its document type. Module Documents, folder
`Letterheads` (server), `features/documents` (client: `LetterheadsPage`, `LetterheadEditorPage`, `TypeLetterhead`,
`lib/letterheads.ts`, `api/letterheadsApi.ts`). The page is `/admin/document-types/letterheads`, opened by a button of the
types' list like the packs, so it is no section of the administration's hub.

## Rules

- A letterhead belongs to the organization's database (nested organizations share it, like the types); at most 50. Permission:
  `documents.types`, no new one.
- Kinds: `General` (the type names the kind of document), `Letter` (address, contacts and the EDRPOU code; no kind and no
  place), `Specific` (a kind of its own, required). Layouts: `Centered`, `Cornered`. What a kind does not print is not kept.
- A type has none by default. With one it also has what is printed (`DocumentType.LetterheadRequisites`): the kind's name, the
  place, and switches for the date and index, the heading, the addressee, «На № … від …», the signers and the executor.
- **Only texts of the editor are printed on it.** Uploaded files and files of .docx templates never are; the interface and the
  manual say so.
- One a type uses is not deleted (409); made inactive it cannot be chosen anew, and the types that have it keep printing on it.
- **A change of a letterhead or of the type's choice touches no file.** A file is made again when its author composes the
  document again, like after a change of a template. Adding or removing an `AnswerTo` link does mark an editable document
  of a type that prints the reference, so it asks for a new file.
- Own fields of a type win over what the cabinet finds, by their keys (`LetterheadTextReader`): `addressee`, `place`,
  `reference_number`, `reference_date`, `executor_phone`. The type's form adds them by buttons: a field added by hand gets its key from
  its name in Latin letters and would not be recognized. The keys stand in `lib/letterheads.ts` too.
- Without them: the addressees are the document's counterparties with their addresses, the reference is the registration of
  the document the letter answers, the full name is that of the organization in the structure. The executor's phone comes only from
  the field, never from the profile. Signers are the route's `Sign` participants; invited people and steps addressed to a
  position or a group are not named.
- The page: A4, margins 30, 10, 20 and 20 mm, the number of the page from the second one on. The file stays deterministic (same
  content, same bytes).
- The sample (`POST /api/v1/letterheads/preview`) is made by the same writer from the unsaved form and saves nothing. Its text is
  Ukrainian in every language of the interface.
- The layout follows the scheme of DSTU 4163:2020. No text may call a letterhead approved or official: the organization checks
  the sample against its own instruction. Manrope is the only face the writer has, so the typeface is not the usual one of
  official papers.

## Interface

- `GET`, `POST /api/v1/letterheads`; `PUT`, `DELETE /api/v1/letterheads/{id}`; `POST /api/v1/letterheads/preview`.
- `letterhead` (nullable) in `DocumentTypeRequestDto` and `DocumentTypeDto`. **Left out of a request it takes the letterhead off
  the type.**
- Error codes: `letterhead_taken` (409), `letterhead_in_use` (409), `letterhead_limit` (400); the sample may answer
  `conversion_busy` (503).
- Settings: `RateLimits:Letterheads` (60 changes an hour per person), `RateLimits:LetterheadPreviews` (30 a minute per person).
- Audit: `documents.letterhead-created`, `documents.letterhead-updated`, `documents.letterhead-deleted`.

## Tables (organization's database; the migration is to be made)

- `letterheads`: unique `citext` name (`ix_letterheads_name`), checks of the names and enums, `xmin`.
- `document_types`: `letterhead_id` (foreign key, `RESTRICT`), `letterhead_requisites` (`jsonb`), and `ck_document_types_letterhead`: both or
  neither. If the generated migration holds `UpdateData` for the built-in types, take it out: no migration writes them again.

## Left out

- An emblem or a logo: the PDF writer draws no images, and an upload would need storage, the malware scan and decoding.
- A serif face, and letterheads for .docx templates.
