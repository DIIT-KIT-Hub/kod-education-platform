# Signing without an account, and letters that are hard to forge

Notes for merging into `CLAUDE.md`, `src/Modules/CLAUDE.md`, `src/ODC.Client/CLAUDE.md`, `docs/API.md`,
`docs/CONFIGURATION.md`, `docs/DEPLOYMENT.md`, `docs/SECURITY.md` and `docs/threat-model.md`. Nothing here was built, run or
tested yet, and nothing was tried with a real key.

## What was added

The author of a document puts a person without an account on its route: a name, an e-mail address and a taxpayer number, an
EDRPOU code or both. When the stage opens, the cabinet e-mails a code. The person enters it on `/sign`, proves with their
qualified key that the invitation is theirs, and only then sees the document, which they sign or refuse. **No account, member,
membership or participation is created.** The feature is off until the operator switches it on.

The code is in `Documents/External` of the module Documents (sub-feature) and `features/external` of the client.

## The way of an invitation

1. `InvitedSigner` (table `document_invited_signers`) is a step of the route like `DocumentSigner`, with the role `Sign` only, at
   most `Invitee.MaxPerDocument` (10) per document. A saved route never keeps one, and a package with annexes refuses them.
2. `InvitationsOfSentDocuments` reacts to `DocumentSigningProgressed`: an `ExternalInvitation` is made when the step's stage is
   open, and ended when the document stops waiting for it (withdrawn, changed, archived, refused).
3. The letter names the author, the organization and the number, never the title. The code is `ORG-` and 25 characters of
   Crockford's base 32 (125 bits). The database keeps its SHA-256, and the code itself encrypted only until the letter is queued.
   The button leads to `/sign#CODE`: a fragment never reaches a server, a proxy or a log. The page takes it out of the address at
   once, fills the field in and waits for the person to press the button, so a scanner of links opens nothing.
4. The code opens a visit: the cookie `__Host-Http-odc.ext` (Data Protection, 30 minutes idle, 4 hours at most), an authentication
   scheme of its own beside a sign-in of the same browser. Its principal has no permission claims.
5. The proof: the server's statement (organization, invitation, one-time value, moment; ten minutes) is shown whole and signed as an
   enveloped CAdES. The verifier checks it like a document's signature, and the certificate must carry the numbers the author
   entered. `ExternalProof` keeps the statement, the signature and the certificate as evidence; the same statement is never
   accepted twice.
6. The document is signed by the member's path: the turn, the route's profile, the cumulative chain, the verifier. The certificate
   must be the one of the proof (issuer and serial number).
7. After the decision the file and the signed version stay open for `AccessAfterDecisionDays`, each time through a new proof.

## Addresses

| Address (`/api/v1/external-signing`) | Who | What it does |
| --- | --- | --- |
| `GET /info` | anybody | the site's address, the sender's domain, whether the feature is on |
| `GET /session`, `POST /code`, `DELETE /session` | anybody | the visit and its antiforgery token; enters a code; ends the visit |
| `POST /challenge`, `POST /identification` | a visit | the statement; the signed statement |
| `GET`, `POST /eusign/proxy`, `GET /eusign/providers`, `GET /eusign/certificates` | a visit | the relay and the trust list |
| `GET /document`, `/document/file`, `/document/signed-file` | a proven visit | the document |
| `POST`, `DELETE /document/signing-session`, `POST /document/signatures`, `POST /document/refusal` | a proven visit | the turn, the signature, the refusal |

The author: `POST /api/v1/documents/{id}/external-invitations/{invitationId}/letters` (a new letter with a new code, three a day)
and `DELETE /api/v1/documents/{id}/external-invitations/{invitationId}`. No new permission: both belong to the document's author.

Error codes: `invitation_unavailable` (404 for a code, 401 for a closed visit), `external_identification_required` (403),
`external_challenge_invalid`, `external_key_mismatch` (400), `external_signing_off`, `external_invitation_limit` (429).

`ExternalSurface` is the allow-list of the scheme, like `ApiKeySurface`: **a new address is closed to a visit until it is added
there** (`ExternalSurfaceTests`).

Public pages of the client: `/sign` and `/about-emails`, both without a guard.

## Migration (organizations' databases only)

- New tables `document_invited_signers`, `document_sent_version_invited`, `external_invitations`, `external_proofs`.
- `document_signatures`, `annulled_signatures` and `document_refusals`: `user_id` becomes nullable; new `invited_signer_id` and
  `invited_name`; checks `ck_<table>_signer` (exactly one of the two signers).
- The master does not change. The way back must refuse, or remove, rows without a `user_id`.

## Settings

