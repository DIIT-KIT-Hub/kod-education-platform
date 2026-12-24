# A document with annexes (packages)

Notes for merging into `CLAUDE.md`, `src/Modules/CLAUDE.md`, `src/ODC.Client/CLAUDE.md`, `docs/API.md`,
`docs/CONFIGURATION.md` and `docs/threat-model.md`. Nothing here was built, run or tested yet.

## What was added

An annex is a document of its own (`documents.package_id` points at the main one, one level, at most 20). It has its own file,
number (`<main>/<n>`), title, type, fields and signatures; the unit, the author and the route are the main document's, and
so is the signature profile where the type of the file allows it. `package_id` is the only truth: no link
(`document_links`) is written for an annex.

| Address | What it does |
| --- | --- |
| `GET /api/v1/documents/{id}/annexes` | the annexes, to whoever sees the main document |
| `POST /api/v1/documents/{id}/annexes` | adds one (multipart), 201 with its identifier |
| `PUT /api/v1/documents/{id}/annexes/{annexId}` | changes its title, type, fields, description or file |
| `PUT /api/v1/documents/{id}/annexes/order` | gives all of them their order |
| `DELETE /api/v1/documents/{id}/annexes/{annexId}` | takes one off |

Changed answers: the register's rows have `annexCount` and `packageId` (query `ShowAnnexes`, export `showAnnexes` and the
column «Додатків»), the card `annexCount` and `mainDocument`, the protocol and the public verification `annexes` and
`mainDocumentNumber`. New error code: `document_in_package` (409). New setting: `RateLimits:DocumentAnnexes` (60 changes
a minute per person). Audit actions: `documents.annex-added`, `-changed`, `-removed`, `documents.annexes-reordered`. No new
permission. The addresses are closed to API keys.

## Migration (organizations' databases only)

`documents`: `package_id` (uuid, null, foreign key to `documents`, restrict), `package_order` (int, null), `annex_count`
(int, 0), `waits_for_package` (bool, false); the check `ck_documents_package`; the index
`ix_documents_package_id_package_order`. The master does not change.

## Rules

- **Everything that moves a document goes through `DocumentPackage`** (`DocumentPackages.LoadAsync`): submit, withdraw, archive,
  restore, delete, approve, acknowledge and refuse act on the main document and every annex in one save. Code that
  calls `Document.Submit` or `Approve` on one document of a package leaves the others behind.
- **Signatures stay per document.** The verifier, the worker, the signing turn and the chain are untouched. A stage advances
  only when every document of the package has finished it: until then the finished ones hold (`WaitsForPackage`), and a
  document of a package never advances by itself, so a forgotten call stops the route and never opens it early.
- **One sending**: a package counts once in `SubmissionLimits`, since its participants are told once. Every file counts in
  the storage quota as it is uploaded.
- An annex with signatures that is taken off becomes a document of its own; one without any is deleted with its file.
- Reordering keeps the numbers; a removed annex leaves a gap. A number that would be longer than 32 characters is given by
  the type's own template instead.
- The public code of the main document creates the codes of its signed annexes, and its revocation revokes them.

## Client

- The editor: `AnnexesEditor` changes the annexes of a saved document at once; `StagedAnnexes` keeps those of a new one in the
  form. The new document is created as a draft, then the annexes are added, then it is sent. A failure in between
  leaves the draft open in its editor.
- Signing: the card and the register open `SeveralSigningDialog`, which adds the annexes that still wait for the person
  (`signingListQuery`). One window holds at most 50 documents, annexes included; a document is never split from its annexes.
- The card of a partly signed document offers «Підписати решту».

## Threat model

- The public page now names, for each annex, the number, the SHA-256, the size, the number of signatures and the address of
  its own page; never its title or file name. Whoever holds the main document's code therefore reaches the public pages of
  its signed annexes, which show the same kind of facts.
- An annex is visible by the same rule as any document. Its route is the main one's, so whoever sees one sees the other.

## Known limits

- A participant whose only ground is an annulled signature on one document of a package may not see the others after a
  withdrawal: the rule looks at each document.
- While the author corrects a returned document, an annex they removed is gone for the participants too.
- Substitutes, route steps by group or position and similar work on `Document` must change every document of the package.
