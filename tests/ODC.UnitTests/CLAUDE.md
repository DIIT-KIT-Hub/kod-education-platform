# CLAUDE.md — ODC.UnitTests

xUnit v3 on Microsoft Testing Platform. ~705 tests, ~3 min (about half of it is the PostgreSQL document tests):

```bash
dotnet build tests/ODC.UnitTests/ODC.UnitTests.csproj -c Lead -v q -nologo -p:SkipClientBuild=true
dotnet test tests/ODC.UnitTests -c Lead --no-build
# One class (the full name; a bare class name runs nothing):
dotnet test tests/ODC.UnitTests -c Lead --no-build -- --filter-class ODC.UnitTests.Infrastructure.EmailTests
# Coverage (Microsoft.Testing.Extensions.CodeCoverage):
dotnet test tests/ODC.UnitTests -c Lead --no-build -- --coverage --coverage-output-format cobertura
```

A build that fails keeps the old DLL, and `dotnet test --no-build` then quietly runs the old tests: check the build
output for `error` (analyzer ids such as `xUnit2017` are lower-case and easy to miss in a filtered log).

## Layout

| Folder | What is tested |
| --- | --- |
| `Domain/` | entity invariants (users, permissions, documents and the signature chain) |
| `Application/` | slices on the `TwoOrganizations` fixture (two EF Core InMemory databases as in production: `Master` with accounts, roles and unit types, `Db` with two organizations and their members; `MemberSync` copies account changes into `Db` — save `Db` before `Master` when both are new; change accounts and roles through `Master`), roles, staff and fakes for identity, spreadsheets, audit, e-mail): scoped administration, user security and export (`Admin/`), roles and audit, unit types and the unit tree (`Structure/`), profile, account settings (`Auth/`), chats, tickets, notifications, news discussion, signing journal and media. `As(user)` builds a real container (`AddApplication()` + fakes), so `SendAsync(new X.Command(…))` runs the whole pipeline: decorators, permission checks and domain events. `ChatClient` adapts the chat slices to short helper calls. Unlike production, both organizations share `Db`: the request works in organization A (`OrganizationContext`), `FakeProvisioning` adds a top-level unit for a new organization, `ResolvedPermissions` answers `IAccountPermissions` from `Db` and `SingleOrganization` runs the work across organizations once on `Db` (the registry has rows for A and B) |
| `Application/Documents/` | the document slices on **PostgreSQL** (`DocumentWorld` on top of `TwoOrganizations`, a manual clock, a scripted signature verifier `ScriptedSignatureVerifier` reading `SIG:serial,…` files): lifecycle, signing chains and turns, annulled signatures, access |
| `Messaging/` | the pipeline itself: domain events delivered once and only after success, failures isolated, reactions raising events, a nested request leaving its events to the outer one, delivery not cancelled with the request |
| `Architecture/` | `ServerAssemblies` (every server assembly and source folder: kernel, platform, contracts, modules, host — every scan uses it), `ModuleArchitectureTests` (project and assembly references per layer: the kernel nothing of the cabinet, the platform and the contracts only the kernel, a module the platform and contracts, the host everything; the host takes a module only through its module class; `InternalsVisibleTo` only for the tests; every module registered with its contracts; namespaces start with the assembly's name; handlers/endpoints of the modules internal and sealed, every request with its permission, handled once and registered; `Domain/` free of EF Core/HTTP/pipeline/other modules), `LayerArchitectureTests` (NetArchTest on the platform's IL: `Shared` knows of the infrastructure only the database contexts, `Shared` and `Infrastructure` know nothing of `Endpoints`; each exception is listed with its reason and must still exist), `TenancyArchitectureTests` (an organization's database is built by hand only in its administration, only the pipeline, the server scopes and the hub filter choose an organization, modules and the host know no connections, database or file secrets, the private folder is reached only through the storages), `DataPlacementTests` (every entity placed in one database, each model holds exactly its entities, no foreign key or table shared across the databases) and `EndpointSecurityTests` (every endpoint of the real `UseWebPipeline` in Development with a client folder — `RealPipeline`, shared with `ApiReferenceTests`: anonymous only on the list — sign-in, activation, the client's page, health, OpenAPI —, the signing library's public files under `/lib/eusign/` only, antiforgery on every state-changing method; an endpoint mapped without methods counts as `*`) |
| `Infrastructure/` | JWT tokens (`FakeTimeProvider`) and refresh rotation and account activation on **PostgreSQL** (`RefreshTokenRotationTests`, `AccountActivationTests`: two requests at the same moment rotate once / send one code), `ConcurrencyTests` (PostgreSQL: one direct chat per pair, two messages cannot take one number — `ChatRoom.NumberTaken` —, a resend lands once), `IdentityServiceTests` (a real `UserManager` configured like the cabinet: password rules, lockout, replay-protected TOTP, encrypted recovery codes, the breached password check over a fake HTTP handler, the claims factory), file and image storage on a temporary folder (`TemporaryFolder`: a folder per organization, the encrypted format bound to the storage key — a file put in place of another does not open, files of the first version `ODC1` still do —, another organization's key, ranges, a cut file), the e-mail outbox (encrypted rows of `email_outbox`) and pickup sender, `OrganizationDatabaseTests` (deletion only when suspended, a restore only into a suspended organization, the two phases of a password rotation, role statements a non-superuser may run, an organization whose preparation failed, the administration connection, the check of a whole backup: cut, another key, an unsafe name), `ResilienceTests` (e-mail retries, member copies at once / later / due, the registry read that raced an invalidation, work across organizations leaving out one that is behind or fails while a decision needs all, memberships reconciled at start, a participation written once), the transactional outbox on **PostgreSQL** (`OutboxTests`: written with the change,
delivered once by the request, a failed handler retried alone after its pause, a request that failed after its save
delivered after the grace, dead after ten failures, an unknown event name, cleanup after 7/30 days, another server's
lock, every integration event named and round-tripping its JSON, no reaction to one depending on `ICurrentUser`), the audit writer, TOTP/token protection, sanitizer, images, upload safety (`UploadSafetyTests`: content signatures, workbook packages, image limits, Markdown attributes, U+0000, the temporary-file sweep), the signature verifier (`DocumentSignatureVerifierTests` with `TestAuthority`: a test CA issuing qualified ECDSA/RSA certificates; CAdES, appended chains, PAdES, ASiC, XAdES); `PostgresDatabase` / `PostgresCollection` |
| `Web/` | `ApiReferenceTests` (the REST API table of `README.md` between `<!-- api-table:start -->` and `<!-- api-table:end -->` is generated from the endpoints of `RealPipeline`; a changed endpoint fails it — rewrite it with `ODC_UPDATE_DOCS=1`, below — and a new OpenAPI tag needs a Ukrainian title in `Sections`), settings validation (`SettingsValidationTests`: what outside Development stops the start, rate limit ranges, SCRAM verifiers of role passwords), API contracts, localization coverage (every `T`/`In`/`ErrorMessage`/Guard literal has English), trust list, `Security/` (headers and CSP, the photo requirement, problem details, permission policies, the current user), endpoint helpers (results → HTTP, antiforgery filter, form files, enum schemas), the SignalR hub and live senders (fake hub context and clients), shared rules (file allow-lists, e-mail addresses, account e-mails, language) |

## PostgreSQL tests

- `PostgresDatabase` is an xUnit collection fixture (`[Collection(PostgresCollection.Name)]`): it creates
  `odc_tests_<guid>` and `odc_tests_<guid>_org` from the two models once (`EnsureCreated`; `MasterOptions`,
  `OrganizationOptions`), each test empties the tables of both (`Reset()`: `DELETE` in
  dependants-first order, much faster than `TRUNCATE`), and it drops both databases at the end (`WITH (FORCE)`).
- The server comes from `ODC_TEST_DATABASE` (a connection string, for CI) or the user secrets of ODC.Web
  (`ConnectionStrings:Database`); only the database names are replaced, so the developer's data is never touched.
  Without either the tests are skipped. `synchronous_commit=off` keeps them fast (~2 s per test).
- Use PostgreSQL when the code needs the real provider: complex properties (`Document.File`: InMemory cannot load them),
  `xmin` concurrency, unique indexes, transactions and advisory locks, `ExecuteDelete`, SQL translation. The chat and
  scoped administration tests run on it too (`new TwoOrganizations(database.MasterOptions, database.OrganizationOptions)`).
- On the build server (`CI=true`) a missing server fails the test instead of skipping it (`Required.SkipWhen`).
- Time: `FakeTimeProvider` (Microsoft.Extensions.TimeProvider.Testing) instead of hand-written clocks.

## Helpers

- `TwoOrganizations.As(user, configure)`: the `configure` hook replaces services, e.g. `ScriptedIdentity.Register`
  (records calls like `"ResetAuthenticator a@b"`, `Outcome` to fail them, `ValidCode` "123456") and
  `RecordingAudit.Register` (`Entries`, `Actions()`). `Written` holds what the fake spreadsheet wrote last.
- `As(user)` resolves the user's permissions with `Task.Run` around a synchronous wait: xUnit's synchronization
  context deadlocks a plain `.GetResult()` on EF Core async calls.
- Fire-and-forget senders (`LiveChatEvents`, …) complete synchronously with fake clients that return completed tasks,
  so a test can assert right after the call.

## Rules

- Tests run in `uk-UA` (`TestCulture` module initializer); assert Ukrainian messages or switch the culture explicitly.
- Pass `TestContext.Current.CancellationToken` to every method that takes a token (analyzer xUnit1051 is an error).
- StyleCop applies here too: document classes and helpers (test methods themselves need no XML docs); member order
  (SA1201/SA1202/SA1204: fields, properties, public test methods, then private static and private helpers).
- The InMemory provider ignores transactions, `ExecuteDelete` and untranslatable queries — use the PostgreSQL fixture
  or verify against PostgreSQL in the running app.
- When an entity passed in from one scope is changed in another, load it again in that scope (EF tracking conflicts).
- `LocalizationTests`, `ModuleArchitectureTests` and `TenancyArchitectureTests` find the repository root by
  `OrganizationalDocumentsCabinet.slnx` and scan the sources of every server project (`ServerAssemblies.SourceProjects`).
- A handler with a new dependency: register it (or a fake) in `TwoOrganizations.As(...)`; the container fails to resolve
  the handler otherwise.
- A new anonymous endpoint or a state-changing one without the antiforgery token must be added to the lists in
  `EndpointSecurityTests` on purpose; a new or changed endpoint rewrites the README table:
  `ODC_UPDATE_DOCS=1 dotnet test tests/ODC.UnitTests -c Lead --no-build -- --filter-class ODC.UnitTests.Web.ApiReferenceTests`; a new project of the server needs its layer in `ModuleArchitectureTests.MayReference` (a module or contracts project gets it from its name).
- Sign-in, 2FA, sign-out and the activation endpoints (cookies, the sign-in manager) are covered by
  `tests/ODC.IntegrationTests` (the real host over HTTP).
