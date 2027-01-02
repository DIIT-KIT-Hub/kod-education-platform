# CLAUDE.md — tests

xUnit v3 on Microsoft Testing Platform. A test project per project of the server, so a test is found by the code it
tests; what every project shares is below, what each one tests is in its own `CLAUDE.md`.

| Project | What it tests |
| --- | --- |
| `ODC.ArchitectureTests` | the rules of the whole server: modules and layers, folders, names, tenancy, API contracts and their table, migrations, translations, licenses |
| `ODC.Platform.UnitTests` | `ODC.Platform` and the shared kernel |
| `ODC.Web.UnitTests` | the host, and what only the assembled cabinet shows |
| `Modules/ODC.Modules.<Module>.UnitTests` | a module: its slices through the real pipeline, its domain rules and services |
| `ODC.IntegrationTests` | the whole cabinet over HTTP; one project, since every test runs the one host with all its modules |
| `ODC.Testing` | no tests: the support the others share |
| `services/processing/tests/ODC.Processing.Tests` | the processing service, in its own solution (below): no filter or solution here holds it |
| `services/gateway/tests/ODC.Gateway.Tests` | the notification gateway, in its own solution too |
| `services/validation/src/test` | the European validation service: JUnit, run by Maven |

```bash
# Every project but the integration tests (UnitTests.slnf), one after another: each run takes the memory of a server.
dotnet build tests/UnitTests.slnf -c Lead -v q -nologo -p:SkipClientBuild=true
dotnet test --solution tests/UnitTests.slnf -c Lead --no-build --max-parallel-test-modules 1
# One project, and one class of it (the full name; a bare class name runs nothing):
dotnet test tests/ODC.Platform.UnitTests -c Lead --no-build
dotnet test tests/ODC.Platform.UnitTests -c Lead --no-build -- --filter-class ODC.Platform.UnitTests.Infrastructure.Email.EmailTests
# Coverage (Microsoft.Testing.Extensions.CodeCoverage):
dotnet test tests/ODC.Platform.UnitTests -c Lead --no-build -- --coverage --coverage-output-format cobertura
```

Every run builds its test databases and drops them at the end. A build that fails keeps the old DLL, and `dotnet test
--no-build` then quietly runs the old tests: check the build output for `error` (analyzer ids such as `xUnit2017` are
lower-case and easy to miss in a filtered log).

## Layout

- A test lives in the project of what it tests, in the folder of its feature; a namespace is the assembly and its folders,
  and a folder holds test files or folders, never both, the project's root none (`FolderLayoutTests`). A test that needs
  two modules or the whole host belongs to `ODC.Web.UnitTests`.
- `TestProject.props` is what every test project imports: the executable, xUnit, the reports CI reads, `ODC.Testing` with its
  namespaces, the run's environment (`TestEnvironment`: Ukrainian and the modules' catalog, set before the tests are
  discovered), the pool of databases (`PostgresServer`, an assembly fixture) and only this system's native libraries.
- `src/TestAssemblies.props` lists the assemblies that see the server's internals. A new test project: import
  `TestProject.props`, add it there, to the solution and to `UnitTests.slnf` (CI runs what the filter lists:
  `TestProjectTests`).
- A helper only one project uses lives in that project's `Support/`; one that two need moves to `ODC.Testing`. A collection
  definition must be in the assembly whose tests use it.

## Support (`ODC.Testing`)

