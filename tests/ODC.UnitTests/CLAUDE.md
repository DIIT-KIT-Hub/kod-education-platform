# CLAUDE.md — ODC.UnitTests

xUnit v3 on Microsoft Testing Platform. ~880 tests, ~2.5 min (the first run on a server builds the test databases: ~2.5 min):

```bash
dotnet build tests/ODC.UnitTests/ODC.UnitTests.csproj -c Lead -v q -nologo -p:SkipClientBuild=true
dotnet test tests/ODC.UnitTests -c Lead --no-build
# One class (the full name; a bare class name runs nothing):
dotnet test tests/ODC.UnitTests -c Lead --no-build -- --filter-class ODC.UnitTests.Platform.Infrastructure.Email.EmailTests
# Coverage (Microsoft.Testing.Extensions.CodeCoverage):
dotnet test tests/ODC.UnitTests -c Lead --no-build -- --coverage --coverage-output-format cobertura
```

A build that fails keeps the old DLL, and `dotnet test --no-build` then quietly runs the old tests: check the build
output for `error` (analyzer ids such as `xUnit2017` are lower-case and easy to miss in a filtered log).

## Layout

The folders follow the server (`docs/ARCHITECTURE.md`): a test lives with what it tests. Namespaces follow the folders
(`ODC.UnitTests.Modules.Documents`); `Support` is imported everywhere (`<Using>` in the project). A folder holds test
files or folders, never both, and the project's root holds no code (`FolderLayoutTests`): helpers of one module's
tests (`DocumentWorld`, `DocumentTestBase`) and the `TestCulture` module initializer live in `Support/`, and
`Platform/` mirrors the platform's folders.

