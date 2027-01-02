# CLAUDE.md — ODC.Platform.UnitTests

The tests of `ODC.Platform` and of the shared kernel it is built on. The folders mirror the platform's: `Messaging/`,
`Endpoints/`, `Security/`, `Shared/` and `Infrastructure/<area>/`. The commands, the PostgreSQL databases, the helpers
and the rules every test project shares are in `tests/CLAUDE.md`.

```bash
dotnet build tests/ODC.Platform.UnitTests/ODC.Platform.UnitTests.csproj -c Lead -v q -nologo -p:SkipClientBuild=true
dotnet test tests/ODC.Platform.UnitTests -c Lead --no-build
```

## What is tested

- the permission every request names (`RequiredPermissionsTests`: OPS-10) and the pipeline (`DomainEventTests`: events delivered once and only after success, failures isolated, reactions raising
  events, nested requests, delivery not cancelled with the request);
- the transactional outbox on **PostgreSQL** (`OutboxTests`: written with the change, delivered once by the request, a
  failed handler retried alone after its pause, a request that failed after its save delivered after the grace, dead
  after ten failures, a late delivery naming the trace of its change, sampled or not (R4-D04), a handler that always fails and clears its change tracker counted, paused and dead while newer
  messages still go, a cancellation no failed attempt, the dispatcher's plan and its sweep, an organization whose visit
  failed visited again after a period (review R4-Q07), the messages waiting for an admission postponed in one save
  (R4-V07), a discarded message's error kept out of the organization's trail but for the exception's name (R4-W05), the
  reactions audited as the system, the turns of one process in a database (`OutboxGateTests`: a wait costs no connection and one that ran out takes no
  turn later), an unknown event name, a payload that cannot be read and a reaction that cannot be
  created counted as failed attempts, the delivered message known to its handlers, a batch's first message fetched with
  a page of its other messages, the operator's list, retry and discard of dead messages (audited; a retry weeks later
  runs only the reactions that had not had it), cleanup, another server's lock, every integration event named and
  round-tripping its JSON, no reaction depending on `ICurrentUser`);
- JWT tokens (the listed claims only, the change of the signing key; `JwtForgeryTests`: every token the standards refuse,
  written by hand, RS256 beside ES256, what a start tells of the key: docs/JWT-CONFORMANCE.md;
  `JwtHardwareKeyTests`: the code of a key in hardware on the system's software store — `SoftwareKeyStore` —, never on a
  real HSM or TPM, and a silent one asked by one request at a time, R1-D07) and refresh rotation on **PostgreSQL**
  (`RefreshTokenRotationTests`: a family rotated while it ends, idle time moved only by activity, a copied token reported
  once, what a read remembers of a sign-in, a sign-in bound to its device renewed by its key alone and its cookie coming alone from elsewhere reported once, R1-D06; `DeviceProofTests`: the proofs, challenges and headers of that binding, a text that is no Unicode, R1-D05; a family begun and bound again only
  under the stamp the account has and the request knew — review R1-Z01 —, or when it is bound to it already — R1-A03; too
  many renewals put off, forged tokens uncounted, a reuse still revoking — PIPE-03) and the encrypted cookies
  (`TokenCookiesTests`: the largest one within 4096 bytes, each read in its own cookie alone);
- `StoredAddressesTests` (one key for every spelling of an address — `EmailLookupNormalizer` —, the start rewriting the
  addresses kept before the rule once, audited and copied to the members, what it cannot rewrite left, counted and never
  named: review R1-Z04);
- TOTP/token protection, the key of the platform's files (`PlatformKeyTests`: created and audited only when nothing
  shows one existed — a platform file, an archive of the platform or of a deleted organization, an image or a module's
  row refuse it with `PlatformKeyMissingException`, review R5-V07; a key declared lost moves its files and archives
  aside, forgets their rows, is audited and followed by a new key, and nothing happens while the key exists, review
  R5-Y01);
- the change of the files' keys on **PostgreSQL** (`FileKeyRotationTests`: online, cut off and gone on, the previous key kept
  while a file needs it: audit DB-12) and what opens a backup of the platform (`PlatformBackupTests`: DB-06);
- durable renames (`DurableMovesTests`: files and folders moved on every system, a folder synchronized on Unix — a
  missing one or a file an error — and nothing on Windows, review R5-V06; new private folders with their parents, a
  whole tree, only a file system that cannot do it forgiven — R5-Y07; the `O_DIRECTORY` flags of this system and
  processor, reviews R5-Y07, R7-Y06);
- the files that are only added to (`DurableLinesTests`: a cut-off end removed and told, only the last lines of a long file
  compared, only a file in use tried again: reviews R5-D04, R5-D07, R5-C07);
