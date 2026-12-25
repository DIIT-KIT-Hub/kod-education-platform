# The organization's electronic seal as a step of the route

Notes for merging into `CLAUDE.md`, `src/Modules/CLAUDE.md`, `src/ODC.Client/CLAUDE.md`, `docs/API.md`,
`docs/INTEGRATIONS.md`, `docs/signing-samples.md` and `docs/threat-model.md`. Nothing here was built, run or tested yet.

## What was added

A participant of a route may put the electronic seal of the organization (`ParticipantRole.Seal`): one per stage, three per
route, always a named person who holds `documents.seal` in the organization of the document. The route waits for a seal like
for a signature, and a route with a seal and no signer ends `Signed`. The feature folder is `Documents/Seals` of the module
Documents.

| Address | What it does |
| --- | --- |
| `GET /api/v1/documents/seal-uses` | the journal of uses, by days (`From`, `To`) and person (`UserId`), in pages |
| `GET /api/v1/documents/seal-uses/people` | who has put a seal, for the filter |
| `POST /api/v1/documents/seal-uses/exports` | the journal as XLSX or CSV, at most 10,000 rows, limit `ExpensiveReads` |

The seal is put through the addresses of a signature (`signing-session`, `signatures`, `rejection`): the server decides by the
role of the awaited participant. `SigningSessionDto.seal` names the organization whose seal is needed.

- Permission `documents.seal`: puts the seal and reads the journal. No predefined role has it but the system administrator's.
  `audit.view` reads the journal too, each where a position grants it.
- `organization_units.edrpou`: the code (ЄДРПОУ) of an organization, on the page of the unit. The code of a root unit asks for
  the step-up. An organization being created gets it after its creation.
- Error codes: `organization_code_required` (409, before any key is read), `seal_other_organization` (409).
- Audit: `documents.sealed`, `documents.seal-declined`, `documents.seal-uses-exported`, `organizations.code-changed`.
- Webhook event `document.sealed`. Notification kind `DocumentToSeal`. History event `Sealed`.
- No new settings.

## Migration (organizations' databases only)

- `document_signatures` and `annulled_signatures`: `kind` (default and backfill `Signature`), `organization_code` (8),
  `organization_name` (256); the checks `ck_document_signatures_seal` and `ck_annulled_signatures_seal`; the partial indexes
  `ix_document_signatures_seal_uses` and `ix_annulled_signatures_seal_uses` on `signed_at` where `kind = 'Seal'`.
- `organization_units`: `edrpou` (8) with `ck_organization_units_edrpou`.
- The checks of every column that keeps a participant's role take `Seal`; `ck_notifications_kind` takes `DocumentToSeal`.
- The master does not change.

## Rules

- **The certificate decides whose seal it is.** `QualifiedStatements.IsSeal`: the type `id-etsi-qct-eseal`
  (`0.4.0.1862.1.6.2`), or, without a type, the national key usage `1.2.804.2.1.1.1.3.9`. A personal certificate never passes as
  a seal, nor a seal as a personal signature.
- **The code** is read from the subject's `organizationIdentifier` (`2.5.4.97`, `NTRUA-########`) and from the subject directory
  attribute `1.2.804.2.1.1.1.11.1.4.2.1`. Two that differ, one with a wrong check digit or none at all name nobody.
- Everything else is checked as for a signature: the chain, the format, the level, the turn, the hash. The taxpayer number of
  the keeper is neither compared nor needed; the permission is asked again when the turn begins and when the seal arrives.
- The document's organization is that of its authoring unit. A nested organization without a code is refused: the code of the
  one above is not taken instead. Moving a document to another organization annuls its seals.
- A seal is shown as the organization's with the keeper named beside it. The public page names the organization alone.
- The journal gives the title of a document only to whoever may open it; anybody else sees its number.
- API keys put no seal and do not read the journal (`ApiKeySurface` is unchanged).

## Not verified without a real seal

- That the seals issued to organizations carry the code where the providers' own certificates of the trust list do. Of 1,003
  certificates there, 843 have `NTRUA-` with eight digits and 140 the directory attribute.
- How the IIT library treats seal certificates with ДСТУ keys, on the server and in the browser, and which certificate it picks
  from a key container that holds several.

## Client

- `RouteField` offers the role with a search that finds only the holders; nobody becomes a keeper by a change of role.
- `SigningWizard` has the variant `seal` of its document target, fixed when the window opens. A session of the other kind stops
  it before a key is read.
- `SealNote` warns of the key of another organization; the server decides.
- `shared/lib/edrpou.ts` holds the check digit, shared by the counterparties and the page of a unit.
- The register offers no seal on several documents at once; a document with its annexes is sealed in one window.
