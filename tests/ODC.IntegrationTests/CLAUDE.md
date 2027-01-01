# CLAUDE.md — ODC.IntegrationTests

The whole cabinet in memory (`WebApplicationFactory<Program>`: the real `Program`, migrations, seeding, middleware,
endpoints, background services) on a throwaway PostgreSQL database, driven through HTTP like the React client: cookies,
the antiforgery header, the password, the authenticator, the photo. xUnit v3 on Microsoft Testing Platform; several
minutes (starting the host and hashing the demo passwords once, the isolation matrix, a second host in Production).

```bash
dotnet build tests/ODC.IntegrationTests/ODC.IntegrationTests.csproj -c Lead -v q -nologo -p:SkipClientBuild=true
dotnet test tests/ODC.IntegrationTests -c Lead --no-build
# One class (the full name):
dotnet test tests/ODC.IntegrationTests -c Lead --no-build -- --filter-class ODC.IntegrationTests.Modules.Documents.DocumentTests
```

As in every test project, a failed build keeps the old DLL and `--no-build` runs the old tests: check the build output.

## The host (`Hosting/OdcApplication`)

- Databases: `odc_it_<guid>` (master) and one per organization (`odc_it_<guid>_org_org`, `…_org_fund`) on the server of `ODC_TEST_DATABASE` (a connection string; CI) or the user secrets of
  ODC.Web (`ConnectionStrings:Administration`, else `ConnectionStrings:Database`); only the database name is replaced. Without either every test skips (and
  fails on the build server: `CI=true`, `Required.SkipWhen`). All of
  them (the master and every `…_org_*`, including organizations a test creates) are dropped at the end, and those of a run that was cut off by the last run to end (`TestRun`, `tests/CLAUDE.md`; `TestDatabases`:
  the sessions the account may end, then a plain drop — never `WITH (FORCE)`, which fails for an account that is no
  superuser on an autovacuum worker cleaning a database just migrated, of `ODC.Testing` like `Required` and `Eventually`),
  and so are their roles (`odc_it_<guid>_app`, the master's application role the host connects as, and
  `…_org_*_owner` / `_app`: roles belong to the server). The account needs `CREATEDB` and
  `CREATEROLE`. `pg_dump` / `pg_restore` come from `ODC_TEST_PG_TOOLS` or the newest PostgreSQL installation
  (`Program Files/PostgreSQL/*/bin`, `/usr/lib/postgresql/*/bin`); without them the backup test skips.
- Addresses: a plain `/api/v1/…` works in the person's default organization (their earliest one: `ORG` for the
  administrator); another organization's data is at `/o/{code}/api/v1/…` (`UserAdministration.In(code, path)`). A person of another
  organization signs and chats there as a guest.
- Everything else lives in a temporary folder: its own P-256 JWT key (never `App_Data/keys`, shared with the running
  app), storage, logs, the trust list cache, an empty client (`Spa:Root`) and the e-mail pickup folder.
- Settings: environment Development (Data Protection keys may stay unencrypted off Windows), `Seed:DemoData=true` with a
  random `Seed:DemoPassword`, no breached-password check, no trust list download, no activation padding. Nothing calls
  the internet. `Authority` (`Clients/TestAuthority`) is a test CA the host trusts (`Signing:AdditionalTrustAnchors`,
  no revocation check): it issues qualified certificates for signing documents.
- One host and one database for all tests (`[Collection(IntegrationCollection.Name)]`, classes run one after another).
  Tests create what they look at and never rely on totals or on a clean database.
- `TestClock` replaces `TimeProvider`: real time plus an offset that `Advance` moves forward (token lifetimes, idle
  limits, authenticator steps). ASP.NET Core Identity's lockout and `AccountLockout` read it too: moving it past a lockout ends the lockout.
- `CaServers`: the servers of the certification authorities behind the signing relay (`ca.example.test`, allowed in
  `Signing:AllowedHosts`): the relay's HTTP client gets a fake handler that records every request (`To(path)`, `All()`)
  and answers with `Answer` (200 by default; throw for an unreachable server).