| Setting | Meaning | Default |
| --- | --- | --- |
| `Documents:External:Enabled` | people without an account may be invited | `false` |
| `Documents:External:SenderDomainVerified` | the operator ran `email domain` and found the domain protected; outside Development the start refuses `Enabled` without it | `false` |
| `Documents:External:InvitationDays` | how long an invitation is valid | 14 |
| `Documents:External:AccessAfterDecisionDays` | how long the documents stay open after the decision | 30 |
| `Documents:External:InvitationsPerOrganizationPerDay` | letters of one organization a day | 500 |
| `Documents:External:Period` | how often expired invitations are ended | 5 min |
| `RateLimits:ExternalInvitations` | invitations of one person a day | 50 |
| `RateLimits:ExternalCode` | codes tried from one address in 10 minutes | 30 |
| `Email:DkimSelector` | the DKIM selector `email domain` looks up | none |

Switching the feature off closes every invitation at once; the background work still ends them.

## Audit

In the organization's trail: `documents.external-invited`, `-resent`, `-revoked`, `-expired`, `-identified`,
`-identification-failed`, `-locked`, `-opened`, `-signed`, `-refused`. The invited person has no account, so the entry is the
system's and names the invitation. Addresses, numbers, reasons, codes and proofs are masked in the recorded changes; names are not.

## For the operator: SPF, DKIM and DMARC

Anybody can write any address into the sender's field. These DNS records let the recipient's mail server refuse a forgery; without
them an invitation to sign is an ideal pretext for phishing.

1. **SPF**: one TXT record at the domain of `Email:FromAddress`, naming the servers that send for it and ending with `-all`
   (`v=spf1 include:<your mail service> -all`). Two such records make both void.
2. **DKIM**: switch signing on at the mail server, publish its public key at `<selector>._domainkey.<domain>` (RSA of 2048 bits or
   more) and set `Email:DkimSelector`.
3. **DMARC**: a TXT record at `_dmarc.<domain>`: begin with `v=DMARC1; p=none; rua=mailto:<your mailbox>`, read the reports for two
   weeks, then `p=quarantine`, then `p=reject`. A policy `none` protects nobody.
4. Run `email domain`. It exits 1 while SPF or DMARC is missing, and calls the policy `none` weak.
5. Send a letter to a mailbox elsewhere and read its headers: `spf=pass`, `dkim=pass`, `dmarc=pass`. The command reads DNS only: it
   does not know whether the mail server really signs.
6. Set `Documents:External:SenderDomainVerified=true`, then `Enabled=true`.

Every letter's footer leads to `/about-emails`, which names the domain and the address of the site and what the cabinet never asks.

## Threat model

New entry points: the anonymous addresses above and the letters. New assets: the code (a bearer secret), the evidence of a proof,
the names, addresses and numbers of people outside the cabinet. New trust boundary: a principal that is no account.

| Threat | What stands against it |
| --- | --- |
| The letter is read or forwarded | the document opens only for a key with the numbers the author named |
| The code is guessed | 125 bits, 30 tries per address in 10 minutes, one answer for whatever is wrong |
| Another person's key | refused and counted: five lock the proof for an hour, twenty end the invitation; both audited |
| A colleague's key when only an EDRPOU code is named | accepted by design: the dialog tells the author |
| The visit reaches something else | `ExternalSurface`, no permission claims, its own organization only |
| The cabinet is used to mail strangers | limits per person and organization, three letters a day per invitation, off by default |
| A forged letter | SPF, DKIM, DMARC, the page about the letters, the advice to type the address oneself |

Residual risks:

- Whoever holds the code, without the key, learns the organization, and with keys of other people can lock the proof for an hour, end
  the invitation (the author sends another) or use the invitation's share of the relay.
- Whoever reads the mailbox also learns the sender and the number of the document.
- A restored backup of an organization may bring an ended invitation back; its code still opens nothing without the key.
- An organization whose database is not ready answers 503, which tells that its code exists.
- The author types the numbers: a mistake there lets the wrong key in or keeps the right one out.
- `/about-emails` helps only whoever opens the real site.

## Pitfalls

- Whatever reads `UserId` of a signature or a refusal must bear its absence: ask `InvitedName`.
- A new list of a route's participants must add `InvitedSigners`; a new check of "everybody has acted" too.
- The antiforgery token belongs to the identity: the client reads `/session` again after a code. `shared/api/client.ts` keeps a
  token the request brought itself, and a 401 of these addresses never ends the sign-in (`endsSignIn`).
- The library's worker gets its addresses from `SigningSources`; the steps of a signature are shared by `signAtDesk`.
- An invited person gets no reminders of deadlines; the author is told of the overdue as usual.
- The names and addresses of invited people belong to the document and stay with it; `IMemberTraces` erases accounts only.

## After merging

- Restore: the new package `DnsClient` changes the lock files; `THIRD-PARTY-NOTICES.md` should name it (Apache 2.0).
- Generate the migration, `schema.d.ts` and `docs/API.md`.
- Try the whole way with a real key: the proof, CAdES and PAdES appended after a member's signature, a key of an organization, a
  key of another person, and the certificate changed between the proof and the signature.