`Cabinet/` (a cabinet with people), `Databases/`, `Server/` (the server's assemblies and pipeline) and `Tools/`:
`TwoOrganizations`: two organizations as in production — `Master` with accounts, roles and unit types, `Db` with A
(nested subsidiary S) and B and their members; `MemberSync` copies account changes into `Db` (save `Db` before
`Master` when both are new; change accounts and roles through `Master`). `As(user)` builds a real container
(`AddApplication()` + fakes), so `SendAsync(new XCommand(…))` runs the whole pipeline: decorators, permission checks
and domain events. Unlike production, both organizations share `Db`: the request works in organization A
(`OrganizationContext`), `FakeProvisioning` adds a top-level unit for a new organization, `ResolvedPermissions`
answers `IAccountPermissions` from `Db` and `SingleOrganization` runs the work across organizations once on `Db`. Also
`SqlRecorder` (an EF Core interceptor: the text and transaction isolation of every command a context ran — `new
DbContextOptionsBuilder<…>(options).AddInterceptors(recorder)` — so a test shows the SQL and counts what a query
reads), `ChatClient` (the chat slices as short calls), `ScriptedIdentity`, `ScriptedStepUp` (whether the second factor was confirmed lately: yes unless a test says no), `RecordingAudit`, `RealEmailOutbox` (the real outbox, recording what each save of the master writes), `RecordingLogger`, `SoftwareDevice` (the key of a browser that binds its sign-ins: proofs, hostile ones too), `FakeIdentityProvider` (an organization's OpenID Connect provider, hostile answers too), `FakeSamlProvider` (a SAML 2.0 one: answers signed by .NET's `SignedXml`, to be changed before or after), `FakeDirectory` (an organization's LDAP directory behind `ILdapClient`), `EndpointParameters` (what an endpoint reads from the request), `ResultAssertions`,
`PostgresServer` / `PostgresDatabase` (below), `Required`, `TemporaryFolder`, `SoftwareKeyStore` (signing keys opened like those in
hardware: OpenSSL's `default` provider or the software provider of Windows), `RealPipeline` (the real
`UseWebPipeline` in Development with a client folder), `ServerAssemblies` (every server assembly and source folder:
every scan uses it) and `TestTaxNumbers` (valid, unique taxpayer numbers: every person of `TwoOrganizations` has one,
since nobody signs without it).

## PostgreSQL tests

- Every test that touches a database runs on PostgreSQL. `PostgresDatabase` is a class fixture
  (`IClassFixture<PostgresDatabase>`; `MasterOptions`, `OrganizationOptions`, `UseMaster(builder)` for `AddDbContext`):
  it rents a slot of the pool of `PostgresServer` (an assembly fixture) for the class, so classes run in parallel, each
  on its own pair `odc_tests_<n>` + `odc_tests_<n>_org`; each test empties the tables of both (`Reset()`: `DELETE` in
  dependants-first order, much faster than `TRUNCATE`).
- **Nothing stays on the server after a run** (the owner's decision of 2026-12-23): `PostgresServer.DisposeAsync` drops
  the slots the run made, and `TestRun` drops what a run that was cut off left — every `odc_tests_*`, `odc_it_<guid>*` and
  `odc_t_*` database and role, by `TestRun.OwnsDatabase` / `OwnsRole` (`TestRunTests`) — when the last run ends: each one
  holds a shared advisory lock, and only who gets it alone cleans. A test that makes a database of its own names it by one
  of these patterns. A run holds a session advisory lock per slot too, so two runs on one server never share one. Only the
  build server (`CI=true`) keeps the slots for its next test project: one is built again there (`EnsureCreated`) when the
  models changed — the hash of their creation scripts is the comment of the master database.
- The server comes from `ODC_TEST_DATABASE` (a connection string, for CI) or the user secrets of ODC.Web
  (`ConnectionStrings:Administration`, the account with `CREATEDB` and `CREATEROLE` like CI's, else
  `ConnectionStrings:Database`: `PostgresServer.FromUserSecrets`); only the database names are replaced, so the
  developer's data is never touched.
  Without either the tests are skipped. `synchronous_commit=off` keeps them fast (~2 s per test). Each slot's pool
  holds at most 25 connections and waits up to 60 s for one: classes run one per processor and a test races up to 80
  requests, and the whole run must stay under the server's `max_connections` (100 by default; on Windows the server
  starts a process per connection, so opening many at once is slow).
- `SignatureSampleTests` and `DstuSampleTests` never ask for a certificate's status (`CheckRevocation = false`): a sample
  is checked at the moment it was signed. The XAdES samples of the levels B-B and B-T still need the provider's OCSP server:
  the IIT library asks it by itself, offline or not (`Native/iit/README.md`), and while it is silent they fail as
  `signature_unverifiable` with the library's error 0x0051 in the message.
- A slice test: `database.Reset()` and `new TwoOrganizations(database.MasterOptions, database.OrganizationOptions)` in
  the constructor. EF Core InMemory is left only where no query is under test: the Data Protection key ring of
  `FileStorageTests` and `PlatformKeyTests` and the organizations' databases of the work across organizations in `ResilienceTests` and
  `PlatformAdministratorsTests` (one per organization, one of them down) — it ignores transactions, unique indexes, `xmin`, `ExecuteDelete`, raw SQL and runs
  queries PostgreSQL cannot translate.
- On the build server (`CI=true`) a missing server fails the test instead of skipping it (`Required.SkipWhen`); the real
  signature samples fail instead of skipping when `ODC_SIGNING_SAMPLES` names their kind
  (`Required.SkipWithoutSigningSamples`: CI sets it after unpacking them).
- Time: `FakeTimeProvider` (Microsoft.Extensions.TimeProvider.Testing) instead of hand-written clocks.

## The broker, the samples of the deployment and the processing service

- `RealBrokerTests` (`ODC.Platform.UnitTests/Infrastructure/Broker`) run two processes over a real RabbitMQ:
  `ODC_TEST_BROKER` holds the AMQP address of a virtual host **of the tests alone**, since they declare and delete its
  exchanges and queues; an address without one, or with the cabinet's `odc`, fails. Without the variable they are
  skipped, and on the build server they fail (`Required.SkipWhen`). `PointerDeliveryTests`, `SignalTests` and
  `BrokerMessageTests` beside them need no broker.
- The files of `deploy/` are held by tests of `ODC.Web.UnitTests/Hosting`, which read them as text and start nothing. A
  deliberate change of a sample changes its test in the same commit:
  - `StackSamplesTests` (`deploy/stack`): images pinned by digest, the published ports, who shares a network with whom,
    the web process reached only through the proxy, containers read-only, without capabilities and with limits, no
    secret in a variable, which process holds which secret, the roles and the delivery, the broker accounts' rights, no
    check turned off;
  - `ContainerSamplesTests` (`deploy/container`, `deploy/nginx`): pinned versions, the database and the proxy of CI,
    only the lines a trial changes, the proxy's own 429, its switch of the maintenance (503, the page and the problem
    JSON), no code or parameter in its log, nothing of the trial in production;
  - `DeploymentSamplesTests`: the units of systemd, the worker's `odc-worker.service` too;
  - `LogStackSamplesTests`: Fluent Bit reads only the cabinet's files, no other container can write as the cabinet,
    nothing is lost silently, the masks and the mapping, the rights of OpenSearch's accounts, no default password, the
    retention;
  - `ProcessingImageTests`: the images of the processing service and of the gateway stand on the bases of the cabinet's, that of the
    validation service on pinned Java ones; each runs as 1654 and opens one port.
- `WorkerHostTests` (there too) starts the host as a worker: the health alone, no signing key, each role's checks;
  `AuthHostTests` as an authentication server and as a web process beside one: who maps which addresses, who has the
  signing key. `BackChannelListenerTests` (`ODC.Web.UnitTests/BackChannel`) open the back channel with real TLS:
  only a certificate of the pinned authority under an allowed name is let in, and the site's port answers nothing of
  it. The unit `odc-auth.service` and the drop-in `odc.service.d/web.conf` are held by `DeploymentSamplesTests`.
- The processing service is tested in `services/processing/tests/ODC.Processing.Tests`
  (`services/processing/CLAUDE.md`), its client in `ODC.Platform.UnitTests/Infrastructure/Processing`; both read
  `tests/fixtures/processing`. Its tests of the recognition run the real Tesseract and Poppler, which CI installs.
- The notification gateway is tested in `services/gateway/tests/ODC.Gateway.Tests` (`services/gateway/CLAUDE.md`), its settings in
  `ODC.Platform.UnitTests/Infrastructure/Gateway`, the cabinet's two ways to Telegram in `TelegramTransportTests` of Notifications.
- The European validation service is tested by Maven (`services/validation/CLAUDE.md`), its client against a stub server in
  `ODC.Platform.UnitTests/Infrastructure/Validation`, what the import makes of its answer in `EuropeanCheckTests` of Documents.

## Helpers

- `TwoOrganizations.As(user, configure)`: `Get<T>()` resolves a service of that container; the `configure` hook replaces services, e.g. `ScriptedIdentity.Register`
  (records calls like `"ResetAuthenticator a@b"`, `BeforeSave` to change the account right before its save, `Outcome` to fail them, `ValidCode` "123456") and
  `RecordingAudit.Register` (`Entries`, `Actions()`). `Written` holds what the fake spreadsheet wrote last.
- `As(user)` resolves the user's permissions with `Task.Run` around a synchronous wait: xUnit's synchronization
  context deadlocks a plain `.GetResult()` on EF Core async calls.
- `Eventually.UntilAsync(condition, timeout, "what is awaited")` / `GetAsync(probe, …)` wait for background work (a
  hosted service, a queue) with growing pauses and fail with the description; never a bare `Task.Delay`.
- Fire-and-forget senders (`LiveChatEvents`, …) complete synchronously with fake clients that return completed tasks,
  so a test can assert right after the call.

## Rules

- Tests run in `uk-UA` (`TestEnvironment`); assert Ukrainian messages or switch the culture explicitly.
- Pass `TestContext.Current.CancellationToken` to every method that takes a token (analyzer xUnit1051 is an error).
- StyleCop applies here too: document classes and helpers (test methods themselves need no XML docs); member order
  (SA1201/SA1202/SA1204: fields, properties, public test methods, then private static and private helpers).
- When an entity passed in from one scope is changed in another, load it again in that scope (EF tracking conflicts).
- **A failure the tested code swallows** (a background service, an event handler): set the environment variable `ODC_TEST_LOG` to
  the path of a file and `FileLogProvider` (`ODC.Testing`) writes there the warnings and errors of the worlds' containers.
- `TwoOrganizations` and `DocumentWorld` register an empty `IConfiguration`, which options that bind lazily read; a test of a
  setting configures the options in the `configure` hook.
- A handler with a new dependency: register it (or a fake) in `TwoOrganizations.As(...)`; the container fails to resolve
  the handler otherwise.
