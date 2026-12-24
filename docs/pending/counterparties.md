# Counterparties

Notes for merging into `CLAUDE.md`, `src/Modules/CLAUDE.md`, `src/ODC.Client/CLAUDE.md`, `docs/CONFIGURATION.md`,
`docs/OBSERVABILITY.md` and `docs/threat-model.md`. Nothing here was built or run yet.

## What was added

A directory of the organizations and people an organization exchanges documents with (`Counterparties/` of the module
Documents, client `features/counterparties`), and the counterparties a document names. A counterparty is a record, not an
account: naming one gives nobody access and sends nothing.

| Address | What it does | Permission |
| --- | --- | --- |
| `GET /api/v1/counterparties` | the directory: search, kind, active or not, paged by name | `documents.create` or `counterparties.manage` |
| `GET /api/v1/counterparties/options?search=` | at most 20 active ones for a picker | the same |
| `GET /api/v1/counterparties/contacts?search=` | contacts with their addresses (the seam below) | the same |
| `GET /api/v1/counterparties/{id}` | the card with its contacts | the same |
| `GET /api/v1/counterparties/{id}/documents?archive=` | the documents that name it, through the register's handler | the same, and `documents.view` |
| `POST`, `PUT …/{id}`, `PUT …/{id}/status`, `DELETE …/{id}` | create, change, (de)activate, delete | `counterparties.manage` |
| `GET …/export` | CSV of what the filters show, at most 10 000 rows | `counterparties.manage` |
| `GET …/import/template`, `POST …/import?dryRun=` | the XLSX template, a check or an import | `counterparties.manage` |
| `POST`, `PUT /api/v1/documents` | new `counterpartyIds` | as before |
| `GET /api/v1/documents`, `POST /api/v1/document-exports` | new filter `counterpartyId`; the export has a column | as before |

None of the new addresses is in `ApiKeySurface`.

New permission: `counterparties.manage`, given to the predefined roles "head of the organization" and "records clerk" **in a
new cabinet**. The seeding adds nothing to the roles of an existing one: `roles.manage` gives it there. The predefined
role "external" holds `documents.create`, so its members can read the directory.

## Rules

- **Kinds and codes**: a legal entity has a ЄДРПОУ (8 digits with the check digit), an entrepreneur a taxpayer number
  (`TaxNumber`), an individual may have none. A code is unique in the organization's database (409
  `counterparty_code_taken`).
- **A taxpayer number is personal data**: it is whole only for `counterparties.manage`, `******1234` for everybody else, never
  searched by, and masked in the audit trail (a contact's address and phone are recorded there like any other field).
- **Life**: one that a document or a sent version names is not deleted (409 `counterparty_in_use`), it is made inactive: no
  longer offered, still shown on the documents that have it.
- **A document** names at most 10. They are a part of `SentVersion`, like the tags: a participant sees those they were sent
  while the author corrects the document. **A guest sees none**, on the card and in the register alike (tags are shown to
  guests; counterparties are the organization's own business contacts).
- **The documents of a counterparty** are read through the register, so the list shows only what the reader sees there.
- **Import**: at most 5 000 rows, 5 MB, XLSX read by the platform's `WorkbookReader`. The Ukrainian headers are fixed whatever
  the language. A counterparty is found by its code, a person without one by the name; rows of one counterparty add its
  contacts; an empty cell keeps the stored value; one wrong row and nothing is saved. The CSV export is not an import file.
- **Seam**: `CounterpartyDirectory.FindContactsAsync` finds contacts with an e-mail address for a later sending of documents to
  outside signers. Nothing uses it yet but its endpoint.
- The reading of uploaded workbooks (`WorkbookGuard`, `WorkbookReader`, `SpreadsheetLane`) moved from the module People to
  `ODC.Platform`, which now references `ClosedXML`.

## Settings (`RateLimits`, `CounterpartyRateLimitOptions`)

| Setting | Default | What it limits |
| --- | --- | --- |
| `Counterparties` | 120 | counterparties created, changed and deleted per person and hour |
| `CounterpartyImports` | 20 | checks and imports per person and hour |

## Error codes

`counterparty_code_taken` (409), `counterparty_in_use` (409); `export_too_large` (400) and `import_busy` (503) as elsewhere.

## Audit actions

`counterparties.created`, `counterparties.updated`, `counterparties.deactivated`, `counterparties.activated`,
`counterparties.deleted`, `counterparties.imported`, `counterparties.exported`.

## Database (a migration is needed)

Organization only; the master does not change.

- `counterparties`: unique partial indexes `ix_counterparties_edrpou` and `ix_counterparties_tax_number`, an index on the
  name, the GIN trigram index `ix_counterparties_search_text_trgm`; checks `ck_counterparties_name`, `_edrpou`, `_tax_number`,
  `_code`; `xmin`.
- `counterparty_contacts` (cascade; the position is the column `job_title`): an index on the counterparty and the order, check
  `ck_counterparty_contacts_order`.
- `document_counterparties`, `document_sent_version_counterparties`: the links, `RESTRICT` towards the counterparty.

## After merging

1. Restore without locked mode once: the lock files of the platform and of everything that references it change.
2. Create the migration, append it to `MigrationList.txt` and `MigrationOperations.txt`.
3. Regenerate `docs/API.md` and `schema.d.ts`; the client does not compile before that.
4. `pnpm i18n:extract`, then the English texts of `src/ODC.Client/src/locales/pending/counterparties.json`.

## Pitfalls

- The entity's property is `JobTitle`, the contract's `Position`: the audit trail already calls `Position` an order.
- Whoever erases a person's data on request must look into `counterparty_contacts` too: a contact is no account, so
  `anonymize-account` does not reach it.
- The manual has two new pages without screenshots; those of the document form and the register are older than the new field.
