# Types of documents, own fields, numbers, tags and links

Notes for merging into `CLAUDE.md`, `src/Modules/CLAUDE.md`, `src/ODC.Client/CLAUDE.md`, `docs/CONFIGURATION.md`,
`docs/OBSERVABILITY.md` and `docs/threat-model.md`. Nothing here was built or run yet.

## What was added

The types are the feature `DocumentTypes/` of the module Documents; the links are `Documents/Links/`, the tags a part of the
document. `Document.Kind` and the enum `DocumentKind` are gone: a document has a `DocumentTypeId`.

| Address | What it does | Permission |
| --- | --- | --- |
| `GET /api/v1/document-types` | the types as an author sees them, inactive ones marked | whoever sees documents; a guest only the names of the types of the documents they see |
| `GET /api/v1/document-types/all` | the types with their numbering and use | `documents.types` |
| `POST /api/v1/document-types`, `PUT`, `DELETE …/{id}` | create, change, delete a type | `documents.types` |
| `GET /api/v1/documents/tags?term=` | the tags of the documents the person sees, by their beginning, at most 20 | as the register; nothing for a guest |
| `GET /api/v1/documents/{id}/links` | the linked documents the reader sees | whoever sees the document |
| `POST /api/v1/documents/{id}/links`, `DELETE …/{linkId}` | add, remove a link | whoever may edit the document |
| `GET /api/v1/documents` | `TypeId` instead of `Kind`, new `Tags` | as before |
| `POST`, `PUT /api/v1/documents` | `typeId` instead of `kind`, new `fields[i].key/value`, `tags` | as before |
| `POST /api/v1/document-exports` | `typeId`, `tags`; columns for the tags and the own fields | as before |

None of the new addresses is in `ApiKeySurface`. The register, the card and the edit model answer `type` (`id`, `name`)
instead of `kind`; a client that uses an API key must follow.

New permission: `documents.types`, given to the predefined roles "head of the organization" and "records clerk" **in a new
cabinet**. The seeding adds nothing to the roles of an existing one: `roles.manage` gives it there.

## Rules

- **Types** live in the organization's database, so nested organizations share them. The twelve built-in ones keep their
  code, name and identifier (`BuiltInDocumentTypes`); everything else on them can be changed, and they are deactivated,
  never deleted. The code of a type is set once. Only an active type can be chosen; a document keeps an inactive one. A type
  is deleted only while no document and no sent version has it.
- **Own fields** (`DocumentFields`, the one validator): at most 20, each with a key that never changes. A document keeps its
  values with the label and the kind they were given under, so a later change of the type rewrites nothing. The browser
  makes the key from the name and never shows it.
- **Numbers** (`NumberTemplates`, `DocumentNumberGenerator`): the shared counter is the existing sequence; a type with
  numbers of its own counts in `document_type_counters` per year, in the transaction that registers the document, so a
  failed registration leaves no gap. Two types with numbers of their own never have one template. A document keeps its
  number whatever becomes of its type.
- **Tags** are compared without case, at most 10 of 40 characters; the register's filter asks for all of them.
- **What a participant sees of a document being corrected** is what they were sent: the type, the fields and the tags are
  a part of `SentVersion`, for the card, the register, its filters and the export alike. The links are not: a participant sees
  them again once the document is sent.
- **Links** give no access and tell nothing: a document the reader does not see is neither listed nor counted. Adding one
  needs the right to edit the source and to see the target; it is removed only from the document that made it.
- The default route is a starting point in the browser: the server never applies it.

## Settings (`RateLimits`, `DocumentCardRateLimitOptions`)

| Setting | Default | What it limits |
| --- | --- | --- |
| `DocumentLinks` | 60 | links added and removed per person and minute |
| `DocumentTypes` | 60 | types created, changed and deleted per person and minute |

## Error codes

`document_type_taken` (409), `document_type_template_taken` (409), `document_type_in_use` (409), `document_type_limit`,
`document_link_exists` (409).

## Audit actions

`documents.type-created`, `documents.type-updated`, `documents.type-deleted`, `documents.linked`, `documents.unlinked`.

## Database (a migration is needed)

Organization only; the master does not change.

- `document_types`: `code` (`citext`, 32) and `name` (`citext`, 100) unique, `description` (500), `sort_order`, `is_active`,
  `is_built_in`, `number_template` (64), `has_own_numbers`, `default_route_id` → `saved_routes` (set null), `fields` (`jsonb`),
  `xmin`; twelve rows by `HasData`.
- `document_type_counters`: key (`type_id`, `year`), `last_number`.
- `document_tags`, `document_sent_version_tags`: the tag (`citext`, 40), unique per document or version; an index on the tag.
- `document_links`: `from_id`, `to_id`, `kind`, unique together; checks that a document is not linked to itself.
- `documents`, `document_sent_versions`: `kind` with its check goes, `document_type_id` (restrict) and `fields` (`jsonb`) come.

**The generated migration drops `kind` and must be reordered by hand**: the new column nullable first, the types' rows
inserted, then this conversion, and only then `NOT NULL`, the foreign keys and the drop.

```sql
UPDATE documents AS d SET document_type_id = t.id FROM document_types AS t WHERE t.code = d.kind;
UPDATE document_sent_versions AS v SET document_type_id = t.id FROM document_types AS t WHERE t.code = v.kind;
```

The codes of the built-in types are the names the enum was stored by: `Order`, `Directive`, `Memo`, `Application`, `Report`,
`Minutes`, `Contract`, `Certificate`, `Regulation`, `Letter`, `Act`, `Other`. `fields` is added as `NOT NULL DEFAULT '[]'::jsonb`,
the default dropped afterwards. The way back needs `kind` again: the code of a built-in type, `Other` for any other one.
Existing numbers stay, and so does the shared sequence.

## After merging

1. Create the migration, append it to `MigrationList.txt` and `MigrationOperations.txt`.
2. Regenerate `docs/API.md` and `schema.d.ts`.
3. `pnpm i18n:extract`, then the English texts of `src/ODC.Client/src/locales/pending/doc-types.json`.

## Pitfalls

- `HasData` writes the built-in rows once; the organization changes them afterwards, so a later migration must not write them
  again. The unit tests put them back between tests.
- Braces are syntax in a Lingui message: a mark of the template (`{n}`) goes into a text only as a value.
- The manual has two new pages without screenshots; the screenshots of the document form and the administration are older
  than the new fields and tile.
