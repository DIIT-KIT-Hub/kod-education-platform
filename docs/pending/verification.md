# Verification protocol, signature sheet, public verification code

Notes for merging into `CLAUDE.md`, `src/Modules/CLAUDE.md`, `src/ODC.Client/CLAUDE.md`, `docs/CONFIGURATION.md`,
`docs/OBSERVABILITY.md` and `docs/threat-model.md`. Nothing here was built or run yet.

## What was added

Server: the module Documents, `Documents/Verification`. All addresses have the tag "Documents".

| Address | What it does | Who |
| --- | --- | --- |
| `GET /api/v1/documents/{id}/verification` | what the server established about every signature, annulled ones apart | whoever sees the document |
| `GET /api/v1/documents/{id}/verification-code` | the public code, its address and what the person may do | whoever sees the document |
| `POST /api/v1/documents/{id}/verification-code` | creates the code, or returns the one in force | a member who sees a signed document |
| `DELETE /api/v1/documents/{id}/verification-code` | revokes the code | the author, or whoever manages the document |
| `GET /api/v1/documents/{id}/verification-code/qr` | the QR code of the public address, PNG, `private, no-store` | whoever sees the document |
| `GET /api/v1/verification/{code}` | the public facts of a document | **anybody**, without a sign-in |

Client: `/documents/:id/sheet` («Аркуш підписів»), `/documents/:id/protocol` («Протокол перевірки»), the public
`/verify` and `/verify/:code`, and the manual's topic `documents-sheet`.

New package: `QRCoder` (the PNG is drawn on the server; no outside service sees an address). No new permission, no
background service, no metric.

## Rules

- **The protocol verifies nothing again.** It reads the stored evidence and asks neither the IIT library nor a provider.
  The source of the signing time is worked out from the level and the two stored moments
  (`GetDocumentVerificationHandler.SourceOf`); where they do not tell it, the protocol says that it is not known.
- **The signed file is never changed.** The sheet is a page of its own that the browser prints.
- **One code in force per document** (a unique partial index; two requests at once end with the same code). 160 random
  bits in Crockford's base 32. The database keeps the SHA-256 for the lookup and the code encrypted with Data Protection
  (purpose `ODC.Documents.VerificationCode.v1`) for the sheet; both are `[AuditMask]`.
- The address is `{Email:SiteUrl}/verify/{ORGANIZATION}-XXXX-…` with eight groups of four. `VerificationAddress` reads it from the
  end, since an organization's code may hold dashes; case and spaces do not matter, `I` and `L` are 1, `O` is 0.
- **A guest** reads the sheet, the protocol and the code there is, and neither creates nor revokes one.
- **What the public answer holds** is `VerifiedDocumentDto` and nothing else: the organization's name, number, day, kind, state,
  size and SHA-256 of the file; of each signature the signer's name, role, time, certificate's issuer and serial
  number, level and whether the server verified it; the number of annulled signatures. Never the title, description, file
  or its name, a signature file, comments, people who have not signed, a position, e-mail, photo or taxpayer number.
  `DocumentVerificationTests` pins the names of the fields: a new one is a decision.
- While the author corrects a returned document, the public page shows the file and kind last sent (`SentVersion`).
- **An anonymous lookup writes nothing**: no audit entry, no counter. Codes that lead nowhere make one throttled log line.
- The code is a secret of the paper: `SecretPaths` takes it out of the request log and the error log, and
  `IncomingAddressRedactor` out of the spans.

## Threat model

- **What an outsider learns**: with the code of a copy, the facts above. Whoever photographs a sheet has the code, so a
  sheet is as confidential as its paper. The person who creates the code is told so before they do.
- **Enumeration**: 160 bits and 30 questions in 10 minutes per client address. An unknown organization, a suspended one,
  a wrong or revoked code and a text that is no code get the same 404 `verification_not_found` after one lookup each.
- An active organization whose database is not ready answers 503 `organization_unavailable`, since a 404 would call a genuine copy
  a forgery. That tells a visitor who names its code that the organization exists; accepted.
- **Revocation** works at once and for good. A new code is another one, and the sheets printed before stay dead.
- **The file check** runs in the browser (Web Crypto) and sends nothing. It compares with the registered file, so a PDF
  that carries signatures differs; the page says so.
- **A forged page**: a QR code can lead to a look-alike site. The address is printed beside the code for that reason.

## Settings (`RateLimits`, `VerificationRateLimitOptions`)

| Setting | Default | What it limits |
| --- | --- | --- |
| `DocumentVerifications` | 30 | public lookups per client address in 10 minutes |
| `DocumentVerificationCodes` | 60 | codes created and revoked per person and hour |

`Email:SiteUrl` is the host of the printed address.

## Error codes

`verification_not_found` (404), `verification_unsigned` (409: nobody has signed the document yet).

## Audit actions

`documents.verification-code-created`, `documents.verification-code-revoked`.

## Database (a migration is needed)

Organization, `document_verification_codes`: `id`, `document_id` (cascade), `code_hash` (64, unique), `encrypted_code` (512),
`created_by_id`, `created_at`, `revoked_by_id`, `revoked_at` (members: restrict), `xmin`; the unique index
`ix_document_verification_codes_document_id_in_force` where `revoked_at IS NULL`; the check
`ck_document_verification_codes_revoked` (both of the revocation or neither). Master: nothing.

## Pitfalls

- Renaming an organization's code, or changing `Email:SiteUrl`, breaks the QR codes already printed.
- A reverse proxy logs paths with the code in them. nginx needs a log format without the path for `/verify/` and
  `/api/v1/verification/`; `deploy/nginx/odc.conf` was not changed.
- A restore under other Data Protection keys leaves codes that still open the public page but cannot be shown again: the
  sheet offers to revoke the code and create a new one.
- The address bar of the client shows `/verify` without the code, so a reader copies the address from the paper.
- The sheet's colours are literal black and white on purpose: paper has no dark theme.
