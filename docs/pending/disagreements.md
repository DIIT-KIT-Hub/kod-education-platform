# Disagreements on a contract

A contract (a document with a card of terms) may have protocols: ordinary documents of any type linked to it as
`DisagreementsTo` («Протокол розбіжностей до») or `SettlementTo` («Протокол узгодження розбіжностей до»). There is no
built-in type for them. A link gives no access to either document.

## Rules (`ContractDisagreements`)

- The state is `None`, `Raised` or `Settled`, worked out when it is read from the protocols **the reader sees**. It is stored
  nowhere, so no path that ends a route can forget it, and two people may rightly see different states: a stored one would
  reveal a protocol to whoever may not see it.
- A protocol of disagreements raises them until its own route is completed (signed or approved), or until a settlement linked to
  the contract is completed after it. A protocol linked after that raises them anew.
- A refused protocol stays unsettled. An annulled one, one archived unfinished and a destroyed one count for nothing.
- A change of the state is not written into the history of the contract: the histories of the protocols tell it, and a line
  every reader of the contract sees would reveal a hidden protocol.
- A contract with unsettled disagreements can be completed or terminated. Only the client asks to confirm it.
- Guests and readers of the version sent see no terms, so no disagreements either.

## API

- `GET /api/v1/documents/{id}/contract` carries `disagreements` (state, since, protocols, note, canNote, canAddProtocol).
- `PUT /api/v1/documents/{id}/contract/disagreement-note` `{ note, shownChangedAt }` → 204; permission `documents.view`, for the
  person responsible, the author until the contract is completed, and whoever manages the document; the rate limit of the
  contracts' changes. 409 `contract_changed` or `contract_closed`. Only keepers of the contract read the note.
- `GET /api/v1/contracts?Disagreements=` and `disagreements` of the export narrow the register; a row carries `disagreements`.
- The editor opens as `/documents/new?disagreementsTo=<contract>` or `?settlementTo=<contract>`; it links the draft before
  sending it. No new settings, permissions or error codes.

## Audit and data

- `contracts.disagreement-note-changed`; the text of the note is masked (`[AuditMask]`).
- `contract_terms.disagreement_note varchar(500) null`; new values in the checks of `document_links.kind`,
  `destroyed_document_links.kind` and `contract_term_changes.field`.

## Pitfalls

- A reminder's `code` is the day, with `+disagreements` behind it for a recipient who sees an unsettled protocol
  (`ContractFacts`): its author and the people it was sent to. Somebody who sees it only by their unit is not told.
- A repeated unread notification takes the newest `code` (`Notification.Repeat`).
- A new state of a document's route must be placed in `ContractDisagreements` deliberately.
