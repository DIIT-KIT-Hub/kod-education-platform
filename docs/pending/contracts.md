# Register of contracts

Notes for merging into `CLAUDE.md`, `src/Modules/CLAUDE.md`, `src/ODC.Client/CLAUDE.md`, `docs/API.md`,
`docs/CONFIGURATION.md` and `docs/threat-model.md`. Nothing here was built, run or tested yet.

## What was added

A main document whose type is marked as a contract (`DocumentType.IsContract`) has a card of terms (`ContractTerms`): number,
day signed, subject, amount with currency and VAT, days in force, prolongation, notice, the person and the unit responsible,
notes. The parties are the counterparties the document already had. The feature folder is `Documents/Contracts` of the module
Documents (a folder `Contracts` in the root of the module would share its namespace with the contracts assembly).

| Address (under `/api/v1`) | What it does |
| --- | --- |
| `GET`, `PUT /documents/{id}/contract` | the card with its changes and documents; sets the terms |
| `POST /documents/{id}/contract/termination`, `/completion` | closes the contract for good |
| `GET /contracts`, `GET /contracts/totals` | the register; the sum and the number per currency |
| `POST /contracts/exports` | the same rows as XLSX or CSV |
| `GET /contracts/people?term=`, `GET /contracts/units` | the choices of the form and of the filters |

- Settings: `Documents:Contracts:RemindDays` (60, 30, 7) and `RateLimits:ContractChanges` (120 an hour per person).
- Error codes: `contract_changed` and `contract_closed`, both 409.
- Audit: `contracts.terms-set`, `.terms-changed`, `.terminated`, `.completed`, `.exported`.
- Notification kinds `ContractExpiring` (22), `ContractNoticeDeadline` (23), `ContractExpired` (24), in the category of
  documents that ask something of the person.
- Link kinds `SupplementTo` and `ActTo`; two new events of the document's history (16, 17).
- No new permission, no webhook event; API keys do not reach these addresses.

The numbers of the enums may meet those of the packages written at the same time: check them when merging.

## Migration (organizations' databases only)

`Documents/Contracts/Persistence/ContractConfiguration.cs` is the source; the master does not change.

- `contract_terms`: one row per document (`document_id` unique, cascade); `number` (100), `signed_on`, `subject` (500, required),
  `amount` numeric(18,2), `currency` (3), `includes_vat`, `starts_on`, `ends_on`, `prolongation`, `prolongation_months`,
  `notice_days`, `notice_on`, `responsible_id` → `members` (restrict), `unit_id` → the units (set null), `notes` (2000),
  `closure`, `closed_on`, `close_reason` (500), `closed_by_id` → `members` (restrict), `closed_at`, `changed_at`, `xmin`.
  Checks `ck_contract_terms_days`, `_amount`, `_currency_code`, `_prolonged`, `_closed` and those of the enums. Partial indexes
  `ix_contract_terms_ends_on_open` and `ix_contract_terms_notice_on_open` serve the reminders.
- `contract_term_changes`: `document_id` (cascade), `field`, `before`, `after` (500), `changed_at`, `user_id` → `members`
  (restrict, null for the server), `basis_id` → `documents` (set null).
- `contract_notices`: `contract_id` (cascade), `kind`, `day`, `days`, unique together.
- `document_types.is_contract`, false by default, true for the built-in type «Договір»
  (`d0c70000-0000-7000-8000-000000000007`). **The generated migration must set only this column** of the built-in types: the
  organizations have changed the rest.
- `ck_document_links_kind` and `ck_notifications_kind` take the new values.

## Rules

- **Rows come only through `DocumentVisibility`.** Whoever sees a contract sees its amount: there is no separate permission. A
  guest has no register and no card. While a document is corrected, whoever sees only the version sent gets no terms and no row.
- The responsible person sees the completed contract with its annexes: a new ground of `DocumentVisibility` (`KeptContracts`).
  Naming them therefore gives access. Only people with a position in the organization are offered.
- The author sets the terms while the document may be edited, nobody while it is on its route. Afterwards whoever holds
  `documents.manage` where a position grants it. The author of a completed supplement and the responsible person may change the
  terms once per supplement, naming it as the basis, but not the unit, the person responsible or the notes.
- **The cabinet never takes terms from a supplement by itself**, and the terms are information: the signed file decides.
- Notes and the reason of a termination are not shown to the participants of the route.
- A change names the state shown (`shownChangedAt`); another one is 409 `contract_changed`.
- Closing is for `documents.manage` alone, has no way back and stops the reminders.
- `ContractReminders`, run by `DeadlineReminderService`, works in every ready organization: a notice per contract, kind, day and threshold is written in the
  save that raises the event. A contract that prolongs itself gets its new last day there, recorded as the server's change.
  Reminders go to the responsible person and the author while they work in the organization.
- The export is audited with its filters; of a search only that there was one.

## Client

- `shared/contracts` holds the card and the form, since the features documents and contracts both use them.
- The editor saves the document, then the terms, then sends it: a refusal of the terms leaves a draft and sends nothing.
- The tile of the home page stands there only while the person is responsible for a contract that is ending.
- `schema.d.ts` must be generated again (`pnpm api:types`) before the client compiles, and the texts of
  `src/locales/pending/contracts.json` carried into the catalogs.
- A toast of the editor changed: «Документ збережено як чернетку, але не надіслано. …» no longer speaks of annexes only.