| Folder | What is tested |
| --- | --- |
| `Support/` | fixtures and fakes (and `TestCulture`). `TwoOrganizations`: two organizations as in production — `Master` with accounts, roles and unit types, `Db` with A (nested subsidiary S) and B and their members; `MemberSync` copies account changes into `Db` (save `Db` before `Master` when both are new; change accounts and roles through `Master`). `As(user)` builds a real container (`AddApplication()` + fakes), so `SendAsync(new XCommand(…))` runs the whole pipeline: decorators, permission checks and domain events. Unlike production, both organizations share `Db`: the request works in organization A (`OrganizationContext`), `FakeProvisioning` adds a top-level unit for a new organization, `ResolvedPermissions` answers `IAccountPermissions` from `Db` and `SingleOrganization` runs the work across organizations once on `Db`. Also `ChatClient` (the chat slices as short calls), `ScriptedIdentity`, `RecordingAudit`, `ResultAssertions`, `PostgresServer` / `PostgresDatabase` (below), `Required`, `TemporaryFolder`, `TestAuthority` (a test CA issuing qualified ECDSA/RSA certificates), `RealPipeline` (the real `UseWebPipeline` in Development with a client folder) and `ServerAssemblies` (every server assembly and source folder: every scan uses it) |
| `Modules/Documents/` | the document slices on **PostgreSQL** (`Support/DocumentWorld` on top of `TwoOrganizations`, `DocumentTestBase`, a manual clock, a scripted verifier `ScriptedSignatureVerifier` reading `SIG:serial,…` files): lifecycle, signing chains and turns, annulled signatures, access; the domain (`DocumentTests`: routes, rejection, the signature chain); the server's signature check (`DocumentSignatureVerifierTests` with `TestAuthority`: CAdES, appended chains, PAdES, ASiC-S, ASiC-E with its manifest and appended containers, XAdES and its edge cases, RFC 3161 time stamps of a trusted or unknown authority); the IIT library itself (`IitSignatureVerifierTests`: the shipped modules start with the trust list in a store of their own, a certificate of another CA or naming other servers never reaches the library, one imitating a listed CA is refused by it, the meaning of its errors); the trust list (`TrustListRefreshTests`: the bundled copy, the cache, a refresh that replaces only with a valid, changed list over HTTPS within its size, a list bringing a new CA certificate held until the operator approves the very list reviewed — audited, then taken by other servers —, a held list forgotten when the source goes back, removals without approval); the relay's address check (`PublicAddressesTests`: only public addresses, also after the name is resolved); the files the signing tool keeps (`SignedFileTests`: verified and unverified signatures, refusals, quotas, owner-only access, the audit) |
| `Modules/People/` | scoped administration (PostgreSQL), user security, invitations and export, the import (`UserImportTests`: the file checks, every refused row with its reason, one account per address, a blocked account losing its sessions, the accounts it created taken back when their positions cannot be written; `SheetError` makes the fake spreadsheet fail like a damaged file), roles (taking a platform-wide permission away ends the holders' sessions) and the audit log, organization boundaries of shared accounts, the unit tree, the unit list and moves (`UnitAdministrationTests`) and unit types, spreadsheets (`UserSpreadsheetTests`) |
| `Modules/Organizations/` | the states of an organization through its slices and the real `OrganizationProvisioning` where no organization's database is opened (`OrganizationStateTests`: unknown, the last active one, a resume of an active one, rotations without own roles or under way, the registry following a renamed root unit); the rest is in the integration tests |
| `Modules/Identity/` | account activation on **PostgreSQL** (`AccountActivationTests`: two requests at the same moment send one code, old requests swept at the start and every hour), account settings, the profile, the sign-in throttle |
| `Modules/Communication/` | chats (PostgreSQL: reactions, members, renaming, editing; `ChatConcurrencyTests`: one direct chat per pair, two messages cannot take one number — `ChatService.IsNumberTaken` —, a resend lands once), tickets (refusals leave no files behind; the list of the handlers: filters, search by number, subject or author, every order), editing and deleting news (`NewsArticleTests`: publishing, the index of the news of the whole cabinet, what goes with a deleted article), the news discussion, news images (an image the server cannot process in time: `image_busy`, `image_too_complex`) |
| `Modules/Notifications/` | notifications: replies, chat messages collected, read and deleted by their recipient, a second delivery of one outbox message notifying nobody twice (two deliveries at the same moment too: the unique index), only members and admitted guests told of an organization (visitors only of replies under news), the retention of read and unread notifications and its settings |
| `Platform/` | the platform's folders: `Messaging/`, `Endpoints/`, `Security/`, `Shared/` and `Infrastructure/<area>/` (`Auditing`, `Email`, `Files`, `Identity`, `Media`, `Outbox`, `Tenancy`, `Text`). The pipeline (`DomainEventTests`: events delivered once and only after success, failures isolated, reactions raising events, nested requests, delivery not cancelled with the request), the transactional outbox on **PostgreSQL** (`OutboxTests`: written with the change, delivered once by the request, a failed handler retried alone after its pause, a request that failed after its save delivered after the grace, dead after ten failures, a handler that always fails and clears its change tracker counted, paused and dead while newer messages still go, a cancellation no failed attempt, the dispatcher's plan and its sweep, the reactions audited as the system, an unknown event name, a payload that cannot be read and a reaction that cannot be created counted as failed attempts, the delivered message known to its handlers, cleanup, another server's lock, every integration event named and round-tripping its JSON, no reaction depending on `ICurrentUser`), JWT tokens and refresh rotation on **PostgreSQL** (`RefreshTokenRotationTests`), `IdentityServiceTests` (a real `UserManager` configured like the cabinet: password rules, lockout, replay-protected TOTP, encrypted recovery codes, the breached password check over a fake HTTP handler, the claims factory), TOTP/token protection, file and image storage on a temporary folder (a folder per organization, the encrypted format bound to the storage key, `ODC1` still read, another organization's key, ranges, a cut file), the image processor, the e-mail outbox and the sender (stored with the change or before the request answers, nothing in memory; the pickup folder; a plain SMTP server on this machine: sent, refused for now and kept, refused for good and dropped, a server that cannot be reached), `OrganizationDatabaseTests` (deletion only when suspended, restore only into a suspended organization, the two phases of a password rotation, role statements, a failed preparation, the administration connection, the check of a whole backup), `ResilienceTests` (e-mail retries, member copies, the registry read that raced an invalidation, work across organizations leaving out one that is behind or fails, memberships reconciled at start, a participation written once), the audit writer and its record of changes (`AuditChangesTests`: added, changed and removed entities before and after, masked secrets and content, complex properties under their path, brief records, the shape of a type read once, a later save naming its own entity, the saves of both databases on one entry), the operator's archive of a trail (`AuditArchiveTests`: old entries into an encrypted file read back, an `audit.archived` entry, the trigger refusing every other update, deletion and truncation, nothing deleted or left behind after a failure), the request log (`RequestLoggingTests`: the scope, no text of a request, the level of each outcome), the sanitizer, upload safety (content signatures, workbook packages, image limits, Markdown attributes, U+0000, the temporary-file sweep), security (`SecurityTests`: headers and CSP, the photo requirement, problem details, permission policies, the current user), endpoint helpers (results → HTTP, antiforgery filter, form files, enum schemas), roles and permissions (`AccessTests`), the organization tree, paging, text, file rules, e-mail addresses, account e-mails, domain failures, the interface language, Kyiv days |
| `Host/` | the SignalR hub and live senders (`RealtimeTests`: fake hub context and clients), settings validation (`SettingsValidationTests`: what outside Development stops the start, rate limit ranges, SCRAM verifiers of role passwords), the operator commands (`OperatorCommandTests`: the command and the host's settings apart, wrong arguments exit 2 with the usage — `audit-archive` too —, `trust-list` shows the held list and approves only by its tag) |
| `Architecture/` | `ModuleArchitectureTests` (project and assembly references per layer: the kernel nothing of the cabinet, the platform and the contracts only the kernel, a module the platform and contracts, the host everything; the host takes a module only through its module class; `InternalsVisibleTo` only for the tests; every module registered with its contracts; namespaces start with the assembly's name; handlers/endpoints of the modules internal and sealed, every request with its permission, handled once and registered; `Domain/` free of EF Core/HTTP/pipeline/other modules, read on the IL: the Web SDK's implicit global usings make a source's usings say nothing), `LayerArchitectureTests` (NetArchTest on the platform's IL: `Shared` knows of the infrastructure only the database contexts, `Shared` and `Infrastructure` know nothing of `Endpoints`; each exception is listed with its reason and must still exist), `TenancyArchitectureTests` (an organization's database is built by hand only in its administration, only the pipeline, the server scopes and the hub filter choose an organization, modules and the host know no connections, database or file secrets (on the IL, NetArchTest), the private folder is reached only through the storages), `DataPlacementTests` (every entity placed in one database, each model holds exactly its entities, no foreign key or table shared across the databases), `EndpointSecurityTests` (every endpoint of `RealPipeline`: anonymous only on the list — sign-in, activation, the client's page, health, OpenAPI —, the signing library's public files under `/lib/eusign/` only, antiforgery on every state-changing method; an endpoint mapped without methods counts as `*`), `ApiReferenceTests` (the REST API table of `docs/API.md` between `<!-- api-table:start -->` and `<!-- api-table:end -->` is generated from the endpoints of `RealPipeline`; a changed endpoint fails it — rewrite it with `ODC_UPDATE_DOCS=1`, below — and a new OpenAPI tag needs a Ukrainian title in `Sections`), `ApiContractTests`, `NamingConventionTests` (`…Command`/`…Query` in their use case folders, `…Handler` beside them, `…Dto` for every type the API reads or writes, `Async` on every method that returns a task), `FolderLayoutTests` (a namespace is the assembly and its folders; a
module's root holds its module class, features and `PublicApi`; a feature only slices, folders of one kind and
sub-features; contracts by kind; entities, configurations, reactions, endpoints, options and DTOs in the folder of
their kind; in the test projects a namespace follows the folders and a folder holds files or folders, never both), `LocalizationTests` (every `T`/`In`/`ErrorMessage`/Guard literal has English; texts follow the UI culture) |

## PostgreSQL tests

- Every test that touches a database runs on PostgreSQL. `PostgresDatabase` is a class fixture
  (`IClassFixture<PostgresDatabase>`; `MasterOptions`, `OrganizationOptions`, `UseMaster(builder)` for `AddDbContext`):
  it rents a slot of the pool of `PostgresServer` (an assembly fixture) for the class, so classes run in parallel, each
  on its own pair `odc_tests_<n>` + `odc_tests_<n>_org`; each test empties the tables of both (`Reset()`: `DELETE` in
  dependants-first order, much faster than `TRUNCATE`).
- The slots stay on the server between runs (creating and dropping databases is slow and serialized by the server): a
  slot is built again (`EnsureCreated`) only when the models changed — the hash of their creation scripts is the comment
  of the master database. A run holds a session advisory lock per slot, so two runs on one server never share one. To
  remove them, drop the `odc_tests_*` databases.
- The server comes from `ODC_TEST_DATABASE` (a connection string, for CI) or the user secrets of ODC.Web
  (`ConnectionStrings:Database`); only the database names are replaced, so the developer's data is never touched.
  Without either the tests are skipped. `synchronous_commit=off` keeps them fast (~2 s per test).
- A slice test: `database.Reset()` and `new TwoOrganizations(database.MasterOptions, database.OrganizationOptions)` in
  the constructor. EF Core InMemory is left only where no query is under test: the Data Protection key ring of
  `FileStorageTests` and the organizations' databases of the work across organizations in `ResilienceTests` (one per
  organization, one of them down) — it ignores transactions, unique indexes, `xmin`, `ExecuteDelete`, raw SQL and runs
  queries PostgreSQL cannot translate.
