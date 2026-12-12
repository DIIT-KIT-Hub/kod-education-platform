# Threat model — ODC (Кабінет організаційних документів)

What the cabinet protects, from whom, where the trust boundaries are and how each threat is met. Update it with every
change that adds an asset, an entry point or a trust boundary (a new external service, a new kind of file, a new way to
work across organizations), and review it before a release. Method: STRIDE per trust boundary; the mitigations name
the code and the tests that keep them.

## System

One ASP.NET Core application — a modular monolith ([architecture](ARCHITECTURE.md)): the host `src/ODC.Web` composes
the platform `src/ODC.Platform` and six modules `src/Modules/ODC.Modules.*` in one process — serves the REST API (`/api/v1`), a SignalR hub (`/api/v1/live`), images
(`/media`), the signing relay and the React client (`src/ODC.Client`). Data: a master PostgreSQL database (accounts,
the registry of organizations, shared catalogs, the platform's audit trail, the e-mail queue) and one database per
organization (structure, members, documents, news, chats, notifications, its audit trail). Private files are encrypted
on disk, a key per organization. Qualified electronic signatures are made in the browser by the IIT library in a Web
Worker; the server verifies every signature it stores.

## Assets

| Asset | Why it matters |
| --- | --- |
| Signers' private keys and their passwords | a stolen key signs anything in the owner's name (legal effect) |
| Documents, signatures, annulled signatures, the signing tool's kept files | integrity and confidentiality of an organization's records; non-repudiation |
| Accounts: password hashes, authenticator keys, recovery codes, refresh token families | taking over an account |
| Taxpayer numbers (РНОКПП) on the accounts | a personal identifier: kept only in the master database (not copied to the organizations), shown only on the account's administration page (`users.view` in its organizations), masked in the audit trail, never exported or logged; shown only to the person and to whoever may change the account as a whole (others see only whether there is one); the only tie of a signature to its owner: required to sign, unique per account, bound to it only by the owner's signature of the cabinet's challenge (the account, the number, a one-time code; `TaxNumberConfirmedAt`, a unique index over confirmed numbers); an administrator is refused a number only when it changes and an account they may see and manage holds it, so the card and a trial import (rate limited, `user-imports`) tell nothing of the accounts of other organizations, and an entered number nobody confirmed occupies nothing; a platform administrator enters their own in the profile |
| The IIT signing library (browser scripts, bundled trust list, native modules) | runs where the private key is (the worker) and decides ДСТУ signatures on the server: a changed file could steal keys or accept forged signatures |
| One organization's data (people, documents, chats, audit trail) | must never be seen or changed from another organization |
| Permissions and positions | privilege escalation |
| Secrets: Data Protection keys, the JWT signing key, organization database passwords, file keys, SMTP | each opens the assets above |
| Real signature samples (`Fixtures/signing-samples.enc`) and their key (`SIGNING_SAMPLES_KEY`) | the samples name their signer and taxpayer number: in git only encrypted (AES-256-GCM), the key only with the owner and in the secret of the GitHub environment `signing-samples`, which only runs of the protected branches' own code enter (a pull request — also from a branch of this repository, whose workflow its author could change — gets no key, and CI fails while the key is a repository secret: review R7-V01); every version of the archive stays in the history, so a leaked key opens all it encrypted (`docs/signing-samples.md`) |
| Audit trails | accountability; must not be altered by the application role, and must outlive a deleted organization (kept with the platform's key before its database is dropped) |
| Audit archives (`BackupRoot/audit`) | the entries an operator archived out of a trail: encrypted with the trail's key like backups, the only copy of those entries (a deleted organization's whole trail and its earlier archives are the platform's: encrypted again with the platform's key before its key goes — found by the organization's identifier in their names or, for older ones, by its key, under the lock `audit-archive` takes too; with several servers `BackupRoot` must be shared storage, `Organizations:BackupRootShared`) |
| The e-mail queue (`email_outbox`) | activation codes and invitations, encrypted with Data Protection; a lost row is a lost e-mail |
| Availability of each organization | one organization's failure must not stop the others |

## Actors

- **Anonymous visitor** — reaches only the sign-in, the activation, the client's page and the health words.
- **Member** — a person with positions in an organization; acts there with the permissions of their positions.
- **Guest** — a person of another organization a member admitted as a signer or a chat member; at most
  `documents.view`, `documents.sign`, `chats.use`, `news.view` there, and data rules narrow what they see. A guest
  admits nobody and finds only the people of their chats (or one person by the whole e-mail address). A reader who
  reacts to or comments on the news of the whole cabinet, and a person who left (out of the organization's group and
  one-to-one chats, their admissions there ended), keep only `news.view`.
- **Former member** — a person who left an organization and was let in again as a guest: only what a member admitted
  them to after they left (`Member.LeftAt`, `DocumentSigner.AdmittedAt`); nothing they wrote or signed as a member.
- **Organization administrator** — administration permissions scoped to the organizations of their positions.
- **Platform administrator** (`administration.all`) — every permission everywhere; their work in an organization they do
  not belong to is audited twice.
- **Operator** — runs the server, PostgreSQL and the operator commands (`migrate`, `backup`, `restore`,
  `rotate-passwords`, `trust-list`, `audit-archive`); holds the production secrets.
- **External attacker** — on the network, with a malicious page in the same browser, or with a stolen password.
- **Malicious insider** — a legitimate user of one organization who tries to reach another one or more rights.

## Trust boundaries

```
 Browser main thread ──postMessage──▶ Signing Web Worker (keys, passwords; IIT library)
        │  └─window.postMessage──▶ IIT browser extension ──native messaging──▶ IIT web library on the computer
        │                           (hardware tokens: PIN, the key stays on the carrier; OCSP / TSP / CMP straight from the computer)
        │  HTTPS, __Host- cookies, X-CSRF-TOKEN                     │ OCSP / TSP / CMP through the relay
        ▼                                                           ▼
 ODC.Web ── /api/v1, /api/v1/live, /media ◀───────────── /api/v1/eusign/proxy ──▶ CA servers (allow-list, public IPs)
   │ master role             │ <org>_app role (per organization)  │ files (AES-256-GCM, key per organization)
   ▼                         ▼                                    ▼
 Master database        Organization databases             App_Data/storage (orgs/<code>/…, platform/…)
   │                                                        SMTP server ◀── e-mail outbox (encrypted rows)
 Operator commands (owner roles, pg_dump/pg_restore, backups encrypted with the organization's key)
```

## Threats and mitigations

### Tenancy (one organization must not reach another)

| Threat | Mitigation | Kept by |
| --- | --- | --- |
| A request reads or changes another organization's data by its identifier | every request works in one organization (`OrganizationMiddleware` → `OrganizationContext`), `OrganizationDbContext` opens only that database; another organization's identifier is simply absent (404); no organization → 409 `no_organization` (fail closed) | `IsolationMatrixTests` (generated from every endpoint), `OrganizationLifecycleTests`, `TenancyArchitectureTests` |
| A compromised application role reaches another database | a login role per database (`<db>_app`, data only, no DDL), `CONNECT` revoked from `PUBLIC`, passwords of 256 bits encrypted per organization | `OrganizationDatabaseTests`, `docs/ORGANIZATION-DATABASES.md` |
| A storage key of another organization opens its files | files under `orgs/<code>/`, encrypted with that organization's key, the organization taken from the unit of work | `FileStorageTests` |
| Permissions of one organization used in another | the token carries the union, `OrganizationMiddleware` replaces the permission claims with those of the chosen organization; guests get a fixed narrow set | `UserSecurityTests`, `CrossOrganizationTests` |
| A hub call or background work runs in the wrong organization | `OrganizationHubFilter` enters the organization of the connection, server work uses `OrganizationScopes.RunAsync` | `TenancyArchitectureTests`, isolation matrix (hub) |
| One organization's database down or behind stops everyone | walks across organizations skip and log a failing one; decisions that need every organization answer 503 | `ResilienceTests` |
| A guest uses an admission to reach other work of the organization (its directory, chats of others, comments of its own news, objects named in a body) | data rules per guest: the documents a member put them on, the chats they are in, the people of those chats; every identifier in a body is checked against what the person takes part in where it exists | `IsolationMatrixTests` (a guest of the fund; identifiers in bodies where they exist), `CrossOrganizationTests` (the people picker of a guest over HTTP), `ChatTests` |
| A person who left keeps reaching their former work through a new admission | the departure is recorded with its event in one save and ends the admissions of that organization; a former member sees, signs and changes only what they were admitted to after leaving; only putting them on a route (again) admits them — saving a draft that still names them does not (review R2-Q02) | `FormerMemberAccessTests`, `IsolationMatrixTests` (the former member) |
| A dropped browser connection leaves an organization half created, or two servers create it at once | the request only registers it; a background service finishes it step by step under an advisory lock per organization, a start finishes an interrupted one with the stored choice of the root, a failure removes everything and is audited | `OrganizationLifecycleTests`, `OrganizationDomainTests` |
| Deleting an organization destroys the evidence of what was done in it | its audit trail is exported (encrypted with the platform's key) and the export audited before the database is dropped; the operator's earlier archives of its trail are encrypted again with the platform's key (read back first) before the organization's key goes; a deletion cut off by its client or a proxy is finished by the background work under a lock per organization | `OrganizationLifecycleTests`, `AuditArchiveTests` |
| The connections of all servers exhaust PostgreSQL (`max_connections`) | the master's and the log's pools are limited (`Database:MaxPoolSize`, `Database:LogsMaxPoolSize`, validated at the start) like each organization's; the start warns when the servers' pools and the migrator together exceed the server's connections | `SettingsValidationTests` |
| Files written by another account (root running a command) that the service cannot read or replace later | the start and every operator command refuse to run on Unix as an account that does not own the data folders (`App_Data`, private files, backups, the log), unless `ODC_ALLOW_OTHER_ACCOUNT=true` | `OperatorCommandTests` |

### Identity and sessions

| Threat | Mitigation | Kept by |
| --- | --- | --- |
| Password guessing, credential stuffing | 12–128 characters, breached-password check, every attempt reserved before hashing (parallel requests cannot pass a limit together), counted under Identity's normalization of the address, throttle per address and client with doubling delays, new devices locked after 30 failures an hour and again on every further one while the owner's known device (device cookie) keeps signing in, judged by its own ten failures over the cookie's life only, mandatory TOTP 2FA (single-use codes, a single-use pending sign-in, every code reserved atomically on the account before it is checked: five per lockout however many pending sign-ins run in parallel; every further lock twice as long up to a day, the owner told by e-mail at most once an hour, the count on the user card) | `IdentityServiceTests`, `RateLimitTests`, `SignInThrottleTests`, `SignInGuardTests`, `SignInTests` |
| Account enumeration | same answers, limits and timing for every address (sign-in, activation with a minimum duration): an unknown address, an account with a password, a blocked, paused, long-code or just activated one answer alike, and the activation leaves the address's limits as they were | `AccountActivationTests` |
| Guessing activation codes in parallel | every check reserved under the address's lock before the code is compared, a right code giving the reservation back: parallel guesses compare no more codes than the request's and the account's limits | `AccountActivationTests` |
| A stranger locking the owner out of the activation | wrong codes only pause the account for a while, the ceiling switches it to long (60-bit) codes instead of blocking it, another browser's request has attempts of its own and is opened by the e-mailed code, and codes are budgeted per network under a higher ceiling per address, so one network cannot use up the owner's codes | `AccountActivationTests`, `ActivationTests` |
| Temporary passwords intercepted | none exist: accounts start without a password and are activated by an e-mailed code bound to the browser (nonce cookie) | `AccountActivationTests`, `ActivationTests` |
| Stolen tokens (XSS, network) | tokens only in `__Host-` `HttpOnly` `Secure` `SameSite` cookies; ES256 with fixed `typ`/`iss`/`aud`/`kid`; access tokens live 5 minutes; refresh tokens rotate and reuse revokes the family; strict CSP | `JwtTokenTests`, `RefreshTokenRotationTests` |
| A revoked sign-in keeps working | a changed security stamp stops every family; changing requests check the family; SignalR closes at token expiry | `SessionTests` |
| CSRF | antiforgery token bound to the identity on every state-changing endpoint | `EndpointSecurityTests` |
| An authenticator replaced with a stolen password | the new key is a draft until the first right code; e-mail change needs a current code and tells the old address | `SignInTests` |

### Authorization

| Threat | Mitigation | Kept by |
| --- | --- | --- |
| An endpoint without a check | deny by default (fallback policy), every request type names its permission or why it needs none | `EndpointSecurityTests`, `ModuleArchitectureTests` |
| A module reaches another module's data around its rules | a module is an assembly that references only the platform and other modules' contracts: another module's entities, sets and internals do not compile; the platform references no module | `ModuleArchitectureTests` (project and assembly references, `InternalsVisibleTo` only for tests) |
| Privilege escalation through roles or imports | no role with more rights than the administrator's without `roles.manage`; platform-wide permissions only from `roles.manage` holders; scoped administration | `ScopedAdministrationTests`, `OrganizationBoundaryTests` |
| An account shared with another organization changed by a local administrator | such an account changes as a whole only by a platform administrator; the user card offers only what the commands allow, and the import counts what an account holds in every organization | `OrganizationBoundaryTests`, `ScopedAdministrationTests` |
| Two administrators create roles of one name at the same moment | unique indexes on the role's code and normalized name; the lost race answers 409 | `RoleAndAuditTests` |

### Signing

| Threat | Mitigation | Kept by |
| --- | --- | --- |
| The private key or its password leaks to the server or the page | they go only into the Web Worker; the server receives the finished signature file only | `src/ODC.Client/src/shared/signing`, `SigningWizard.test.tsx` |
| A key on a hardware token: its PIN, the IIT EndUser library on the page, the IIT extension and the native library on the computer (a new trust boundary, accepted by the owner on 2026-12-11) | the key never leaves the carrier and the PIN goes only to the native library through the extension (never to the server, the field is cleared at once); the EndUser library (`wwwroot/lib/eusign/web/euscp.enduser.js`) is pinned in `Native/iit/manifest.json` and runs only with that SHA-256 as its `<script integrity>`; the page's CSP is unchanged (`script-src 'self'`: the library's fallback to the sign agent on `localhost:8083` is refused, so the client starts it only once the extension's marker is on the page); replies of the extension posted by another window are dropped before the library sees them (it checks only a `sender` field); every call has a time limit; the native library contacts the providers (CMP, OCSP, TSP) from the user's computer, outside the relay, and keeps its settings there; the server verifies the signature like any other, so a spoofed or tampered answer can only fail a signing, never store a forged one | `token.test.ts`, `TokenKeyFields.test.tsx`, `SigningWizard.test.tsx`, `IitManifestTests` |
| Forged or arbitrary bytes accepted as a signature | the server verifies every signature: container, exactly one new signer over the registered bytes, qualified certificate of that person, chain to the trust list, time from a trusted time-stamp; unverifiable formats refused in every environment | `DocumentSignatureVerifierTests`, `SignatureVerificationTests` |
| A signer signs a different file than registered | the browser checks the SHA-256 before signing; the server checks the bytes | `previousVersion.test.ts`, verifier tests |
| A signed PDF whose incremental update changes what the signed version shows (shadow attacks: a redefined object, a hidden or second definition the cross-reference points at, `#xx`-escaped names, duplicate keys, another `/Root`, XFA or `/NeedAppearances`, a dangling reference defined later, a visible signature widget drawn over the page — the "sneaky signature") | `PdfIncrement` reads the signed version and the update through their cross-references as a viewer does (every object of the update listed exactly where it stands, nothing outside the table, nothing older, nothing freed; names decoded, duplicate keys refused) and compares them object by object: only the signature, its invisible field and widget, the form's fields and flags, the page's annotations, `/DSS` and the document information may change; after the signed bytes only B-LT validation data and B-LTA document time-stamps, each under the same rules, their RFC 3161 tokens verified over the bytes they cover and their authority chained to the trust list (`signature_timestamp`, `signature_timestamp_untrusted`) | `PdfIncrementTests`, `DocumentSignatureVerifierTests` |
| A signer's browser appends a signature to, or the signing tool calls valid, a signed PDF changed after its newest signature (a definition hidden in another stream's data, a second definition the cross-reference does not list, a signature dictionary only a text search finds) | the worker reads the PDF through its cross-reference as a viewer does (`pdfStructure.ts`, `pdfSignatures.ts`: tables, cross-reference and object streams, hybrid files; every object after the signed bytes listed exactly where it stands; the server's long-term rules; the library's count must agree) within the server's limits and a deadline; a structure it cannot read is never signed on and the verification shows a warning instead of «Підписи дійсні»; the server checks every signature again | `pdfSignatures.test.ts`, `previousVersion.test.ts`, `SigningPages.test.tsx` |
| A hostile PDF that exhausts the server (300 000 nested arrays overflowed the stack and killed the process; a Flate bomb in an object or cross-reference stream; millions of objects; a burst of such uploads) | a reader without recursion within `PdfLimits` (depth, items, values, objects, sections, inflated bytes per stream and per check, a deadline): 400 `signature_unreadable`, never a crash; `PdfInspection` runs a bounded number of checks at once and answers 503 `signature_busy` after its queue wait | `PdfIncrementTests`, `HostilePdfTests` (both upload paths over HTTP) |
| A namesake's key signs for another person, or one key signs for two accounts | the certificate must carry the taxpayer number of the signer's account (the name decides nothing; a certificate without one is refused); nobody signs without a number on the account (403 `tax_number_required`, before the key is read); a number belongs to one account: only an enveloped CAdES signature of the cabinet's challenge (a Data Protection token of the account, the number and a nonce, ten minutes) made with a key carrying it binds it (`ConfirmTaxNumber`, `SignerTaxNumbers.ConfirmAsync`, `ix_users_confirmed_tax_number`; 409 `tax_number_taken` when another account confirmed it), and a document signature or a kept file needs a confirmed number (409 `tax_number_unconfirmed`) | `DocumentSignatureVerifierTests`, `DocumentSigningTests`, `TaxNumberConfirmationTests`, `SignedFileTests`, `ScopedAdministrationTests`, `UserImportTests`, `SignatureVerificationTests` (integration) |
| A person binds another person's number to their own account by sending a signature the owner made elsewhere (a document signed in another system, a file shared with them) | a document signature or a kept file binds nothing and requires a confirmed number; the binding signature covers the cabinet's challenge naming the account, the number and a one-time code, issued to that account and good for ten minutes, so a signature made for anything else does not confirm (review R2-V01); a refusal of a signature under an unconfirmed number never says whether another account holds it | `TaxNumberConfirmationTests`, `SignatureVerificationTests` (integration) |
| An organization's administrator learns whose a taxpayer number is in another organization (trying it on a card or in trial imports), or occupies another person's number before they sign | the user editor and the import refuse a number only for the accounts the administrator may see and manage (a platform administrator: every account); imports and their trial runs are limited per person (`user-imports`, 20 an hour); only a changed number is checked, with the same reads whoever holds it (reviews R2-V02, R2-V03); the number is bound to an account only by its owner's signature of the challenge (reviews R2-Q01, R2-V01) | `ScopedAdministrationTests`, `DocumentSigningTests` |
| A changed IIT library (a script given to browsers that reads keys, a native module that accepts forged ДСТУ signatures) | `Native/iit/manifest.json` pins the SHA-256 of every file; the worker fetches each script, checks its hash against the one built into the client and runs it only from a `blob:` address under a worker CSP of its own (`script-src blob:`, `connect-src 'self'`); the server refuses native modules that are not exactly the release and reports changed browser files (`/health/ready` degraded) | `IitManifestTests`, `IitSignatureVerifierTests`, `libraryIntegrity.test.ts`, `SecurityTests` |
| The native library's answer read at a wrong offset (a signer's serial taken from another field) | `EU_SIGN_INFO` mirrored by a packed struct whose size and offsets follow the vendor's binding | `IitSignInfoLayoutTests` |
| Lost or overwritten signatures in parallel routes | a signing turn, `xmin` concurrency, signatures only over the latest version | `DocumentSigningTests` |
| The relay used as an open proxy or to reach the internal network (SSRF) | signed-in users with the antiforgery token, hosts of the trust list or `Signing:AllowedHosts` only, configured ports, public addresses only after resolution, size limits, timeouts, rate limit | `SigningProxyTests` |
| The signing tool's kept files read by others or filling the disk | nothing is uploaded unless the user chooses to keep a copy (after the key is released); only the owner lists, downloads and deletes them (404 otherwise), encrypted with the organization's key; only a signature the server verified as the signer's is kept (several files outside XAdES and ASiC-E, another person's or a broken one are refused; each file of a XAdES or ASiC-E checked by its reference), so the store is no free file hosting; space reserved under a lock before any work, so parallel saves cannot pass the quotas per person and organization; every size limit from one setting; copies of people who left deleted after the retention | `SignedFileTests`, `SignedFileLimitsTests`, `IsolationMatrixTests`, integration `SignedFileTests` |
| The signing tool starving document signing (memory, the IIT library) | saves per person limited (429), a server-wide lane holds at most a few saves in memory (503 `signing_busy`), uploads read once without copies; DSTU checks of the tool take the IIT library only while no document signature waits, and the library's OCSP request is a separate turn | `SignedFileTests`, `IitGateTests`, `SignedFileLimitsTests` |
| A tampered trust list (a root of the attacker's, a server of the attacker's for the relay and the IIT library to contact) | downloaded straight from the vendor (no system proxy, public addresses only) and validated before an atomic replacement, else the previous one stays; a list that brings a CA certificate or a server of a provider nobody trusted before (not in the shipped copy, the current list or the approved ones) is held until the operator compares the fingerprints and servers and approves it (`trust-list approve TAG`, the tag covering both files; audited in the same save), and the readiness check is degraded meanwhile; the approvals live in the master database (`trust_list_approvals`), so one decision holds for every server and none trusts on its own file (review R3-T06); the browser hands the IIT library (the worker's and the token page's) only a list whose SHA-256 is the entity tag the server sent with it, the digest of the list the server approved and serves (`shared/signing/trustList.ts`, review R6-V02) — integrity of the way from the server, not a second approval: a server that serves another list is out of reach of any check in the browser | `TrustListRefreshTests`, `OperatorCommandTests`, `trustList.test.ts`, `token.test.ts`, `SigningProxyTests` |
| An appended CMS signature that quietly drops or replaces an earlier signer's unsigned data (its signature time-stamp, CAdES-C/X Long validation data, a counter-signature) or a certificate of the previous version | every earlier signer must stay with its whole encoding, and every certificate and revocation entry of the previous version must stay (`CmsParts`); every earlier XAdES signature of an ASiC container stays whole; else 400 `signature_chain` (review H2) | `DocumentSignatureVerifierTests`, `XadesSignatureTests` |
| Hostile XML that exhausts the server (a huge or deeply nested file, millions of nodes, thousands of references resolved by walking the whole document each, canonicalization of gigabytes, hundreds of references to one huge base64 object, a burst of such uploads) | `XadesDocument` reads every XML (XAdES file, ASiC signatures file and manifest, an enveloped signature's document) without DTDs, entities or resolver within `XadesLimits` (characters, nodes, depth 64, references, objects and certificates per signature, a deadline per stage) and indexes the identifiers once: 400 `signature_unreadable`; every byte the transforms and digests process — base64 decoded, canonicalized, hashed, the earlier signatures of an appended container compared — counts toward `MaxProcessedBytes` (256 MB plus eight times the signed files) and the clock is read at every step (review R3-V02); two references to one element are refused, a reference of the signed properties' type to anything else fails before its target is processed, and an object is decoded once; `XadesInspection` runs a bounded number of checks at once and answers 503 `signature_busy` after its queue wait (review R3-Q03) | `XadesSignatureTests`, `DocumentSignatureVerifierTests` |
| An earlier XAdES signature of an appended ASiC container changed in a way XML reads as the same (quotes, white space in a tag, a character reference) | the earlier signatures are compared by the SHA-256 of their markup as the files write it, decoded strictly (UTF-8, UTF-16 with its byte order mark), never re-serialized; a previous signatures file kept as it is is not read again (review R3-V03) | `XadesSignatureTests` |
| The IIT library on the server connecting by itself to an address from input (a certificate's OCSP address, a provider's access point: SSRF from inside the library) | the library runs offline: no OCSP, no downloads, signatures verified with the store's certificates only; only a revocation check (`Signing:CheckRevocation`) puts it online for that one call, under the gate, and only when every server it would ask — the issuer's access point of the trust list and the OCSP addresses the certificate names — is a plain host name (no scheme, credentials, port or query: `IitSignatureVerifier.AccessPoint`) whose every address, resolved with a time limit, is public (`PublicAddresses`); otherwise the status is unknown and the signature is refused (review R3-V04) | `IitSignatureVerifierTests` |

### Events between modules (transactional outbox)

Integration events (`documents.signing-progressed`, `communication.*`, `people.left-organization`,
`organizations.guests-admitted`) are rows of `outbox_messages` in the database the change was saved to (the master or
the organization's), delivered by the request and, for what is left, by `OutboxDispatcher`.

| Threat | Mitigation | Kept by |
| --- | --- | --- |
| A crash between the change and its reaction loses a notification, a support e-mail or a guest's participation | the event is written in the same save as the change and delivered again until it succeeds | `OutboxTests`, `OutboxDeliveryTests` |
| A retried message repeats a reaction (two notifications, two e-mails) | `inbox_messages` records each handler that finished a message, for as long as the message is kept (review R4-W04); a retry, the operator's too, runs only the others | `OutboxTests` |
| A reaction runs in the wrong organization or as the wrong person | the dispatcher delivers an organization's messages in a scope of that organization; handlers get only what the event carries (no current user, no HTTP context), and every scope a handler opens in another organization acts as the system too, even when the request delivers it (review R4-Q05) | `OrganizationScopesTests`, `OutboxTests` (`Reactions_to_integration_events_depend_on_nothing_of_the_request`), `OutboxDeliveryTests` |
| A poisoned or unknown message blocks delivery or is silently dropped | a failing message waits with growing pauses and is dead after 10 attempts (logged, `/health/ready` degraded); an unknown name counts as a failed attempt; a batch's first message is fetched with its page, so a page of its other messages never postpones it for ever; the operator lists, retries or discards dead messages with `outbox` (audited, no payload shown) | `OutboxTests` |
| Event payloads expose personal data | payloads carry identifiers and short facts, stay in the database of their organization (encrypted backups as any data), processed rows are deleted after 7 days and dead ones after 30 | `OutboxDispatcher` cleanup, `OutboxTests` |
| Two servers deliver the same message at once | a PostgreSQL advisory lock per database for the dispatcher; the handlers bear a second delivery themselves (the inbox only keeps a retry from repeating a handler that already succeeded, review R4-T06): what they write elsewhere is keyed by the message (`DeliveredMessage.Id`), and a unique index `(origin_id, user_id, kind)` keeps one notification per message and recipient even when two deliveries race | `OutboxTests` (another server's lock), `NotificationTests` |
| A failing reaction corrupts the delivery of others (a cleared change tracker, a failed save) | every handler runs in a scope of its own; the bookkeeping lives in a context of its own, saved per message | `OutboxTests` |
| Someone who left an organization keeps hearing of its documents and chats | the recipients of a notification about an organization are its members and admitted guests at the moment of delivery, live messages included; of a document only who sees it (a former member let in again hears nothing of the routes of their membership, review R2-T02); a departure delivered late takes them out of the chats they joined before it, not of those a member let them into since (review R2-Q04) | `NotificationTests`, `FormerMemberAccessTests`, `ChatTests` |
| A reaction's changes escape the audit | every save of a reaction is audited as the system, naming the event | `OutboxTests`, `AuditChangesTests` |

### Files, images and input

| Threat | Mitigation | Kept by |
| --- | --- | --- |
| Malicious uploads (renamed executables, zip bombs, decompression bombs) | content signatures per extension, XLSX package checks, image limits (megapixels, encodings, deadline) and re-encoding to AVIF without metadata | `UploadSafetyTests` |
| Stored XSS in news, chats, Markdown | allow-list sanitizer, no raw HTML in Markdown, strict CSP without inline scripts | `RichTextSanitizerTests`, `SecurityTests` |
| CSV formula injection | formulas neutralized in exports | `UserSpreadsheetTests` |
| Files read from the disk directly | private files outside `wwwroot`, encrypted per organization (AES-256-GCM, a key per file by HKDF bound to its storage key) | `FileStorageTests` |

### Operations

| Threat | Mitigation | Kept by |
| --- | --- | --- |
| Secrets in the repository | user secrets in development, files outside the repository in production, `.gitignore`, secret scanning with push protection | `SECURITY.md` |
| A release that cannot migrate the installed databases | the released migrations only grow and keep their files byte for byte: `MigrationListTests` and the CI gate judging every transition of a pull request and of a push (never cancelled) against its base; a squash only with the record of that very transition and its upgrade path; a database a newer or pre-squash version migrated stops the start unchanged (`KnownMigrations`) | `MigrationListTests`, `migration-list-gate.mjs`, `OrganizationDatabaseTests` |
| Development settings in production | settings validated at start (https site address, no demo data, no `.local` administrator, Data Protection certificate) | `SettingsValidationTests`, `ProductionTests` |
| Backups leaking data | `pg_dump` encrypted with the organization's key, files already encrypted, restore only into a suspended organization after a full check | `OrganizationDatabaseTests` |
| Personal data in logs | no e-mail addresses in logs; audit details without document contents; the request log keeps no text of a request (`RequestValues`) | review rule (`CLAUDE.md`), `RequestLoggingTests` |
| The audit trail is erased or rewritten (a bug, a compromised application role) | the trigger `audit_entries_append_only` in the master and every organization refuses updates, truncation and deletions, except deleting entries older than the moment of an `audit.archived` entry of the same transaction, and only by a member of the table owner's role (an organization's `_owner`, the master's own account: a forged `audit.archived` row inserted by the application role opens nothing) — which only the operator's `audit-archive` does after the encrypted export was read back and compared; the application role has no `UPDATE`/`DELETE` on an organization's trail at all; migrations write the trigger's SQL out instead of reading the application's constant. **Residual (review R5-Q05, sixth round):** the trigger stops the application role of an organization, not the owner of a database: an organization's `_owner` and the administration account (a member of it) can still delete with a forged `audit.archived` entry, and in the **master** the application itself connects as the table's owner, so a compromised application can erase the platform's trail the same way. The trail is append-only against the application only in the organizations' databases; the master needs a role of its own for the application (as the organizations have) to close it, and until then the platform's trail is as trustworthy as the master's account. | `AuditArchiveTests`, `OrganizationLifecycleTests` |
| An e-mail is lost in a restart, or sent twice | the message is stored in `email_outbox` before the request answers (in the same save as the change where there is one); memory only wakes the sender; each outcome is saved as the server answers, untried messages are given back at once, a batch stops before its lease runs out; an e-mail sent again keeps its `Message-ID`, and a reaction delivered again queues nothing new | `EmailTests` |
| Secrets in the audit trail's record of changes | the entities before and after are readable by `audit.view`: secrets are left out or masked (`[AuditIgnore]`, `[AuditMask]`, Identity's hash and stamp, the tables of tokens and keys) | `AuditChangesTests` |
| Vulnerable dependencies | CI lists vulnerable NuGet packages, `pnpm audit --prod`, CodeQL gate (exceptions name one finding: rule, file, line, its text), Dependabot with a cooldown; the runtime is pinned to 11.0.1 or newer (CI's runtime gate, and a host outside Development refuses an older one: `RuntimeVersion`) | `.github/workflows/ci.yml` |

## Residual risks and assumptions

- An issued access token keeps reading for up to 5 minutes after revocation (changes are refused at once).
- The sign-in throttle and the rate limits live in the memory of one server; several servers need a shared store.
- SignalR with several servers needs a backplane; without it a user connected to another server misses live events
  (data stays correct through REST).
- The participations of guests are written through the outbox (`organizations.guests-admitted`); the news index of the
  master has none: a crash between two saves hides a news item until the next start rebuilds the index, never shows
  what should not be seen.
- A reaction runs at least once per handler: a handler that fails after its own save runs again on the retry.
- The IIT libraries are vendor binaries trusted as delivered: the manifest proves that the files are the release the
  repository reviewed, not that the release is sound. A browser fetches the scripts and runs them a moment later, so a
  file changed between the two cannot run (the blob holds the checked bytes), but a server that serves a different
  client (the built hashes) is out of reach of any check in the browser. A real ДСТУ signature is checked by
  `DstuSampleTests` only once a person signed its sample with a qualified key. Where the browser files come from is
  recorded (`Native/iit/provenance.json`: the ID.GOV.UA sign widget's files with their SHA-256) and
  `tools/IitProvenance/verify.mjs` rebuilds them from there (review R7-V06), but IIT publishes no JavaScript
  distribution of its own: that is a copy of the state's widget, not the vendor's signed release.
- The IIT library on the server checks a certificate's status online when `Signing:CheckRevocation` is on: the
  addresses are checked as it is put online, but the library resolves the name again itself, so a DNS answer that
  changes between the two (rebinding) is not ruled out; the addresses come only from the trust list the operator
  approved and from certificates issued by its CAs.
- People without a taxpayer number (a religious refusal of the РНОКПП) cannot sign in the cabinet.
- The operator, PostgreSQL superusers and anyone with the Data Protection keys can read everything; the platform
  administrator sees every organization (audited in both trails).
- The browser and its extensions are trusted while the user signs; a compromised device can misuse a key it reads.