- file and image storage on a temporary folder (a folder per organization, the encrypted format bound to the storage
  key and naming its key, `ODC1` refused, `ODC2` read, another organization's key, ranges, a cut file), the room for files
  (`StorageQuotaTests`: parallel uploads never pass a quota; `StorageSpaceTests`: the reserve of the disk — RATE-01),
  the sweep of images without a row over successive rounds (`MediaSweepTests`; the other categories: `StoredFileOrphanTests` of
  Documents);
- the malware scan (`UploadScanTests`, `ClamAvScannerTests`, `SignatureAgeTests`) and the scheduled
  backups (`BackupScheduleTests`, `BackupServiceTests`);
- the private files in an object storage (`BlobStoreTests`: what the folder and `S3BlobStore` both promise, on
  `FakeObjectStorage`, a storage in memory under the SDK's real client; `ObjectStorageTests`: encryption, a changed key, a backup
  of either store restored into the other, a replacement cut off at every step, deletion by prefix, `storage copy`;
  `StorageClaimTests`: the mark of the cabinet at work refuses a restore elsewhere, R5-E01); nothing
  checks a signature or a real MinIO or Ceph;
- the report service (`Infrastructure/Reporting`: `ReportPdfTests`, `ReportWorkbookTests`, `ReportCsvTests`,
  `ReportWriterTests` — the lane, the page limit, the log that names nobody; `ODC_REPORT_SAMPLES=<folder>` writes sample
  files —, `ReportFactListTests`);
- reading a table of a person (`Infrastructure/Spreadsheets`: `TableReaderTests` on the leaf library (WEB-01, hidden data,
  unpacked size), `LocalTableReaderTests`, `RemoteTableReaderTests` against a stand-in service, `TableFrameTests`,
  `SpreadsheetTextTests`);
- the image processor (`FairImageProcessorTests`: one person works one image at a time, waits in a line of their own,
  the overflow is refused at once, another person is served meanwhile, a photo counts apart, the server's own work is
  not limited, a place is given back when the work fails);
- the e-mail outbox and the sender (stored with the change or before the request answers, nothing in memory, a discarded
  message not written by the next save, the sender woken only after the commit of a transaction the caller opened; the notices of an e-mail change and a password reset written by the save of the
  change — `RealEmailOutbox` records what each save of the master writes —; the pickup folder; a plain SMTP server on
  this machine: sent, refused for now and kept, refused for good and kept dead, a full mailbox kept, a refusal of the
  cabinet's own sender, a failed sign-in or a server that cannot be reached counting an attempt only for the message it
  met while the rest waits without one and no session opens before then, but a session that delivered a message pausing
  nothing (the rest due again at once), a recipient refused with a protocol code (Postfix's `504 5.5.2`) dead alone
  while the other mail goes, a temporary refusal of the sender counting an attempt only for the message it met (review
  R4-Y03), a server that closes the session with a 421 or after a refusal costing the next message nothing
  (`FakeSmtpServer`: `closing@…`, `dropped@…`), the operator's resume of the waiting e-mails and a retry noticed by a
  running sender in its pause (R4-X05), a sender address that is none killing no message (R4-X06), a reaction listing
  its recipients in another order queuing nothing twice (R4-V02), an address MailKit's SMTPUTF8 check refuses dead alone
  while the rest goes and nothing waits (review R4-Y01: `FakeSmtpServer.Utf8`), the same refusal for several recipients
  of a session kept as the server refusing the cabinet while one amid accepted ones is the recipient's, an unreadable
  message kept dead, a refusal for good with which the server closed a session that had delivered nothing tried again
  (after a delivery the recipient's: review R4-A02), failures of single messages sharing one session (R4-Z04), a round
  claiming no more than a batch whatever the plan (R4-A03), a pause ended by its time or the operator's sign alone, on
  every server and whatever the clocks say (R4-A01), after a refusal for good that closed a session the rest waiting
  for the refused message's next attempt and that message going after the others, a sign given while the batch is
  claimed (`ClaimHook`) ending the pause, a `NOOP` answered with an error delaying nothing (`FakeSmtpServer.ProbeAnswer`;
  review R4-B03), a batch cut short for a code queued in its middle (`FakeSmtpServer.WhenRecipientAsync`), the second cut
  in a row sending the oldest of its rest first, no cut for what the claim had no room for (R4-C06), dead ones cleared after 30 days, the operator's list, retry and
  discard of dead e-mails (audited, the domain only); `SmtpRefusalTests`: the command first — only before the sender was
  accepted the cabinet's side (a 4xx there too: review R4-Y03), never `RCPT TO`, `DATA` or the message —, then the reply
  and enhanced status codes classified, a command MailKit did not name taken from its error code, a demand for a
  sign-in, refusals of a session compared by their codes);
- `OrganizationDatabaseTests` (an organization whose preparation was put off unavailable until the background work
  prepares it — R4-Y04 —, deletion only when suspended, restore only into a suspended organization, the two phases of a
  password rotation, role statements, a failed preparation, the administration connection, the check of a whole backup and of its parts belonging together:
  audit DB-10);
- the master's two accounts (`MasterDatabaseTests`: the application role's password derived from the owner's and the
  database, the owner's and the application's connection strings, the requests left with the owner without a password or
  with `Database:SeparateRole=false`, the role's connection limit — the pools of every server and of an operator command
  and every lock, review R5-Y05 —, a server older than PostgreSQL 19 refused (R5-N10), what it may do with each table
  (`MasterAccessOf`), the refusals before any connection, the log's pool in the budget; `MasterRoleTests` on
  **PostgreSQL** under an owner with only `CREATEDB` and `CREATEROLE`: the role created and repaired by every start — a
  powerful one refused, a password that no longer signs in set again, a new owner's password deriving a new one —, the
  platform's trail, the key ring and the platform's secrets only read and added to, even with a forged archiving entry,
  no DDL, no writing of the migrations' history, nothing of the log or of a table the owner creates later, the other
  tables' data as usual, a grant to `PUBLIC` beyond that refusing the start, the evidence of taxpayer numbers and the
  approvals of trust lists only added to (R2-Y05), a role that belongs to the owner or to any other role refused and
  named, `CREATE` in the schema `public` taken from everyone or refused with the SQL (R2-X04), an operator's repair
  granting what its model needs and taking nothing away, a newer version's table and a higher connection limit included
  (R2-Y04, R5-Y02, R5-Z05), an existing master found without the database `postgres` (R5-Z03), what the application role
  created while it held `CREATE` (a function, a schema named like the owner)
  refusing the master until removed, and `CREATE` on another schema refused with its SQL (review R2-B01), a large object
  and a default privilege of the role only warned of, stopping neither the start nor an operator's repair (R2-D02), a missing
  master created
  by the administration account and owned by the owner — with no membership left behind, or refused naming the statement
  for a superuser (R5-N07); it shares the collection `DatabaseAccountsCollection` with `AdministrationAccountTests`,
  which empty every pool of the process);
- `Tenancy/PlatformAdministratorsTests` (audit findings TEN-03, TEN-04: who administers the platform, what a change takes
  away, a silent organization, two changes at once, the operator's `grant-administrator`, which no change that read the account before
  blocks again and which unblocks one blocked meanwhile (review R2-D05); TEN-06: a suspended
  organization read as its owner for a decision on what all share, or the decision fails; DB-13: the erasure of an account
  nobody uses);
- `ResilienceTests` (e-mail retries, member copies, the registry read that raced an invalidation, work across
  organizations leaving out one that is behind or fails, memberships reconciled at start, an admission that keeps the
  rest of its batch waiting until it is delivered (never a dead one), a participation written once;
  `Tenancy/OrganizationScopesTests`: the server's own work stays the system in every scope it opens inside a request;
  `Tenancy/OrganizationMiddlewareTests`: a change reads the member's permissions from the database, a read the cache, and a
  platform-wide permission no answering organization confirms is dropped for both: reviews PIPE-05, PIPE-06; a change
  takes neither an ended admission or membership from the cache nor an unconfirmed permission from the token: review
  R2-C04);
- the audit writer (`AuditLoggerTests`), the operator's archive of a trail (`AuditArchiveTests`: old entries into an
  encrypted file read back, an `audit.archived` entry, the trigger refusing every other update, deletion and truncation
  and a deletion by a writer that does not own the trail even with a forged archiving entry, nothing deleted or left
  behind after a failure, one archive of a deleted organization's trail however often its deletion is tried, archives
  named by the organization's identifier and found under any former code, a damaged one set aside unchanged as
  `.damaged` while the others are adopted, its entries that still read kept in a partial archive of the platform's
  (R4-X07), the lock of a trail's archives waited for only as long as the caller says (R4-W05), a damaged own export of
  a deleted organization replaced and reported — R4-W03 —, a lock lost before the archive is put in place stopping it
  and a lock surviving an idle session timeout — R5-W02);
- the chain of a trail on **PostgreSQL** (`AuditChainTests`: entries linked in the save that writes them, eight writers
  at once taking their numbers one after another — the cost printed —, an entry changed, removed, removed with its link,
  moved, written past the chain, a link forged, a chain of another key, a tail cut off, the checkpoints removed — found by
  their copies outside —, a forged checkpoint; the archive keeping its boundary while links and checkpoints refuse every
  other change; the readiness counting the trails whose newest outcome is a break — by its verified link, not by a date anyone may
  insert: audit DB-09 —; only the next number linked, an archive's or an acceptance's checkpoint only the owner's, and an
  impossible link set aside by the operator's acceptance: audit DB-08; a whole verification cut off tried again after an
  hour and told when overdue, the entry that holds an archive named, a cut-off copy told: reviews R5-C07, R5-D04);
- what the cabinet asks of PostgreSQL (`PostgresServerTests`: the releases with the known fixes, the versions of the
  tools and their TLS settings: audit DB-03, DB-07; `DatabaseExecutionStrategyTests`: what is tried again, never a
  timeout; `FailureLoggingTests`: which failures of the database are errors of the log) and which databases and roles the end of a test run may drop
  (`TestRunTests`);
- the request log (`RequestLoggingTests`: the scope, no text of a request, the level of each outcome) and the lines anybody
  can cause (`LogThrottleTests`: RATE-06);
- which process warns of a protection nobody set (`MissingProtectionsTests`: backups the worker, the scan the web process);
- the refusal of memory dumps (`MemoryDumpsTests`: on Linux the process is not dumped unless `ODC_ALLOW_MEMORY_DUMPS=true`,
  elsewhere nothing is done: security test W4A-02);
- the addresses the server may call (`Infrastructure/Net/PublicAddressesTests`: only public ones, also after the name is
  resolved);
- the maintenance (`Shared/MaintenanceWindowTests`: the phases of a window by the clock, an end that comes by itself or waits for a
  person, what a change may move; `Infrastructure/Maintenance/` — `MaintenanceGateTests`: the whole rule as a matrix of phase,
  method, mark and bypass, the refusal with its code, state, `Retry-After`, language and SCIM form, no cookie touched;
  `MaintenanceBypassTests`: the cookie bound to the account, the sign-in and the window, believed only with `administration.all`
  and never from an API key; on **PostgreSQL** `MaintenanceStateTests` (the state read at the start, on a change and each round, the
  last one kept while the master is silent), `MaintenanceAdministrationTests` (one open window, the revision, the audit entries of
  an administrator and of the operator, the start noted and an automatic end settled once among several processes — the process
  of the tests is `MaintenanceProcess`) and `MaintenancePauseTests` (routine work waits and resumes spread out));
- the forms of Ukrainian words (`WordFormsTests`: the pinned archive of the dictionary, known words, what it does not know);
- the sanitizer, upload safety (content signatures, image limits, Markdown attributes, U+0000, the temporary-file sweep);
- security (`RateLimitShareTests`: a server's share of the limits, RATE-N1; `SecurityTests`: headers, HSTS and CSP, the photo requirement, permission policies, the current user; `ClientAddressTests`: the
  networks a client is counted by and `Retry-After` — RATE-09, RATE-11 —; `PasskeySettingsTests`);
- endpoint helpers (results → HTTP, antiforgery filter, form files, enum schemas), roles and permissions (`AccessTests`);
- the organization and its tree, paging, cursors, search patterns, taxpayer numbers, the audit entry, an update an
  aggregate refuses changing nothing (`RefusedUpdateTests`), text, e-mail addresses (only ASCII mailboxes, a domain kept in its ASCII
  form, the translated reasons: review R4-Y01; a domain of digits kept as it is typed, like the client's forms: R6-A05);
- account e-mails, domain failures, the interface language, Kyiv days;
- `SignInGuardTests` on **PostgreSQL**: parallel reservations lock exactly once at the threshold, one try per lock,
  release and forget, cleanup; the single-use pending sign-in (`TwoFactorRedemptions`: one hold among parallel requests,
  a lease that expires, one redemption; a request that lost the completion to another or outlived the token is told so
  by `PendingSignInTakenException` and issues nothing);
- `AdministrationAccountTests` runs creation, migration and the PostgreSQL 16+ role grant under an account with only
  `CREATEDB` and `CREATEROLE` (CI runs the whole suite under such an account), and shows the organization's application
  role only reading its migrations' history and a suspension emptying only that organization's pools, and that only a
  refused password counts as a wrong one (`SignInWithAsync`, review R4-X07), and that the application role creates
  nothing in a database whose schema `public` belongs to another account — what `pg_upgrade` from PostgreSQL 14 leaves,
  with an ordinary account in the superuser's place (reviews R2-A01, R2-A02), and that what an application role created
  while it held `CREATE` (a function, a schema named like the owner) refuses its
  database until removed, like `CREATE` on another schema, refused with its SQL (review R2-B01), while a large object
  and a default privilege, which nothing runs, are warned of (R2-D02), the advised statements run nothing the role
  planted — `SET search_path = pg_catalog;`, `pg_catalog.lo_unlink` — (R2-D01), and a function another account left in
  `public` is named in a warning (R2-D03). A server older than
  PostgreSQL 19 is
  played by `Support/OldPostgresServer` (its greeting only: review R5-A01).