- On the build server (`CI=true`) a missing server fails the test instead of skipping it (`Required.SkipWhen`).
- Time: `FakeTimeProvider` (Microsoft.Extensions.TimeProvider.Testing) instead of hand-written clocks.

## Helpers

- `TwoOrganizations.As(user, configure)`: `Get<T>()` resolves a service of that container; the `configure` hook replaces services, e.g. `ScriptedIdentity.Register`
  (records calls like `"ResetAuthenticator a@b"`, `Outcome` to fail them, `ValidCode` "123456") and
  `RecordingAudit.Register` (`Entries`, `Actions()`). `Written` holds what the fake spreadsheet wrote last.
- `As(user)` resolves the user's permissions with `Task.Run` around a synchronous wait: xUnit's synchronization
  context deadlocks a plain `.GetResult()` on EF Core async calls.
- `Eventually.UntilAsync(condition, timeout, "what is awaited")` / `GetAsync(probe, …)` wait for background work (a
  hosted service, a queue) with growing pauses and fail with the description; never a bare `Task.Delay`.
- Fire-and-forget senders (`LiveChatEvents`, …) complete synchronously with fake clients that return completed tasks,
  so a test can assert right after the call.

## Rules

- Tests run in `uk-UA` (`TestCulture` module initializer); assert Ukrainian messages or switch the culture explicitly.
- Pass `TestContext.Current.CancellationToken` to every method that takes a token (analyzer xUnit1051 is an error).
- StyleCop applies here too: document classes and helpers (test methods themselves need no XML docs); member order
  (SA1201/SA1202/SA1204: fields, properties, public test methods, then private static and private helpers).
- When an entity passed in from one scope is changed in another, load it again in that scope (EF tracking conflicts).
- `LocalizationTests`, `ModuleArchitectureTests` and `TenancyArchitectureTests` find the repository root by
  `OrganizationalDocumentsCabinet.slnx` and scan the sources of every server project (`ServerAssemblies.SourceProjects`).
- A handler with a new dependency: register it (or a fake) in `TwoOrganizations.As(...)`; the container fails to resolve
  the handler otherwise.
- A new anonymous endpoint or a state-changing one without the antiforgery token must be added to the lists in
  `EndpointSecurityTests` on purpose; a new or changed endpoint rewrites the table of `docs/API.md`:
  `ODC_UPDATE_DOCS=1 dotnet test tests/ODC.UnitTests -c Lead --no-build -- --filter-class ODC.UnitTests.Architecture.ApiReferenceTests`; a new project of the server needs its layer in `ModuleArchitectureTests.MayReference` (a module or contracts project gets it from its name).
- Sign-in, 2FA, sign-out and the activation endpoints (cookies, the sign-in manager) are covered by
  `tests/ODC.IntegrationTests` (the real host over HTTP).