- `OdcApplication.InProductionAsync()`: another host in Production on databases of its own (no demo data, the public name
  `odc.example.com` in `AllowedHosts` and `Email:SiteUrl`, a Data Protection certificate made for the run); dispose it.
  On a machine whose runtime is older than 11.0.1 such a host would refuse to start (`RuntimeVersion`), so it skips
  there (`Required.SkipWhen`: on the build server it fails).
- `ClientAddressStartupFilter` gives every client its own remote address (header `X-Test-Client-Address`), so the
  per-address rate limits of the sign-in and activation endpoints count each client separately.

- `SplitCabinet` (`[Collection(SplitCabinetCollection.Name)]`, after every other test): the cabinet as two hosts,
  `Hosting:Role=Auth` and `Web`, on one database, started in that order (`OdcApplication.PrepareAsync` writes the files and
  starts no host of its own). `CreateApiClient()` is a browser whose paths go where the proxy sends them (`SplitProxy`: the
  two expressions of `deploy/nginx/odc.conf`; a stopped process is 502), `CreateMisroutedClient(role)` one that reaches one
  process with every path. `StopAuthServerAsync` / `StartAuthServer` really end and start that host: start it again in a
  `finally`. `Link` is the back channel: `Renewals` counts, `LoseNextAnswer()` drops an answer the server finished. TLS and
  the certificates are not part of it. There is no worker, so no e-mail goes out: only the demo accounts sign in.

## Clients (`Clients/`)

- `app.CreateApiClient()`: a cookie-keeping client on `https://localhost`. `ApiClient` sends `X-CSRF-TOKEN` with every
  state-changing request; call `RefreshContextAsync()` after an identity change (the token is bound to the identity —
  the helpers below do it). `GetAsync<T>`/`PostAsync<T>` fail the test with the problem details on an unexpected status;
  `SendFormAsync` posts multipart forms (`UploadedFile`); `ProblemCodeAsync` reads `code`.
- `app.Accounts`: `SignInAsync(email)` (demo password) signs in through `/auth/login`, enrolls the authenticator at the
  first sign-in (`EnrollAsync` returns the recovery codes) or enters its next code, and uploads a photo when the
  account has none. `AdminAsync()` activates `admin@odc.local` by e-mail once per run, then signs in. `ActivateAsync(email, password, withPhoto)` is the activation
  page. Codes are single-use: `NextCode` moves the clock to the next 30-second step instead of reusing one;
  `LastCode` gives a used one (replay tests).
- `Demo`: the demo accounts (`DatabaseInitializer.DemoStaff`) — first organization `ORG` (director, deputy, engineer,
  clerk, HR, heads of IT and finance, press), second organization `FUND` (head, HR, project coordinator).
  `Demo.LockedOut` collects wrong passwords in the sign-in tests (its client is slowed down): no other test may use it.
- `UserAdministration`: `CreateUserAsync(admin, email, unitCode, roleCode, organization)` (the administrator's form in that
  organization; an invitation e-mail follows — take it with `Mailbox.WaitForAsync` before activating, or the activation
  reads the invitation instead of the code), `FindAsync(client, email, organization)` (the user list the client may see
  there) and `In(organization, path)`.
- `DocumentRegistry.SubmitAsync(author, title, text, signerId)`: a text document in the author's first unit, submitted
  to one signer.
- `TaxNumbers.ConfirmAsync(client, key, at)`: binds the signed-in person's taxpayer number to their account with a key of
  `Authority` (the challenge signed as an enveloped CAdES: `TestAuthority.SignEnveloped`), unless an earlier test did;
  call it before a document signature or a file of the signing tool (both refuse an unconfirmed number: 409
  `tax_number_unconfirmed`).
- `SoftwarePasskey`: a browser with a passkey authenticator (a P-256 key): `Register(options)` and `SignIn(options)` answer
  the server's options; the origin, the host, the verification flag, the counter and the account can be set to hostile values.
- `Mailbox`: the pickup folder. `WaitForAsync(address)` waits up to 15 s for the next e-mail to an address and hands
  each file out once; `WaitForCodeAsync` takes the six-digit code; `HasMailTo` checks that nothing was sent.
  `app.MailSettledAsync()` waits until everything queued so far has gone out (instead of a pause).
- `app.LiveConnection(client, prefix)`: a SignalR connection of that browser (its cookies and address) over long polling.
- Request and response types are the server's own contracts (`LoginRequestDto`, `DocumentDetailsDto`, …), so a contract change
  breaks the build here.

## Layout

Namespaces follow the folders, and a folder holds test files or folders, never both (`FolderLayoutTests` of
`ODC.ArchitectureTests`), the root no code: the host and its helpers are in `Hosting/`, what the unit tests need too
(`Required`, `Eventually`, `TestDatabases`, the run's Ukrainian) in `ODC.Testing` (`tests/CLAUDE.md`).

| Folder | What is tested |
| --- | --- |
| `Modules/Identity/` | sign-in (enrolment, codes, single use, same answer for wrong password and unknown address, lockout, the photo requirement, anonymous requests; parallel wrong passwords pass only the free attempts, every spelling counts toward one wait, guessing from everywhere locks new devices but never the owner's own browser — shown in the user card and lifted by ending the sessions —, a completed pending sign-in cannot be used again, a completed sign-in forgets the wrong codes before it, parallel wrong codes of many pending sign-ins check no more than five and tell the owner of the lock by one e-mail, a new pending sign-in after the right password renews nothing, a known device judged by its own ten failures over its cookie's life and slowed down like any source after them), the account (`AccountTests`: a recovery code once, the pending sign-in, enrolment codes, the language of a visitor and of a user, a password change), passkeys (`PasskeyTests`: a sign-in without the password and the code, the authenticator's code before adding, answers of another site, browser or account, replayed, late or of a copied key, an administrator's reset, a fresh confirmation before removing one, a blocked account), the confirmations by the second factor (`StepUpTests`: before an administrator changes another account, never one's own on the card; one's own authenticator replaced with only this browser left signed in; the e-mailed code before a new authenticator after a reset), sign-ins bound to the device (`DeviceBindingTests`: the offer, one binding, renewals with the key, copied cookies renewing nothing, a skipped renewal, other keys, replayed and late proofs, wrong proofs audited a few times a minute and stopping no right one — R1-D03 —, a reuse), activation (the first administrator, wrong codes, no enumeration, the status and giving it up, another browser asking for the same address cannot use up the owner's attempts, the owner whose browser asked second enters the code the first request brought), session (access token renewed by the refresh cookie, the idle limit moved by reported activity only, the twelve hours, sign-out, reads and changes after an end elsewhere, a demoted administrator's old token, antiforgery, requests of other sites) |
| `Modules/Documents/` (relay) | the signing relay over `CaServers` (`SigningProxyTests`: a message there and back, GET lookups with the token, every refusal before anything leaves — no token, other media types, literals, internal and unlisted names, ports, schemes, credentials —, 502/504 — a provider that fails, cannot be reached, stalls or breaks off its answer within the exchange's one deadline (the host's `Signing:ProxyTimeoutSeconds` is 5), an answer over the limit with or without a length —, 503 `relay_busy` while every turn of the server's lane stays taken (nothing leaves), anonymous 401; the trust list served to signed-in people, private and revalidated by its ETag) |
| `Platform/` (start) | a start in Production (`ProductionTests`: HSTS for the public name, CSP, no `Server` header, no OpenAPI, another `Host` refused, no demo accounts, Data Protection keys encrypted); a server that lost everything restored from the backups of the platform and its organization (`PlatformBackupTests`: DB-06; a backup of an unknown schema refused first); the operator commands on the running host's services (`OperatorCommandTests`: nothing done while a restore of the platform is unfinished, migrate again, an unknown code exits 1, a restore only into a suspended organization, a backup of one organization, a cancelled command saying what stays, an archive shown with the key of the organization its name gives whatever code is typed and one no key reads named without a stack trace, `platform-key lost` changing nothing while the key exists, `grant-administrator` refusing an unknown account and changing nothing unconfirmed) |
| `Modules/People/` | invitation → activation → work; an HR specialist sees and manages only the people of their organization; a search and an export by a taxpayer number are the platform administrator's and carry it in their body — an address that names one filters nothing (review R2-Z01) |
| `Modules/Documents/` | registration with a file and a route, the signer's list, the file, hidden from another organization, rejection, a signer from another organization, refused file types; the server's signature check (`SignatureVerificationTests`: a forged certificate, another person's key, other bytes and another format than the route's are refused, a key of the test CA is kept as checked by the server; a platform administrator enters their own number in the profile and binds it by a signature of the challenge — detached, other bytes and a changed challenge refused —, an employee may not enter one; `HostilePdfTests`: a PDF nested 300 000 arrays deep sent with the signing tool and as a document signature answers 400 `signature_unreadable` and the server goes on, and so do twelve cross-reference streams whose entries pass the limit only together — two of them, the control, are read whole —, objects written inside one another and a stream whose `/Length` names itself); the signing tool's copies (`SignedFileTests`: the limits, another person's key and XAdES refused with nothing kept, a verified signature kept with its file; `TestAuthority.Sign` makes a detached CAdES signature); the public verification (`DocumentVerificationTests`: a visitor reads exactly the agreed fields until the code is revoked, whatever leads nowhere answers alike, the limit per address) |
| `Modules/Communication/` | a one-to-one chat across organizations and its privacy, idempotent resend, a person taken out of a group losing its photos; a request answered by support, seen only by the author and support; the cabinet's news (`NewsTests`): the same in every organization, written by their editors alone, a reply told where its recipient works and forgotten in every organization with the article, an image of no published article seen only by its uploader |
| `Platform/` | the attributes of every cookie, at an organization's address too (`CookieTests`: PIPE-01); rate limits (`RateLimitTests`: sign-in attempts per address, the people picker per person); the address a visitor is audited under behind a proxy (`ForwardedAddressTests`: a trusted proxy's `X-Forwarded-For`, never a stranger's, R4-C06); request contracts (`RequestContractTests`: a broken annotation answers 400 `validation` naming the field in every module that has contracts, JSON and forms, after the antiforgery token; `RequestBindingTests`: a body, a query value or a form that cannot be read answers 400, a wrong media type is refused); the client's files (`ClientFilesTests`: the PDF viewer's under its worker's CSP, the pages under the site's); every organization's structure in its own database, an unknown organization (404), a person of one organization in another (no administration, no documents of their own); across organizations: the start context, the home page and notifications of a signer from another organization, chats in both lists, people of other organizations in the pickers, a guest's people picker (only the people of their chats, anyone else by the whole address), the double audit of a platform administrator; the outbox (`OutboxDeliveryTests`: messages left in two organizations'
outboxes are delivered by the running dispatcher in each organization's scope, a guest's participation after all; a request's event left in the master outbox delivered without keeping the organizations waiting); the isolation matrix (`IsolationMatrixTests`: generated from the endpoints themselves — every `/api/v1` and `/media` route with an identifier and every method, with a sample body for each that takes one; a new route without a sample value or body fails the test, and only `/roles/{id}` and `/unit-types/{id}` (shared catalogs), the cabinet's news and the person's own passkeys are left out with the reason. An employee, an HR specialist and the director of the first organization try each with the fund's identifiers at their own and at the fund's addresses: the answer must be exactly the one their permissions there decide (the exact oracle, review R7-Q02: the permissions are read from `/auth/context` at that address, and a route's `RequirePermission` metadata that none of them satisfies must answer 403 `permission_required`, every other 404 — a 404 where a policy should refuse, or a 403 where the data rules should, fails), an exemption that names no route any more fails, nothing is answered or changed; the lists, notifications and the audit log show nothing of the fund; identifiers in bodies are also tried where they exist (the first organization's chats the director has no part in; the fund's chat, unit and people for a guest at the fund's address, who admits no third person); a guest of the fund reaches only what admitted them (holding no more than a guest's permissions there) and finds in the fund's people picker (`/chats/people`) nobody by a part of a name or an address before a chat, only the people of their chats after one, anyone else only by the whole address, while someone the fund never let in is refused by its policy; a former member let in again through a chat reaches none of the documents they wrote or signed as a member (every document route) and is told of nothing they took part in then — the group they were in, the document they wrote there, rejected — while the others are told and they are told of the chat that let them in; the unit list filtered by the fund's root is an empty page in the first organization; a person with positions in both organizations holds in each exactly what that position gives (an HR specialist of the first reads and changes nobody of the fund: 403 `permission_required`, 404 from the first organization's address); the people pickers and the list of accounts find nobody of the fund by a part of the address or the surname, the pickers one person by the whole address, named without it; a typing signal into the fund's chat reaches nobody; 40 alternating requests of two organizations never mix; an organization's address without a sign-in answers 401) |
| `Modules/Documents/` (more) | an invited person who signs with their key alone (`ExternalSigningTests`), documents signed elsewhere (`DocumentImportTests`), composed files (`ComposedDocumentTests`), the packs (`DocumentPackTests`) |
| `Modules/Identity/` (SSO) | a sign-in through an organization's provider (`SsoTests`; `OdcApplication.IdentityProvider` stands behind the host's HTTP client): the second factor asked, refusals, the attributes of its cookie; `SamlTests`: the same through a SAML 2.0 provider, whose page posts the answer |
| `Modules/Identity/` (roles) | a sign-in with a separate authentication server (`SeparateAuthTests` on `SplitCabinet`): work on the web process, renewals over the back channel, nobody signed out while the server is down, a lost answer, a reuse audited with the browser's address, the ends of a sign-in, the photo, the antiforgery token, a sign-in bound to its device |
| `Modules/Identity/` (directory) | a sign-in with the password of an organization's directory (`DirectorySignInTests`; `OdcApplication.LdapDirectory` is the directory): the second factor asked, only an allowed host, the saved password never shown |
| `Modules/Integrations/` (MCP) | the address over HTTP (`McpTests`) |
| `Modules/Integrations/` (background jobs) | an import of counterparties over HTTP, from the order to the saved rows, and a register ordered as a file (`ExchangeHttpTests`; it waits for the real background work) |
| `Modules/Integrations/` | API keys and webhooks over HTTP (`IntegrationTests`): what a key opens and what stays closed to it, its own organization alone, its end with the sign-ins of its owner |
| `Modules/Organizations/` | the life of an organization (`OrganizationLifecycleTests`): the host serving the master as `<master>_app`, own roles without privileges (the migrations' history only read), the administration account a member of both, who may connect, an append-only audit trail for the application role (and for the owner, but for the operator's archive of old entries into an encrypted file), no takeover of roles that exist, no empty database for a lost one, the health endpoints, create in the background (202, the step, the administrator's root type and sort order, an interrupted one finished by `OrganizationCreationService`, a failed one leaving nothing and audited) → suspend → resume → new passwords → delete (its audit trail kept encrypted with the platform's key first and read back with `audit-archive show platform`), an interrupted rotation of the passwords settled by the ones the roles accept, an organization in detail (people with positions, administrators, a suspended one from the accounts, 403 for an organization's own administrator), encrypted files in its folder, restoring one organization from its backup while another keeps its data (only when suspended; whoever was erased since the backup erased there again, an erased account never put to use again: R5-D03, R5-D08; a damaged backup or one of another organization changes nothing; no `.tmp`, `$rst` or `$old` left), a restore cut off between its database and its files finished before the organization resumes (R5-N08) and before a backup copies it (R5-Z01), an operator's repair of the master's role waiting for a start under way (R4-X03, R5-Z03), a start that meets a held lifecycle lock putting the organization off (503) and the background work serving it once the lock is free (R4-Y04; the host waits `Organizations:StartLockWaitSeconds` = 2); the maintenance over HTTP (`MaintenanceTests`: a closed cabinet refuses everybody with 503 `maintenance` while the sign-in, the health and the status answer, the read-only mode refuses a change with `maintenance_read_only` but for an administrator who took the bypass, only a platform administrator sees and plans the windows) |

The cross-organization signer and chat tests pin what the database per organization must keep: the signer and the
chat partner from the fund work in the first organization as guests (`/o/ORG/…`).

## Rules

- Same as the unit tests: `uk-UA` (`TestEnvironment`), `TestContext.Current.CancellationToken`, StyleCop, XML docs on
  classes and helpers.
- Dispose every `ApiClient` (`using var`).
- Never pause and hope: wait for what happens in the background with `Eventually.UntilAsync(condition, timeout,
  "what is awaited")` or `Eventually.GetAsync(probe, …)` of `ODC.Testing`.
- Prefer the API over the database. When a test must look into the database, use `app.InScopeAsync(...)`.
- A new demo account a test changes for good (locks, blocks, resets) is reserved like `Demo.LockedOut`; better, create a
  fresh account with `UserAdministration.CreateUserAsync`.
