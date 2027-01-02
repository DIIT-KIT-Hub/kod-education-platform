# CLAUDE.md — ODC / КОД (Organizational Documents Cabinet, Кабінет організаційних документів)

Electronic document management for any organization: documents with signing routes and an **electronic signature on a
qualified certificate, made in the browser** (a file key gives an advanced signature, never called a qualified one: `docs/SIGNING.md`), several organizations with arbitrary unit trees, roles and permissions per
position, news, profile, admin panel, user manual. The UI is Ukrainian with a full English translation.
`README.md` (Ukrainian) is the overview and `docs/` the user/operator documentation (security, signing, API,
development, client, configuration, deployment, organization databases); this file is the working guide for changing the
code.
Every project has its own `CLAUDE.md` with its layout, rules and pitfalls — read the one of the project you touch:
`src/ODC.Web` (the host and the guide to the server's code: vertical slices, mediator, domain events),
`src/ODC.Platform`, `src/ODC.SharedKernel`, `src/Modules` (the modules and their contracts), `src/ODC.Client`,
`tests/` (the guide all test projects share) and every project in it, `services/processing` and `services/gateway` (each a
process of its own with a solution of its own). The architecture and its decisions: `docs/ARCHITECTURE.md`,
`docs/adr/`.

Naming: the solution is `OrganizationalDocumentsCabinet.slnx` (the English expansion of the logo), projects are `ODC.*`
(namespaces too), and every runtime identifier uses the same prefix: cookies `__Host-Http-odc.*`, claim types `odc:*`, JWT
issuer `urn:odc`, Data Protection application `ODC` and purposes `ODC.*`, the embedded translation prefix `odc-i18n:`,
the user-secrets id `odc-web-…`, log files `odc-*.log`, the database `odc`, demo accounts `@odc.local`. The old `kod`
names are gone (only the git branch `KOD/full-refactoring` and the repository folder keep them). Changing any of these
identifiers signs everyone out or makes stored keys unreadable — acceptable during development, not after a release.

ODC.Web is an ASP.NET Core Web API (REST under `/api/v1`, a SignalR hub, image and signing endpoints) that also serves
the React single-page application (`src/ODC.Client`) at the root of the site. It is the host of a modular monolith: the
platform and seven modules, each an assembly of its own, in one process. There are no server-rendered pages. A
deployment may run that process twice, as a web process and a worker, with a broker, a backplane and the processing
service around it: "Processes and services" below.

## Commands

```bash
# Build everything with tests. Use your own configuration name (Lead, Release, …): the user often runs the app
# from bin/Debug, which locks the Debug output (what `Lead` is: docs/DEVELOPMENT.md, "Тести"). Warnings are errors ("Conventions": the analyzers).
dotnet build tests/UnitTests.slnf -c Lead -v q -nologo -p:SkipClientBuild=true 2>&1 | grep -E "error|warn" | sort -u

# Tests (xUnit v3 on Microsoft Testing Platform; several minutes; every database test runs on PostgreSQL, see tests/CLAUDE.md):
# every unit and architecture project one after another, or one project by its folder
dotnet test --solution tests/UnitTests.slnf -c Lead --no-build --max-parallel-test-modules 1
dotnet test tests/Modules/ODC.Modules.Documents.UnitTests -c Lead --no-build

# Integration tests: the whole app in memory on a throwaway PostgreSQL database, through HTTP (several minutes)
dotnet build tests/ODC.IntegrationTests/ODC.IntegrationTests.csproj -c Lead -v q -nologo -p:SkipClientBuild=true
dotnet test tests/ODC.IntegrationTests -c Lead --no-build

# The processing service has a solution of its own, which neither build above holds; its tests need no database.
dotnet build services/processing/ODC.Processing.slnx -c Lead
dotnet test services/processing/tests/ODC.Processing.Tests -c Lead --no-build
# So has the notification gateway.
dotnet build services/gateway/ODC.Gateway.slnx -c Lead
dotnet test services/gateway/tests/ODC.Gateway.Tests -c Lead --no-build
# RealBrokerTests (tests/ODC.Platform.UnitTests) need a real RabbitMQ: ODC_TEST_BROKER holds the AMQP address of a
# virtual host of the tests alone, never the cabinet's; without it they are skipped (tests/CLAUDE.md).

# Run (migrations and seeding run at startup). The user's own instance is usually on https://localhost:7180;
# for your own verification use the launch config "odc-web-verify" (port 7181, -c Lead) in .claude/launch.json.
dotnet run --project src/ODC.Web --launch-profile https

# Migrations (local tool), one set per database. Build with a non-Debug configuration if the app is running.
dotnet tool restore
# (environment variable SkipClientBuild=true: -p: is not passed through dotnet ef)
dotnet ef migrations add <Name> --project src/ODC.Web --configuration Lead --context MasterDbContext --output-dir Migrations/Master
dotnet ef migrations add <Name> --project src/ODC.Web --configuration Lead --context OrganizationDbContext --output-dir Migrations/Organization
```

```bash
# React client (src/ODC.Client; Node 24+, pnpm). In development ODC.Web serves its dist/ (Spa:Root). Building ODC.Web
# (F5 in Visual Studio, dotnet run/build) runs pnpm install/build itself when the lockfile or client sources are newer
# than the last result (incremental targets in ODC.Web.csproj); -p:SkipClientBuild=true skips that.
cd src/ODC.Client
pnpm install
pnpm build                  # tsc -b + vite build (production; fails on a missing English translation)
pnpm dev                    # vite build --watch in development mode (sourcemaps); reload the page after a rebuild
pnpm typecheck && pnpm lint && pnpm test
pnpm e2e:server && pnpm e2e  # Playwright on an isolated server (two terminals; src/ODC.Client/CLAUDE.md "End-to-end tests")
pnpm format                 # Prettier (indent from .editorconfig: 4 spaces)
pnpm i18n:extract           # update src/locales/{uk,en}/messages.po after changing texts
pnpm api:types              # regenerate src/shared/api/schema.d.ts from a running server's /openapi/v1.json
                            # (the script points at 7180; for your own server run the same command with 7181)
```

Publishing ODC.Web runs `pnpm install --frozen-lockfile && pnpm build` and copies `dist` (without source maps) into
`ClientApp` next to the app (`Spa:Root`); `-p:SkipClientBuild=true` skips the client build.

Secrets live in user-secrets of `src/ODC.Web` (`ConnectionStrings:Database`, `ConnectionStrings:Administration`,
`Seed:DemoPassword`, `Email:*`). Never print or commit them. The local accounts are those of production
(`docs/DEVELOPMENT.md`): the master's owner `odc` without powers, `odc_admin` with `CREATEDB` and `CREATEROLE`, the
requests as `odc_app`; `postgres` is not used by the app, and the tests (unit, integration, e2e) take the
administration account, like CI's, and drop their databases when a run ends (`tests/CLAUDE.md`; the e2e server when it stops). There is no admin password anywhere: the first administrator (`Seed:AdminEmail`) is created without a
password and activates the account by e-mail like everyone else. For your own runs set `Email:PickupDirectory` so
codes land in `.eml` files instead of real mailboxes (the user's secrets contain a real SMTP server).

A master database (`ConnectionStrings:Database`, e.g. `odc`) and one database per organization on the same server
(`<master>_org_<code>`, e.g. `odc_org_org`, `odc_org_fund`; see "Databases" below). The migrations of both contexts live in
the host (`src/ODC.Web/Migrations`, an `InitialCreate` each, of 2027-01-02: that squash folded the migrations added
since 2026-12-26 into it and came with changes of the schema itself — the deal rooms, the parts of a scan —, so no
earlier database has a way to it);
the start migrates the master (as its owner; the requests run as its application role `<master>_app`, created by the start) and every
organization's database. A database created
before the squash of 2027-01-02 cannot be migrated: drop the master and every `<master>_org*` database and the roles
`<master>_app` and `<master>_org_*_owner` / `_app`, and let the start create them again (ask the user first — it is their data). Never run
`dotnet ef database update`: the design-time connection is the master's.

The migrations are pinned: `tests/ODC.ArchitectureTests/MigrationHistory/MigrationList.txt` names them in order
(`MigrationListTests`); a new migration is appended with `ODC_UPDATE_MIGRATION_LIST=1` on that test class, and only a
deliberate squash rewrites the file (`ODC_UPDATE_MIGRATION_LIST=rewrite`) — before the first release only (a git tag
`v*`; the CI gate refuses a squash after it). A new migration is appended to `MigrationOperations.txt` too:
`ODC_UPDATE_MIGRATION_LIST=1` on `MigrationOperationsTests` (review R7-B01). Databases and backups made before a squash
cannot be migrated or
restored by the new version; the manual path through the intermediate builds is in `docs/DEPLOYMENT.md` («Бази,
створені до зведення»).

Operator commands (the app with its usual settings does the work and stops; run as the service's account, never as root:
the command refuses with exit 2 unless `ODC_ALLOW_ROOT=true`; on Unix the start and every command also refuse with exit
2 while an existing data folder — `App_Data`, `Storage:PrivateRoot`, `Organizations:BackupRoot`, the log's — belongs to
another account than the process's, unless `ODC_ALLOW_OTHER_ACCOUNT=true`: `Hosting/DataFolders`;
`docs/ORGANIZATION-DATABASES.md`):
`dotnet run --project src/ODC.Web -c Lead -- migrate` | `backup CODE|platform|--all` | `restore CODE FOLDER [--without-trail] [--take-storage]` | `restore platform FOLDER [--take-storage]` |
`rotate-passwords CODE|--all` | `rotate-file-key CODE|platform|--all` | `trust-list [approve TAG]` | `audit-archive CODE|platform|--all YYYY-MM-DD` |
`audit-archive show CODE|platform FILE` | `audit-verify CODE|platform|--all` | `audit-verify accept CODE|platform --yes` | `outbox dead CODE|platform|--all` | `outbox retry CODE|platform ID|--all` |
`outbox discard CODE|platform ID --yes` | `email dead` | `email retry ID|--all` | `email resume` | `email discard ID --yes` | `email domain` | `storage copy --to s3|folder [--verify]` | `maintenance status` | `maintenance on read-only|full […]` | `maintenance until "YYYY-MM-DD HH:mm"` | `maintenance off` | `platform-key lost [--yes]` | `grant-administrator EMAIL [--yes]` | `anonymize-account EMAIL [--yes]`
(`Hosting/OperatorCommands`).

**CI** (`.github/workflows/ci.yml`, on pushes to `develop` and `KOD/full-refactoring`, pull requests and by hand; a newer
run of the same pull request cancels the older one, a push or a run by hand is never cancelled — each gets a concurrency
group of its own, review R7-Q06): every job that needs .NET installs the SDK `global.json` names (`11.0.101`, whose
runtime is 11.0.1; `rollForward: latestPatch`) and `.github/dotnet/runtime-gate.mjs` fails the job on a
runtime older than 11.0.1 (the security bulletin; the host refuses one at its start: `Hosting/RuntimeVersion`, review
R7-V03); the server job builds in
Release (locked restores), checks that both models match their migrations (`dotnet ef migrations
has-pending-model-changes`); the samples job, which builds nothing beside its secret (the built document tests come
from the server job as an artifact; audit OPS-11), unpacks the real signature samples (`tools/SigningSamples/archive.mjs`,
`docs/signing-samples.md`) only in runs of the protected branches' own code — a push or a run by hand on them, which
enter the GitHub environment `signing-samples` that alone holds the secret `SIGNING_SAMPLES_KEY` (review R7-V01) — and
there their tests must pass and a missing key fails the job (R7-Q01), and before its tests run the job gives up sudo,
Docker and `ptrace` for good (review R7-C05); pull requests (also from branches of this
repository) and forks skip them with a notice and fail when the key reaches them anyway (a repository secret of that
name), and runs the client's check of the real signed PDFs (`pnpm vitest run
src/shared/signing/pdfRealSamples.test.ts`). The server job runs the unit and integration tests
(`LD_LIBRARY_PATH` names the IIT modules' folder, as the systemd unit of `docs/DEPLOYMENT.md` does) — like the e2e job, under the account `odc_ci`
(`CREATEDB`, `CREATEROLE`, never `SUPERUSER`, as in production; `AdministrationAccountTests` reproduces the PostgreSQL 16+
`GRANT … WITH ADMIN OPTION`) — on a PostgreSQL 19 service with `pg_dump` 19 (TRX and
Cobertura reports as artifacts; `.github/coverage/coverage-gate.mjs` fails a run below its minimum line coverage —
raise the minimums in `ci.yml` when coverage grows; a report a failed run did not write fails it with exit 2; the
coverage runs with `.github/coverage/coverage.settings.xml`, dynamic instrumentation only: the static one rewrites the
assemblies the tests read, review R7-B02), with a RabbitMQ service beside the database for `RealBrokerTests` (the very
image of `deploy/stack/compose.yaml`, pinned by digest, which `workflows.test.mjs` holds equal; a user and a virtual
host of the tests alone, named in `ODC_TEST_BROKER`), builds `services/processing/ODC.Processing.slnx` and `services/gateway/ODC.Gateway.slnx` and runs their
tests (without coverage; their lines are gates of `workflow-rules.mjs`; the job installs Tesseract with the Ukrainian and
English data, Poppler's tools and the Liberation fonts for them), and lists
vulnerable NuGet packages (of the cabinet's solution and of both services'), before the tests (the job has 90
minutes, the unit tests 60 of them: review R7-E01) — the integration tests, the coverage gate and the package list run after failed steps too,
on their builds' outcome, the second build after a first one that failed, and every check of the client job after one
that failed (`!cancelled()`, review R7-X04) —; the deployment job reads `deploy/` with the pinned nginx (`nginx -t`)
and `systemd-analyze security` of both units, `odc.service` and `odc-worker.service` (audit OPS-04, OPS-05); the client job runs
typecheck, lint, tests, the production build and `pnpm audit --prod`; the e2e job runs Playwright (`pnpm e2e`) on
the built client and a Release server with the demo data; the migrations job (pull requests, pushes, by hand) first runs
the self-tests of the CI gates (`node --test` of `.github/{migrations,codeql,dotnet,coverage,tests,release}/*.test.mjs`; `workflows.test.mjs` holds the workflows to their
rules (`.github/tests/workflow-rules.mjs`, a strict reader: triggers, permissions, secrets, actions, scripts, caches and
the exact line of every gate; a deliberate change of a gate's line or minimum changes it there too, review R7-C04; and
what switches a check off without a word, review R7-D02: a step with an `id` is one the rules name, runs its line and
stands above whatever asks `steps.<id>`, and `needs`, the `with` of every action, `concurrency` and the variables a
gate reads — `GENERATED`, `TESTS`, `TAG`, `COMMIT` — are exactly what the rules name):
actions pinned by commit, no build beside a secret, PostgreSQL's version and digest), then
`.github/migrations/migration-list-gate.mjs` judges the **transition** from the base (a pull request's base branch as merged — `HEAD^1` of the merge commit
checked out, review R7-W08 —, a
push's previous head — fetched, or the job fails) to the change: the base's migrations stay the first ones and every
migration both name keeps its files (`<id>.cs`, `<id>.Designer.cs`) byte for byte, unless `docs/migration-squashes.md`
records exactly that transition (`` `<hash of the base's list>` → `<hash of the new list>` ``, review R5-V01) — and never
once the base holds a release, a git tag `v*` among its ancestors (`git tag --merged`; the job fetches every tag;
`CONTRIBUTING.md` "Releases", review R7-X02) —, and the migrations folder holds exactly the two files of every listed
migration in its database's folder and the two model snapshots, nothing else (review R5-X01, like
`MigrationSourceTests`), and no C# source under `src/` and no build file outside `tools/` holds what could make the compiled
assembly or its PDB name another file than the one compiled — only harmless directives (no `#line`, no `#pragma checksum`), UTF-8, no
`PathMap`, response file or added `<Compile>` (review R7-Z01, `compiled-sources.mjs`, like `CompiledSourceTests`; no
record allows it), nor an interceptor (`InterceptsLocation`, or a build file that turns them on), which would replace a
call of a released migration from another file (review R7-A01; `MigrationAssemblyTests` reads the IL of the compiled
migrations for the same), nor a `global using`, a using alias or a build file's `<Using>` that is not on the short lists
of `compiled-sources.mjs` and `CompiledSourceTests`; and `MigrationOperations.txt` holds one fingerprint of what every
listed migration does, which never changes for a released one (review R7-B01); CodeQL (C#, JavaScript/TypeScript and the
workflows; `security-extended`; its matrix has `fail-fast: false`, so one language never cancels another, review R7-C01)
keeps its
SARIF as an artifact and `.github/codeql/codeql-gate.mjs` fails on an error or a security severity of 7.0+ unless
`.github/codeql/accepted.json` lists that very finding — rule, file, start line and the trimmed text of the line (and the
SARIF fingerprint, optionally) with the reason; another finding of the rule in the file, or the same one moved, blocks
(review R7-V04). On the build server (`CI=true`) a test that needs PostgreSQL
or its tools fails instead of skipping (`Required.SkipWhen` in both test projects). The repository settings CI relies on
(branch protection with the required checks, the environment `signing-samples`, secret scanning and push protection)
are the owner's, listed in `CONTRIBUTING.md` ("Repository settings"). **Releases** (`.github/workflows/release.yml`, tags
`v*`; audit OPS-01): the gate job checks the tag, the branch and the CI run of the commit, the build job packs a
portable publish (the lock files name no runtime identifier) with a CycloneDX SBOM and without any right to write,
the publish job (environment `release`) attests, refuses a tag that names another commit by then than the gate judged
(review R7-C07), verifies and publishes; only that archive is deployed. The gate judges the CI run of the tag's own
commit: a run started by hand judges the head of the branch, never an older commit.
`vulnerabilities.yml` compares the locked packages with the advisories every day (audit OPS-07), once it is in
`develop`: a schedule runs only from the default branch (review R7-D04). Process and policy: `CONTRIBUTING.md` (small pull requests
into `develop` with CI), `SECURITY.md` (reporting, secrets), `docs/threat-model.md` (update it with a new asset, entry
point or trust boundary), `.github/CODEOWNERS` (tenancy, identity, signing, `/deploy/`, `/services/processing/`). The
REST API table of `docs/API.md` is
generated (`ApiReferenceTests`, `ODC_UPDATE_DOCS=1`).

Tooling on this machine: Windows, Git Bash + PowerShell, Node.js available (use it for scripts), `python` is only the
Store stub. Bash heredocs with Ukrainian text and quotes sometimes break — write scripts to the scratchpad with the
Write tool and run them with `node`. `/tmp` in Git Bash is not visible to Windows Node: pass `$(cygpath -w /tmp/x.js)`.

## Architecture (modular monolith, vertical slices, .NET 11 / C# 15 + React)

The server is a **modular monolith** (docs/ARCHITECTURE.md, ADR 0001 and 0002): one process, seven modules — business
capabilities, each an assembly of its own with a contracts assembly —, the platform and the host. Inside every project
the code is organized by feature (vertical slices with CQRS): a use case is a folder `Commands/<UseCase>/` or
`Queries/<UseCase>/` with its request and handler, a file each (and the DTOs only it uses); its address is
a minimal API endpoint in the same folder (`<UseCase>Endpoint`, ADR 0007), and `<Feature>/Endpoints/<Name>Endpoints.cs` lists the
addresses of a feature with what they share. A feature folder holds nothing but slices, folders of one kind (`Dtos`, `Domain`, `Persistence`, `Services`,
`EventHandlers`, `Endpoints`, `Options`) and sub-features (ADR 0005, `FolderLayoutTests`). The client is sliced by
feature the same way. Details and rules: `src/ODC.Web/CLAUDE.md` and the guide of each project.

```
src/ODC.SharedKernel    Entity, Result/Error, Guard, domain and integration events, request markers, the permission
                        catalog and attributes, Texts, shared DTOs, paging. References nothing of the cabinet.
src/ODC.Platform        Messaging (our own mediator: IRequestHandler<,> injected directly, decorators
                        Logging(Authorization(AuditScope(DomainEvents(handler)))); no MediatR), Endpoints (the secure /api/v1 group,
                        Result → HTTP), Security, Shared (the platform's entities: User, Member, Role, OrganizationUnit,
                        UnitType, the registry, MediaFile, AuditEntry; access rules, e-mail layout, files, media, the
                        translations), Modules (IModule, ModuleCatalog, IModuleSeed), Infrastructure (EF Core +
                        PostgreSQL: MasterDbContext, OrganizationDbContext, DataPlacement, MemberSync, seeding; tenancy,
                        Identity + JWT, e-mail outbox, file/media storage (libvips → AVIF), sanitizer, audit, the
                        transactional outbox, background jobs, the report service and its PDF writer, the broker's and
                        the processing service's clients). Knows no module.
src/ODC.Processing.Core  The leaf library the cabinet and the processing service share: encoding (libvips), the launch
                        of the converter and of other programs, reading tables (XLSX, CSV), lanes, protocol, limits,
                        the pinned authority. References nothing of the cabinet.
src/ODC.Channels.Core   The leaf library the cabinet and the notification gateway share: Telegram's Bot API and the gateway's
                        protocol. References nothing of the cabinet.
src/Modules/ODC.Modules.<Module>   Organizations, People (structure, users, roles, audit log), Identity (sign-in,
                        activation, profile), Documents (documents, signatures, signing relay, trust list, home page,
                        packages, registration, resolutions, acquaintance, cases, contracts, counterparties, templates),
                        Communication (chats, news + discussion, requests, news images), Notifications (in the
                        cabinet, by e-mail, push and Telegram), Integrations (API keys, webhooks, MCP, the jobs' addresses). The root holds
                        <Module>Module.cs, feature folders (the main one too: Documents/Documents) and PublicApi/ (the
                        implementations of its contracts). References the platform and contracts.
src/Modules/ODC.Modules.<Module>.Contracts   What other modules may use, by kind: Dtos/, Events/ (integration
                        events), Queries/, Services/ (fact interfaces). References only the shared kernel.
src/ODC.Web             The host: Program, Hosting (DI, pipeline), Logging, Spa, Realtime (SignalR hub),
                        Composition (ApplicationModules), the migrations of both databases.
src/ODC.Client          React SPA at / (see "React client").
services/processing     The processing service: images, .docx files, scans and tables in a process of its own (its
                        own solution).
services/gateway        The notification gateway: alone holds the bot's token and speaks to Telegram (its own solution).
deploy/container        The cabinet in one container for a trial (its image is the stack's too); deploy/stack: the
                        Compose stack of web, worker, processing, PostgreSQL, RabbitMQ, Valkey, nginx, scanner and logs.
tests/Modules/ODC.Modules.<Module>.UnitTests   A module's domain rules and slices through the real pipeline (PostgreSQL).
tests/ODC.Platform.UnitTests, ODC.Web.UnitTests   The platform (pipeline, outbox, JWT, tenancy, files, e-mail); the host.
tests/ODC.ArchitectureTests   The rules of the whole server: project references, module boundaries, endpoint security, API
                        contracts, migrations, localization.
tests/ODC.Testing       The support the test projects share (databases, a cabinet with two organizations); no tests.
tests/ODC.IntegrationTests  The real host over HTTP (WebApplicationFactory) on a throwaway PostgreSQL database: sign-in
                        with the authenticator, activation by e-mail, sessions, administration, documents, chats,
                        requests, API keys and webhooks, and what one organization must not see of another.
```

- A module reaches another only through its contracts (`ModuleArchitectureTests`: project and assembly references,
  the host taking a module only through its module class, internals visible only to the tests); side effects in other
  modules go through **events** (e.g. notifications and webhooks react to `DocumentSigningProgressed`, notifications to `DocumentCommentPosted`, `TicketSubmitted`,
  `ChatMessagesPosted`, `NewsCommentPosted`, `ItemSeen`), delivered after the request succeeded.
- Pragmatic DDD: aggregates with invariants and domain events; no repositories (slices use `MasterDbContext` and
  `OrganizationDbContext`; a module reads its own entities with `Set<T>()`). Events other modules react to are integration
  events (`IIntegrationEvent` + a stable `[IntegrationEvent("module.event")]` name): the **transactional outbox**
  (`Infrastructure/Outbox`) writes them into `outbox_messages` of the database being saved, in the same save, the
  request delivers them right after it succeeded (`OutboxDelivery`: every handler in a scope of its own as the
  system with the message's organization entered — `OrganizationScopes.RunAsServerAsync`, whose mark (an `AsyncLocal`)
  makes every scope the handler opens in other organizations the system's too, never the request's person (review
  R4-Q05) —, the bookkeeping in a context
  of its own saved per message, so a handler that fails or clears its change tracker spoils nothing else; a
  cancellation is no failed attempt; events raised only after the request's last save are written in a scope of their own,
  tried again after 200 ms, 1 s and 3 s within 10 s: what still cannot be written fails a reaction, whose message is
  delivered again, but never a request, whose change is made — it is lost, told by a critical line, `odc.outbox.lost` and a
  readiness degraded for a day in that process: `OutboxStatus.RecordLost`; raise an event before the save, which writes
  both at once), and `OutboxDispatcher` delivers what is left after a minute, with growing pauses,
  dead after 10 failures (the health check turns degraded): every 5 s it visits only the databases `OutboxSchedule`
  expects a due message in (a save that wrote messages, a failed delivery's next attempt, the next message a visit
  saw), and once a minute it sweeps the master and every ready organization with one indexed read each (an advisory
  lock per database for a visit). The events of one change go in `IntegrationEventOrder` (`First = true`:
  `GuestsAdmitted` before the rest), and that order is a dependency, not a hint (review R4-Q01): every message a scope
  writes carries the scope's `OutboxLedger.Batch` (`outbox_messages.batch`) and a first one `goes_first`; a delivery
  (the request's or the dispatcher's) runs the first messages first and puts the others of their batch off, with no
  attempt counted (`OutboxMessage.Postpone`), while one of the same database is neither processed nor dead, to the
  moment it is tried again — a dead admission keeps nothing waiting. A visit of the dispatcher takes a page of 100 due
  messages and adds the due first messages of the page's batches even when they are not on it (review R4-V01: a batch
  whose admission was written after a whole page of its other messages would otherwise be postponed for ever). A dead
  message waits for the operator (`OutboxAdministration`, command `outbox`: `dead` lists them without the payload,
  `retry` makes one or all due again with their attempts forgotten, `discard --yes` removes one with its inbox rows; both
  audited as `outbox.retried` / `outbox.discarded` in that database's trail, review R4-Q06; of a discarded one an
  organization's trail names only the event's type and the exception, the platform's trail and the log the whole error:
  review R4-W05). `inbox_messages` remembers
  which handler had which message, so a retry runs only the others; a row lives as long as its message (processed ones
  go after 7 days, dead ones after 30, the inbox rows of a message only with it: review R4-W04 — a retry of a dead
  message in the weeks between ran every handler again). It keeps a retry from repeating a handler that succeeded, not
  two deliveries at once from both running it: that is what the handlers' own keys are for (below). Their handlers get only what the event carries (no current user), are audited as the system naming the
  event (`PendingAudit.BeginReaction`) and must bear a second delivery: one that writes into another database keys
  what it writes by the message (`DeliveredMessage.Id`, scoped; notifications keep it as `OriginId`, unique with the
  recipient and kind, so even two deliveries at once notify nobody twice). Reading a payload or creating a
  handler happens per message, so a failure there is one failed attempt of that message (a handler that needs an
  organization's database cannot be created in the master's round), and the master's round failing never keeps the
  organizations' messages back.

### Processes and services

One process that does everything is the default and stays supported; everything below is off without its settings (ADR
0009; the operator's side: `docs/STACK.md`, `docs/DEPLOYMENT.md`). The modules stay in one code base and one image.

- **Roles**: `Hosting:Role` is `All` (default), `Auth` (the sign-in, the profile and the tokens: ADR 0010), `Web` (answers the
  other requests) or `Worker` (the background work, and over HTTP only `/health/live` and `/health/ready`); another
  value ends the start with exit 2. A web process needs an authentication server beside it. `IProcessRole` tells it at run
  time, `services.FindProcessRole()` while services are registered. A worker has no API, no sign-in schemes and no
  signing key. The operator's commands run in any role.
- **Every background service names its place**: `AddBackgroundWork<T>(WorkPlace.…)`; `AddHostedService` is banned
  (RS0030). The rule for a new one:
  - `Worker`: the work belongs to the cabinet and the databases hold all it needs. The usual answer.
  - `Web`: it keeps something the requests need in this process's memory, or watches what only they use
    (`ConversionCheckService`, `LiveSignInCheckService`, `SignatureAgeService`, `SigningLibraryCheckService`,
    `TrustListRefreshService`, `UnscannedUploadsNotice`, `WordFormsWarmup`).
  - `Auth`: it watches what only the process that issues the tokens has (`JwtKeyMonitor`).
  - `Every`: it finishes what this very process remembers (`DeferredOrganizationsService`, and `BrokerService`, which is
    registered only with `Broker:Host`).

  `BackgroundWorkTests` lists those outside the worker: a new line there is a decision. A worker may run twice for a
  moment (a deployment), so its work still takes its advisory lock or claims its rows.
- **`Organizations:Servers` counts the processes that answer requests, `Organizations:Processes` every process that
  opens the databases**, the workers too (`OrganizationOptions.ProcessCount()`: without the setting, `Servers`). By
  `Servers`: the shares of the rate limits, the need of a common signing key. By `Processes`: the `CONNECTION LIMIT` of
  every application role, the connection budget, the warning of an unshared `BackupRoot`, the need of the backplane.
  Where this guide says "every server" of pools, locks and connections, a worker is one. All processes get the same two
  numbers: each start sets the roles' limits. Refused at the start: fewer processes than servers, a role other than
  `All` with as many processes as servers, more than one process without `Realtime:Redis:ConnectionString`.
- **The authentication server** (`Hosting:Role=Auth`, ADR 0010; `Authentication:Server:*`,
  `Organizations:AuthServers`): it alone holds the key that signs tokens (`IProcessRole.IssuesTokens`); a web process
  holds only public halves (`Authentication:Jwt:VerificationKeyPaths`, `JwtVerificationKeys`) and refuses to start with
  a private one (`JwtKeyFile.FindPublicOnlyProblem`). A module maps the addresses of the sign-in in
  `IModule.MapAuthEndpoints`, everything else in `MapEndpoints`; the proxy sends
  `/api/v1/{auth,profile,sign-in-providers}` (also under `/o/{code}`) there, except `PUT /api/v1/profile/photo`, a
  stranger's file, which stays with the web process and only drops the access cookie (`SignInCookies.DropAccess`): a
  new address of a sign-in goes under one of the three (`EndpointPlacementTests`), and one that reaches the wrong
  process answers 404 (`AuthServerAddresses`). A web process checks a token by itself and has an expired one renewed
  over the back channel (`ISignInRenewals`: `RemoteSignInRenewals` → `AuthServerClient`, HTTP/2 with mutual TLS and
  the pinned authority, `POST /internal/v1/renewals`; the listener of the authentication server is
  `src/ODC.Web/BackChannel`, which admits only the names of `AllowedClients`). The answer is believed only about the
  very sign-in asked for, and the web process asks the database whether it stands before it sets a cookie. No answer
  is 503 `sign_in_unavailable` with `Retry-After` and the cookies kept, **never** an ended sign-in; an answer lost
  after the rotation is asked once more within the reuse interval. `Organizations:Servers` counts the web processes,
  `AuthServers` the authentication servers: the limits of the sign-in are shared among the latter
  (`OrganizationOptions.Issuers()`). An operator command needs none of it (`StartPurpose`). The databases and the
  Data Protection keys are still those of every process: the role takes the signing key from the web process, not
  the data (the next phases: ADR 0010).
- **The outbox and the broker** (`Infrastructure/Broker`, RabbitMQ; `Broker:*`, TLS and an account of its own per
  process): `Outbox:Delivery` is `Inline` (default: the request delivers what it wrote) or `Broker` (needs
  `Broker:Host`: `BrokerOutbox` hands the worker pointers and the request delivers nothing). **The rows of
  `outbox_messages` stay the only truth**: a message of the broker names a database and rows, never the content of an
  event, and one that is lost, repeated or forged changes nothing — `PointerDelivery` reads the rows under the lock of
  `OutboxDispatcher` and delivers by the same rules (one delivery of a process per database at a time, `OutboxGate`: a
  pointer waits for its turn without a connection of that database's pool), and while the broker is down the dispatcher's sweep delivers them
  after a minute. Nothing fails because the broker is down: `BrokerOutgoing` drops what it cannot send and the readiness
  is degraded.
  - Exchange `odc.outbox` → the quorum queue `odc.outbox.deliver`, refused ones to `odc.dead`; exchange `odc.signals` →
    a queue of its own per process, the only object the cabinet declares. The operator's definitions create the rest
    (`deploy/stack/stack-setup.sh`); a process only checks that it is there. `odc_web` writes pointers and cannot read
    them, `odc_worker` reads and cannot write them.
  - **Signals** (`ISignals`, the names in `SignalNames`) wake the other processes: e-mail, webhooks, backups, a changed
    registry or right, an ended sign-in. A signal is a hint: whoever gets one reads the database again, and every work
    keeps its own round for the one that never came.
  - What a handler of an integration event may assume: the change is committed, and nothing else. It may run in another
    process, later, a second time and without the request, so what it needs is in the event or in the database.
- **The processing service** (`services/processing`, its own guide there; `Processing:*`): with `Processing:Url` set
  images are encoded and .docx files converted there, over HTTP/2 with mutual TLS on port 8443: `POST /v1/images`,
  `POST /v1/conversions/docx-to-pdf`, `POST /v1/recognitions` (the text of a scan, asked by the worker: "Search in the
  texts"), `POST /v1/workbooks` (the rows of an XLSX or CSV file, only for `Workbooks:AllowedClients` when set),
  `GET /health/live`. Its callers are `RemoteImageProcessor` (`IImageProcessor`), `RemoteDocumentConverter`
  (`IDocumentConverter`), `RemoteTextRecognizer` (`ITextRecognizer`) and `RemoteTableReader` (`ITableReader`), through
  `ProcessingClient`. One that does not answer, or answers
  what the cabinet does not accept, is 503 `processing_unavailable` and never a fall back to this process; the readiness
  is degraded. **A new consumer of strangers' bytes goes there, not into the cabinet's process**: a parser with a bug
  then meets no database, no key and no way out. Size, type, signature, quota and the malware scan stay in the cabinet
  before anything is sent, and its answer is checked here (`RenditionCheck`, `ConvertedPdf`).
- **The notification gateway** (`services/gateway`, its own guide there, ADR 0013; `Gateway:*`): with `Gateway:Url` set it alone holds
  the token of the Telegram bot and alone speaks to Telegram, over the transport of the processing service (port 8443, mutual TLS, `ProcessingHandler`):
  `POST /v1/telegram/updates` (a long poll; the offset travels with it), `POST /v1/telegram/messages`, `GET /health/live`. **The cabinet
  calls it, never the reverse; it has no database, remembers nothing and decides nothing**: what a message may say, the person's choice, the
  limits, the codes and the lease stay in Notifications. Both ways stand behind `ITelegramTransport` (`DirectTelegramTransport`,
  `GatewayTelegramTransport`) over the one Bot API of `src/ODC.Channels.Core`. `Gateway:Url` beside `Notifications:Telegram:BotToken` is refused at
  the start, and the bot's number is then `Notifications:Telegram:BotId` (a separate web process needs it with `BotName` too). One that does not answer pauses the channel and
  degrades the readiness (`gateway`); Telegram itself degrades nothing, except a token it does not know: a 401 loses no message (`Unavailable`, tried again) and degrades the worker's readiness (`telegram-token`, `BotTokenState`) until an answer comes or for 15 minutes. Never log an address or an exception of Telegram: the token is
  in it. Another messenger ends there, its webhooks too.
- **The backplane** (Valkey or Redis, `Realtime:Redis:*`; "Real time" below) carries the live messages: what the worker
  sends to a person reaches the browsers connected to a web process. While it is not connected, `/api/v1/live/negotiate`
  answers 503 `realtime_unavailable` with `Retry-After` (`LiveBackplaneMiddleware`) and the pages try again.
  `Realtime:Redis:CertificateAuthorityPath` names the authority of its certificate (`RedisBackplane.TrustOnly`): then only
  a certificate that authority issued is accepted, whatever the system's store holds; it needs `ssl=true` and an existing
  file, else the start is refused. Never the library's `SERedis_IssuerCertPath`: it refused Valkey as soon as the same
  authority stood in the system's store too.
- **Two units of systemd** run the roles on one server: `deploy/odc.service` with `Hosting__Role=Web` in a drop-in and
  `deploy/odc-worker.service`, whose first lines name the steps.
- **The stack** (`deploy/stack/compose.yaml`, held by `StackSamplesTests`): the web process takes requests only on its
  address in the proxy's network and on the loopback, the worker's health only on the loopback, so a container taken
  over in another network cannot send requests past the proxy and its limits. The processing service admits `odc-web` and
  `odc-worker`, the gateway (the profile `gateway` with `compose.gateway.yaml`, off by default) `odc-worker` alone. The web process is given the address of `auth` in the back channel's network (`extra_hosts`): the two share
  several networks, and Docker answers a name with an address of any of them (found live: the renewals were refused). A secret is a file mounted where it is read, never a variable. `stack-egress.sh` writes the firewall rules
  of the containers' ways out and closes the machine itself to every network of the project, the internal ones too (the
  gateway of each is an address of the machine: security test S11-01). A network that is not internal and has no ports of
  its own (`edge`, one that only publishes a port, a companion's) lets nothing leave its bridge; an `apply` first finishes
  one that was cut off, so rules in force never go before the new ones stand; `check` also fails while a rule stands
  before the stack's (W4A-03, W4A-06, W4A-07), or while the rules differ from `.env`, which the script reads itself (R8-E05).
  `clamd` is named by its fixed address (`ODC_SCAN_NETWORK`), never by its name (R8-E02), and the proxy keeps the bodies under
  way in the volume `proxy-cache`, never in a `tmpfs` (R8-E01).
  `install.sh` installs it step by step (checks the machine, asks, writes `.env`, runs `setup`, writes the operator's two
  secrets through the standard input of a container, starts the stack): it does only what the steps of `docs/STACK.md` list by
  hand, and a new setting of `.env` it should ask for goes into `env.example` first (`StackSamplesTests`).

### Reports, exports and imports

ADR 0012. **Two kinds of files**: the cabinet's own (lists, sheets, protocols, import templates, the inventory of a case
archive) are written only by the report service; organizations' documents (and what `Composition` makes) never pass
through it.

- **The report service** (`Infrastructure/Reporting`, `IReportWriter`): a `ReportTable` as XLSX, CSV or PDF, a
  `ReportPaper` as PDF (the writer and the embedded Manrope are `Infrastructure/Pdf`; no browser). The house style has no
  parameter that turns it off: never write such a file another way (`ReportingBoundaryTests`). `ReportLane` bounds the
  writing (503 `report_busy`). A search shows in a file only that there was one.
  A page has room for some eleven columns: a wider table marks the lesser ones `IsDetail`, which a PDF leaves out, the last
  first, naming them under the table (Excel and CSV hold all); look at the PDF of a new export with real data.
- **Every export is a job** (the owner's decision of 2026-12-30), a short one too: the request only orders it (POST → 202 with the
  job, through `IReportDesk.OrderAsync`), the worker makes it, and the person takes the file at `/exchange` alone. Nothing downloads by
  itself. Never answer an export with a file. A blank import template and a stored original are no exports; a `GET` of a sheet with
  `inline=true` only shows it for printing. Closed to API keys and guests, refused in read-only maintenance.
- **There is no limit of rows** (`ReportExports.MakeAsync`): they are read in parts in one snapshot and spooled encrypted on the disk
  (`ReportSpool`). An Excel sheet holds 1 048 575 rows, a book three sheets, a PDF 50 000 rows; what is longer becomes a ZIP of several files
  (`ReportFileLimits`). What bounds it: `Jobs:MaxResultMegabytes`, `Jobs:MaxDuration`, the quotas and the disk.
- **Two lanes**: above `ReportLimits.QuickRows` (10 000; a PDF `QuickPdfRows`, 2 000) a handler answers `ReportLimits.TooLarge()` and the job
  starts again in the lane `Large`, which has a consumer of its own and one export at a time.
- **A new export**: a query of plain values returning `DownloadableFile`, an endpoint that orders it, `AddReportJob<TQuery>(kind, version, format)`,
  its name in the client's `subjectOf`, and an `IReportOrderCheck<TQuery>` when something must be refused before the order. A change of
  the query's shape takes a new version (else queued ones run as before; `job_outdated` for another). The client sends the order with the
  `Idempotency-Key` of that click (`headers: orders`): an order sent again after a lost answer is the same job, not a second one. An archive of an organization's own files
  goes through `IReportWriter.PackAsync` (the case archive, `documents.case-archive`).
- **The number in the menu**: `background_jobs.seen_at`; `GET /api/v1/jobs/unseen` counts what ended and was not seen, the page marks what it
  shows (`POST /api/v1/jobs/seen`).
- **A new import**: an `IImportJob` (permission, step-up, size, extensions; `RunAsync(input, apply)` answering problems
  per row) registered with `AddImportJob<TImport>`. It saves all at once and bears a second run. `POST /api/v1/imports/{kind}`
  checks size, extension, signature, quota and malware and stores the file encrypted; the worker only checks it, the person
  confirms a report without problems, the worker runs it again to save. Kinds: `people.users`, `documents.counterparties`.
- **Tables of strangers** are read by `ITableReader` alone (the processing service when `Processing:Url` is set): no
  formula is evaluated, hidden data refuses the file, limits of size, rows, columns, characters and time.
- **Jobs** (`Infrastructure/Jobs`, table `background_jobs` of the organization; addresses `/api/v1/jobs`, module
  Integrations `Exchange/`): the worker claims rows (`SKIP LOCKED`, a lease; signal `job.due`), runs one short export, one long
  export and one import of an organization at a time and pauses in maintenance. **The row is no authority**: the order, the
  confirmation and the result are sealed with Data Protection and compared before anything runs; the work runs through
  the usual pipeline as the person (`OrganizationScopes.RunAsPersonAsync`, banned elsewhere) only while their security
  stamp stands; rights that change between making and saving, or before a download (409 `job_rights_changed`), fail it.
  Only the owner sees a job. Limits `Jobs:*`, `Storage:Quotas:Jobs*`, `RateLimits:Exchange`; prepared files live 72 h, an
  import's source 24 h, rows 30 days; a file no row names goes only a day after it was stored (a save may be under way); **backups leave jobs and their files out**; a destruction of a case, erasing a person or an appeal's
  applicant expires the organization's prepared files. Metrics `odc.jobs.finished`, `odc.reports.written`.

### Maintenance mode

The whole cabinet, never one organization (that is a suspension), is announced, read-only or closed (ADR 0011; the operator's
side: `docs/DEPLOYMENT.md`, «Обслуговування кабінету»).

- **The truth is one open row** of the master's `maintenance_windows` (`MaintenanceWindow`), and the phase (`None`, `Announced`,
  `ReadOnly`, `Full`) a function of that row and the clock: the start comes by itself in every process. The planned end is an
  estimate (`overrun`), and a person ends the window unless it `EndsAutomatically`. `MaintenanceState` keeps the row in memory: read at
  the start, on the signal `maintenance.changed` and every `Maintenance:RefreshSeconds` (15); a master that does not answer leaves the last state.
- **One gate**, `MaintenanceMiddleware`, after the sign-in and the limits and before the organization is chosen. `ReadOnly` lets GET,
  HEAD and OPTIONS pass, `Full` nothing. **A new address is refused by itself**; one that must answer says why:
  `WorksWhileReadOnly("why")` for a read sent by POST or a mark of what was read, `WorksDuringMaintenance("why")` for the sign-in, the health
  and the maintenance itself; `MaintenanceSurfaceTests` lists them. A GET that changes something would slip through: write none.
- **The refusal** is 503 with `Retry-After`, `maintenance_read_only` or `maintenance`, and the state in the member `maintenance` (for
  SCIM in its own format); never a 401, a 404 or cleared cookies. API keys, SCIM, MCP and invited signers meet the same gate.
- **Who works meanwhile**: a platform administrator who turned the bypass on (`MaintenanceBypass`: the cookie `__Host-Http-odc.maintenance`, bound to
  the account, the sign-in and the window, believed only with `administration.all` in the token; step-up, audited). Never add a
  bypass by a header, an address or an IP.
- **A change** goes through `MaintenanceAdministration` (the page `/admin/maintenance` with the step-up, the operator's command): audited
  as `maintenance.*` in the platform's trail and e-mailed to every platform administrator. The messages are public plain text.
- **Every background service says what it does then**: `AddBackgroundWork<T>(place, DuringMaintenance.Continues | Pauses)`. `Continues` finishes what
  is saved or guards the process (outbox, e-mail, backups, the audit chain); `Pauses` is routine work that changes content, reminds or loads the storage,
  and awaits `MaintenancePause.WaitAsync` at the top of every round, before it opens a scope.
- The readiness is not degraded (that process serves the page of the maintenance). Read-only is no lock of the database.
- **While the application is stopped the proxy speaks**: the file `maintenance.on` makes `deploy/nginx/odc.conf` answer 503 with `maintenance.html` or
  the problem JSON (without the member). `proxy_intercept_errors` stays off. A restored master brings the state of its backup: `maintenance on full` before the servers start.

### Databases (master + organizations)

The plan (`docs`: the published "Бази організацій ODC" page) moves every organization into a database of its own.
All phases are done (2–8): two contexts, the registry and routing (every organization has its own database), the
client (addresses `/o/:code/…`, the switcher, lists gathered from all organizations), the work across organizations,
the maintenance (roles and secrets per database, encrypted files per organization, suspension and deletion, the
migrator, backups), the isolation tests (`IsolationMatrixTests`, `OrganizationLifecycleTests`,
`TenancyArchitectureTests`) and the guides (`docs/ORGANIZATION-DATABASES.md` for the operator, the manual's "intro-organizations" and
"admin-organizations"). A new endpoint that takes an identifier answers 404 for one of another organization (it is not
in this database) — add it to the matrix of `IsolationMatrixTests`.

- **Registry** (master): `organizations` (`Organization`: code, name, `DatabaseName`, `State` (Creating / Active /
  Suspended / Deleting), `SchemaVersion`, the encrypted passwords of its roles and key of its files) and `memberships`
  (`Membership`: who works in which organization — kept by `Memberships.SyncAsync` whenever positions change: a person
  with a position there is a member; a write that races another request is read again and retried, and every start
  brings the memberships in line with the positions of each organization's database: `Memberships.ReconcileAsync`).
  `OrganizationRegistry` (singleton) keeps the registry in memory for a minute as one immutable snapshot
  (`Invalidate` after a change; a read that was under way during an invalidation is not kept and is done again). The
  root unit of an organization's structure has the organization's identifier.
- **Routing** (`Infrastructure/Tenancy`): `/o/{code}/…` addresses are served as the plain ones
  (`OrganizationPathMiddleware` moves the code into `PathBase`); `OrganizationMiddleware` (after authentication)
  chooses the organization — the one of the address, else the person's earliest membership, else (a platform
  administrator) the first one — and enters it into the scoped `OrganizationContext`. An unknown or suspended code
  answers 404 `organization_not_found` to whoever is signed in; anybody else gets the answer of an existing one (audit
  TEN-09). `OrganizationDbContext` opens the database of `OrganizationContext.Require()`;
  without an organization it throws `NoOrganizationException` (409 `no_organization`): fail closed.
- **Permissions per organization**: the access token carries the union over the person's organizations
  (`IAccountPermissions`); `OrganizationMiddleware` replaces the permission claims of the request with those of the
  chosen organization (`OrganizationPermissions.Effective`; for a read cached for a minute in `AccessCache`, `Changed()`
  drops it; for a change — any method but GET, HEAD, OPTIONS — read from the database: review PIPE-06; a change reads the membership and the admission from the master too, and a guest or a platform administrator keeps of the token only what their organizations confirm: `KeepConfirmedAsync`, review R2-C04): a member gets their positions' permissions there; a platform administrator (`administration.all`) has every
  permission of their token in every organization they do not work in, and the platform-wide ones (`roles.manage`, `tickets.manage`, `news.manage`) follow the person;
  anyone else is a **guest**: admitted there by a member (`Participation.Admitted`: a participant of a route, a chat member) at most
  `documents.view`, `documents.sign`, `chats.use` (data rules decide what they see: the documents whose
  route names them, the chats they are in; in the chat picker only the people of their chats, or one person by the whole e-mail
  address: `SearchChatPeople`; a one-to-one chat they begin only with such a person — a companion of a chat, or one the request
  names by that whole address beside the identifier, never by an identifier alone: `OpenDirectChatHandler`, security test
  S7-01) plus the platform-wide ones, otherwise — someone who lost their positions there — only
  the platform-wide ones. `OrganizationMiddleware.EnterAsync` decides it; `OrganizationScopes` uses it for
  work across organizations on behalf of a person, so the pipeline checks their permissions *there* (else `System`).
  Changing a role's permissions drops the cache (`AccessCache.Changed`); taking platform-wide ones away — by the role, a
  position, an individual permission, the import or the end of a membership (`UserDirectory.SaveMembersAsync`) — ends the
  holders' sessions (one's own: the other ones), and `OrganizationMiddleware` never takes them from the token alone: a
  change asks the databases, a read the cache of a minute (JWT-01). When one of the person's organizations does not
  answer, both keep only what the others confirm (review PIPE-05): an administrator whose only organization granting the
  rights is down has no platform powers, reading included, until it answers (a read up to a minute longer).
- **Every request names its permission**: `[RequirePermission]` or `[NoPermission("why")]` (the person's own data,
  rules in the handler) on every request type (`ModuleArchitectureTests`); the `AuthorizationDecorator` checks it in the
  organization of the request; `AddMessaging` refuses to register a request with neither (audit OPS-10), and a handler is
  taken only by its interface, never by its class.
- **Leaving an organization**: `UserDirectory.SaveMembersAsync` raises `LeftOrganization` for everyone whose last
  position there is gone (`Memberships.SyncAsync` returns them; a start or a resume whose reconciliation ends a membership
  writes the event into the organization's outbox: `Departures`); `ChatOffboarding` takes them out of the organization's
  group chats (a chat they were alone in goes away) and out of its one-to-one chats (`ChatMember.LeftAt`, a query
  filter leaves them out of every chat query: they read and receive nothing of them, even as a guest let in later); the
  other person keeps such a chat as history (`ChatMemberDto.HasLeft`, no new messages) until a member opens the
  conversation again, which admits the person like a new chat would (`ChatMember.Return`: they join it anew then).
  A departure delivered late (the outbox trying again, a start announcing it) undoes nothing that happened since
  (review R2-Q04): a person who holds a position there again by then has come back and loses no chat at all
  (`Member.LeftAt` is not cleared on a return), and otherwise only what they joined up to the departure goes
  (`ChatMember.JoinedAt` ≤ `Member.LeftAt`), so the chats a member let them into since as a guest stay. What they were told
  there as a member goes by the same rules (`NotificationOffboarding`: the notifications up to `LeftAt`, read ones too,
  with the e-mails planned for them — a guest let in later would read the titles and quotations of that time; those about the
  platform, requests to the support and replies under the news, stay: security test S7-02). Their documents stay. A profile copy without a
  position is no member for the pickers and the signers' check: such a person is found and admitted only as anyone of
  another organization. The departure is recorded (`Member.LeftAt`, written with the `LeftOrganization` event in one
  save of the organization's database) and the admissions of that organization end in the same save of the master's
  memberships; a start or a resume announces departures before it ends the memberships it announced. A former member
  let in again is a guest: they see only the routes a member put them on after they left (`DocumentSigner.AdmittedAt`
  after `LeftAt`; `DocumentVisibility`), never what they authored or signed as a member — not to read, archive, delete,
  take the signing turn of or sign — and they are told of nothing else either (`DocumentFacts`: the awaited participants
  and the author only while they see it, `DocumentSigningFactsDto.AuthorSeesIt`; review R2-T02). Only putting a
  person on a route (again) admits them: saving a draft whose route still names a person who left keeps their
  `AdmittedAt` and admits nobody (`Document.SetRoute`, `DocumentService.AdmitSignersAsync`; review R2-Q02); taking
  them off and putting them on again does. Archiving and deleting a document need `documents.create` (one's own) or
  `documents.manage` (any), submitting and withdrawing `documents.create`: a guest holds neither.
- **A document opens to the participants of its route when it is sent** (audit finding OBJ-09, the owner's decision of
  2026-12-23), whatever their role and stage (a stage decides only whom the document waits for and who is told):
  `DocumentVisibility.SentRoutes` — in signing, signed, approved, or sent after they were put on the route
  (`Document.SubmittedAt` ≥ `DocumentSigner.AdmittedAt`: a refused document being corrected opens to nobody new), or
  holding a signature of theirs annulled since they were put on the route — is the one rule for the register, the card,
  the files and the evidence of a
  participation (`RouteParticipation`). A draft that names a person of another organization only copies the profile its
  row points at (`ExternalParticipants.IntroduceAsync`); every path that sends it admits them (`Document.IsSent`,
  `DocumentService.AdmitSignersAsync`). While the author corrects a document that came back (refused, or withdrawn with
  annulled signatures), whoever sees it only as a participant, and every guest, sees what they were sent (review R2-C02):
  `Document.SentVersion` (`document_sent_versions` with `document_sent_version_signers`), taken by the first change
  (`KeepSentVersion`) and dropped by `Submit`; `DocumentVisibility.FindShownVersionAsync` decides it for the card and
  the file, `GetWithheldAsync` for the register, its search, filter and sort. A new read of a document's texts, route or
  file asks one of them. An annulled signature opens the document only when it was annulled after the signer's
  `AdmittedAt`.
- **The other grounds of `DocumentVisibility`**, none of them a guest's: `SubstituteSteps` (what waits for the absent person one
  stands in for), `AcquaintedEntries` (the document of an open round, or of one the person confirmed, with its annexes),
  `ResolutionPartsOf` (the sent version of a document a resolution in force names them on), `KeptContracts` (a completed contract
  the person is responsible for, with its annexes), `AppealFilesOf` (the received documents of a citizen's appeal, for its executor
  until the applicant is erased, and for a substitute while it is open). One more is a guest's too: `DealtGround`, the documents of the
  deal rooms the person is in now, a draft only where the room shows it (`DealRoomGround`). A list, a search or an export starts from the documents this class
  gives; a new ground belongs here and nowhere else. **The rule is a union of sets of identifiers** (`GroundsOf`), each found by
  an index that begins with what is the person's own, never one condition with "or", which made PostgreSQL read the whole table.
  A list takes `FilterVisibleAsync`; a few known documents `FindAmongAsync`, the annexes of one `FindAnnexesAsync`: the same
  grounds, each asked only about them (`DocumentVisibilityTests`).
- **A permission counts where a position grants it** (audit finding TEN-07): nested organizations share a database and a
  request's permissions are the union over its positions, so what reaches beyond one's own objects asks
  `IAccessScope.GetAdministrationScopeAsync(permission)` (organizations) or `GetUnitScopeAsync(permission)` (units),
  never `ICurrentUser.Has` alone: the documents of an organization or a unit, their management, authoring units, the
  roles one hands out (`UserDirectory.CanAssignAsync`). Whether an account holds more than its administrator is decided
  the same way, position by position (`AccountPowers` of the platform, review R2-C01): what they hold in a
  nested organization gives no power over the head of the upper one. The audit trail is the exception: one per database.
- **People of other organizations** (`ExternalParticipants`): `IsEligibleAsync` checks (an active account holding the
  permission in an organization of theirs) while a slice validates; `AdmitAsync` is called only once the change passed
  its rules, right before the save: a copy in this organization's `members` (no membership, copied in a scope of its
  own) and the domain event `GuestsAdmitted`, so the `Participation` (master) is written by `GuestAdmission` only
  after the request succeeded (a refused change grants nothing; the event goes through the outbox, so a crash in
  between loses nothing: it is delivered again, and only a message that went dead leaves the participation out until
  the route or the chat is saved again); they work there as guests through `/o/{code}/…`. Nobody admits themselves, and only a member
  (or a platform administrator, or the server) admits anyone: a guest neither finds nor brings in a third person, and adds
  nobody to a group chat, the organization's own people included, and begins no group (`AddChatMembersHandler`,
  `CreateGroupChatHandler`, review TEN-N3).
  `EnsurePresentAsync` copies the profile and records a participation that is no admission
  (`Participation.Admitted` false: the copy is kept up to date and their notifications are read there, no powers) for
  a platform administrator at work there (middleware); an admission turns it into one. `Memberships.ParticipateAsync` writes a
  participation once (a duplicate of a concurrent request is no failure); every start removes the participations
  nothing is left of and takes an admission without grounds away (`Memberships.SettleParticipationsAsync` with the
  modules' `IParticipationEvidence`: routes and chats let in, notifications only known). `SearchAsync` finds a person of another organization only by the whole e-mail address and returns no
  address (the staff of an organization cannot be listed; rate limit `people-search`, 60 per minute per person);
  `DescribeGuestsAsync` puts the organization in place of the position of guests who already take part here and leaves
  their address out (audit finding OBJ-06), and a part of an address finds only the people who work here. `MemberCopies` writes profile changes to every
  organization of memberships and participations. The users list of an organization leaves out the copies of people
  without a position there who work or take part elsewhere (`UserDirectory.GetPeopleOfThisOrganizationAsync`).
- **Work across organizations** (`IAcrossOrganizations`, `Workplaces`): a person's organizations are their memberships
  (the default one first), participations and, for the switcher of a platform administrator, every other one
  (`OrganizationAccess.Member` / `Guest` / `Platform`; the auth context returns `organization` and `organizations`, and
  in `duties` the work the modules have for a member there that no permission tells of: `IPersonalDuties`, one cheap read each).
  `ReadEachAsync` / `ReadInAsync` / `RunInEachAsync` run a read or change in each of a person's organizations (not every
  organization of a platform administrator): notifications (list, unread count, mark all read, delete read, items seen),
  the home page (documents waiting for the signature, counts) and the chat list carry `OrganizationId`/`OrganizationCode`
  of each item. `ReadEveryAsync` reads every active organization (the audit log of a platform administrator, which names
  the trail of each entry); `ReadEveryCompleteAsync` is for work that needs every active organization, `ReadEveryEvenSuspendedAsync` for
  decisions that count the suspended ones too, read as the owner of their database (is a role or unit type still used:
  deleting a role or a unit type, changing the organization flag of a type in either direction, which only a type no unit
  has allows, audit finding TEN-06), and both answer 503
  `organization_unavailable` (`OrganizationUnavailableException`) when one did not answer; `FindHoldersAsync` finds holders
  of a platform-wide permission everywhere (request handlers: lists, assignment, mail);
  `INotifier.NotifyWhereTheyWorkAsync` saves a notification in each recipient's home organization (requests to the
  support), and `MarkReadAsync` marks read where the item lives, else in the home organization, never everywhere.
  Every walk skips an organization that is not ready (`OrganizationSchema.IsReady`: active with the latest schema) and
  leaves out one that fails (`OrganizationScopes.TryRunAsync` logs it), at most `AcrossOrganizations.Parallelism` (4)
  at once, so one database that is down never fails a list, a sign-in or a token refresh. Unit tests replace it with
  `SingleOrganization`.
- **The news belong to no organization**: they are the cabinet's own announcements (a new feature, planned maintenance)
  and live in the master like the requests to the support — articles, comments, reactions and views point at `User`. Every
  signed-in person reads, reacts to and comments on them without a permission (`[NoPermission]`), the same at every
  organization's address and without any organization; `news.manage` (platform-wide: it follows the person and is
  handed out only by holders of `roles.manage`) writes them, sees the drafts and deletes other people's comments. Their
  slices take `MasterDbContext` only.
- **Double audit**: what a platform administrator does in an organization they do not work in
  (`OrganizationAccess.Platform`; where they work they are a member) is audited there and, after its save, in the
  platform's trail with `[CODE]` in front of the details (`PendingAuditInterceptor`, `AuditEntry.CopyFor`; no other
  entry's details begin with `[`: the constructor turns a leading one into `［`). The trail of one organization and its
  card show those copies only while its own trail cannot be read (else they would show twice).
- The master's pointers (participations, written by `GuestsAdmitted` through the outbox) are written so that a lost write only
  hides something until the start (or the next change) repairs it, never shows what should not be seen. A start whose
  first organization's database is down still starts: the administrator and the demo data are seeded by
  the next start (`DatabaseInitializer.TryInitializeAsync`).
- **Creating an organization** = creating a top-level unit (`CreateUnit` → `IOrganizationProvisioning`,
  `OrganizationProvisioning`): the request only registers it — the registry row (`Creating`, `CreationStep` `Queued`,
  new secrets, the root's type and sort order the administrator chose, who asked) — and answers 202 with
  `/api/v1/organizations/{CODE}`; `OrganizationCreationService` (woken by `OrganizationCreationQueue`, else every 30 s,
  and a start) finishes it in the background, one server per organization (an advisory lock): the roles, the database
  (`Database`), the migrations as the owner (`Schema`), the root unit (`Structure`), then `Active`. A failure removes it
  all and is audited in the platform's trail (`organizations.creation-failed`, by the person who asked), so a database
  or roles of that name that already exist on the server are refused (409) before anything is registered. The
  administrator's page asks again while it is being created. Seeding uses `CreateNowAsync` (the same steps at once). **Codes** (`OrganizationCodes`, reviews TEN-N1, TEN-N2): a new code and
  one a rename changes begins with a letter or a digit and is none of the words the commands and the audit log read
  specially (`PLATFORM`, `SHOW`, `ACCEPT`: a new such word goes there), and two codes that give one database name
  (`A-B`, `A_B`) are refused (409); an organization registered before keeps its code. The databases of a restore are
  `<database>$rst` and `<database>$old` — names `NameFor` never makes —, and before any database is dropped or renamed
  the registry is asked whether another organization has it (`OrganizationDatabaseAdmin.EnsureNobodyElsesAsync`). Renaming the root unit renames the organization; a
  unit never moves between organizations. The platform administrator suspends, resumes, deletes (a suspended one, the
  code typed again; carried out after `Organizations:DeletionGraceDays`, 7, unless they choose at once; cancellable until
  then: `POST /organizations/{id}/cancel-deletion`) and rotates the passwords on `/admin/organizations` (module Organizations, audited in the
  platform's trail). `/admin/organizations/{code}` (`GetOrganization`, addressed by the code) shows one in detail: the registry, the size of its
  database (`pg_database_size`, read as its application role, as the owner only while it is not active: review R4-X07) and files (`StorageUsage`), and, for an active one with the latest schema, what its
  database holds (read in a scope of that organization: counts, people with positions, the holders of `users.manage`,
  its audit trail merged with the platform's entries about it); a suspended one shows its people from their accounts. A
  start finishes an interrupted creation or deletion. **One lifecycle lock per organization** (`MasterLocks.LifecycleOf`,
  review R5-08): its creation, suspension, resumption, deletion, the rotation of its passwords, its backup and restore —
  the administration's requests, the background work, the start's preparation and the operator's commands alike —
  take it and read the organization again under it; a request waits at most `OrganizationProvisioning.RequestWait`
  (10 s) and answers 409 `organization_busy`, the operator's commands (`OrganizationProvisioning.BackupAsync`,
  `RestoreAsync`, `RotatePasswordsAsync` with an infinite wait) and the start wait until it is free (the start says
  so in the log) — the start only `Organizations:StartLockWaitSeconds` (30 s; reviews R4-Y04, R5-Y03): then it puts the
  organization off (`OrganizationSchema.Deferred`: 503 `organization_unavailable`, a warning), prepares the others and
  goes on, and `DeferredOrganizationsService` prepares it once the lock is free
  (`DatabaseInitializer.PrepareDeferredAsync`, every 30 s, in every process: each has its own mark); `migrate` names it
  and exits 1. Every lock is a session of its own (`MasterLock`: out of the pool, TCP
  keepalive of the system every 30 s on both ends, also while it waits for the lock — not over a Unix socket —,
  `idle_session_timeout` and `idle_in_transaction_session_timeout` off for it; the start's, `MasterLocks.Start`, is one
  too, always taken in the master itself: reviews R5-Z02, R5-Z03), and an irreversible step
  — a database dropped, a restored one swapped in, archived entries deleted — first checks that it is still held
  (`MasterLock.EnsureHeldAsync`, review R5-W02). A suspension also takes the lock of the platform's administrators (`PlatformAdministrators`,
  `MasterLocks.PlatformAdministrators`, always after the lifecycle lock), so "never the last active organization" and
  "somebody still administers the platform" are decided by one change at a time, and locks the sign-in to the database first (`NOLOGIN`, its connections ended; undone
  when the save fails), then marks it suspended and ends the sessions. `Organization` has an `xmin` row version (a concurrent change
  answers 409 `concurrency`); only a suspended organization is deleted (a failed creation removes itself, but never a database that
  holds work: `HoldsWorkAsync`). **A row that says `Deleting` drops nothing by itself** (audit DB-01: the requests' role
  writes the state): `DeleteAsync` writes a decision sealed with Data Protection — the organization, its database's name,
  when (`Organization.DeletionTicket`, `DeleteAfter`; `OrganizationSecrets.SealDeletion`, `DeletionDecision`) — as the
  master's owner, and the background work drops only what a valid, due one names (`EnsureRemovableAsync`), only a database
  called `<master>_org_…` (`OrganizationDatabases.IsOrganizationDatabase`); the roles stay locked meanwhile. Before its
  database is dropped its whole audit trail is kept (`AuditArchives.KeepTrailOfAsync`: JSON lines in
  `Organizations:BackupRoot/audit` encrypted with the platform's key, read back before the drop, audited as
  `organizations.trail-exported`; operator command `audit-archive show platform FILE`), and the operator's earlier
  archives of its trail are encrypted again with the platform's key under the same names (`AdoptArchivesOfAsync`:
  read back first; `show` falls back to the platform's key, also under the former code); one its key does not read
  whole (truncated, damaged) is audited as `organizations.archive-damaged` (with the number of the entries that still
  read, kept with the platform's key as `….partial.jsonl.odc`: review R4-X07) and moved aside unchanged as `….damaged` —
  still the organization's key, which goes with it, so the cabinet cannot read it — instead of failing every attempt of
  the deletion (reviews R4-V05, R5-V05; the trail's own export must still read back). The request that deletes it
  works under a lock of that organization (`FinishDeletionAsync`); one cut off (a client or a proxy that gave up) or
  failed is finished by `OrganizationCreationService.FinishDeletionsAsync` within 30 s (one whose trail the operator is
  archiving at its next round: the deletion waits for the trail's lock only as long as a request may, the background
  work not at all, review R4-W05; why the last attempt failed and when — `Organization.DeletionError`,
  `DeletionFailedAt`, the secrets masked by `DeletionFailure` — shows on the card, review R5-V05) — one that keeps failing after
  pauses that double from 30 s up to an hour, per organization in the server's memory (review R4-V04) —, and the client
  asks again while one is `Deleting`. The export has one name per organization (`<code>-deleted-<id>.jsonl.odc`): a
  deletion tried again reuses an archive of the same content (`AuditArchive.Reused`, no second
  `organizations.trail-exported`) or replaces it — one that no longer reads back whole (damaged, cut off) too, audited as
  `organizations.archive-damaged` (`AuditArchive.ReplacedDamaged`, review R4-W03). The operator's archives carry the organization's identifier in their
  names (`<code>-before-<day>-<moment>-<id>.jsonl.odc`), so the deletion gives every one of them to the platform
  whatever code the organization had (older names without one are tried with its key, which opens only its own; review
  R5-V04); the operator's `audit-archive` and the deletion take the same advisory lock of the trail
  (`MasterLocks.ArchivesOf`, `AuditArchives.LockTrailAsync`), and an archive waits for, then refuses, an organization
  being deleted. `Organizations:BackupRoot` must be storage every process shares; the start warns when
  the cabinet has more than one process (`Organizations:Processes`, else `Servers`) and `Organizations:BackupRootShared`
  is not set. A failed creation removes the
  organization only while the database still says `Creating` (`RemoveFailedCreationAsync`, re-read under the
  creation's lock, which `CreateNowAsync` takes too; review R5-Q06). The operator's archive deletes the archived rows in batches of 5 000 (`DeleteBatchSize`),
  each with the long command limit; a rotation of the
  passwords has two phases (`PendingOwnerPassword`/`PendingAppPassword` stored, the roles changed, then made current;
  the start settles an interrupted one by trying which passwords sign in: `SettlePasswordChangeAsync`).
- **PostgreSQL roles** (`OrganizationDatabaseAdmin`, with the administration account: `ConnectionStrings:Administration`,
  else the master's; `CREATEDB` + `CREATEROLE`, never a superuser): `<database>_owner` owns the database and runs the
  migrations and backups, `<database>_app` serves the requests (data only through default privileges, no DDL; the
  audit trail only `SELECT`/`INSERT` and `__EFMigrationsHistory` only `SELECT` — review R5-07: a forged or deleted
  migration kept the organization from the next start —, revoked in the transaction of the grants and again after
  every migration, then checked: `RestrictOrganizationAppAsync`, which also refuses — the organization answers 503 — an
  application role that may create in the schema `public` (a database `pg_upgrade` brought from PostgreSQL 14 or older,
  whose schema is the superuser's; review R2-A01) or schemas in the database (a grant of another account; review R2-A02),
  naming the SQL that repairs it); `CONNECT` is revoked from `PUBLIC`. What an application role owns in its database, or
  `CREATE` on any schema, refuses the organization or the start before the owner's migration (`ApplicationRoleObjects`,
  `SecureMasterAsync`, review R2-B01; nothing is dropped by the cabinet, an operator's repair refuses the objects only;
  a large object or a default privilege of the role, made without any right and run by nothing, is only a warning, so one
  statement as the role stops no start or command, and so is a function, operator or type another account owns in
  `public`; the advised statements begin with `SET search_path = pg_catalog;`: reviews R2-D01 to R2-D03),
  and every connection pins `search_path` (`DatabaseOptions.SearchPath`: `public`; the locks and that check
  `pg_catalog`): build a connection string through `DatabaseOptions.Pooled` or `OrganizationDatabases`. Every database
  of the cabinet is created from
  `template0` with the encoding and locale of `template1` (`DatabaseStatement`, `ReadLocaleAsync`). Roles get
  only `LOGIN`/`NOLOGIN`, `CONNECTION LIMIT` and `PASSWORD` (`RoleStatement`: what a non-superuser may set); an
  existing role with `SUPERUSER`, `CREATEDB`, `CREATEROLE`, `REPLICATION` or `BYPASSRLS` is refused. The
  administration account is made a member of both roles (to create, drop and end their connections). **The master
  has two accounts too** (`MasterDatabase`, review R5-Q05): its owner (`ConnectionStrings:Database`) owns the tables
  and runs the master's migration (an owner context of its own: `MasterDatabase.OwnerContext`), the start's lock and
  grants, the operator's archive of the platform's trail (`AuditArchives`), the log and the base of the
  organizations' connection strings (`OrganizationDatabases`); the application role `<master>_app` serves every
  request and background service (`MasterDbContext`): its password is derived from the owner's
  (`MasterDatabase.ApplicationPasswordOf`: HMAC-SHA256 keyed with the owner's password over `"ODC master application
  role\n" + database`, base64url — nothing stored, every server derives it), the start creates and repairs it with the
  administration account right after the master's migration and before anything opens the application's connection
  (`DatabaseInitializer.PrepareMasterRoleAsync` → `OrganizationDatabaseAdmin.EnsureMasterRoleAsync`: `LOGIN`,
  `CONNECTION LIMIT` = `Database:MaxPoolSize` × (processes + 1) + 4 × processes + 1 +
  `Organizations:MigrationParallelism` + 2, the processes being `Organizations:Processes`, else `Servers` —
  the pool of every process and of one operator command, four lifecycle locks of every process
  (`DatabaseOptions.LockConnectionsPerServer`), the operator command's lifecycle lock, a start's per organization
  prepared at once and
  two more: `DatabaseOptions.ApplicationConnectionLimit`, reviews R5-V09, R5-Y05 —, the SCRAM verifier only when it does not
  sign in; refused: the forbidden attributes, a name over 63 bytes, an owner of that name) and sets its privileges as
  the owner (`GrantMasterAsync`: `CONNECT`, `USAGE` on `public` — accepted without a grant when `PUBLIC` already
  gives them —, then in one transaction the privileges of every table the owner owns by `MasterAccessOf`: DML on the
  tables of the master's model (`GetRelationalModel` of an owner context) and every sequence, only `SELECT`/`INSERT`
  on `audit_entries`, the chain's tables, `data_protection_keys`, `platform_secrets`, `tax_number_confirmations` and
  `trust_list_approvals` (reviews R2-X02, R2-Y05: nothing of the cabinet updates or
  deletes a key or a secret — Data Protection adds keys and revocations, `FileKeys` the platform's key once —, and a
  changed key would forge a session key), on `organizations` `UPDATE` of named columns alone
  (`RegistryWritableColumns`, audit DB-01: the database's name, the roles' passwords, the file key and the deletion's
  decision are written by the owner, `MasterDatabase.SaveAsOwnerAsync`; a new column is protected until it is named
  there), only `SELECT` on `__EFMigrationsHistory`, nothing of any other table —
  the log, whatever an operator created (review R2-X01) —, and no default privileges (those an earlier version set are
  revoked), so a table the owner creates later — the log the sink creates at any time — gives it nothing; what the
  role still holds beyond that is read back in the same transaction and refuses the start (a grant to `PUBLIC`);
  `CONNECT` and `TEMPORARY` on the master are taken from `PUBLIC` and given to the owner, this role, the administration
  account and the log's (`AdmitToMasterAsync`, `CloseMasterAsync`; audit DB-05: what remains is a warning with its SQL);
  `CREATE` on the schema `public` is taken from `PUBLIC`, or the start refuses naming the SQL when the schema is not the
  owner's, and `CREATE` on the database from `PUBLIC` and the role, refused when another account's grant remains (review
  R2-A02); refused too: a role that is the owner or a member of any role — the owner's, the trail's owner's,
  `pg_write_all_data` —, like the organizations' roles (`RefuseMembershipsAsync`, review R2-X04));
  `PrepareLogTableAsync` revokes the log table from it again as it creates it, only while the role holds something (it runs
  after the start's lock, beside another server's grants: review R4-X03). The operator's commands repair the role first
  (they run without the start), under the start's advisory lock (`DatabaseInitializer.RepairMasterRoleAsync`, review
  R4-X03: a server starting meanwhile changes the same role), and wait for a start under way; they never touch a
  master a newer version migrated (`KnownMigrations`) and grant only what their own model needs — a table they do not
  know keeps its privileges and refuses nothing (reviews R2-Y04, R5-Y02), and nothing is revoked nor the role's
  connection limit lowered (`onlyAdd`, review R5-Z05: the servers running may be of the version before). A missing master is created by the start and
  `migrate` with the administration account, owned by the owner (`OrganizationDatabaseAdmin.EnsureMasterDatabaseAsync`:
  the master is opened first, the database `postgres` only when the server says it does not exist — review R5-Z03 —,
  the account takes `SET` on the owner's role for the statement and gives it back; one that may not stops the start
  naming the `CREATE DATABASE` a superuser runs; review R5-N07), and a server older than PostgreSQL 19 stops the start
  and every command (`DatabaseInitializer.ServerVersionRefusal`, review R5-N10; `MasterLocks.TakeAsync` asks it by the
  version the server tells on connecting, before any query: PostgreSQL 13 does not know `idle_session_timeout`, review
  R5-A01). `Database:SeparateRole=false` or an owner's connection string without a password (or a
  database name) keeps the requests on the owner (`MasterDatabase.SharedReason`, a warning in every environment).
  Rotating the owner's password means restarting every server: each sets the new derived password at its start. The
  account serving the requests holding a power stops the start; every start (in every environment: a developer's
  cabinet runs with the accounts of production, `docs/DEVELOPMENT.md`) warns when the master's
  owner holds `SUPERUSER`, `CREATEDB`, `CREATEROLE`, `REPLICATION` or `BYPASSRLS`
  (`DatabaseInitializer.ReportPowersAsync`); every audit trail (the master's and each organization's) is append-only
  by a trigger (`audit_entries_append_only`, `AuditArchives.AppendOnlySql`: no update or truncation, and a deletion
  only by a member of the table owner's role — an organization's `_owner`, in the master its owner's account, never
  the application roles; review R5-Q05: an archiving entry is a row any writer of the trail may insert — of entries
  older than the moment of an `audit.archived` entry of the same transaction — the operator's `audit-archive`, which
  first writes an encrypted, read-back export to `BackupRoot/audit`), and its chain's tables likewise (`audit_links`:
  only the next number is inserted, a deletion only by a member of the owner's role up to an `Archive` checkpoint of the
  same transaction or of links it set aside; `audit_checkpoints`: `Archive` and `Accepted` only from the owner's role,
  never changed; `audit_links_quarantine`: only added to; below, "The chain of every trail"). The size of an organization's database on its
  card is read there as its owner (`DatabaseSizes`: the master's application role may connect to the master alone). Migrations write their SQL out and never read the application's code
  (review R4-Q07, `MigrationSourceTests`): a change of `AppendOnlySql` is a migration of both databases with its text. Passwords (256 bits) live in the
  registry encrypted with Data Protection, a purpose per organization (`OrganizationSecrets`);
  an organization without its roles' passwords while `SeparateRoles` is on answers 503 and is never served as the
  master's owner (audit DB-01), unless `Organizations:DatabasesWithoutRoles` names its database;
  `OrganizationDatabases.ConnectionStringOf` builds the app role's connection once per organization and password (a
  pool of `Organizations:MaxPoolSize`, 10, per process; the app role's `CONNECTION LIMIT` is the pools of
  every process (`Organizations:Processes`, else `Servers`) and of one operator command and two more, applied at every
  start; a suspension, a
  restore and a deletion empty only that organization's pools — `ClearPoolsOf`, every connection string built for it,
  review R5-10 —, never the master's, the log's or another organization's),
  `OwnerConnectionStringOf` the owner's. The master's pool is `Database:MaxPoolSize` (30 per server, applied to its
  application connection — and to the owner's text the organizations' strings derive from — whatever the connection
  string says: Npgsql's default of 100 let a burst take every connection; review R5-Q02), the log always a pool of its
  own `Database:LogsMaxPoolSize` (2; `ConnectionStrings:Logs`, else the master's owner); every start warns when
  `DatabaseOptions.ConnectionsOfAllServers` exceeds what `max_connections` admits — the pools of every server with
  their work outside the pools (`WorkConnectionsPerServer`: four lifecycle locks, the trail's lock and two of
  work), one operator command (`ConnectionsOfOperatorCommand`: three outside the pools) and one start
  (`ConnectionsOfStart`: its lock and three per organization prepared at once, its lifecycle lock among them); reviews R5-V09, R5-Y05 —
  (`DatabaseInitializer.ReportConnectionBudgetAsync`; the log's pool counts whenever the log is on the master's server:
  `DatabaseOptions.LogsOnTheMasterServer`).
  `Organizations:SeparateRoles=false` (a server where the cabinet creates no roles) has the master's owner create, own,
  migrate and serve every organization's database: the settings check refuses it with `Database:SeparateRole` on (the
  start would have to create `<master>_app`) and with `ConnectionStrings:Administration` (that account would own the
  databases, which the owner could not migrate on PostgreSQL 15+) — `SettingsValidation.OrganizationSettings` —, and
  every start warns, also while organizations created so remain (review R2-X03, `OrganizationOptions.SharedRolesReason`).
  A suspension locks the app role (`NOLOGIN`).
- **Files** (`LocalFileStorage`, scoped): `{PrivateRoot}/orgs/{organization}/…` with the organization's key and
  `{PrivateRoot}/platform/…` (`tickets`, images) with the platform's key (`PlatformSecret`; created by the start,
  audited as `storage.platform-key-created` in the platform's trail, and only when nothing shows one existed — files
  under `{PrivateRoot}/platform`, archives of the platform or of deleted organizations under `BackupRoot/audit`, rows
  of `media_files` or of a module's platform files (`IPlatformFileReferences`: the requests' attachments); else the
  start stops with `PlatformKeyMissingException` naming them, `docs/DEPLOYMENT.md` "The platform's key", review
  R5-V07; a key lost for good is declared so by the operator's `platform-key lost --yes` — `PlatformKeyLoss`, review
  R5-Y01: the platform's folder and archives moved aside, never deleted, the photos, images and modules' rows forgotten
  (`IPlatformFileReferences.ForgetAsync`), audited as `storage.platform-key-lost`, then a new key), every file in the
  `EncryptedFile` format (AES-256-GCM in 64 KiB chunks, a key per file by HKDF bound to its storage key — `ODC3`, whose
  header names the key it was written with; `ODC2`, without the name, is read; the first version, `ODC1`, had no binding and
  is refused: audit DB-14 —, seekable for ranges; an organization's missing
  key is never made again while it has files, audit DB-01: `OrganizationKeyMissingException`, 503). The organization
  is the unit of work's, so a storage key of another organization opens nothing. The SHA-256 of a document is of the
  content (the browser checks it before signing). **The keys change online** (audit DB-12, `FileKeyRing`, `FileKeyRotation`,
  command `rotate-file-key`): the registry keeps a current key and the previous one (`organizations.previous_file_key`,
  `file_key_changed_at`, written by the master's owner; the platform's in the row `files-previous` of `platform_secrets`);
  the command adds a key, waits until every server knows it, writes every file again beside the old one, reads it back and
  replaces it, and removes the previous key only once every file reads with the new one — cut off, it goes on when run
  again (`storage.file-key-added`, `storage.file-key-retired`). It ends by telling the operator to make a new `backup platform` and `backup CODE`: the master alone holds the new keys, so an earlier backup of it opens no file written since (review R5-C05). Read a file by the key its header names, never by "the" key. A rename that makes something durable (an audit archive, a backup's
  folder, a restore's swap) goes through `DurableMoves` (review R5-V06), which synchronizes the folders it changed
  (`fsync` of the directory on Unix through libc's `open`/`fsync`/`close` with the system's `O_DIRECTORY` flags —
  `DurableMoves.DirectoryOpenFlags`, reviews R5-Y07, R7-Y06 —, so a crash right after it cannot lose the new name; nothing on
  Windows, a developer's machine, where the journal of NTFS keeps a folder consistent but the last rename may be lost with
  the power); a new private folder
  is durable with its parents (`CreatePrivateFolder`) and files a library unpacked before they take their place (`SyncTree`).
- **Where the private files lie** (`Storage:Provider`: `Folder`, or `S3` with `Storage:S3:*`): `IBlobStore` stands under
  `LocalFileStorage` and the media storage (`FolderBlobStore`, `S3BlobStore`); encryption, keys and names are above it, so an object
  is byte for byte the file of the folder. `PrivateRoot` is still needed (`spool`, a restore's unpacking); archives, anchors,
  backups, logs and keys stay in folders. A bucket that does not answer is 503 `storage_unavailable` and degrades the readiness; the
  start needs it, since the marker of an unfinished restore (`orgs/<id>.restoring`) lies there. **A restore asks whose bucket it is** (review R5-E01, `StorageClaim`): the worker renews the object `cabinet.json` (a digest of the
  PostgreSQL server's identifier and the master's name, and the time) every 2 minutes; while it is younger than 10, `restore platform`
  is refused, and `restore CODE` when the mark is another installation's, unless `--take-storage`. A clone of the machine has the same
  digest, so the mark names the start of the PostgreSQL server too, and every sweep of stored files asks it first: under another's mark it
  deletes nothing (review R5-F01). A fresh mark of another start is never written over (`StorageHolder.Unclear`): renewed meanwhile it is
  foreign, left alone for 10 minutes it is free; only a process that wrote that very mark goes on after a restart of PostgreSQL alone
  (review R16-01; what remains: `docs/ORGANIZATION-DATABASES.md`). `StorageCopy` (command
  `storage copy`) copies every file to the other store and changes no setting: run it with every server stopped.
- **Migrator**: every start (`DatabaseInitializer.PrepareOrganizationsAsync`, `Organizations:MigrationParallelism` at
  once; several servers take turns through a PostgreSQL advisory lock held for the whole start; each organization under
  its lifecycle lock, read again: one deleted meanwhile is left alone) repairs the roles and
  privileges (`RepairAsync`: a missing database is never created again empty — only `CreateAsync` of a new
  organization creates one), migrates as the owner (`Organizations:MigrationTimeoutSeconds` per command, 600; the
  administration account's commands — creating, dropping, renaming databases — get the same limit) and records
  `SchemaVersion`; a database that records a migration this version does not have (a newer version ran:
  `KnownMigrations.EnsureAsync`, before the master's migration too) is not migrated — the master stops the start, an
  organization fails like any other (`docs/DEPLOYMENT.md`: going back needs the backups); one failure is logged, `OrganizationSchema.Failed` marks it and that organization answers 503
  `organization_unavailable` while the others work; every process looks again at what it marked, under the lifecycle lock
  (`DeferredOrganizationsService.RecheckFailedAsync`: pauses from a minute to 15, ended early by the signal
  `registry.changed`), so one repaired by another process serves here without a restart. `/health/live` and `/health/ready` (`DatabaseHealthCheck`:
  the master database, degraded while an active organization is unavailable, the outbox holds dead messages or an
  e-mail died within the last day — `EmailAdministration.CountRecentlyDeadAsync`, `AlertWindow`; reviews R4-W02,
  R4-Y05; `StorageHealthCheck`: degraded while the disk has less than the attachments' reserve) answer anonymously with
  the status word.
- **Room for files** (audit RATE-01, `Infrastructure/Files`): `StorageQuota` reserves the bytes of a chat, request or
  document file under an advisory lock (`storage_reservations` of the database that keeps the rows; an hour at most)
  before they are stored (the files of jobs too: `Jobs*`), within `Storage:Quotas:*` per person and per organization (409
  `storage_quota`; a holder of `administration.all` is never refused). Below `Storage:AttachmentReserveMegabytes` of free space `AttachmentStore`
  answers 503 `storage_low`, while documents and signatures still use the reserve.
- **Files nobody names** (`Infrastructure/Files`): one mechanism sweeps the whole storage. `StoredFileOrphanService` (the worker, 15 min
  after the start and every 6 h) walks every category of the private files, the platform's by the master and each ready
  organization's by its own database, and `MediaCleanupService` the images; `OrphanSweep` deletes what is 30 days old and
  no row names, one process at a time (an advisory lock per kind), counted in `odc.files.orphans`. A round looks at 20 000
  files of a kind at most and deletes 1 000; the next one goes on after the key in `storage_sweeps` (both databases; a row only
  while a walk is unfinished), in the ordinal order of `IBlobStore.ListInOrderAsync`. **A module answers for its categories
  through `IStoredFileReferences`: a new column with a storage key is asked there, or its files go a month after they were
  stored** (`StoredFileCategoryTests` lists the columns and the categories). A row is saved by the request that stored its
  file, never later. An organization whose restore is unfinished (`.restoring`) is left alone, and so is every database whose audit
  trail this process has not verified whole since its start or found broken (`AuditTrails.IsFoundWhole`, review R5-E02): put back
  to an earlier moment it does not know the files written since.
- **Limits of what one person writes** (audit RATE-05): the rate limit policies of messages, comments, reactions and
  requests are the Communication module's (`CommunicationModule`, `RateLimits:*`). The chats' limits are groups created
  (`ChatGroups`, `ChatGroupsPerDay`), changes (`ChatChanges`) and reactions (`ChatReactions`); an edit counts like a new
  message or comment; `ChatLimitTests` holds every address that changes a chat to its limit (review R4-C04).
  `SubmissionLimits` counts how often one document is sent for signing, how many documents one person sends and how
  often they ask one signer, per hour and day (review R4-C04); a refused sending takes nothing from any budget, nor does a
  save refused for its file: a save that sends asks `Check` (which takes nothing) before any work on the file and `Count`
  only once the file passed its checks and the scan, right before it is stored (review R2-D04).
- **Backups** (`OrganizationBackups`; the tools are asked their version first — an older major than the server's is
  refused, `PostgresTools` — and get the connection's TLS mode, root and client certificate:
  `DatabaseTransport.ToolEnvironment`, audit DB-03, DB-07): `pg_dump` as the owner encrypted with the organization's key, its files (already
  encrypted) and a manifest with the keys as the registry keeps them (Data Protection), written into `<folder>.tmp` and
  renamed when whole (the manifest flushed to the disk, both folders synchronized: `DurableMoves`); the backup and the
  restore run under the organization's lifecycle lock and read it again there (a deleted or deleting one is not backed
  up, a restore needs it still suspended); `backup --all` goes on after a failure and exits 1. A restore (`OperatorCommands` and
  `RestoreAsync`) only into a suspended organization: the whole backup is read first (`VerifyAsync`: every encrypted
  chunk, every zip entry, safe names, and that the parts belong together: format 3, audit DB-10 — a random identifier the
  dump's encryption is bound to, the sizes and digests of both files in the manifest, sealed by `manifest.mac`, an HMAC
  with the organization's key; earlier formats are refused: `BackupFolder`, `OpenBackup`), restored into `<database>$rst` and migrated, the files into a sibling folder; only
  then do both replace the old ones (`ReplaceDatabaseAsync`: renamed aside, then dropped; a database that is gone is
  simply replaced; one a cut-off replacement left aside gets its name back first). **A restore erases no audit trail** (audit
  DB-04, `RestoredTrails`): the current one is kept first in an archive of the platform's (`<code>-replaced-…`, links and
  checkpoints too), both trails get `organizations.restored`, and an `Accepted` checkpoint lets the chain go on only when
  both chains verified whole — else the operator accepts it; a trail that cannot be read refuses the restore without
  `--without-trail`, which also lets an active organization whose database is gone be restored (a lost server).
  **The platform's backup** (audit DB-06, `PlatformBackups`: `backup platform`, `restore platform FOLDER`): the master without
  its log and the platform's files under a random key encrypted for the Data Protection certificate and signed with it (the
  platform's own key is inside the dump); restored only into a missing or empty master, every session ended,
  `platform.restored`. A restore of the platform is finished by `PlatformRestoreCompletion` under a durable marker (`platform.restoring`; reviews R5-C02, R5-C03, R5-C06): sign-ins ended, erased accounts erased again by `ErasureLedger` (`BackupRoot/audit/erasures.jsonl`, sealed lines), decided deletions cancelled, every API key and SCIM token ended (`ICredentialCopies`: one revoked after the backup would work again); the marker is written again with `LoadedAt` once `pg_restore` returned, and only such a one is finished by a start or `migrate` (which prints what it cancelled and erased); a marker beside a master without tables, or one that records no dump beside a master with tables, stops both before the master's migration and nothing but a finished restore removes it — the same command run again completes any (reviews R5-D01, R5-D06, R5-D07). The command reads the master's types again after the dump (`PlatformBackups.ReloadTypesAsync`: it looked into the empty master before, and Npgsql remembered no `citext`). `backup platform` holds `MasterLocks.PlatformFiles` and names the files no key in it opens (exit 1; review R5-C04). An organization's restore erases whoever is erased in the master before the swap (`ErasedAccounts`). `KnownMigrations.EnsureRestorable` refuses a backup of an unknown schema first (reviews R5-B01, R5-B02). Never advise a plain `pg_dump` of the master. **Scheduled backups** (`BackupService`, `Organizations:Backups:*`, off by default): daily at `Schedule:Hour` (2, Kyiv time) every active organization, then the platform (last, so its registry knows whoever the others hold: review R5-E08), one server at a time (`MasterLocks.BackupWork`), at most three attempts a day; every run, the commands' too, is a row of the master's `backup_runs` (kept a year), shown on `/admin/backups`, where an administrator may ask for one (`POST /api/v1/backups`, step-up, 202; 409 `backup_in_progress`, `backup_unavailable`). `BackupPruning` keeps 7 days, 4 weeks and 6 months and deletes only folders ending in `-scheduled` whose manifest names that very target, and after a day what a killed scheduled backup left (`….tmp`, R5-E05). `BackupHealthCheck` degrades the readiness while the newest *scheduled* run failed or is older than `WarnAfterHours` (36). There is deliberately no restore over HTTP. The first Ctrl+C — or SIGTERM, SIGHUP, SIGQUIT (`OperatorCommands.CancelOnSignals`, review R5-N08) — cancels an
  operator command (the step under way undoes what it began, what was finished stays — `OperatorCommands.CancelledMessage`,
  review R5-W03; it exits 1, like a command that fails: one line on the error stream,
  the exception in the log; a terminal that is gone — SIGHUP — neither keeps it running nor changes the code: R5-Z04),
  a second ends the process. Settings the start would refuse end a command with exit 2 and their messages (R4-W05). A restore writes `<files folder>.restoring` before it swaps
  the database and removes it once the files are in place; a start, a resumption, the next restore or a backup (which
  would pair the restored database with the old files: review R5-Z01) first finishes one
  cut off in between (`OrganizationBackups.SettleInterruptedRestoreAsync`, review R5-N08). Resuming refuses an organization whose database is gone (400 `organization_database_missing`),
  repairs the roles and privileges, migrates, clears `OrganizationSchema.Failed` (`Prepared`: it serves again without a
  restart), reloads the Npgsql types (the extension types get new identifiers — other servers restart) and reconciles
  the memberships.
- **Erasing a person** (audit DB-13, `AccountAnonymization`, `anonymize-account`): only a blocked account without a position
  anywhere; the copies of every organization first (a suspended one's as its owner), the account last. Signatures, the
  evidence of taxpayer numbers and the trails stay; the entry `users.anonymized` names only the identifier. A new place that
  copies a person's name, address, phone or number belongs into it — a module's in an organization's database into an
  `IMemberTraces` (as `AbsenceTraces` does for the notes of absences), which both callers ask —, and into `ErasedAccounts` (an organization's) or
  `AccountAnonymization.EraseAgainAsync` (the master's), which erase again after a restore (review R5-C03). An erased account
  never works again (review R5-D03): `User.SetActive(true)` refuses it, and so do the card (400 `account_erased`), the import,
  SCIM and `grant-administrator`; a new path that brings an account back does the same. An organization's
  restore takes the erased from the record too, since the master may not know them (`ErasedAccounts.ReadAsync` with the
  ledger, review R5-D05). Databases put back by PostgreSQL itself are only compared with the record: every start and
  `migrate` name the accounts whose data is back (`ErasureLedger.FindReturnedAsync`) and erase nobody (review R5-D02;
  `docs/INCIDENT-RESPONSE.md`).
- **The server's own work** in an organization: `OrganizationScopes.RunAsync(organization, work)` (a scope with the
  organization entered); seeding, `MemberCopies` and `AccountPermissions` use it. SignalR runs hub calls in scopes of
  their own: `OrganizationHubFilter` enters the organization of the connection's request, so hubs resolve handlers
  inside their methods (the hub is created before the filters run).

- `DataPlacement` lists where every entity lives; each context applies only the configurations of its entities, and
  `DataPlacementTests` fail for an unplaced entity, a model that holds a foreign entity or a shared table name.
  - **Master** (`MasterDbContext : IdentityUserContext`): accounts (`users`, `user_logins`, `user_tokens`, an unused
    `user_claims`), refresh token families, activation challenges, Data Protection keys, the registry of organizations
    with memberships and participations, the catalogs every organization shares (roles with their permissions, unit types), images
    (`media_files`), the cabinet's news with their discussions, requests to the platform support, the platform's audit trail, the e-mail queue (`email_outbox`),
    the operator's approvals of trust lists (`trust_list_approvals`), the API keys (`api_keys`), the settings and the
    identity providers with their domains (`identity_providers`, `identity_provider_domains`), the runs of backups
    (`backup_runs`), the browsers and chats of the notifications (`push_subscriptions`, `telegram_links`, `telegram_link_codes`,
    `telegram_bots`, `notification_messages`), the SCIM connections with the accounts they keep (`scim_connections`,
    `provisioned_accounts`), the queue of the members' copies (`member_repairs`), how far the sweeps of stored files have come
    (`storage_sweeps`, in every organization's database too), the bookkeeping of notification e-mails (`notification_settings`, `notification_preferences`, `notification_digests`,
    `notification_emails`).
  - **Organization** (`OrganizationDbContext`): the structure, **members** with their positions and individual
    permissions, documents with their comments and views (`document_comments`, `document_views`), tags and links
    (`document_tags`, `document_sent_version_tags`, `document_links`), the types of documents with their counters
    (`document_types`, `document_type_counters`) and the letterheads (`letterheads`), the moved deadlines and the marks of the reminders
    (`document_deadline_changes`, `document_deadline_notices`), the public verification codes
    (`document_verification_codes`), chats, notifications
    with the e-mails planned for them (`notification_deliveries`), webhooks and their deliveries
    (`webhook_subscriptions`, `webhook_deliveries`), the organization's audit trail, the document number sequence; and the tables of the features under
    "Security invariants": annexes are rows of `documents`; absences, groups and addressed steps (`member_absences`,
    `signer_groups`, `document_route_addresses`), invited signers (`document_invited_signers`, `external_invitations`,
    `external_proofs`, `external_deadline_notices`), counterparties, contract terms, texts for the search (`document_texts`), templates, installed packs,
    journals and registrations, imports, resolutions with their signed statements and changes of control
    (`resolution_signatures`, `resolution_control_changes`), acquaintance rounds, citizens' appeals with their topics and the
    non-working days, cases with holds, acts, what they destroyed and the evidence records (`case_evidence`,
    `case_evidence_files`), deal rooms (`deal_rooms`, `deal_room_counterparties`, `deal_room_members`, `deal_room_documents`, `deal_room_offers`,
    `deal_room_events`; the chat of a room is a chat with `deal_room_id`).
- `Member` (table `members`) is the organization's copy of an account's profile (name, e-mail, phone, photo, active,
  awaiting activation, last sign-in). Authors, signers, chat members and notification actors point at members, so the
  organization's queries never join the master database. `MemberSync` (an interceptor of the master context) copies
  every added or changed `User` into the databases of the account's organizations (`MemberCopies`) after the save —
  after the commit inside a transaction, nothing on a rollback — but only a real profile change at once: a change of
  nothing but the last sign-in is written by the queue, within a minute or so, so a
  sign-in never waits for an organization's database (`ProtectedUserStore.UpdateAsync` remembers the profile before the
  Identity store marks every property changed). **The queue is a table of the master** (`member_repairs`, `MemberRepairs`):
  the transaction that changes an account writes its row (`MemberQueueInterceptor`), so a crash between the two databases
  loses nothing; the copies written after that commit remove it, and what is left — a sign-in, a request cut off, a copy an
  organization refused (down, behind) — the worker's `MemberRepairService` writes every minute (rows claimed for 15 min,
  pauses from a minute to 15, never given up). A row asked for again meanwhile has a new `revision` and stays. The seeding
  repairs every copy at start too. Never edit a member's profile on the organization's side.
- Positions (`StaffPosition`, table `staff_positions`) and individual permissions (`UserPermissionOverride`, table
  `permission_overrides`) belong to the member: `Member.SetPositions` / `SetPermissionOverrides`. They refer to roles
  and unit types by identifier only.
- The organization's side reads the catalogs through `Catalog` (scoped, loaded once per request: `GetRolesAsync`,
  `GetUnitTypesAsync`, `GetOrganizationTypeIdsAsync`, `GetRoleIdsGrantingAsync`) and people's positions through
  `PositionDirectory` (`GetPrimaryAsync`, `GetAllAsync`, `FindAsync` for people pickers). Who holds a permission:
  `db.GetMembersWithAsync(catalog, permission)`.
- A slice that changes both databases saves them one after another (no transaction spans both): the master first when
  an account is created (the member must exist), the organization first otherwise. `IAuditLogger.Add` keeps the entry
  until the next save of either database (`PendingAudit`), so an organization's action is audited in its database and
  an account change in the master one; a slice that saves both names the trail (`AuditTrail.Organization`: editing or
  importing people, whose accounts are saved first; `AuditTrail.Platform`: creating an organization) and the entry
  waits for that database. The audit log merges both trails (`ListAuditEntries`: each trail gives the identifiers and
  moments of its candidates — up to the end of the page and one more —, and only the page's entries are read whole,
  from their own trail: review R5-12). A trail is counted only when it goes on past the page and the request carries no
  `KnownTotal` (the first page always counts); the client keeps the total of the same filters (`adminKeys.auditTotal`)
  and sends it with the next pages, and the server never answers a total below the entries it read (exact again on a
  last page). `GET /api/v1/audit-entries/{trail}/{id}` (`GetAuditEntry`; the trail is `platform` or a code) answers one
  entry by the same rules, and whatever the list would not show the reader is a 404.
- **Changes in the audit trail** (`AuditEntry.Changes`, jsonb): while an entry waits, every save of either database
  records what it changes (`AuditChanges` from the change tracker, in `PendingAuditInterceptor`): each added, changed
  or removed entity with its key and the whole entity before and after (`Before` / `After`, `Changed` names the
  properties whose value changed); the first entry written carries the record (the platform's copy too), at most 64 KB,
  values cut at 500 characters. Left out: the infrastructure's tables (outbox, inbox, e-mail queue, refresh token
  families, keys), derived Identity fields (normalized names, concurrency stamp), concurrency tokens and
  `[AuditIgnore]` (`ActivationChallenge`; read state: `Notification`, `ChatMember.LastReadSequence`, the last
  sign-in). Secrets show only that they changed (`***` before and after, the property in `Changed`): the password's
  hash, the security stamp, the sign-in's tokens (`user_tokens`: the authenticator's key, recovery codes) and
  `[AuditMask]` (the organizations' role passwords and file key; and content an auditor has no business reading: chat
  messages and attachment names, a document's description, a signer's comment, the title of a file signed with the
  tool, a news comment's and a request message's body, a request attachment's name, the signing tool's files and
  signature, a certificate's taxpayer number). Complex properties are recorded under their path
  (`Certificate.SerialNumber`; `[AuditMask]` on one masks all of it); `[AuditBrief]` (chat messages, attachments and
  reactions, hidden messages, news reactions and views) records only keys, foreign keys and the names of the changed
  properties; what a type records is read from the model once (`AuditChanges.ShapeOf`). A value the database
  generates in the save (an identity column) shows as null; `ExecuteUpdate`/`ExecuteDelete` are not seen. The page of an event shows the record
  ("Зміни": field, before, after; the names of entities and fields are in the client's `shared/i18n/auditNames.ts`, which
  `AuditNamesTests` holds complete) and names people with their place of work (`AuditPeople`; an organization's auditor
  sees positions only in their own organizations). A new entity holding a secret needs one of the attributes.
- **Every command is audited** (`AuditScopeDecorator` marks `PendingAudit.Command` while the outermost command and
  the reactions to its events run): a save that changes recorded data and finds no waiting entry still writes one with
  its own changes — the action of the command's first entry again (a later step of the same action: the second phase
  of a rotation of passwords), else `data.changed` with the command's name in the details (category "Інші зміни
  даних"), naming the first entity that save changed, under the only account it changed when nobody is signed in yet
  (a sign-in being completed). The reactions to integration events are audited the same way,
  as the system with the event's name. The trail is only added to, never updated. Outside a command or a reaction
  (background services, the server's own scopes, sign-in events written with `WriteAsync`) nothing is added.
  **One successful attempt leaves one entry** (reviews R1-Y04, R1-Z02, R2-Z02; `PendingAuditInterceptor`): the entries of
  a save that failed or was cancelled are settled at the next save — still added in the change tracker (the same change
  is saved again: `AccountSaves`) they wait for that save, thrown away with it (`DiscardChanges`) they are gone, since
  the command makes the step again with an entry of its own. A step that a command takes back or runs again in another
  way (a refusal after `Add`, the body of a transaction the execution strategy repeats) calls `IAuditLogger.Discard`
  first, like `IEmailOutbox.Discard`. Add the entry of a change before its save, never with `WriteAsync` after it
  (review R4-W05: a process that died in between left a password reset nobody made). `IAuditLogger.WriteAsync` never
  takes the caller's token (a limit of 30 s ends it), and once an attempt of a sign-in is counted nothing of it is
  cancelled by the client (review R1-C01): pass `CancellationToken.None` after a reservation; `CabinetUserManager` gives
  the store none either.
- **The chain of every trail** (tamper evidence, NIST SP 800-53 AU-9(3) and AU-10, like the digests of AWS CloudTrail;
  `Infrastructure/Auditing`: `AuditChain`, `AuditChainInterceptor`, `AuditTrails`, `AuditAnchors`): the trigger stops the
  application, not the owner of a database or a superuser; the chain makes what they change visible. Every entry of the
  master's and of each organization's trail gets a link in `audit_links` of its database (`sequence`, `entry_id`,
  `hash` = HMAC-SHA256 over `ODC-AUDIT-LINK-1`, the number, the hash of the link before and the entry's whole row as the
  database holds it: `AuditChain.LinkHash`), written by **the transaction that writes the entry**: `AuditChainInterceptor`
  (after `PendingAuditInterceptor` in both contexts) makes a save that adds entries run in a transaction and, as it
  commits, reads them back, takes the trail's lock (`pg_advisory_xact_lock` until the commit: the writers of one trail take
  their numbers one after another and the chain never forks; some 2 ms a save with eight writers at once,
  `AuditChainTests`) and links them after the head — the last link; only with none the newest checkpoint of an archive or an acceptance whose
  seal verifies (`HeadAsync`, audit DB-08) —; a statement outside EF (the archive's entry) calls
  `AuditChain.AppendAsync` in its own. The key is the platform's secret `audit-chain` (`platform_secrets`, encrypted with
  Data Protection; `AuditChainKeys`, created by the start and audited as `audit.chain-key-created`), one per trail by HKDF,
  so the database alone — its owner, a superuser, a dump — cannot write a link that verifies. Sealed checkpoints
  (`audit_checkpoints`: `Genesis`, `Periodic`, `Archive`, `Accepted`; HMAC with another derived key, `AuditChain.Seal`)
  name a link and its hash, and each is copied outside the database once committed: the **anchors**, a JSON line each in
  `Organizations:BackupRoot/audit/chain/<trail>-<key id>.jsonl` (the trail is the organization's identifier or
  `platform`). A copy a crash cut short is cut off and written again from the database, nothing twice, and `audit-verify
  accept` sets a damaged copies file aside (`AuditAnchors`, `DurableLines`, review R5-C01). The checkpoints are indexed
  by their kind and number (review R5-C07). An append compares only the last 64 KB of the file, and what it cuts off the end
  is a warning (review R5-D04); only a file somebody else has open is tried again (`DurableLines.IsInUse`, review R5-D07).
  `AuditCheckpointService` verifies every trail (the platform's and every
  ready organization's) a minute
  after the start and every `Audit:CheckpointInterval` (15 min) from the newest checkpoint, whole every
  `Audit:VerificationInterval` (a day), and seals the head of a whole one. The whole one is due per trail
  (`AuditTrails.VerifyDueAsync`, in the process's memory): one that did not come to its end is tried again after an hour,
  and a trail without a finished one for two intervals degrades that process's readiness (`CountOverdue`, review R5-C07).
  `AuditChain.VerifyAsync`, in one read-only
  snapshot, checks the seal of every checkpoint since the operator's last acceptance, that every anchor is still in the
  database unchanged, every link from the start (the beginning, the newest `Archive` or `Accepted` checkpoint): no number
  missing, its entry there with the same content; that every later checkpoint still names its link (a chain rewritten or
  cut off at its end); and, whole, that no entry stands outside the chain. Every start begins the chain of each trail that has
  none (`AuditTrails.BeginAllAsync`; else its first verification): `Genesis` at 0, the entries written before taken in
  by their moments, and nothing is linked before the beginning (`AuditChain.AppendAsync`), so an earlier version's
  entries come first and the archive can take them. The archive takes the chain's prefix of entries older than its
  cut, so an entry taken in late (accepted with an old moment) waits for the entries linked before it; the command names
  the entry whose later date keeps older ones (`AuditArchiveHold`, review R5-C07). A new organization's chain begins as it
  is created, before anything is written there. A break is logged as critical every round, audited as
  `audit.chain-broken` when it is new (an organization's in its trail and the platform's; the entity is the trail,
  `AuditTrails.EntityType`) and keeps `/health/ready` degraded (`AuditTrails.CountBrokenAsync`: trails whose newest
  outcome is a break — newest by the outcome's link in the platform's chain, whose hash must verify, never by its date;
  a row anyone inserted counts for nothing, and a server remembers the breaks it found itself: audit DB-09) until a verification finds it whole again (`audit.chain-verified`) or the operator, having
  explained the breaks, accepts the trail as it is (`audit-verify accept CODE|platform --yes`, as the database's owner: links
  past a gap of a billion numbers set aside in `audit_links_quarantine` — the repair of a chain left without numbers,
  `QuarantineAsync`, audit DB-08 —, the entries outside the
  chain taken in, an `Accepted` checkpoint where verification starts, `audit.chain-accepted`; what came before stays
  as it is). `audit-verify CODE|platform|--all` verifies whole at once and prints every break (exit 1). The archive
  (`audit-archive`) verifies the trail whole first and refuses a broken one, exports the entries of the links up to its
  cut with their `chain_sequence` and `chain_hash`, writes an `Archive` checkpoint at the cut and only then deletes those
  links with their entries, so verification starts at the archived boundary. A lost key is never replaced silently: a
  new one is logged as critical and every trail fails (its anchors are under another key's fingerprint) until accepted.
  **Residual**: entries cut off the end after the newest checkpoint go unseen (at most `Audit:CheckpointInterval`); an
  owner who deletes the newest entries and checkpoints both is found only by the anchors, so `BackupRoot/audit/chain`
  must be out of reach of the database's accounts; whoever holds the master and the Data Protection keys holds the
  chain's key too, and only the anchors show what such a person rewrote.
- **Colours of the interface** (`UserPalette`, master table `user_palettes`, module Identity `Profile`): four `#rrggbb` colours
  per person and theme; no row means the cabinet's own. `PUT /api/v1/profile/colors` replaces both themes, the auth context
  carries them (`CurrentUserResponseDto.Colors`). The server checks only the format; the contrast and every derived shade
  are the client's (`src/ODC.Client/CLAUDE.md`, "Design system").
- No foreign key crosses the databases, nor does the platform's `media_files.news_article_id` have one (the platform knows
  no module's table): the code keeps those references, and the columns say so in a comment (`HasComment`: `\d+` shows it).
- **The database holds the values the model declares** (the review of the database design, 2026-12-21):
  `ValueChecksConvention` (`ModelRules.EnumsAsStrings`) adds `ck_<table>_<column>` for every enum — every one stored
  by its name, the chats' and the signatures' too, never a number — and `ck_<table>_<column>_length` for every
  `citext` with a maximum length (`citext` takes none of its own); a configuration adds the checks of a form or a
  pair (`ck_users_tax_number`, the palettes' colours, `ck_news_comments_depth`, `ck_notifications_count`). A new
  enum needs nothing; a value added to one is a migration (its check changes). A vocabulary the people manage or that
  carries a name to show is a table instead: the news categories (`news_categories`, `NewsCategory`: code, name,
  order; `HasData` writes them, the articles point at them with `ON DELETE RESTRICT`, `GET /api/v1/news-categories`
  lists them, `StoredText.Display` translates the seeded names). An attachment and a hidden message are held to the
  chat or request of their message by composite foreign keys (`(message_id, chat_id)` → `chat_messages (id, chat_id)`,
  an alternate key). A search by a part of a text that may grow large goes through `SearchPattern.Containing` and
  `EF.Functions.ILike` over a GIN trigram index (`pg_trgm`, created by the migrations: the audit trail's name, details
  and address, a document's title and number); `Contains` on a small list stays. Queues are vacuumed after 2 % of
  their rows changed (`ModelRules.AsQueue`), rows rewritten often leave room on their page (`ModelRules.UpdatedInPlace`,
  fillfactor). The application roles (`<master>_app`, every `<database>_app`) carry `statement_timeout` (2 min) and
  `idle_in_transaction_session_timeout` (1 min) and `search_path = public` (the organizations' owners too:
  `OwnerRoleSettings`) — `OrganizationDatabaseAdmin.ApplicationRoleSettings`, set by every
  start —, which the lock sessions turn off; the connections name themselves by their work (`odc`, `odc-org`, `odc-log`, `odc-lock`)
  (`application_name`). The start warns when the master's locale does not fold Ukrainian letters or a database's
  collation changed since its creation (`DatabaseInitializer.ReportLocaleAsync`), and when the server lacks known security fixes, which also degrades the
  readiness (`PostgresReleases`: 19.0, the oldest major release the cabinet starts on; `Database:MinimumServerVersion` raises it; audit DB-03 —
  raise the table with every PostgreSQL bulletin; docs/DEPLOYMENT.md, «Сервер
  PostgreSQL»).

### Hosting

- `SpaHostingExtensions`: static files of `Spa:Root` (`../ODC.Client/dist` in development, `ClientApp` when published;
  `/assets/*` cached for a year, the rest revalidated) and `index.html` as the fallback of every route without a file
  extension. Unknown `/api/*` addresses answer 404 problem details, any other address nothing answers at (a file that does
  not exist) a plain 404 to everybody — no token is read for it, so the fallback policy would otherwise challenge it —; the
  former `/app/*` addresses redirect to the root.
- Errors answer with problem details (`ApiExceptionHandler`, RFC 9457; the SCIM addresses with SCIM errors), each with a `code`: also the answers of the
  pipeline — `unauthenticated` (401), `permission_required` (a policy's 403, before any data is read),
  `antiforgery` (400), `account_setup_required` (403), `too_many_requests` (429; the rate limiter runs before
  `OrganizationMiddleware`). Every 429 and 503 names when to try again in `Retry-After` (`Error.RetryAfter`, else 10 s:
  `Security/RetryAfter`; audit RATE-11), and a load of the client waits that long when it is at most 10 s; the proxy's
  own 429 is the same problem JSON with `Retry-After` (`deploy/nginx/odc.conf`, `ContainerSamplesTests`), its
  own 413 the problem with `bad_request` like the application's, at most ten large bodies of one address at once (`odc_large`: 10 MB and
  more, or of no declared length, which a `DELETE` of a browser is not; reviews R4-F01, R16-02), and while the application
  does not answer at all the proxy says 503 `unavailable` with `Retry-After: 15` itself, a page for a person
  and the problem for a program, instead of nginx's 502 and 504 (security test W4A-01). Strict CSP
  (`SecurityHeadersMiddleware`, one
  constant policy): no inline scripts, no `eval`, no inline `<style>` (`style-src 'self'`; only `style-src-attr
  'unsafe-inline'` for the sanitized news HTML — the Tiptap editors run with `injectCSS: false` and their base styles
  live in `global.module.css`), `connect-src 'self'` (covers the own WebSocket; no host from the request). The client's
  workers have policies of their own (`PolicyOf`): the signing one (`/assets/workers`) and the one that parses a PDF
  (`/assets/pdf`: `default-src 'none'; script-src 'wasm-unsafe-eval'`, no network). `base-uri 'none'`; violations go to
  `POST /csp-reports` (`Reports/CspReports`: 64 KB, else 413; no sign-in, a log line a minute per directive; audit WEB-07; the
  Reporting API's `application/reports+json` by `report-to` and `Reporting-Endpoints`, else `report-uri`). Trusted Types are
  only reported (`ReportOnlyPolicy` in `Content-Security-Policy-Report-Only`). `/api`
  answers get `Cache-Control: no-store` unless the endpoint set one. A 413 over HTTP/1.x says `Connection: close`: the
  server ends the connection of a body it did not read, and a proxy that was not told used it again, so the next request
  got a 502. HSTS (a year; `Security:Hsts:*`) outside
  Development, no `Server` header, `AllowedHosts` is `localhost` unless configured. Request localization runs before
  `OrganizationMiddleware`, so its errors are translated.
- **What anybody can send without a sign-in is never an error of the log** (review PIPE-02): a request outside the API that
  cannot be read is answered by `ApiExceptionHandler` with a throttled line, a former `/app/…` address with a control
  character or of another site goes to the root (`FormerPage`), and the framework's antiforgery logger, which logs a garbled
  cookie as an error, is off in `appsettings.json`. A header every answer needs is written in `OnStarting` (the exception
  handler clears the others): `SecurityHeadersMiddleware`, `StrictTransportSecurityMiddleware` (HSTS).
- **The limits over time are the cabinet's**: a server enforces its share, the limit divided by `Organizations:Servers` and
  rounded up (`RateLimitShare`, applied by `RateLimitOptions.ShareAmong` as the options are read and by
  `PersonRateLimits.Within`, and by `SubmissionLimits`; review RATE-N1); the requests under way at once are each server's own, and
  `ForeignAddresses`, which the master database counts for every server, stays whole.
- **Rate limits come in two layers** (`src/ODC.Web/Limits`, `RateLimitOptions`; the limits of one module are in its own
  options of the same section `RateLimits`). First `AddressRateLimitMiddleware`, by the
  client's address alone, for every path but the files `UseSpaFiles` serves, before the sign-in is read (audit RATE-03):
  `AddressPerSecond` 100 with a burst of `AddressBurst` 2000, so an office behind one address never meets it. Then
  `GeneralRateLimits`, by the person (the address before the sign-in): `ApiAtOnce` 20 requests under way with a line of
  five times as many — not the live connection nor an address with `WithLongAnswer` (downloads, the relay) —, `Api` 400 a
  minute that come back a twelfth every 5 s, `Media` 1200, the policy `ExpensiveReads` (exports, that of the document register too, the audit log, the
  search by a taxpayer number: 60, two at once), and the POSTs to `/auth` and `/profile`: `Account` 20 of a signed-in
  person, `AnonymousAccount` 120 of an address for each step of the sign-in (audit RATE-08: guessing is stopped by the
  throttle and the guards, this only by a flood), signing out never; the renewals by a device's key are counted for each refresh
  cookie and address (`Account`), those without a readable cookie by the address (`AnonymousRenewals` 120), so an office behind
  one address shares nothing (review R1-D04). An IPv6 client is counted by its /64, /56 (three
  times the limit) and /48 (ten times): `ClientAddress` (audit RATE-09). A client meets every limit of its own first,
  then those of its /56, then of its /48 (review R4-C02); the activation's limit is there too, the policy `activation`
  only marks the endpoint. An endpoint that asks nobody who they are carries
  `WithoutSignInAttribute` (the client's page, static files, `/health`, `/csp-reports`): its cookies are not read and no
  token is renewed. `/health/ready` is worked out once in 5 s (`ReadinessReport`). A check that cannot ask answers
  Degraded and never throws (`SigningHealthCheck` while the master database is away, which the database's own check
  tells). `X-Forwarded-For` from an address that
  is no trusted proxy is a warning once an hour (`UntrustedProxyMiddleware`). A request body is at most 1 MB
  (`WebServiceCollectionExtensions.MaxRequestSize`) unless its endpoint says `LimitRequestSize`; every text of an anonymous
  contract has `[MaxLength]` (audit RATE-12).
- **Settings are validated at startup** (`Hosting/SettingsValidation`, called in `Program` right after `Build()`; a
  start they refuse exits 2, which systemd does not repeat):
  every options class must bind and keep its data annotations; outside Development `Email:SiteUrl` must be https and
  not local, `Seed:DemoData` must be off, `Seed:AdminEmail` not `.local`, `AllowedHosts` must name the hosts (never `*`), `Security:Hsts:Preload` needs `IncludeSubDomains` (in every environment),
  `Organizations:Servers` above 1 needs `Authentication:Jwt:SigningKeyPath` or `HardwareKey` (audit OPS-09; in every
  environment), the roles, the broker and the processing service have rules of their own ("Processes and services"),
  PostgreSQL on
  another machine needs `SSL Mode=VerifyFull` in every connection string (`DatabaseTransport`, audit DB-02) and a remote mail
  server TLS. Production needs a Data Protection
  certificate on every OS. Two settings of a developer's machine left on a server are warnings of every start outside
  Development, not refusals (a trial needs both; security test S11-04, S11-05): active accounts at `@odc.local` with a
  password (`DatabaseInitializer.ReportDemoAccountsAsync`: demo accounts share one password) and `Email:PickupDirectory`
  (`SmtpEmailSender`: the codes lie in a folder, which the sender creates for its account alone).
  **No memory dump, no abort** (security test W4A-02): the first line of `Program` tells Linux not to dump the process
  (`MemoryDumps` of `ODC.Processing.Core`, the processing service too; `ODC_ALLOW_MEMORY_DUMPS=true` leaves the dumps on),
  and a start that fails after its settings were accepted is logged as fatal and returns 1, never thrown on.
  Three more warnings of such a start name what protects the cabinet and is missing (security review of 2026-12-28, R1, R8, R9;
  `DatabaseInitializer.ReportMissingProtections`, `ReportClocksAsync`): no scheduled backups
  (`Organizations:Backups:Schedule:Enabled`; told by the process that does the background work), no malware scan (`Storage:Antivirus:Host`; told by the process that takes files from people: `MissingProtections`), and clocks of the application and the
  PostgreSQL server more than 5 s apart. Under systemd the secrets are encrypted credentials (`ServiceCredentials`: a file per setting in
  `$CREDENTIALS_DIRECTORY`, above every source but the command line; audit OPS-04). The first administrator is seeded only into a master without other accounts. Before the
  settings, `Hosting/RuntimeVersion` checks the runtime (review R7-V03): outside Development the start and every
  operator command exit 2 (logged as critical) on a `Microsoft.NETCore.App` or `Microsoft.AspNetCore.App` older than
  11.0.1 (`RuntimeVersion.Minimum`, the security bulletin's fix; `Runtime:MinimumVersion` may only raise it); in
  Development a warning (a host of the integration tests in Production skips on such a machine and fails on the build
  server). `docs/DEPLOYMENT.md` is the operator's checklist (`appsettings.Production.json`), `deploy/` holds the
  samples it names (`odc.service`, `odc-worker.service`, `odc-command` for the operator's commands, `nginx/odc.conf` — with a
  recipe that keeps a browser on one of several web processes —; CI checks them), and
  `docs/INCIDENT-RESPONSE.md` the alerts and the steps of an incident (`IncidentResponseTests`: every event it names
  exists in `AuditActions`).
- `AccountSetupMiddleware`: until a profile photo is uploaded, the API answers 403 (except `/api/v1/auth` and
  `/api/v1/profile/photo`); the client's guards lead the user to the same step.

### Identity tables and authentication

- `MasterDbContext` is an `IdentityUserContext<User, Guid, …>` (users, logins, tokens; no Identity role store:
  `ProtectedUserStore : UserOnlyStore`). `Role : IdentityRole` (`Name` = unique display name — `ix_roles_normalized_name`
  and `ix_roles_code` are unique indexes, a lost race answers 409 (`RoleRules.SaveAsync`) and a predefined role a release
  brings takes a free name (`Role.FreeName`) —, `NormalizedName` via
  `Role.NormalizeName`; `Code` stays the stable key) and `RolePermission : IdentityRoleClaim` are mapped by
  `RoleConfiguration`, never through a `RoleManager`. Permission claim types are in `PermissionClaimTypes`
  (`odc:permission` granted, `odc:permission.denied`); query them through `ClaimType`/`ClaimValue` in LINQ. Positions
  and individual permissions live in the organization's database (see "Databases"); `PermissionResolver` combines them
  with the role catalog.
- **Stateless JWT access tokens + rotating refresh tokens (RFC 9700 §4.14.2).** `JwtTokenService` issues ES256 JWTs — RS256
  with an RSA key — (key: `JwtSigningKey`, PEM from `Authentication:Jwt:SigningKeyPath`, P-256 or RSA of 2048 bits and more
  (`JwtKeyFile`: on Unix the start exits 2 when the group or others may read or write it), or a P-256 key generated into
  `App_Data/keys` encrypted with Data Protection; one it cannot read is replaced, logged as critical and audited as
  `auth.signing-key-replaced` by `JwtKeyMonitor`, which also warns of a file older than `SigningKeyLongestAge`, a year, and
  of no configured key outside Development). Instead of a file the key may stay in an HSM, a TPM or a KMS
  (`Authentication:Jwt:HardwareKey`: `JwtHardwareKey` — an OpenSSL provider on Linux, whose own library context reads no
  `openssl.cnf`, a CNG provider on Windows; both sources at once stop the start): it signs once at the start, then one
  signature at a time (`JwtHardwareLane`), its public half checks the tokens in memory, and `JwtKeyHealthCheck` degrades
  the readiness while it does not sign (docs/DEPLOYMENT.md; not tried on a real device yet). A key that made no signature is
  `SigningKeyUnavailableException` → 503 `signing_unavailable`, never a lost sign-in (reviews R1-D01, R1-D02): a renewal signs
  before it rotates (`LocalSignInRenewals`), so without a signature the family and the cookies stay as they were; a new sign-in
  whose access token could not be issued is taken back while the browser's previous one stands, and its right password is no
  failure (`JwtAuthenticationHandler.HandleSignInAsync`); a request whose own change is already saved is answered as usual and
  only loses the access cookie. While the hardware is silent one request at a time waits for it, the others get the 503 at
  once (review R1-D07). Each key has exactly one algorithm (`JwtSigningKey.AlgorithmOf`); a token is
  read strictly first (`JwtCompactForm`: one base64url spelling, no name twice, a `kid`, no `crit`), its key is the one whose
  identifier is exactly that `kid` (`IssuerSigningKeyResolver`: left to itself the library accepted a token whose `kid` did not match exactly, `JwtForgeryTests`), and its claims are
  required after the signature. **The standards requirement by requirement: `docs/JWT-CONFORMANCE.md`** — change it with the
  code. The kinds: access `at+jwt` (5 min; only the claims `JwtTokenService` lists: `sub`, `sid`, `auth_time`, `amr`, language, photo and
  permissions — never a name or an address, which the handler adds to the request's identity from the database: JWT-09)
  and `2fa+jwt` (between password and code). A sign-in in its last second issues no token: `SignInEndedException`, 401
  (review R1-C03). Keys that are only accepted, by their `kid`, are
  `Authentication:Jwt:VerificationKeyPaths` (a rotation: docs/DEPLOYMENT.md) — on Unix the start exits 2 when others may
  write such a file or it belongs to neither the service's account nor root (`JwtKeyFile`, review R1-C04);
  `Organizations:Servers` above 1 without
  `SigningKeyPath` or `HardwareKey` stops the start. Refresh tokens are opaque (`RefreshToken`: family id ‖ generation ‖ HMAC with the family
  key) and live in `refresh_token_families` (`RefreshTokenStore`, the only server-side auth state): every use rotates to
  the next generation, any older authentic generation revokes the family (except the previous one within
  `RefreshTokenReuseInterval` = 10 s, for parallel requests: it gets the current token, no rotation; one from another
  browser or network then, and every reuse but the last token's return to its own browser, is audited —
  `auth.session-anomaly`, `auth.session-revoked` — and told to the owner, `AccountEmails.SignInCopied`, once per sign-in; so is
  the cookie of a sign-in bound to its device that comes alone, or with a wrong proof, from elsewhere: reviews R1-D06, R1-D03). Families end on
  sign-out, idle 1 h / absolute 12 h (NIST SP 800-63B-4 AAL2; outside Development the start refuses longer than 1 h / 24 h),
  or a security stamp mismatch; an end deletes the family by its identifier, whatever generation it has, and is never
  cancelled (JWT-02). **Idle means the person** (JWT-03): a rotation moves no end, only `PUT /api/v1/auth/session/activity`
  does (`RecordActivityAsync`, `LastActivityAt`), which the client sends for the pointer and the keyboard
  (`shared/session/sessionWatch.ts`); whatever a page sends by itself counts for nothing.
  `JwtAuthenticationHandler` (scheme `Jwt`, `AppSignInManager.AuthenticationScheme`) reads `__Host-Http-odc.at`, falls back to
  `__Host-Http-odc.rt` (rotates, re-reads the user: active + stamp, rebuilds claims) only when the response can still set
  cookies, and answers 401 / 403 (never redirects: the client handles sign-in). The token cookies are written as the
  response starts (`OnStarting`), so an exception's answer, which clears the headers, still carries the rotated token
  (JWT-05), and only while the sign-in stands. **Their contents are encrypted** (`TokenCookies`, RFC 10017 §6.1.3.2: a Data
  Protection purpose per cookie, the pending second factor's too): a value that does not decrypt is no cookie, and a test
  that reads one goes through `TokenCookies.Unprotect`; the largest cookie stays under 4096 bytes (`TokenCookiesTests`: a new
  claim or many new permissions meet it). A request without an endpoint reads no cookie. **One sign-in renews at most 30
  times a minute** (`RenewalLimiter`, review PIPE-03; the parallel requests answered with the current token 300; each
  server enforces its share by `Organizations:Servers`: `RateLimitShare`),
  counted only after the token's HMAC proved right: beyond it `HandleRequestAsync` answers 429 `too_many_requests` with
  `Retry-After` before the pipeline goes on, nothing rotates and nothing ends, while a reuse still revokes. The 401 of a
  browser whose sign-in ended (a token was presented, the sign-in no longer stands) and the sign-out send
  `Clear-Site-Data: "cache", "storage"` (`ClearSiteData`; never `"cookies"`: the known device and the language stay), a
  stranger's 401 does not. `TwoFactorJwtHandler` is registered
  under `IdentityConstants.TwoFactorUserIdScheme`. Claim types are JWT names (`AppClaimTypes`); the security stamp never
  goes into a token.
- Revocation: sign-out deletes the family; a new security stamp (`IIdentityService.InvalidateSessionsAsync`: password
  change/reset, block, 2FA reset, "end all sessions", profile "sign out on other devices") stops every family bound to the
  old stamp, while `RefreshSignInAsync` rebinds the current browser's family. A changing request (not GET/HEAD/OPTIONS)
  also checks that its family stands (`RefreshTokenStore.FindCurrentStampAsync`: exists, not expired, bound to the account's
  current stamp, account active), so a revoked sign-in changes nothing at once; a read asks the same at most every 5 s per
  server (`SignInStandings`: forgotten at once on the server that ended it), and its open SignalR connections close with it
  (review PIPE-04): `SignInStandings.Ended` / `StampChanged` — whatever ends a sign-in calls one of them, never `Changed` —
  tell the host through the port `ILiveSignIns` (`LiveConnections`: every connection with its account and `sid`), at once on
  this server; `LiveSignInCheckService` asks every 30 s, in one query, which of its connections' sign-ins still stand.
  **Sign-ins bound to the device** (W3C draft Device Bound Session Credentials; `Infrastructure/Identity/DeviceBinding`,
  `Authentication:DeviceBinding`; what remains: `docs/JWT-CONFORMANCE.md`): a new family is offered
  `Secure-Session-Registration` (`SignInCookies`); the browser posts its public key with a signed challenge to
  `/api/v1/auth/session/binding` (`BindSession`: once per family, `auth.session-bound`) and renews at
  `/api/v1/auth/session/renewal` (`RenewSession`), both without `X-CSRF-TOKEN` (`WithoutAntiforgeryAttribute`: the browser
  itself calls them). A challenge (`DeviceChallenges`, Data Protection) names its kind, family and generation, so a proof
  works once. The first proof confirms the binding (`RefreshTokenFamily.BindingConfirmedAt`); from then on
  `RefreshTokenStore.RefreshAsync` renews nothing without one (`RefreshStatus.ProofRequired`: 401, the family and the cookies
  stay; 503 `session_renewal_skipped` when the browser says `Secure-Session-Skipped`), and re-issued tokens of such a
  family end no later than the one presented. An older generation is a reuse with or without a proof. Every renewal goes
  through `SignInRenewal`, every token cookie through `SignInCookies` (the access cookie goes `CookieMargin` before its
  token). An EC key must lie on P-256 (`DeviceKey.IsOnP256`: CNG throws
  `PlatformNotSupportedException` otherwise), and after 5 refused proofs of one sign-in in a minute (each server its share:
  `RenewalLimiter.MaxRefusedProofs`) another wrong one answers 429 and is not audited, while the device's right one still renews
  (review R1-D03: whoever holds the cookie alone must not stop the owner). Tests use `SoftwareDevice`.
  **The list of one's sign-ins** (review JWT-N1, OWASP ASVS 5.0 §7.5.2; `ListSessions`, `EndSession` of the profile):
  `GET /api/v1/profile/sessions` lists the person's families that stand, never a key or a token;
  `DELETE …/{id}` (`[RequiresStepUp]`) ends another one (404 for anybody else's, 400 `current_session` for this one),
  audited as `auth.session-revoked` in the transaction of the deletion.
  **A new device puts nobody out** (`FreshSignIns`, `Authentication:Session:FreshDevicePeriod`, a day): a sign-in on a device the
  account first used less than that ago ends no other one of an earlier device (403 `fresh_sign_in`) — one, all, by a new
  password or authenticator, or an administrator's own on their card. The device cookie keeps the first sign-in's moment
  (`KnownDevices.SinceOf`), the family has it as `DeviceSince`. Whatever ends other sign-ins of one's own asks it first.
  **No session outlives an administrator's change** (review R1-Z01: a request that read the account again after a reset
  took its new stamp for its own). A new sign-in: `RefreshTokenStore.CreateAsync` begins the family only while the
  account still has the stamp the sign-in was made under, is active and has a password — checked with the row locked
  (`FOR SHARE`) in the transaction of the insert —, else `SignInRefusedException` (401 `no_pending_sign_in`). A
  continuation (`RefreshSignInAsync`): `JwtAuthenticationHandler` remembers the stamp the request was authenticated
  under, and `RefreshTokenStore.RebindAsync` — one conditional statement — binds the family to the account's stamp only
  from that one, and only when it is the same or the request's own changes lead to it (`AccountSaves.OwnsStamp`: every
  change of a stamp goes through `AccountSaves`); otherwise nothing is issued, no cookie changes and **never** a new
  family begins. **Two own changes at once** (review R1-A03: a new password and "sign out on other devices" of one
  browser signed it out): the person's own change of the stamp (`IIdentityService.ChangePasswordAsync`,
  `EndOtherSessionsAsync`) binds the family to the new stamp in its own transaction (`AccountSaves.SaveOwnAsync`,
  `continues`), and a family already bound to the account's stamp goes on (`RebindAsync`, a renewal under way too);
  an administrator's change binds no family, so it still ends every one.
  **No change of one's own account outlives its sign-in** (review R1-A02: a request authenticated before "end all
  sessions" lost its save, read the account again and wrote its new address): the handler tells `AccountSaves` which
  family the request was authenticated with (`Authenticated`), and every save of that person's account asks in its own
  transaction whether it stands (`EnsureSignInStandsAsync`: the family exists, the account is active and has the stamp
  the family is bound to, or one only this request set on top; `SignInLock` says what stays locked — the family first,
  then the activation's lock of the address, then the account), else `SignInEndedException` → 401 `unauthenticated`,
  nothing saved. Asked by `IdentityService` (both `UpdateAsync`, the password, the authenticator, the recovery codes,
  the step-up code before it is counted) and by the two statements that write the account past Identity: the
  confirmation of the address (`ConfirmEmailHandler`) and of the taxpayer number (`SignerTaxNumbers.ConfirmAsync`). A
  new save of one's own account goes through `IIdentityService` or asks itself; the language and the photo, no security
  data, do not ask, nor do the completion of a sign-in, an unlock and an end of the sessions.
- **One rule of addresses** (review R1-Z04 = R4-Z02): the accounts keep `EmailAddress.Normalize` (lower case, an ASCII
  mailbox, the domain in its IDNA ASCII form), and every lookup by a typed address goes through it: Identity's
  `ILookupNormalizer` is `EmailLookupNormalizer` (that rule, then NFC and upper case; what the rule refuses is
  normalized as Identity does), so `ivan@пошта.укр` signs in, activates and shares the keys of the throttle, the guards
  and the activation with its `xn--` spelling; the searches of people compare `EmailAddress.SearchTerm`; the client's
  schemas use `shared/lib/emailAddress.ts`. Every start rewrites the addresses accounts kept before the rule
  (`StoredAddresses`, after the organizations are prepared: the same mailbox, so `EmailConfirmed`, the password and the
  sessions stay; a new concurrency stamp; audited as `user.updated`; the members' copies follow) and counts in one
  warning, never naming them, those it cannot: a mailbox outside ASCII or an address another account has. Such an account neither signs in nor
  activates, and Identity refuses every save of it (not blocked, its sessions not ended, its password not reset) until an
  administrator changes its address on the card; the warning says so.
  The client takes a domain of digits as it is typed, like the server (review R6-A05: the URL parser of the browser reads
  `1234` as `0.0.4.210`).
  `Seed:AdminEmail` follows the rule too (`SettingsValidation`, review R4-Z03).
- Sign-in throttle (`SignInHandler`, settings `Authentication:SignIn`: `SignInThrottleOptions`, validated at the
  start by `SignInSettings`). Every attempt is **reserved before the password is hashed** and a right password takes
  its reservations back, so parallel requests never pass a limit together (review R1-T01). The address is keyed as
  Identity normalizes it (`UserManager.NormalizeEmail`: NFC + upper case), so every spelling that finds the account
  counts together (the Kelvin sign, a decomposed accent). The account is looked up first, then the attempt goes one
  of two ways:
  - a **known device** (a browser the account completed a sign-in on keeps a device cookie: `KnownDevices`,
    `__Host-Http-odc.device`, Data Protection, up to 5 accounts, a nonce each, 180 days; the OWASP device cookie) is judged
    by its own guard only, never by the source's pause (review R1-Q03): `KnownDeviceLockThreshold` (10) wrong passwords
    over the nonce's whole life (`DeviceLimits`: window and lock = `KnownDeviceLifetime`), after which it counts as
    unknown until a sign-in completes on it again and issues a new nonce — a stolen cookie buys at most ten guesses,
    once (review R1-Q02);
  - any other browser is reserved by the source (`SignInThrottle`, singleton, memory of one server): typed address +
    client (`ClientAddress.Keys`: IPv6 by its /64, and by its /56 and /48 with three and ten times the free failures; audit RATE-09); after `FreeFailures` (5, of all
    servers together: each allows its share, two at least — `SignInThrottle.ShareOf`; the start refuses more than
    `AccountLockThreshold`) it waits 30 s, doubling up to 15 min
    (`Backoff.Doubling`, saturating; 429 `sign_in_delayed`, even with the right password) while the owner elsewhere
    signs in as usual; at most 100 000 sources (expired ones first, then those whose wait ends soonest); then by the
    address (`SignInGuardStore`, table `sign_in_guards` of the master, shared by every server; one atomic upsert per
    attempt): 30 failures within an hour from unknown devices lock **new devices** for 15 min, and while the failures
    stay at the threshold every further one locks again (one try per lock). Guessing from everywhere never locks the
    owner out of their own browser. Unknown addresses get guard rows too (same timing).
  An administrator's unlock (`DELETE /api/v1/users/{id}/lockout`, `UnlockUser`, with a fresh confirmation; `IIdentityService.UnlockAsync`)
  forgets the lock, "end all sessions" does not (review SF-3: it needs no confirmation); the user card shows
  `NewDevicesLockedUntil` and `LockedOutUntil`. `SignInGuardCleanupService` removes stale rows.
  Identity's own lockout (`AccessFailedCount`, `LockoutEnd`: 5 failures, 15 min) is fed only by wrong second-factor
  codes and wrong current passwords, counted by `AccountLockout` (platform, review R1-Q01): every attempt is
  **reserved by one atomic `UPDATE` before its code is checked** (counted unless locked out; the fifth locks), a right
  answer takes it back, so parallel requests — of one pending sign-in or of many, a new one per right password — never
  check more than five codes together; the count is not reset when the lock begins (one try per lock while it stays at
  the threshold), only by a completed sign-in, a right confirmation code, an administrator's unlock or password reset
  (`RemovePasswordAsync` lifts the lock and forgets the address's guard of new devices like `UnlockAsync`, in the
  save that removes the password; review R1-W02). A password tried while the second factor is locked is counted
  (by the known device's guard, or the source's and the address's) and never taken back, the right one too: it is not compared then (a decision,
  review R1-Q05). Every lock past
  the threshold lasts twice as long as the one before (15 min, 30, 60, … up to `Authentication:Lockout:LongestLockout`,
  a day; `AccountLockoutOptions`, the length computed in the same `UPDATE`), and the attempt that locks tells the owner
  (`AccountEmails.SecondFactorLockout`: the failures in a row and the end of the lock) through `IEmailOutbox.Enqueue`
  in the save that claims the notice (`users.lockout_notice_sent_at`, claimed by one conditional `UPDATE`, so parallel
  requests send one) — at most once per `NoticeInterval` (an hour); the audit entry of a lock names the failures in
  a row and its end (`AccountLockout.LockDetails`) — a lock by wrong current passwords or step-up codes too (review
  R1-W04-5) —, and the user card shows the count (`UserDetailsDto.SecondFactorFailures`;
  review R1-V03: a guesser who knew the password got a try every quarter of an hour for ever, unnoticed). Those
  `UPDATE`s (a reservation, its release, the claim of the notice) give the account a new concurrency stamp only while
  it still has the stamp the request read, and the request adopts it only then (review R1-Y01, R1-W04-4): an account
  changed elsewhere meanwhile (blocked, its stamp changed by an administrator) gets a stamp no request holds, so the
  request's stale account loses its save instead of writing the old state back; `LockoutReservation.Current` says so,
  and the code is then checked on the account read again (`AccountSaves.RefreshAsync`), while a completion asks
  `CanSignInAsync` again right before it issues the session (`SignInFlow.CompleteAsync`, enrolment). The sign-in
  handlers check the codes themselves (`SignInFlow.CheckAsync` / `CompleteAsync`), never Identity's
  `TwoFactor*SignInAsync`, whose in-memory count lost parallel failures on the concurrency stamp. `AccountLockout`
  reads the application's `TimeProvider`, like Identity's `UserManager` in .NET 11. An unknown or passwordless account computes a dummy hash and answers the same
  generic error. Anonymous requests hash at most as many passwords at once as the server has processors (`PasswordLane`: the sign-in and the
  activation; no turn within 2 s answers 503 `server_busy`, taken before anything about the account shows and before the attempt is counted; audit RATE-09). A quarter of the turns, one at least, is kept for known devices (`EnterKnownAsync`, review R1-C06), and a known device that finds no turn free waits for both kinds and takes the first that comes free, anybody's or a kept one (review R4-D02); a device that used up its allowance waits with the strangers, and a change of one's own password takes no turn.
- **Saving an account under parallel attempts** (`AccountSaves`, review R1-V04): every reservation of an attempt gives
  the account a new concurrency stamp, so a request that loaded the account before a parallel attempt loses its own
  save of it. `AccountSaves.SaveAsync(user, change)` runs a change that ends in Identity's save and, when the save
  loses such a race (`ConcurrencyFailure`, or the unique key of `user_tokens` a parallel request wrote first), reloads
  the account with its tracked tokens, logins and claims and runs the change again — at most `MaxAttempts` (5) times,
  then returns the conflict with a clean change tracker. The change decides again on the reloaded account: the replay
  marker of the authenticator (`ReplayProtectedAuthenticatorTokenProvider`) checks the last used step again, so a step
  another request used stays refused while a right code that only met a parallel attempt is accepted; a recovery code
  is redeemed again among the codes left. Every save of the sign-in and of the account's security settings goes
  through it: the record of a completed sign-in (`SignInFlow.RecordSignInAsync`: the ignored failure stayed in the
  change tracker, the audit entry's save failed and the owner with a right code got 409), the enrolled key and its
  enabling and recovery codes, `IdentityService` (ending the sessions and unlocking throw when the save still fails:
  no caller reports them done when they are not; removing or changing the password, resetting the authenticator,
  recovery codes) and the profile (`IIdentityService.UpdateAsync(user, change)`, review R1-Y04: the step-up code is
  checked first, then the whole change — what changes, whether it needs the step-up, the notices, the audit entry —
  is decided inside it on the account as it is, so a profile change never writes back what a parallel attempt or an
  administrator changed meanwhile). Unsaved changes of the account made before the call are lost with a reload: make
  the whole change inside it; it may refuse (`AccountSaves.Refused`: no race, not made again). The entry of a save that
  failed is written once by the save made again ("Every command is audited"). `UpdateAsync(user, change)` runs every
  attempt in a transaction (`SaveInTransactionAsync`, review R1-X02), so the statements of the change — the activation
  requests closed — go with a refusal; from the second attempt it takes the activation's lock of the address first. The
  user card saves the account the same way, and answers 409 only when the profile itself changed since it was checked.
- **The pending sign-in is single-use** (review I1, `TwoFactorRedemptions`, table `two_factor_redemptions`): a request
  checking a second factor holds the `2fa+jwt` token's `jti` for 30 s (one atomic upsert; a parallel one answers 409
  `sign_in_busy`), a wrong code gives the hold back, and the sign-in it completes redeems the token as
  `TwoFactorJwtHandler` ends the pending sign-in; a redeemed token is never accepted again (401 `no_pending_sign_in`),
  and a completion whose redemption another request won fails closed: `TwoFactorJwtHandler` throws
  `PendingSignInTakenException` while ending the pending sign-in, `SignInFlow.EndPendingAsync` turns it into 401
  `no_pending_sign_in` before anything is issued (enrolment and both completions), and `ApiExceptionHandler` answers a
  stray one the same way, never 500 (review R1-Q05). The hold only orders requests while its lease lasts (a crash or a
  request slower than 30 s loses it); the redemption is what decides.
- **The pending sign-in belongs to one security stamp** (review R1-Z01): that of the account the password was checked on
  (its fingerprint in the token; `TwoFactorJwtHandler` never reads it again), kept in `PendingSecondFactor.Stamp`.
  Everything that may read the account again — a reservation that found it changed, a save made again — is followed by
  `SignInFlow.StandsAsync` (the same stamp, active, with a password): a sign-in whose password was reset, whose sessions
  were ended or whose account was blocked meanwhile answers 401 `no_pending_sign_in` to a right and a wrong code alike
  (`SecondFactorOutcome.Ended`), uses up no recovery code and enables no authenticator. The enrolment goes on with the
  stamp it set itself. `AppSignInManager.CanSignInAsync` refuses an account that awaits activation.
- **Passkeys** (WebAuthn; `Passkey`, master table `passkeys`, the store's methods in `ProtectedUserStore` instead of
  Identity's JSON column; the checks are Identity's `IPasskeyHandler<User>`): an optional sign-in without the password
  and the code (`POST /api/v1/auth/login/passkey/options`, then `/login/passkey`: `SignInFlow.CompleteWithPasskeyAsync`,
  `amr` mfa), since the device must verify the person. `PasskeySettings` fixes the host and the one accepted origin by
  `Email:SiteUrl` (another host makes every passkey useless; a local server must be opened at exactly that address).
  `PasskeyCeremonies` keeps the challenge in `__Host-Http-odc.passkey` (5 min, its purpose and account, redeemed once through
  `TwoFactorRedemptions`). Adding one (`/api/v1/profile/passkeys/options`, then `POST /api/v1/profile/passkeys`) needs the
  authenticator's code; at most `Passkey.MaxPerAccount` (10); the notice and the audit entry are in the save. Every
  refusal of a sign-in answers `passkey_failed`; no lock counts it and the second factor's lock does not stop it. An
  administrator's reset of the password or the authenticator removes them all in its first save
  (`IdentityService.RemovePasskeysAsync`); the owner's own password change and ended sessions keep them. The client's
  conversions are `shared/lib/passkeys.ts`; the integration tests' authenticator is `Clients/SoftwarePasskey`.
- **Sign-in through an organization's provider** (OpenID Connect, `Auth/Sso` of Identity; providers on `/admin/sign-in-providers` with
  `administration.all`): **it replaces the password, never the second factor** — the callback opens the same pending sign-in.
  Code flow with PKCE, `state` and `nonce` in the cookie `__Host-Http-odc.sso` (10 min, once: `TwoFactorRedemptions`), **the only
  `SameSite=Lax` cookie** (that of SAML, below, the only `None`). The account is the one linked with the `sub` (`user_logins`), else the one with the token's address when
  `email_verified`, the domain is the provider's and the owner proved the address here; none is ever created. Refused: a
  blocked account, a holder of `administration.all` in any organization (nobody is let in while one does not answer). The first
  sign-in of an account that awaits activation activates it. The entry `auth.sign-in` names the provider or the directory the
  sign-in began at. The callback only redirects (`?sso=sso_failed`, `sso_no_account`,
  `sso_unavailable`). Requests go through `PublicAddresses` (443, 8443). Detaching (the person's own, or `users.security` on
  the card; step-up) is no block: the next sign-in links again. The secret is masked; audited as `auth.sso-*`. The redirect
  URI is `Email:SiteUrl` + `/api/v1/auth/sso/callback`. `SsoTokens` and its rules: `docs/JWT-CONFORMANCE.md`.
- **Sign-in through a SAML 2.0 provider** (`Auth/Saml` of Identity; an `IdentityProvider` of the kind `Saml`, set up from pasted metadata or
  their address, which only fill the form): the rules of the OpenID Connect one (`SsoAccounts`, `SsoLanding`, the same `auth.sso-*`
  entries and `?sso=`), SP-initiated only. The request goes by HTTP-Redirect, unsigned; the provider's page **posts** the answer to
  `/api/v1/auth/sso/saml/acs` from another site, so the ceremony has a cookie of its own, `__Host-Http-odc.saml`, **the only
  `SameSite=None` one**, and the address no antiforgery token: the cookie, `RelayState` and `InResponseTo` stand for it. Never give
  another cookie `None`, never take an answer nobody asked for. **Every value is read from the signed bytes alone** (`SamlSignatures`:
  one signature in one place with one reference to the element consumed, exclusive C14N, RSA from 2048 bits or ECDSA from P-256 with
  SHA-2, the pinned certificates in force; `KeyInfo` decides nothing; what was verified is the canonical text, parsed again):
  never read the posted document after it, never use `SignedXml` for the check. An assertion counts once (`TwoFactorRedemptions`). The
  link is the persistent `NameID` or the chosen attribute; in the place of `email_verified` stand the pinned certificates and the
  provider's domains, so the address must not be the person's to change there. The readiness is degraded (`sign-in-certificates`, `SamlCertificateWatch`, every process) from 30 days before the last pinned certificate of a provider in use ends. No encrypted assertions, no single logout, no
  refresh of metadata. `SamlAssertionTests` holds every check.
- **Sign-in with an organization's directory** (LDAP, `Auth/Ldap` of Identity; an `IdentityProvider` of the kind `Directory`): on the
  usual page, with the address and the **directory's** password, which replaces the password, never the second factor. No account
  is created. Where it connects: only a host of `Authentication:Ldap:AllowedHosts`, the operator's list, asked before every connection
  (a directory's address is private, so `PublicAddresses` cannot guard it); TLS always (`ldaps://`, or `ldap://` = StartTLS), no setting
  turns the check of the certificate off. The client writes LDAPv3 itself (not `System.DirectoryServices.Protocols`: on Linux
  `libldap` cannot be held to the check): **never build a filter from text, never send an empty password** (a directory
  answers "success"). Every attempt is one search and exactly one bind, a decoy where the password must not go, so an address
  without an account does not show. The passwords of a holder of `administration.all`, and of an activated unlinked account whose address
  nobody proved, stay the cabinet's; nobody else falls back to the cabinet's, nor while the directory is down
  (503 `directory_unavailable`). The link is `objectGUID`, `entryUUID` or `nsUniqueId` (`user_logins`). Its limits of guessing are
  stricter (`Authentication:Ldap:Account*`), so the directory does not lock the person. One's own password change answers
  `directory_password`; a person is stopped by blocking. Audited as `auth.ldap-*`; `docs/DEPLOYMENT.md`.
- **Passwords** (audit AUTH-07, 08, 10): 12 to 128 characters of any Unicode in NFC (`PasswordText`), no rules of composition; refused when
  known from a breach (`PwnedPasswordValidator`, skipped while the service is down) or made of at most three guessable
  pieces (`CommonPasswords`: the embedded `common-passwords.txt`, runs, years, the person's and the organizations' names —
  no network). `CabinetPasswordHasher`: PBKDF2-SHA512 with 220 000 iterations, an older hash costs the same to check;
  `CabinetUserManager.CheckPasswordAsync` replaces it by one conditional statement, never with a new security stamp.
  Recovery codes (AUTH-09; `RecoveryCodeSet`): 65 bits, only salted hashes kept (encrypted too); a set of an earlier
  version works and is hashed by the first code used.
- Enrolling an authenticator: the key is a draft in the pending 2FA cookie (`AppClaimTypes.AuthenticatorDraft`,
  encrypted) and is saved to the account only with the first right code, so a stolen password cannot replace the key.
  The code is checked against the draft itself (`NewAuthenticator.FindStep`, counted by `AccountLockout` like every code), and one
  save writes the key, the step its code used up and the enabling (review SF-8); every attempt of that save refuses once
  another sign-in enrolled an authenticator (review R1-Z03).
- **Dangerous changes ask for the second factor again** (step-up, audit AUTH-01; OWASP ASVS 5.0 §7.5.3): a command
  marked `[RequiresStepUp]` (shared kernel) runs only within ten minutes of a confirmation in this very sign-in
  (`IStepUp` → `StepUp`: `RefreshTokenFamily.ConfirmedAt`; a completed second factor or passkey counts), checked by
  `AuthorizationDecorator` after the permission; else 403 `step_up_required` (`StepUpRefusal`). The person confirms at
  `/api/v1/auth/step-up` with the authenticator's code (counted by `AccountLockout`) or a passkey, audited as
  `auth.step-up`. Marked: accounts (create, change, status, both resets, import), roles, an organization's life and
  passwords, lifting the locks of a sign-in, one's own new password, removing a passkey, ending another sign-in of one's own, creating an API key, creating or changing a webhook and replacing its secret, creating a SCIM connection and renewing its token, a sign-in provider's settings and the check of a directory. Creating or changing a **root unit** (a whole
  organization) asks in its handler (`IStepUp.RefusalAsync`, review SF-2), an ordinary unit does not. It takes no right from anybody, a platform administrator included. `ModuleArchitectureTests` holds the
  list and the reasons of the commands on people, roles, organizations, the structure and the profile left out: a new one goes into either. The profile's own
  `step_up_required` (400, the e-mail change) is another answer: the code travels with that request.
- **One's own account is changed in the profile, not on the card** (AUTH-01): the card refuses one's own password reset,
  authenticator reset and new address (400 `own_account`), whatever permissions one holds. **Replacing the authenticator**: `POST` then
  `PUT /api/v1/profile/authenticator` — a code of the former one or a recovery code gives a draft key (a Data Protection token,
  `AuthenticatorDrafts`, 15 minutes, nothing stored; it names the account's stamp), the first code of the new key puts
  it in place with new recovery codes in one save, ends the other sign-ins and keeps this one and the passkeys; 409
  `authenticator_draft_expired`; audited as `auth.authenticator-replaced`.
- **After an administrator's reset of the authenticator the password alone enrols nothing** (AUTH-02):
  `User.AuthenticatorResetAt` makes `login/authenticator` answer 403 `email_code_required` until the code e-mailed to
  the account's address is entered in that pending sign-in (`login/authenticator/email-code`, `…/confirmation`;
  `EmailConfirmations` with a purpose of its own, at most 5 e-mails an hour, the check counted by a guard of its own; both by
  the account and the client's network, with a ceiling of 20 an hour per account, `SignInGuardStore.ReserveBothAsync`, and both
  forgotten by a new reset, a password reset and an unlock: review SF-4). The
  address may be unproven (the e-mail names nobody then); without e-mail configured it answers 503 `email_unavailable` and
  nothing is enrolled. An activation (it proved the address) and an enrolment clear the mark. An account that never had an
  authenticator still enrols by the password alone.
- **The owner is told of every change of their ways in** (AUTH-03; `AccountSecurityEmails`, enqueued in the save of the
  change): the password changed, an authenticator connected or replaced, recovery codes made anew, one used. The right
  password with a wrong code in a browser the account never signed in from is told at once, at most once a day
  (`users.second_factor_notice_sent_at`, claimed by one conditional `UPDATE`).
- Changing one's own e-mail (the sign-in name) needs the current authenticator code (`AuthenticatorCode`, error
  `step_up_required`) and tells the previous address, like an administrator's change (`AccountEmails.EmailChanged`):
  one the owner proved (`EmailConfirmed` before the change) with the name and the new address, an unproven one
  anonymously — no name, no new address, only that an account's address there was replaced (review R1-Y02: a mistyped
  address being corrected reveals nothing, and a real one is not left untold) —, queued with `IEmailOutbox.Enqueue`
  so the save that changes the address writes the notice (review R4-Q03; a refused change discards it:
  `IEmailOutbox.Discard`). An administrator's change tells the previous address the same way
  (`UserDirectory.QueueEmailChangedNotice`), and so does the notice of a password reset (`QueuePasswordResetNotice`,
  written with the removed password) — a blocked account's too (review R1-W03: blocking, changing the address,
  unblocking and resetting the password left the owner unaware), without the call to an activation that sends a blocked
  account no code (review R1-X02). A reset of the authenticator tells the owner too (`QueueAuthenticatorResetNotice`,
  `AccountEmails.AuthenticatorReset`, written by the reset's first save). Either change of the address closes the
  activation requests of the former one in the same transaction (`IActivationRequests.CloseForChangedEmailAsync`; below).
- **A changed address is unproven until its owner proves it** (review R1-X01): either change (`User.ChangeEmail`; a
  change of nothing but the case keeps it) clears `EmailConfirmed`, which only the activation and the profile's
  confirmation set. Until then the account's e-mails to it name nobody (`AccountEmails`: no name in the greeting or the
  recipient's header — an invitation to a new account too), request e-mails skip it (`TicketMail`) and a later change
  tells it only anonymously (above). Sign-in does not depend on it (`RequireConfirmedAccount = false`). The profile offers the proof
  (`ProfileDto.EmailConfirmed`; the user card shows `UserDetailsDto.EmailConfirmed`): `POST /api/v1/profile/email/code`
  e-mails a six-digit code that names nobody (rate limit `email-confirmations`, `RateLimits:EmailConfirmations`, 5 an
  hour per person; 409 `email_already_confirmed`, 503 `email_unavailable`) and answers an opaque Data Protection token
  (`EmailConfirmations`, purpose `ODC.Identity.EmailConfirmation.v1`: the account, the address, the code, the moment;
  ten minutes, nothing stored; asking again sends the token held, and the new token carries the previous code and its
  moment too, so the code of the previous e-mail still confirms while it is in force — a late e-mail is no dead end,
  review R1-Y03); `POST /api/v1/profile/email/confirmation` takes the token and the typed code — read without the
  white space, Unicode separators, dashes and format characters a pasted code carries, then exactly six ASCII digits
  (`EmailConfirmations.Normalize`, the client's `normalizeEmailCode` too; review R6-Y05) —, reserves the check with
  a guard of its own before comparing it (`EmailCodeRefusal.Limits`: a row of `sign_in_guards` keyed by the
  account, `SignInGuardStore.EmailConfirmationKey`; 5 wrong codes lock the confirmation for an hour, audited as
  `auth.locked-out`; review R1-Y03: counted by `AccountLockout`, a stranger's wrong codes locked the owner's sign-in;
  429 `too_many_attempts` while locked, 400 `email_code_invalid`), and marks the address confirmed by one statement that holds only while the account still
  has it, with a new concurrency stamp (else 400 `email_confirmation_invalid`, like a token expired or of another
  account). Audit: `auth.email-confirmation-sent`, `auth.email-confirmed`.

Central Package Management (`Directory.Packages.props`). Keep every dependency on its newest version — NuGet
packages, the dotnet tools (`dotnet-tools.json`), pnpm (`packageManager`) and the client packages — once the release
is three days old (pnpm `minimumReleaseAge` with `trustPolicy: no-downgrade`, NuGet `minPublishAgeHours`, Dependabot
`cooldown`). `nuget.config` clears every other source and maps all packages to nuget.org (`NuGetConfigTests`, audit
OPS-06). Dependabot proposes the images of the Dockerfiles and the Compose files too (`deploy/container`,
`deploy/stack`, `services/processing`, `services/gateway`); one `ci.yml` also names is changed there by hand in the same pull request, or
the tests of the workflows fail. Restores write `packages.lock.json` (commit
them; CI restores in locked mode) and the client keeps `pnpm-lock.yaml`. Prereleases only where no stable release exists; a major
version that needs a newer SDK than the installed one (a .NET release candidate) waits for that SDK.

### Account activation (no temporary passwords)

Nobody hands out passwords. Accounts are created (UI, import, seeding of the first admin) **without a password**:
`User.AwaitsActivation` ⇔ `PasswordHash == null`. An admin "password reset" (`IIdentityService.RemovePasswordAsync`)
removes the password and changes the security stamp; the authenticator stays and is asked for after the reset.
Invitations / reset notices: `AccountEmails` (`Shared/Email`), sent by the user administration slices (`UserDirectory`) when
e-mail is configured. An account that awaits activation is called to it when it is unblocked — on the card
(`SetUserStatus`) or by the import —, by the save that unblocks it (`UserDirectory.QueueActivationCall`, review R1-A01:
the reset or the invitation of a blocked account calls to nothing, and nobody told the owner afterwards): the invitation
when it was never activated, else the notice of the reset with its button; its wrong activation codes are forgotten.

- Flow (`AccountActivationService` in `ODC.Modules.Identity/Auth/Activation/Services`, slices `StartActivation`, `VerifyActivationCode`,
  `SetActivationPassword` at `/api/v1/auth/activation`, client `features/auth/pages/ActivationPage.tsx` at `/account/activate`):
  `POST` e-mail → a 6-digit code (or a long one, below) by e-mail → `POST /code` → `POST /password` (Identity validators, `EmailConfirmed`)
  → `PasswordSignInAsync` opens the usual 2FA step (`login/authenticator` enrolment or `login/two-factor`) → photo.
  The password step (review R1-W04-1) runs the validators first, then one transaction under the address's lock and a
  `FOR UPDATE` of the account's row reads the request and the account again and writes the password (with a new
  security stamp), `EmailConfirmed`, the closing of every request of the address and the entry
  `auth.account-activated` (`IAuditLogger.AddFor`: the account named as the one who acted) in one save, so a request
  cut off in between leaves nothing half done and an account changed meanwhile is decided on as it is.
- State: `ActivationChallenge` rows (`activation_challenges`: SHA-256 of the address, nullable user, code encrypted with
  Data Protection, expiry, failed attempts, `VerifiedAt`, `VerifiedBrowser`, `xmin`), bound to the browser by the
  encrypted cookie `__Host-Http-odc.activation` (time-limited protector, 30 min, `SameSite=Strict`) that carries a random
  nonce of its own: the right code records the SHA-256 of that nonce, and only that browser sees the password step and
  may set the password (another browser holding a ticket of the same request gets `activation_expired`). Codes of one
  address are issued and checked one at a time (`pg_advisory_xact_lock` of the address inside a transaction). Only the
  newest code of an address is valid; a code that was used or replaced is ended (`ActivationChallenge.CodeEndedAt`)
  while its request lives on, so a later guess there is answered like any wrong code. Setting the password closes
  every request of the address (`Close`) instead of deleting them, so its limits stand; rows go away a day later
  (`ActivationCleanupService`). A change of the account's address (one's own profile, an administrator's card) closes
  the requests of the former address and of the account the same way, by one statement under the address's lock in the
  transaction of the change (`IActivationRequests`, `ActivationRequests` in the Identity module; reviews R1-W01, R1-X02:
  as tracked rows with `xmin` they made the change lose to every parallel check of a code), and every step — a code
  compared, a verified request, the password set — also checks that the account still holds the request's address
  (`AccountActivationService.HoldsAddress`), so a code e-mailed to the former address, even one racing the change,
  opens nothing (`activation_expired` / a wrong code).
- **Every check is reserved before the code is compared** (review R1-V01): under the address's lock, in one
  transaction, the request's attempt and — when a code could match — the account's failure are counted and saved; only
  then, outside the transaction, is the code decrypted and compared, and a right code gives both back
  (`ActivationChallenge.ReleaseFailure`, `User.ReleaseActivationFailure`, undoing a pause or the switch to long codes it
  began) before the request is verified. Parallel guesses therefore compare no more codes than the request's and the
  account's limits allow (`AccountActivationTests` counts the decryptions). A right code whose request this very
  browser verified meanwhile (a double submit, a second tab) gives its reservation back too and opens the same
  password step (review R1-W04-2). A check that compares no code is audited with its reason (blocked, activated,
  paused until …, the code used or replaced, the address changed: review R1-W04-3), never shown to the person.
- No enumeration (review R1-V02): a row is written for **every** valid address (no e-mail and no matching code when
  there is no active account awaiting activation), so answers, limits and timing match (`MinimumRequestDuration` pads
  the request). An unknown address, an account with a password, a blocked, a paused, a long-code account and one
  activated meanwhile answer alike, start and code alike (a code is compared only for an active account awaiting
  activation and not paused); the activation itself leaves the address's limits as they were.
- Limits in `ActivationOptions` (`Authentication:Activation`, validated at the start by `ActivationSettings`): code 10
  min, password step 15 min, 5 wrong codes, 60 s between codes, 15 wrong codes per account
  across requests pause it (`User.ActivationFailures`, `ActivationPausedUntil`: 15 min, twice as long each round, at
  most a day); at 60 in total the account is sent only **long codes** (`User.LongActivationCodes`, column
  `long_activation_codes`: 12 letters of Crockford's base 32, 60 bits, e-mailed as `XXXX-XXXX-XXXX`, case, spaces and
  dashes ignored, I/L read as 1 and O as 0) and pauses no more, until a new invitation, a password reset or the
  activation (review R1-N01: anyone who knows the address can type wrong codes, so the ceiling must not lock the owner
  out, and a long code cannot be guessed; a six-digit code sent before opens nothing then). The pause is **silent**
  (review R1-T04): a wrong code is answered alike before and during it, a paused account gets no e-mail and its codes
  are not compared, so the moment a pause begins tells nothing; the user card shows `ActivationPausedUntil` /
  `LongActivationCodes`. Parallel wrong codes are all counted (`xmin` of the request, a new `ConcurrencyStamp` of the
  account per failure, retried). **Another browser** asking for the same address while a code is valid (within 60 s
  of it, or once the hour's codes are used up) gets a request of its own (`ActivationChallenge.ForOtherBrowser`, no
  e-mail), never a ticket to the request that asked (review R1-N01): it has
  attempts of its own (a stranger never uses up the owner's) and is checked against the newest code of the address,
  so the owner whose browser asked second enters the e-mailed code there (review R1-Q04); the right code verifies that
  request and ends the code for every other one (`EndCode`), wrong codes count toward the account. **Budgets per
  network, ceilings per address** (review R1-N01): every request records its source (`ActivationChallenge.Source`, the
  SHA-256 of `ClientAddress.SubscriberKey`: IPv4 or the IPv6 /48, the most one subscriber is given; audit RATE-09), and the codes of an hour are counted per source
  (`MaxCodesPerHour`, 5) and per address (`MaxCodesPerAddressPerHour`, 20), the other browsers' requests the same
  way (`MaxOtherBrowsersPerHour`, 20, and `MaxOtherBrowsersPerAddressPerHour`, 100); the start refuses an address
  ceiling not above its per-network budget (`ActivationSettings`). A stranger who uses up their network's budget gets
  `too_many_codes` there while the owner on another network still gets a code, and while a code stands a browser whose
  network spent its codes still gets a request of its own that the code opens (within the other browsers' budgets), so
  a stranger's burst never keeps the owner from the code already e-mailed. The residual risk (review R1-N01, accepted):
  a stranger on four or more networks (4 × `MaxCodesPerHour` 5 = `MaxCodesPerAddressPerHour` 20) reaches the
  address's ceiling, and then every network, the owner's included, gets `too_many_codes` for the rest of that hour —
  again every hour they repeat it; it delays the activation and opens nothing (the pause and the long codes stand). The answers and limits stay the same whether or not an account is
  behind the address. Plus the `activation` rate limit policy (30 requests / 10 min per IP).
- Error codes the client relies on: `activation_invalid`, `activation_expired`, `no_activation`, `too_many_codes` (429),
  `email_unavailable` (503). Audit: `auth.activation-code-sent`, `auth.activation-failed`, `auth.activation-locked`, `auth.account-activated`.
- There is no self-service "forgot password": the admin resets it and the user goes through the activation again.

### Images, news editor, discussion

- **Images** (`MediaFile`): every upload goes through `MediaLibrary` → `IImageProcessor` (`VipsImageProcessor`: loader
  allow-list, EXIF orientation, sRGB, metadata stripped, AVIF with quality/size lowered until the main rendition fits
  its budget — news 1600 px / 100 KB, avatars 320 px square; at most 64 MP for JPEG/WebP that shrink on load (the whole frame of a 50-megapixel phone camera, review R4-D04; not a progressive JPEG nor a lossless or animated WebP: `ShrinkOnLoad`) and 25 MP
  for the formats decoded in full, at most 8 encodings, a 20 s deadline between the steps, its own queue for profile
  photos; a full queue answers 503 `image_busy`, a missed deadline 400 `image_too_complex`; `FairImageProcessor` in front
  of it gives one person at most half the shared slots (one profile photo) and a short line of their own — `ImageFairness`,
  a partitioned concurrency limiter —, so a burst waits behind itself and what overflows it is refused at once) → `IMediaStorage` (`App_Data/storage/media/xx/{id}.avif` +
  `.thumb.avif`). An upload is read only once it holds both places (the person's, then the server's), once, into one
  buffer of its length (`IImageProcessor` takes a stream and a length: never read it before; review R4-C01);
  `Storage:Images` (`ImageProcessingOptions`) sets the places. The encoding itself is `ImageEncoder` of
  `ODC.Processing.Core`: `VipsImageProcessor` runs it in this process, and with `Processing:Url` `RemoteImageProcessor`
  has the processing service run it, behind the same `FairImageProcessor` (libvips is not loaded here then, and the
  places of the encoding are the service's). An image over the pixel limit is 400 `image_too_complex`;
  a chat or request photo that cannot be encoded again is refused (`photo_unreadable`), never kept as it came (review
  R3-C05). Served by `GET /media/{id}` and `/media/{id}/thumb` to signed-in users, `immutable` cache: avatars
  and chat photos to everyone, a news image to its uploader until an article uses it, then to whoever may read that
  article (`INewsImageAccess`: a published one everyone, a draft whoever writes the news — asked again on every showing, `no-cache`). `NewsService.SyncImagesAsync` attaches only the author's own unattached images.
  `MediaLibrary.SaveChangesAsync` deletes files of removed images only after the database save. `MediaCleanupService`
  removes unattached images after a day (once the platform's trail was found whole), image files without a row ("Files nobody names") and stale `*.tmp` files of interrupted writes
  (both storages write through a temporary name).
- **Uploads and input**: the first bytes of every document, chat and request file must match its extension
  (`FileSignatures`, 400 `file_content_mismatch`); the name of a file is kept through `Guard.FileName` — no path, control
  character or mark of the text's direction (U+202E made a .docx read as a .pdf: security test S10-04); a table to import is read by `ITableReader` (`ODC.Processing.Core/Workbooks`): an
  XLSX is checked before anything opens it (`WorkbookGuard`: parts, unpacked size, compression ratio) and read as a stream,
  never by ClosedXML, which evaluates formulas and walks the whole range of a link or an array formula (audit WEB-01): a
  cell with a formula is refused by its address, at most 10 001 × 100 cells, a deadline, a few files at once (503
  `import_busy`). CSV export quotes every field and neutralizes formulas after any separator
  except plain phone numbers (WEB-05); Markdown renders without raw HTML or generic attributes and through the sanitizer,
  which tells a link of the cabinet from another site's by the address resolved as a browser does it (`//host`, `/\host`: WEB-06).
  `ApiEndpoints.MapModules` holds every bound request to the annotations of its contract (`RequestContracts`, 400
  `validation` naming the field by its `[Display]`; not `AddValidation`, whose generator sees only one assembly), refuses a
  number that names no value of an enum (400 `bad_request`: the framework takes any) and
  U+0000 in every value an endpoint binds (`NulCharacters`, 400 `invalid_characters`;
  PostgreSQL cannot store it), and `ApiExceptionHandler` maps a refused character from PostgreSQL to the same answer.
- **The malware scan** (`Infrastructure/Scanning`, `Storage:Antivirus:*`; off while `Host` is empty): every path that takes a file from a
  person calls `UploadScan.RefuseAsync(upload, kind, trail, ct)` after its cheap checks (size, type, signature, the reserved
  space) and before the file is processed or stored, **never inside a transaction or holding a lane**. One person has at most 2 files scanned at once (`ScanFairness`; by the account, the invitation, else the
  address); without a turn the answer is 503 whatever `WhenUnavailable` says. Only clamd's exact
  `stream: OK` is clean. 400 `file_infected`; 400 `file_not_scannable` when clamd gave the file up at one of its limits (`Heuristics.Limits.Exceeded`,
  which `AlertExceedsMax yes` makes it tell; review R8-E04), whatever `WhenUnavailable` says; 503 `scanner_unavailable` when it could not be scanned
  (`WhenUnavailable=Refuse`, the default; `Accept` stores and audits it). The person never sees the malware's name, the audit entry never holds the file's
  (`storage.malware-refused`, `storage.upload-not-scanned`); the metric is `odc.files.scanned`. A new upload path calls it too.
  `SignatureAgeService` asks clamd for its `VERSION` (at the start, hourly, every 5 min while something is wrong): signatures older than
  `MaxSignatureAgeDays` (7; 0 turns it off), or of an unknown age, degrade the readiness and are logged once a day; they refuse no upload.
- **Profile photo is mandatory**: claim `odc:photo` (claims factory) → `AccountSetupMiddleware` (API 403) and the client
  guard `requireReadyUser` (→ `/account/photo`). The photo goes to `PUT /api/v1/profile/photo` (multipart, crop fractions
  from `PhotoPicker`), which re-issues the JWT cookies (`RefreshSignInAsync`). User DTOs carry `PhotoId`.
- **News body** is HTML from the Tiptap editor (`features/news/components/RichTextEditor.tsx`, `@tiptap/react`; images
  are uploaded at once through `POST /api/v1/media`). The server sanitizes it (`IRichTextSanitizer`, allow-list; images
  must be `/media/…`) and the client inserts only that HTML (`ArticleBody`). Older articles keep
  `NewsBodyFormat.Markdown` until edited. `NewsService.SyncImagesAsync` attaches the images an article uses and removes
  the dropped ones. Galleries are `<div data-type="gallery">` of thumbnails with `data-full`; `ArticleBody` opens them
  in a full-screen viewer.
- **The view counter**: the article page calls `POST /api/v1/news/{id}/views` once it shows a published article;
  `RecordNewsViewHandler` counts each reader once with one `INSERT … ON CONFLICT DO NOTHING` (no audit entry).
- **Discussion** (Reddit-like): a comment answers the article or any comment; `NewsComment` keeps `ParentId`, `RootId`
  (the top-level comment of its thread) and `Depth` (max 50), so `GET /api/v1/news/{id}/discussion?page&pageSize&sort`
  loads one page of threads with their first replies (`DiscussionReader.MaxReplies`, 500 a page, shared among its
  threads; the rest by `GET …/comments/{threadId}/replies?after=`, `MoreAfter`: audit RATE-05) and builds the tree in
  memory (`ReplyTo` names the author answered, `ReplyCount` counts the branch). A deleted comment stays a placeholder while replies remain and goes
  away with the last one; nobody can answer it. The client draws branches with fold lines, shows 5 replies then "more",
  opens branches deeper than 6 on their own, pages threads (`?comments=`) and sorts them (Oldest — the default: the
  order they were written —, Newest, Best; equal weight in Best keeps the writing order). It is plain REST with no live
  updates: «Оновити» above the threads and a return to the tab (`refetchOnWindowFocus`) read it again, an own comment or
  reaction shows at once, and a new thread takes the reader to the last page and scrolls to it. The form is under the
  threads.
- **Real time: SignalR** (`Realtime/LiveHub` at `/api/v1/live`, `[Authorize]`, own-origin connections only,
  `CloseOnAuthenticationExpiration`: a connection closes when its access token expires and the client reconnects with a
  fresh one; an ended sign-in closes its connections at once, on another server within 30 s). One connection per client (`shared/realtime/live.ts`:
  `useLiveEvent` for user-addressed messages, no groups; every caller waits for the same start, and it reconnects
  forever and backs off when connections drop right after connecting). One person has at most `RateLimits:LiveConnections`
  (10) connections per server (`LiveConnections`; the negotiation of the next answers 429, so the client's pauses grow) and
  signals typing once in 2 s per chat, five chats at once (`TypingSignals`; audit RATE-07), and only into a chat they
  still hear of (`GetChatMemberIds` answers nobody to a caller outside `ChatAudience`: a member whose `chats.use` was
  taken away signals nothing, security test S7-03). Every change goes through REST (antiforgery,
  validation); the only client → hub call is `Typing`. SignalR is for chats and notifications only: the news
  discussion has none (above).
  Chats: `IChatEvents` → `LiveChatEvents` → `Clients.Users(members)` (`SubjectUserIdProvider` maps connections to the
  token subject) with the full `ChatMessageDto`; the members are read from the database for every change, never from
  SignalR groups. Hub JSON uses the API conventions (enums as names). With several servers `Realtime:Redis:ConnectionString`
  passes the messages between them (`BackplaneExtensions`; TLS to another machine or the start is refused, `ChannelPrefix` one
  per cabinet, `CertificateAuthorityPath` its own authority; `BackplaneHealthCheck` degrades the readiness while it is not connected; without it a cabinet of several
  processes does not start: `RealtimeSettings`). The limits of connections and typing stay per server, and the end of a
  sign-in never goes through Redis (the broker's signal `sign-in.ended` tells it, if there is a broker).
- **Chats** (`ODC.Modules.Communication/Chats` slices + `ChatService`, client `features/chats`): one-to-one (`Chat.DirectKey`, unique per pair) and group chats (owner
  removes people, anyone renames/adds/leaves; the last member leaving deletes the chat with its files). Every message
  takes the next `Chat.LastSequence` (xmin concurrency; a lost race shows either as the chat's version or as the unique
  index `ix_chat_messages_chat_id_sequence`, and `ChatService.IsNumberTaken` retries both), so numbers have no gaps: the client detects a gap in a
  live message and fetches `?after=`; members keep `LastReadSequence` (unread = newer text messages of others).
  Deleting works like Telegram: an own message for everyone (`DeleteChatMessage`, placeholder) or any message for oneself
  (`HideChatMessage` → `HiddenChatMessage`; the reader gets an empty `IsHidden` placeholder, so numbering keeps no gaps,
  and the client keeps it hidden in `mergeMessages`); `ClearChatHistory` sets `ChatMember.ClearedSequence` (older
  messages are not returned, a cleared one-to-one chat leaves the list until a newer message); `DeleteChat`
  removes a chat for everyone (either person of a one-to-one chat, the owner of a group). `ForwardChatMessages` copies messages
  into another chat as the user's new messages with `ForwardedFromId` (the first author) and copies their files (a
  forwarded message cannot be edited); the client picks the chat or a person in `ForwardDialog`.
  `ClientId` (unique per chat and author) makes a resend idempotent; the client shows the message at once as pending
  and offers "send again" with the same id. Bodies are sanitized by `IRichTextSanitizer.SanitizeMessage` (text
  formatting and links only) and `ToText` gives previews. Attachments (`AttachmentRules.FileTypes` allow-list, 10 × 25 MB,
  50 MB per message) go to `IFileStorage` (`chats/…`); photos become AVIF (`MediaPurpose.Chat`) with a thumbnail; all
  are served by `GET /api/v1/chats/{id}/attachments/{attachmentId}` to members only, as downloads
  (a photo, there and in a request, `private, no-cache` with an entity tag, the access checked before every 304:
  `ToRevalidatedPhoto`, audit OBJ-08). A forwarded file is the same stored object (`ChatAttachment.Share`), deleted with
  its last reference (`ChatService.DeleteUnusedFilesAsync`): a forward locks the rows it takes files from
  (`LockAttachmentsAsync`), so no reference is added to a file being deleted, and one whose files exceed
  `AttachmentRules.MaxMessageSize` together is refused first (audit RATE-01). `ChatAudience` alone decides who receives a
  chat, live and as notifications: its active members who hold `chats.use` in that organization and its admitted
  guests; the membership stays, so a permission given back returns the chats (audit OBJ-02). The client keeps
  each open conversation in the query cache (`threadQuery`, merged by `mergeMessages`), and `ChatSync` (mounted in the
  shell for users with `chats.use`) applies live events everywhere, including the unread badge of the menu.
- **Requests** (`Ticket`, `ODC.Modules.Communication/Tickets` slices + `TicketService`, client `features/tickets`, routes `/requests`, `/requests/new`, `/requests/:id`,
  `/admin/requests`; API `/api/v1/tickets`): every user submits requests and writes in their own; `tickets.manage`
  (cabinet-wide, module `Tickets`) sees all, answers, assigns (`IAcrossOrganizations.FindHoldersAsync` lists the handlers; a
  system administrator always holds every permission), changes state/category/priority. `Ticket.Comment` makes the
  automatic changes (first handler answer → In progress + assignee; author answer on Waiting/Resolved → In progress) and
  returns the history entries to add. `Number` is an identity column. Plain-text bodies; files go through
  `AttachmentStore` (shared with chats: `AttachmentRules.FileTypes`, photos → AVIF + thumbnail) into `IFileStorage`
  (`tickets/…`), served only to the author and handlers. The card carries the newest `TicketService.HistoryPageSize` (100)
  entries with the description; `GET /api/v1/tickets/{id}/messages?before=` answers the earlier ones. Client allow-list: `shared/lib/attachments.ts`.
- **E-mail** (`IEmailOutbox`, scoped: `Enqueue` adds the message to the master's unit of work, saved with the change
  that caused it; `SendAsync` saves it at once, before the request answers → the master table `email_outbox`
  (`OutboxEmail`, the message encrypted with Data Protection) → `SmtpEmailSender` background service, woken by
  `EmailQueue` after a save — inside a transaction its caller opened, only after the commit (`EmailWakeInterceptor`) — and else every 15 s (memory holds no message), MailKit: due rows claimed for a lease with
  `FOR UPDATE SKIP LOCKED` — by `EmailPriority` (`Security` codes and notices, then `Invitation`, then `Notice`), with
  `SmtpEmailSender.OldestInBatch` places of a batch for the longest waiting, so nothing starves (audit RATE-10) — (chosen in a `MATERIALIZED` query: under `IN (SELECT … LIMIT … SKIP LOCKED)` a plan may read the
  subquery again and claim the whole queue, review R4-A03), a failure tried again after a growing pause up to 10 times, so a restart or a mail server that is down loses nothing; the outcome of each message is saved as soon as the server
  answered it, a batch stops 5 minutes before its 15-minute lease runs out and what a stop or the lease left untried is
  due again at once (`OutboxEmail.Release`, review R4-Q03). A batch is also cut short for a message more urgent than its
  next one that became due since the claim (review R4-C06: a code queued in the middle of a batch waited for all fifty):
  looked for between messages, at most once a second, and never for what the claim itself left behind (the oldest part
  of a batch is those messages' share), nor while the session delivered nothing and met refusals for good (review R4-E04: it
  would be judged by one refusal); the rest is given back and follows it in the next batch, and of two cuts in a row
  the second first sends the `OldestInBatch` oldest of what it gives back, so codes that keep coming starve nothing. An SMTP refusal is classified by the command it answered
  first (MailKit names it: `SmtpCommandException.Command`; review R4-X01), then its reply and enhanced status code
  (`SmtpRefusals`, RFC 5321/3463; review R4-V03). Once the server accepted the sender, a refusal of `RCPT TO`, `DATA`
  or the message is that message's and never holds another: a code of the cabinet's own side there (authentication
  530/534/535/538, 5.7.8–5.7.12, the sender 5.1.7/5.1.8, the protocol 5.5.x, 500–504, a 530 MailKit reports as
  `SmtpServiceNotAuthenticatedException`) is a refusal for now, except a recipient's address refused with a protocol
  code (501, 504, and 5.5.x with them or 550/551/553: Postfix's `504 5.5.2` to an address without a full domain, which
  formerly paused all mail for some sixteen hours), which is the recipient's. Only a refusal of that one message — its
  recipient's mailbox or address (550, 551, 553, 5.1.x, 5.2.x but a full mailbox), its content or the recipient's
  policy (5.6.x, 5.7.x, 5.3.4; at `MAIL FROM` a message too big: 552, 5.3.4, 5.2.3) — makes it dead (each message has one recipient) — but only once its session showed the refusal was
  that recipient's: the same refusal (`SmtpRefusals.SameRefusal`: the command, reply and enhanced codes, never the
  text) for two or more different recipients of a session — different domains for a refusal about a mailbox (5.1.x,
  5.2.x), so mistyped addresses of one organization stay their own — is the server refusing the cabinet (a relay that
  refuses outside recipients, a policy against its sender): logged as an error, its messages tried again after the
  growing pause, the session goes on for the others (review R4-V03). Nor is a refusal for good the recipient's when the
  server closed the session with it before the session delivered anything (review R4-A02: nothing shows whose it is, and
  the queue died a message a minute): its message counts an attempt and is tried again, the rest of the batch waits for
  that attempt (review R4-B03: a fixed minute gave a server that refuses the cabinet altogether a session a minute), and
  in this sender's batches such a message goes after the others until it is sent or dead — a server that takes another
  one first shows the refusal to be the recipient's. A full mailbox, the mail system or network (5.3.x,
  5.4.x) and every 4xx to a transaction whose sender was accepted are tried again after the growing pause; a failure
  of the session before the server accepted the sender — the connection, TLS, the greeting or the sign-in, `MAIL FROM`
  refused for good or for now (a 4xx there is the session's, never one message's: review R4-Y03) or a sign-in demanded
  there, a broken connection, logged as an error (a 4xx as a warning) — counts an attempt only for the message it met (so one that causes it cannot
  hold the queue for ever) and puts every untried message of the batch off to that message's next attempt without
  counting one (`OutboxEmail.Postpone`, which keeps the failure in their `last_error`), and the sender opens no session before then (review R4-W01) — unless the
  session already delivered a message: the server works for the cabinet then, so the message that met the failure
  counts its attempt, the session ends and the untried rest is due again at once, nothing paused (review R4-X01). That pause lives in the
  sender's memory and ends at its time or by the operator's sign alone (reviews R4-X05, R4-A01): every round the sender
  looks for an audit entry `email.resumed` or `email.retried` that was not there before its session
  (`EmailAdministration.SignsSinceAsync`: the identifiers decide, never the moments, so the machines' clocks do not
  matter; a session reads the signs it knows before it claims its batch, so one given during the claim still ends the
  pause: review R4-B03); no state of the rows ends it — a message another server put off looked like one brought back. The operator's
  `email resume` (`EmailAdministration.ResumeAsync`, always audited, also when no message waits; a message a server is
  sending now — claimed, no `last_error` — is left alone) makes every waiting message due with its attempts forgotten,
  once the cause is repaired: due at a moment past on every clock (`OutboxEmail.DueAtOnce`, like `email retry`; review
  R4-A02), so every running server tries at its next round, within 15 s. A server that closes the session (a 421, or a connection gone after any answer) never costs
  the next message an attempt: it is not offered to the closed connection, and a 421 after a delivery counts none at
  all (review R4-Y03). An `Email:FromAddress` that is no plain address stops the start (`SettingsValidation`, in every
  environment: the name belongs in `Email:FromName`), and met at a delivery it holds the batch for a minute, no attempt
  counted, no message dead (`SmtpEmailSender.SenderOf`, review R4-X06). A
  failure MailKit raises while the session stays connected is one message's too (review R4-Y01: an
  `SmtpUtf8AddressException` — mixed scripts, an A-label domain beside a Cyrillic mailbox — formerly paused the whole
  queue): an address it cannot write (`ParseException`, `FormatException`) or its SMTPUTF8 check refuses makes that message dead at once and the session goes on
  (`IsUnsendable`); anything else unforeseen with the connection still up counts an attempt for that message alone
  and the session goes on once it answered a `NOOP` (review R4-Z04: it ended, so a failure that repeated cost a session a
  message) — with an error too, while the connection stands and the answer is no 421 (review R4-B03); only a broken connection holds the batch as above. Every
  address the cabinet keeps is ASCII (`EmailAddress.Normalize`: the mailbox before `@` only ASCII —
  `EmailAddress.Refusal` tells the person so —, a domain of another script kept in its IDNA ASCII form, `пошта.укр` →
  `xn--80a1acn3a.xn--j1amh`, an invalid `xn--` label refused, one mailbox to MimeKit), so no e-mail of the cabinet
  needs SMTPUTF8, which has not been verified with a real server. A
  dead message — every attempt failed, refused for good, unreadable or with an address that cannot be written or
  sent — is kept 30 days (`Email:DeadRetentionDays`) for the operator: `EmailAdministration`, command `email` (`dead` lists them
  with the recipient's domain only, `retry ID|--all` makes them due again with their attempts forgotten, `discard ID
  --yes` removes one; audited as `email.retried` / `email.discarded` in the platform's trail), and `/health/ready` is
  degraded for a day after one died (`DatabaseHealthCheck`, `EmailAdministration.AlertWindow` by `FailedAt`; reviews
  R4-W02, R4-Y05: one mistyped address formerly kept it degraded for the 30 days), while `email dead` lists it all along. Duplicates that remain possible are made harmless (review
  R4-Q04): every attempt of a row carries the row's identifier as its `Message-ID` (a message the server took whose
  answer or save was lost goes again as the same e-mail), and the e-mails of a reaction to an integration event get
  identifiers derived from its outbox message, the recipient and the subject (`EmailOutbox.KeyOf`; never from their place in the list, which the database may return
  in another order: review R4-V02), so a second delivery queues nothing still waiting.
  What a request sends with `SendAsync` after its own save (an invitation) is lost if the process dies in between —
  "Надіслати запрошення ще раз" repeats it; a notice of what a change did (the e-mail changed, a password reset, a
  second-factor lock) is enqueued and written by the save of that change (review R4-Q03); settings
  `Email:*` in `EmailOptions`, password only in user secrets): requests never wait for SMTP; nothing is sent without
  `Email:Host` and `Email:FromAddress`. A mail server whose certificate the organization's own authority issued needs
  `Email:CertificateAuthorityPath` (`SmtpTrust`: only that authority, the name checked, no revocation asked, which
  such an authority does not publish; without it MailKit refuses the server: "unable to get certificate CRL"). Bodies are built by `EmailLayout` (inline-styled tables in the cabinet's
  style, plain text twin) inside `EmailLayout.InLanguage(user.Language, …)` so `Texts.T` follows the recipient. New
  requests: `TicketMail` (a reaction to the domain event `TicketSubmitted`) writes to every `tickets.manage` holder
  except the author.
- **Notifications** (`Notification`, module Notifications, client `features/notifications`): other modules never call
  them. They raise events and `ODC.Modules.Notifications/Notifications/EventHandlers` turns them into notifications through the
  internal `INotifier` (`NotifyAsync(draft, recipients)`: saves separately, skips the actor, inactive accounts,
  whoever the same outbox message already notified and whoever does not belong where the notification lives
  (`NotificationRecipients`: members and admitted guests; everyone for replies under the cabinet's news and requests
  to the platform; one read per organization), and throws on a failure so the outbox tries again; the
  organization's database is resolved only when written, so a reaction in the master's scope notifies people in
  their organizations) after the request succeeded; `ItemSeen` (document/ticket opened, a news' discussion read, chat read to the end
  or gone) marks the user's notifications about it read. `NotificationRetentionService` deletes read notifications
  after `Notifications:Retention:ReadDays` (180) and unread ones after `UnreadDays` (365) in every ready organization,
  at the start and every 6 hours (review R4-Q07). `Collect` folds chat
  messages into one unread notification per chat (`Count`); `INotifier.SettleAsync` marks the requests to sign read for
  whoever a document stopped waiting for (signed by others, declined, withdrawn: `DocumentNotifications` after every
  `DocumentSigningProgressed`), and `ItemDeleted` (an integration event raised before the save that deletes a document, an
  article or a chat) deletes every notification about it (`DeletedItems`; of an article, which comes from the master's outbox, in
  every active organization, and one that does not answer makes the outbox try again: `ReadEveryCompleteAsync`), while `ContentDeleted` (a deleted message or comment: `Notification.SourceId`) and `ItemWithheld` (a signer taken off a route) erase only the text a notification quotes (audit OBJ-07); an edited message or comment (`ChatMessageEdited`, `NewsCommentEdited`: identifiers only) is quoted as it is now (`INotifier.RequoteAsync`; review R4-C03) — a chat message only for the chat's audience of that moment (`ICommunicationFacts.GetChatQuotationAsync`: `ChatAudience`), while whoever was taken out of the chat since keeps no quotation (review R4-D01); a suspended organization keeps its quotations as they were (a risk that remains: `docs/threat-model.md`); `OnceSince` tells a participant once per submission. A participant is told by their role (`DocumentToSign`, `DocumentToApprove`, `DocumentToAcknowledge`, `DocumentForInformation`), the comments of one document are collected in one notification that never quotes them (`DocumentCommentNotifications`). Seals, contracts, rounds, resolutions, appeals, an annulment and steps taken over or left unfilled have kinds of their own too
  (`DocumentToSeal`, `Contract*`, `DocumentToAcquaint`, `AcquaintanceOverdue`, `Resolution*`, `Appeal*`, `DocumentAnnulled`, `DocumentTaskDone`, `DocumentStepUnfilled`), and so do deal rooms (`Deal*`: about the room, naming no document or file; category `Deals`, off in every channel by default). A job that took longer than `Jobs:NoticeAfter` notifies its owner (`Export*`, `Import*`; category `Exchange`, at once by default; link `/exchange/{id}`). Deadlines have kinds of their own (`DocumentDeadlineNotifications`: `DocumentDeadlineSoon`, `DocumentOverdue`, `DocumentDeadlineMoved`, `DocumentOverdueForAuthor`; `Code` is the Kyiv day of the deadline), at most one a day, settled once the person acted or the deadline moved. Titles are
  built on the client from `Kind` (`features/notifications/lib/display.ts`); `Code` carries a machine value (the new ticket
  state). Live: `LiveNotificationEvents` → `NotificationReceived(dto, unreadCount)` / `NotificationsChanged(unreadCount)`
  to the user; `NotificationSync` (shell) updates the badge, invalidates `["tickets"]`/`["documents"]` and toasts (not
  for chats). The bell (`NotificationTrigger`) opens `NotificationPanel` (a `popover="auto"` inside the shell, so it
  reads `--_sidebar-current`). News reply links end with `#comment-{id}` (`Discussion` scrolls there, `:target` marks it).
- **Notifications by e-mail** (`Notifications/Delivery`): every kind belongs to a category (`NotificationCategories`; its
  numbers are part of the unsubscribe links and never change), and a person chooses per category `Immediately`, `Digest`
  or `Off` (`GET`/`PUT /api/v1/notifications/settings`, page `/profile/notifications`; audited as
  `notifications.settings-changed`; the `PUT` names the `revision` the `GET` answered, and another choice saved meanwhile is
  409 `concurrency`; the one-click unsubscribing names none). Without a choice: what asks something of the person in a document and the requests at
  once, the progress of documents in the digest (9:00 Kyiv time), the chats and the news never. `TicketCreated` is not
  carried: `TicketMail` writes that e-mail. `DeliveryPlanner` adds the planned e-mail (`notification_deliveries`) in the
  save of the notification; `NotificationDeliveryService` sends it after `Notifications:Email:Delay` (2 min), and
  everything is asked again then: still unread, still chosen, still a member or an admitted guest, an active account with
  a **proven** address. One e-mail per item within `ItemInterval` (10 min) and `MaxPerHour` (20) per person; what is
  beyond them, or waited longer than a day, goes into the digest (`NotificationDigestService`, one a day, only with
  something new: what a digest could not show, an e-mail still waiting or an organization that did not answer, stays new for
  the next one, and it waits `SilenceHours`, 2, for such an organization, review R4-E05). A row of `notification_emails`, written under an advisory lock of the person, keeps a repeated delivery
  from sending twice. An e-mail names the item (`NotificationTitles`) and never quotes a message or a comment. Every one
  carries `List-Unsubscribe` with the one-click `POST /api/v1/notifications/unsubscribe` (RFC 8058): anonymous, without
  antiforgery, a Data Protection token of 90 days that can only stop e-mails; its `GET` changes nothing (mail programs
  open links by themselves) and leads to `/unsubscribe`, where only the button does it; an account that is gone answers
  like any other. Another channel is an `INotificationChannel` (`PushNotificationChannel` and
  `TelegramNotificationChannel` stand beside the e-mail's), a value of `NotificationChannel` and a column of the
  preferences.
- **Push and Telegram** (`Notifications/Push`, `Telegram`; off until `Notifications:Push:Subject` / `Telegram:BotToken` with
  `BotName` are set; with `Gateway:Url` the gateway holds the token): `Immediately` or `Off` per category, never a digest, by default what asks something of the person, once they
  connected the channel; the item and hour limits of e-mail hold per channel (`notification_messages`, written under a lock before
  the sending). **No channel quotes content.** A push message is encrypted for its browser (RFC 8291) and names the item, of a chat
  only that there are messages; a Telegram message says a general kind and has a button to `/notifications/open/{id}`, never a
  title, number, organization or name; one Telegram refuses with a 400 goes once more without the button (it takes no button to
  `localhost` or to a name of an inner network: `TelegramApi.SendAsync`). A browser's address must be on `AllowedHosts`, https on 443, through `PublicAddresses`,
  checked again before every message (`push_service_unknown`, `push_keys_invalid`, `push_limit`: 10 browsers); 404, 410 or 20 failures
  remove it. The VAPID key is the platform's secret `web-push`: losing it ends every subscription. The bot is polled
  (`TelegramPollingService`, a lease in `telegram_bots`); a link's code works once within 10 minutes under the same security stamp,
  one chat per account. A service that is down never degrades the readiness. Audited as `notifications.push-*`,
  `notifications.telegram-*`.
- **API keys** (`ODC.Modules.Integrations/ApiKeys`, ADR 0008, `docs/INTEGRATIONS.md`): `Authorization: Bearer
  odc_pat_…`, a second authentication scheme (`ApiKeyAuthenticationHandler`), chosen by the header alone
  (`ForwardDefaultSelector`): the cookies beside it are not read or renewed, and a wrong key never falls back to them. The
  master keeps the SHA-256 of a 256-bit secret, shown once. A key belongs to a person with `integrations.use`, one
  organization they work in, chosen scopes, an end (`Integrations:ApiKeys:*`: 90 days offered, 365 at most) and the
  fingerprint of the owner's security stamp, so a new password, a block or all sessions ended stops it. Its permissions
  are the scopes the owner holds there at that moment (`ApiKeyDefaults.Narrow`, in `OrganizationMiddleware` and
  `OrganizationScopes`), nothing without `integrations.use`; another organization's address is 404. **It reaches only the
  addresses of `ApiKeySurface`** (else 403 `api_key_not_allowed`): the register, a document with its files, history and links, drafts,
  sending, the catalogs they need, never signing, approving, acknowledging, comments, history, views, the export,
  administration or the keys themselves. A new address is closed until it is added there with its scope
  (`ApiKeySurfaceTests`). Every refusal of a key is one 401, an unknown one compared in the same time. Creating one asks
  for the step-up and tells the owner by e-mail; one's own is revoked on `/integrations`, those of the organization's
  people by `users.manage`. The audit entries of its work begin their user agent with `odc-api-key/<id>`; a client that
  only calls itself so is marked `(unverified)`.
- **MCP** (`ODC.Modules.Integrations/Mcp`, `POST /api/v1/mcp`): an AI assistant reads documents with a key of the scope `mcp.read`
  (`[ApiKeyOnly]`: no cookies are read there), which opens only this address and needs `documents.view`; each tool asks for the
  scope of what it reads. **The tools go through `IDocumentReader`** (contracts of Documents: queries of that module run as the
  key's owner): a new tool is a method there, never a query in Integrations. A model reads nothing but a tool's description: it names the values a result may hold (taken from the reader: `Roles`, `ParticipantStates`, `EventTypes`) and what is left out, and `isMe` marks the key's owner on a route. Descriptions, comments, reasons, taxpayer numbers,
  files and public codes are left out; adding one is a decision. `IsQuiet` keeps a program's reading from marking notifications
  read, over MCP and by the REST address with a key alike (review R10-E02). Limits: `RateLimits:Mcp` (120 messages a minute per key: a batch counts every message it holds, `McpLimits`, and one
  with no room left is refused whole with 429 — security test S5-02), 256 KB in, 200 KB out, 50 rows, 10 messages a batch. Errors `mcp_origin`,
  `mcp_protocol_version`, `mcp_too_large`; audited as `integrations.mcp-called` once a minute per key and tool.
- **SCIM 2.0** (`ODC.Modules.Integrations/Scim`, `docs/INTEGRATIONS.md`): an organization's identity system creates, changes and blocks
  accounts at `/api/v1/scim/v2`, through `IAccountProvisioning` of People alone (rules: `ProvisioningRules`). A connection
  (`users.manage`; step-up to create or renew) belongs to one organization and gives one unit and one role, never a role with a
  platform-wide permission, `users.manage`, `users.import` or `users.security` (`provisioning_target`), nor when it grows into one later. Its token
  `odc_scim_…` (shown once, SHA-256 kept) opens these addresses alone (`ScimAuthenticationHandler`), cookies and API keys do not.
  **It sees only the accounts it keeps** (`provisioned_accounts`), the others are 404; it takes over an existing account only with a mark
  of this organization no connection in force keeps, any other taken address is 409 `uniqueness`, counted by
  `RateLimits:ForeignAddresses`. It never touches passwords, authenticators, taxpayer numbers, permissions or other positions;
  403 `account_protected` for whoever works elsewhere or holds more than the role. `DELETE` blocks and takes the position. A repeated
  message that changes nothing writes nothing. Audited as `integrations.scim-*`, the user agent `odc-scim/<id>`.
- **Webhooks** (`ODC.Modules.Integrations/Webhooks`, `integrations.manage`): `DocumentWebhooks` reacts to
  `DocumentSigningProgressed` and only queues rows (`webhook_deliveries`), naming the public events by the step the event
  carries (`DocumentProgressStep`: a signature, a seal, an approval and an acknowledgement are four events, and the last one of a
  route also tells `document.completed`, for an approved route too: `DocumentEvents`; a step handed over tells only that);
  `document.registered` `document.annulled` and `document.acquaintance-completed` (`AcquaintanceWebhooks`) come from events of their own; `WebhookDeliveryService` and `WebhookSender`
  send them (a round starts the visits and waits for none, so one organization's slow receivers hold its own queue alone; an
  answer counts by its status, whatever became of its body): at least once, 10 attempts with pauses from a minute to 6 hours, a 10 s deadline, 410 or
  `Integrations:Webhooks:DisableAfterFailures` (50) failures in a row switch the webhook off
  (`integrations.webhook-disabled`). A webhook belongs to the organization and outlives whoever made it. The body holds
  identifiers, the number and the state, never a title or a name; `ODC-Signature` is the HMAC-SHA256 of the time and the
  body with the webhook's secret (Data Protection, shown once).

## React client (`src/ODC.Client`)

React 19 + React Compiler, Vite, TypeScript, CSS Modules only, no UI libraries, Lingui, TanStack Query, openapi-fetch.
**Everything about the client — stack, structure, data, session and guards, forms, toasts, list views, the manual, the
design system and client gotchas — is in `src/ODC.Client/CLAUDE.md`.** Read it before changing the client.

## Conventions

- **Analyzers, TreatWarningsAsErrors**: StyleCop.Analyzers, Meziantou.Analyzer, SonarAnalyzer.CSharp, Roslynator.Analyzers
  and the .NET ones, for every project (`Directory.Packages.props`). Their rules and settings are only in `.editorconfig`
  (StyleCop's too, `stylecop.*`: a `stylecop.json` would win over it, so there is none); a rule turned off there says why,
  and a single place that breaks one says why in `#pragma warning disable … // reason`. A `[GeneratedRegex]` names its
  `matchTimeoutMilliseconds`. XML documentation in English on every type and member, including
  private ones. Member order matters (SA1201/SA1202: fields before properties, public before private). Avoid
  multi-line `a && b ? x : y` (SA1143) — use `if`.
- Modern C#: file-scoped namespaces, primary constructors, `field`, extension blocks (`extension(IServiceCollection services) { … }`),
  collection expressions, `_camelCase` private fields, no `this.`.
- TypeScript/React: JSDoc on every exported and inner function, component and props member; function components,
  named exports, `@/` imports across folders. Plain JS (the signing worker): JSDoc on every function.
- Match the surrounding code: comment density, naming, idioms. Code and docs in English, UI texts in Ukrainian.
- Commits: imperative subject, body with bullets, end with the Co-Authored-By line. Branch `KOD/full-refactoring`,
  main branch `develop`.

## Localization (Ukrainian source, English translation)

- **The Ukrainian text is the key.** Server: `Texts.T("…")`. Client: Lingui (below).
- With values: `T("Знайдено {0} документів", count)` — never interpolate or concatenate inside `T()`; the key must be a
  plain literal so the coverage test can find it.
- Same Ukrainian word, different English: `Texts.In("context", "…")` looks up `"context|…"` first
  (e.g. `In("document-kind", "Довідка")` = Certificate, plain `T("Довідка")` = Help; `audit|…` for audit event names;
  the manual titles use the `help` context in the client).
- Server translations: `src/ODC.Platform/Shared/Localization/en/*.json` (flat `{ "uk": "en" }`, embedded automatically by
  `Directory.Build.props`; the file names `domain`, `application`, `infrastructure`, `web`, `common` follow the former
  projects — any of them works).
- The fields of request contracts are named by `[Display(Name = "Назва")]` (Ukrainian, translated by `RequestContracts`);
  data-annotation `ErrorMessage` elsewhere stays a Ukrainian constant (translated when shown).
- `Guard.Text(value, max, "Назва")` translates the field name itself — add the name to a catalog.
- `PermissionDefinition.Title/Description` and `SystemRoleDefinition.Name/Description` are translated properties; the
  Ukrainian source is `Source*` (used for seeding). Seeded role and unit-type names are translated in display-only DTOs
  via `StoredText.Display` (never in edit models — a translated name must not be saved back).
- Database data (audit details, user-entered names, seed data) is not translated.
- Culture: `LanguageCultureProvider` (claim `odc:lang` from the profile, then cookie `__Host-Http-odc.lang`, else uk-UA);
  `UseRequestLocalization` runs **after** authentication. Language switch, for a signed-in person in the profile (like the
  theme, kept per browser): `PUT /api/v1/auth/language` (saves the profile, sets the cookie, re-issues the tokens; 401
  without a sign-in). The public pages (sign-in, activation, unsubscribing, `/sign`, `/verify`, `/about-emails`) have a switch
  too (`shared/session/LanguageSwitch.tsx`): for a visitor `POST /api/v1/auth/language`, anonymous, which only sets the cookie —
  it reads no account and writes no row —; a signed-in person there changes their profile's language.
- **React client**: Lingui with Ukrainian source texts — ``t`Зберегти` `` / `<Trans>` from `@lingui/react/macro`,
  ``msg`…` `` for module-level descriptors (shown with `t(descriptor)`), `msg({ message, context })` for the same word
  with different meanings (the context matches the server's `In("context", …)`). Catalogs:
  `src/ODC.Client/src/locales/{uk,en}/messages.po`; after changing texts run `pnpm i18n:extract` and fill every English
  `msgstr`. The production build fails on a missing translation. Dates in Kyiv time through `shared/i18n/format.ts`,
  enum names through `shared/i18n/display.ts`.
- `LocalizationTests` fails for any `T(…)`, `In(…)`, `ErrorMessage`, contract `[Display]` or Guard field name literal in the C# sources without
  an English translation. Tests run in uk-UA (`TestEnvironment` of `tests/ODC.Testing`).

## Security invariants (do not break)

- The private key and its password never leave the browser: they go only to the Web Worker
  (`src/ODC.Client/src/shared/signing/eusign.worker.js`, IIT EUSignCP-JS). Only file keys are supported for now.
  Hardware keys (tokens, smart cards) come later (the owner's decision of 2026-12-20): IIT licenses them apart, for a fee,
  so until the owner has the license and asks for the work the cabinet ships neither code nor library files for them
  (`Native/iit/README.md`, "Hardware keys: later"); the texts say they will be added later, never "not supported". The server receives the finished signature
  file only (never certificate data or a time reported by the browser), public OCSP/TSP/CMP messages through
  `/api/v1/eusign/proxy`, and from the file signing tool — only when the user ticks "keep a copy in the cabinet", and
  only after the wizard released the key (it releases it right after signing, before any upload, documents too) — the
  finished signature with the files it signed (`POST /api/v1/signing/files` → `SignedFile`: the server keeps only a
  signature it verified as the signer's like a document's — one file, or several in ASiC-E (through the manifest's SHA-2
  digests, or a XAdES signature inside) or a XAdES file (each file by the name its reference gives) — and refuses the
  rest (several files in another format: `signed_file_format`); the space is reserved first under an advisory
  lock (`SignedFileQuota`, `signed_file_reservations`; the sums read the index of the signed files by owner, which
  carries their sizes — `INCLUDE (total_size)`, review R4-Q07), so parallel saves cannot pass the quotas `Signing:SignedFiles:*`;
  every limit follows `MaxFilesMegabytes` (`SignedFilesOptions.MaxRequest`, the endpoint's request size limit); a rate
  limit of saves per person and a server-wide lane (`SignedFileChecks`, 503 `signing_busy`); DSTU checks of the tool
  take the IIT library only while no document signature waits (`IitGate`, `NationalSignaturePriority`); copies of
  people who left are deleted after `RetentionDaysAfterDeparture` (`SignedFileRetention`, audit
  `signing.signed-file-expired`); a kept file and its stored files stand or fall together (`SignedFileCleanup`, review
  R3-C04): the save is not cancelled with its request, and after a failed one the reservation, removed in the save's own
  transaction, tells whether it was committed; while the database does not answer the files stay; what no row names a month
  later the platform's sweep deletes ("Files nobody names"); audit
  `signing.files-signed` / `signing.signed-file-deleted` (their details give
  the number of files and the format, never a file name); only the owner lists,
  downloads and deletes them).
- **The relay** (`EuSignRelay`, called by `RelayMessageEndpoint`) asks for the antiforgery token (the worker adds `X-CSRF-TOKEN` to the library's
  requests, `sendTokenToRelay`), contacts only hosts of the trust list, the providers' known servers (`SigningOptions.KnownHosts`, in the code) or
  `Signing:AllowedHosts` (DNS names with a dot; the operator's list only adds: review R7-W08)
  on the configured ports, and connects only to public addresses (`PublicAddresses.ConnectAsync`: loopback, private and
  link-local addresses are refused after the name is resolved); only hosts are logged. One deadline covers the whole
  exchange with a provider — the connection, the headers and the body (`EuSignRelay.Timeout`:
  `Signing:ProxyTimeoutSeconds`, 5–60 s, the HTTP client's timeout too) — and the answer (at most 20 MB) is read whole
  before a byte goes to the browser, so a provider that stalls or breaks off is a clean 504 and one that answers too
  much a 502, never a status after the answer began or a message cut short (review R6-Q04). Since an exchange holds the
  request's body and the whole answer in memory (up to some 30 MB), the whole server runs at most
  `Signing:ProxyConcurrentRequests` (16, 1–256) at once (`RelayLane`, a singleton); a request that gets no turn within
  5 s answers 503 `relay_busy` before anything is sent on (review R3-X03). A body is read before the request takes a
  turn, within `Signing:ProxyReadTimeoutSeconds` (30, 5–300; else 408), its place counted in the person's share from the start and
  the bodies of the whole server bounded by what the turns' largest ones need (`RelayBody`, `RelayLane.MaxBodyMemory`:
  beyond it 503 `relay_busy`; the first 48 KB of each are free, so an ordinary message always passes) — a body trickled in
  held a turn for ever before (review R4-Z01). One person (the account; the rate limit's key,
  `EuSignRelay.PersonOf`) holds or waits for at most `Signing:ProxyConcurrentRequestsPerPerson` (4, 1–256, never
  above `ProxyConcurrentRequests`: `SigningOptions.Validate`) of those turns, and a request beyond the share answers
  503 `relay_busy` at once, never queued; the answer is written to the browser within
  `Signing:ProxyWriteTimeoutSeconds` (30, 5–300: `EuSignRelay.WriteTimeout`), else the connection is ended
  and the turn given back; an answer to a `GET` (a certificate or a revocation list) is at most 10 MB, one to a
  `POST` (OCSP, TSP, CMP) 20 MB; a busy lane logs the account holding the most places and their number (review
  R4-Y02 = R3-Y01: slow exchanges of one account held every turn), and everybody's first turn comes before anybody's second: the turns
  people hold beyond their first one are together at most `Signing:ProxyExtraRequests` (a quarter of the lane by default,
  less than the lane; review R4-Y02 of round 10: four accounts held all sixteen, now twelve are needed), and a turn given
  back goes to the earliest request of a person who holds none (`RelayLane.GrantTurns`); one line a minute per kind of refusal with the number
  of refused requests (`RelayLane.CountRefusal`, review R4-Z04).
- **The relay of visitors** (`/api/v1/public-signing/eusign`, `VisitorRelay`, `Signing:PublicTool:*`, on by default): on `/sign-file` anybody signs a
  file of their own in the browser; the server keeps nothing. The same rules of `EuSignRelay`, but anonymous (`WithoutSignInAttribute`), with a lane,
  sizes and limits of its own (per address and for all visitors together) and a throttled log: never let a visitor take a turn of
  `RelayLane`'s signers. No address there may take a file, a key or a signature.
- **The server verifies every document signature** (`ISignatureVerifier` → `DocumentSignatureVerifier`, review C1):
  it reads the format's container (CMS, PAdES `/ByteRange`, ASiC through `SafeZip`: at most 100 entries / 50 MB, XAdES
  with DTDs prohibited), requires exactly one new signer over the registered bytes (an appended file keeps every earlier
  signer and the document unchanged: a CMS file keeps every earlier signer whole — its very encoding, unsigned
  attributes such as time-stamps and validation data included — and every certificate and revocation entry of the
  previous version (`CmsParts`, review H2; else 400 `signature_chain`), an ASiC container keeps every entry of the previous one, and a PDF's incremental
  update may add the signature with its invisible field and widget but change nothing the signed version shows —
  `PdfIncrement`, review R3-T01: both parts are read as a viewer reads them, through the cross-reference (`PdfFile`,
  `PdfUpdate`: tables and streams, object streams, `/Prev`; every object of the update listed exactly where it stands,
  each number once per revision, nothing outside the table, no entry to an older definition, nothing freed, no number
  in use defined again under another generation — a number the signed version freed included: the generation of its
  last definition, review R6-Y02 —; names `#xx` decoded, a key twice in one dictionary refused; a number a section of
  the signed version freed keeps its last definition in use — PDFium frees nothing for a classic table's free row,
  whatever its generation, and keeps the object (review R6-Z05), and though a cross-reference stream's free entry
  frees it there, the cabinet keeps it in both cases —, so the update defining it again changes that object and
  is compared with it, never added as new, and its references count wherever the references of the file do
  (`PdfFile.EverUsed` / `LastDefinition` / `LastEntry`, reviews R3-X01, R6-Y01); a hybrid file's number free in its table and in use in
  its `/XRefStm` is in use, while in use in the table and free in the stream, or in use in both at two places, is
  refused as read two ways, and a number free in the table and in use in the stream of one revision is refused when an
  object, a trailer or an entry refers to it: pdf.js keeps the table's row (review R6-A02, `PdfFile.CheckFreedByTable`;
  what Word writes — an older table with the free rows, the stream named by a newest section with an empty table — is
  read as the stream says by pdf.js too, and accepted); and none of the structures **known** to send pdf.js to give up
  the cross-reference and rebuild it from the text of the file, where the bytes of a certificate may hold another object,
  in the signed version or after it
  (reviews R6-Z01, R6-A01; found in its source, nothing proves the list complete; review R6-D02 takes three forms common
  writers produce and every viewer reads alike: an object stream's `/Extends`, which nobody follows and whose reference
  counts like any other; a classic table's row `0000000000 00000 n` in the signed version, a number reserved and never
  written, which is free — never in an update or a hybrid file's table, nor for the number of the file's first object —;
  and generation 65536 in the free row of object 0): an object stream has generation 0, a reference (a `/Length` too) names the generation of its object in
  use, object 0 is never in use, a table's subsection beginning at 1 does not begin with a free row before one in use,
  a hybrid file's `/XRefStm` names no other `/Prev` than its table, an object stream holds every number only where its
  entry says, every slot of an object stream an entry names is exactly one value, also a slot no entry names
  (`ReadSlots`), with only white space before the first, no free entry names an object stream as its next free object
  and the number's index there as its generation (in an update: none names an object stream at all), the catalog and the
  root of the page tree are dictionaries (`CheckCatalog`), the token pdf.js reads ahead after these two, an object stream
  or a section is one it can read (`PdfParser.CheckReadAhead`; by pdf.js's own lexer: a lone sign or point is 0 before a
  space, a tab, a line break, `(`, `<` or the end of the file and is refused before anything else, review R6-B03),
  no object of the update stands at an offset that is an object stream's number, and a stream has neither
  `/F` nor `/DP`: `PdfFile.CheckGeneration`, `CheckHeld`, `PdfUpdate.CheckReferences`, `PdfStreams.Decode`,
  `PdfXrefSection`; and as a defence in depth for whatever else makes a viewer rebuild the file, an update holds
  nothing a rebuilding would find beside its own objects and sections — `endobj`, `12 0 obj`, a `trailer` before white
  space (a NUL included) or `<<`, or after an `xref`, as words (review R3-B01), wherever they stand in its raw bytes,
  `/XRef` in an object that is no section:
  `PdfUpdate.CheckNothingHidden`, linear in the update; what the **signed version** hides is not searched, since real
  files hold such bytes (an embedded PDF, an earlier revision's objects): there only the list above protects),
  the trailer keeps `/Root` and `/Encrypt` and a direct integer `/Size` never below the signed version's and above every number in use (the signed version's own too; review R3-X04: PDFium drops an
  object at or beyond the newest `/Size`), the catalog changes
  only `/AcroForm` (its `/Fields` grow by new signature fields and `/SigFlags`: no `/XFA`, no `/NeedAppearances`),
  `/DSS` and an exact copy of `/Pages`, a page only its `/Annots` (grow by new signature widgets), the information only
  producer, creator and dates — and where the signed version has none, a trailer may name as `/Info` a number nobody ever writes, under any generation: the IIT library signs a PDF without information so (`NamesNothing`; found with a real key on 2027-01-02, when every such PDF was refused) —; a new signature field or widget has no actions and draws nothing (no appearance, or a
  zero-size or hidden rectangle: the "sneaky signature" attack), a new object is never a number the signed version
  already refers to, a page, a catalog or another annotation, and the update holds exactly the one signature dictionary
  whose byte range is verified (a signature, not a document time-stamp); 400 `signature_pdf_changed`; after the signed
  bytes only the long-term data of a B-LT/B-LTA signer may follow (`PdfIncrement.CheckLongTerm`): validation data —
  `PdfIncrement.CheckValidationData`: new objects that are no page, annotation, field or signature and that the
  `/DSS` of a catalog the update writes reaches through new objects (certificates, OCSP answers, CRLs, `/VRI`), or the
  new document information its trailer names, or the update's own cross-reference and object streams, or a copy of
  the document information with only its producer, creator and dates that nothing refers to (the IIT library writes
  one beside the `/DSS`) — nothing else,
  so no page, resource or annotation draws them (review R3-X01) —, the catalog again with only its `/DSS` changed,
  the document information; else 400 `signature_coverage` — and document time-stamps
  (ETSI EN 319 142-1 §5.5), each an update under the signature's rules (invisible field and widget, no actions, nothing
  the document shows: else 400 `signature_pdf_changed`) whose dictionary is `/SubFilter /ETSI.RFC3161` (`/Type
  /DocTimeStamp` or none) and whose byte range covers the whole file before it to the end of its update; another
  signature there is a second signer (400 `signature_signers`). A time-stamp is no signer: its RFC 3161 token is
  verified (`DocumentSignatureVerifier.CheckDocumentTimeStampAsync`: the token's signature and its message imprint over the
  covered bytes, an authority with the time-stamping key usage that chains to the trust list at the stamped time
  — .NET for SHA-2/ECDSA/RSA, the IIT library for the national algorithms, `INationalSignatures.VerifyTimeStampAsync`, its
  authority a certificate of the bundle or one issued by a listed CA naming the providers' servers): 400
  `signature_timestamp` when broken or not of the covered bytes, 400 `signature_timestamp_untrusted` for an authority
  the trust list does not name. A time-stamp token is verified by the cabinet itself (`TimeStampTokens.Verify`), not by
  .NET's `Rfc3161TimestampToken`, which demands a critical usage: the authority's certificate must contain the
  time-stamping usage; one the trust list holds byte for byte (`ICertificateTrust.IsListed`) needs neither a single
  usage nor a critical one, any other a critical one (review R3-C01). A SHA-2 token that carries no certificate of its
  service (RFC 3161 leaves it out unless asked) is verified with the one of the trust list it names
  (`ICertificateTrust.AllListed`, `TimeStampTokens.IsBare`; review R3-D02), by the same rules. The reader
  is bounded (R3-T02, R3-Q01, R3-Q02: `PdfParser` without recursion, `PdfLimits`: depth 64, 100 000 items per array or
  dictionary, a million values, 64 MB of strings and names per check (by their tokens' length: R3-V01), 16 MB inflated per stream and 64 MB per check, 1024 sections, 500 000 object numbers
  per file in all its sections together — each section merged as it is read, an entry of 12 bytes per distinct
  number, never a section kept —, 4 million cross-reference entries read per check, 4 million references counted
  (`MaxReferences`), 16 document time-stamps, 40 revisions after the signed version (`MaxRevisions`, review R3-W02), 10 s
  counted in work units that include the bytes every scan passes over (comments, strings, inflated data) and every
  comparison of the rules (`PdfValue.Same`, `SameExcept`, `GrowsBy`, the information's keys: R3-W02); and over all
  of these 128 MB kept per check (`MaxMemoryBytes`, review R3-W04: `PdfBudget` counts each value, string byte,
  inflated byte, cross-reference entry, offset and counted reference at an estimate of what it keeps, so a check holds
  at most that much and the server `PdfInspection`'s concurrency × 128 MB); a stream's `/Length` given by
  reference must name an integer object, never a stream, and the numbers being resolved are tracked (review R3-W01: a
  length naming its own stream or a cycle recursed until the stack overflowed and the process ended); Flate and
  PNG predictors only; no object lies inside another — an entry pointing into another object's string is refused
  and every object built is kept for the check, `PdfBudget.Objects` (R3-V01); the XMP metadata may be written again only with new dates, tool, producer, instance
  identifiers and history, compared element by element and attribute by attribute at any depth (a changing property
  holds only a value: text, RDF containers, `stEvt:*`), and its stream's dictionary keeps every entry but `/Length`,
  `/Filter`, `/DecodeParms`: `PdfMetadata`, R3-Q04, R3-V05; what follows a signed version is read as the revisions a
  viewer reaches from the last `startxref` of the file, wherever it stands — a comment holding `startxref` after the
  signed version, a comment between `startxref` and its offset, a last `%%EOF` before the last `startxref` are
  refused: `PdfUpdate`, R6-V01; the file begins with `%PDF-` at its first byte and ends as every viewer reads it —
  the last `startxref` within the last 1024 bytes (`PdfUpdate.TailLength`: PDFium looks no further and rebuilds the
  cross-reference otherwise), followed only by its offset, `%%EOF` and white space —, and a first object whose
  `/Linearized` dictionary's `/L` is the file's whole length is refused (pdf.js would read the cross-reference
  after it instead of the last one; a stale linearization, `/L` shorter than the file as after any update, is
  ignored by every viewer and signed as usual): review R3-W03; the first object's header is read with its numbers
  in any form (`1. 0 obj`, like pdf.js) and `/L` compared as a number in any form (`12345.0`, `+12345`), while an
  `/L` that is no direct number or no whole number (PDFium cuts it, pdf.js finds the file not linearized) is
  refused: review R3-X02; a changing XMP property is one only where properties
  stand — an element whose parents are `rdf:RDF` > `rdf:Description`, or an attribute of that description —, so a
  date or a tool nested in the title is compared with it: R3-V05): a PDF over a limit answers 400 `signature_unreadable` ("too complex"), one whose cross-reference does not
  match its objects 400 `signature_unreadable` too; `PdfInspection` (singleton) runs at most half the processors' checks
  at once and answers 503 `signature_busy` after 10 s in the queue — the signing tool keeps nothing then), takes the certificate and the time from the signature (a verified RFC 3161
  signature time-stamp of a trusted authority first — SHA-2 by .NET, one of the national algorithms in a CAdES or
  XAdES signature by the IIT library (`INationalSignatures.VerifyTimeStampAsync` over the signature value or the canonical
  `ds:SignatureValue`, review L12) —, else the signing-time attribute within ±10 minutes of the
  submission and the receipt and no further back than the signing turn (`SignatureChain.TurnDuration`: a browser's
  clock moves a time without a stamp by minutes, not days), else the receipt), and checks the certificate: signing key usage, qualified statements (`QualifiedStatements`: the ETSI or the national one; a seal or a web site is `certificate_usage`; audit SIG-03),
  issued to the signer (the taxpayer number of the account, `User.TaxNumber`, ten digits with the check digit `TaxNumber` verifies: the certificate's `TINUA-…` serialNumber or ДРФО attribute must equal it, `DocumentSignatureVerifier.TaxNumberOf`; the name decides nothing, and a certificate without a number is refused as `certificate_other_person`), in force at the signing time.
  **The number is mandatory and unique**: an account without one cannot take the signing turn, add a signature or keep
  a file of the signing tool (`SignerTaxNumbers`, 403 `tax_number_required`, before any key is read: the wizard says
  so in its step; the message tells a platform administrator to enter it in the profile, anyone else to ask the
  administrator); an administrator enters it in the user card (`UserDetailsDto.HasTaxNumber` shows its absence even
  to one who may not see it) or in the import's РНОКПП column, and a platform administrator (`administration.all`)
  enters their own in the profile (`PUT /api/v1/profile/tax-number`; `ProfileDto.TaxNumber`, `TaxNumberConfirmed`,
  `CanEditTaxNumber`). One number belongs to one account, **bound only by a signature of the cabinet's challenge**
  (review R2-V01; R2-Q01 bound it by any first verified signature, but a signature of arbitrary bytes — a document the
  owner signed elsewhere — proves nothing about the account it is sent from): `POST /api/v1/signing/tax-number/challenge`
  — only for an address its owner proved (`EmailConfirmed`, else 409 `email_unconfirmed` and the wizard's key step points
  to the profile's confirmation; review R2-Y01: an administrator could put another person's address on a stooge
  account) — (`TaxNumberChallenges`: a Data Protection token, purpose `…TaxNumberChallenge.v3`, of the account, its e-mail, the
  number, the cabinet's address, a 256-bit nonce and the issue time, ten minutes on the application's clock; `Data` is the Ukrainian
  statement, UTF-8 with `\n` lines, naming the cabinet — `TaxNumberChallenges.CabinetName` and `Email:SiteUrl` as it was
  at the issue (the token carries it, at most `EmailOptions.SiteUrlMaxLength` bytes, so a setting changed or differing
  between servers before the confirmation rebuilds the same bytes: review R2-X04) —, the
  number, the account's e-mail and identifier, the nonce and the time in UTC, and saying it signs no document; reviews
  R2-W02, R3-W06, R6-W01) → the wizard shows the statement whole (`TaxNumberStatement`; only text that encodes back
  to the very bytes: `statementText`) and the owner, after ticking that they read it and pressing «Підписати заяву»,
  signs exactly those bytes as an **enveloped** CAdES with their key (declining signs nothing) →
  `POST /api/v1/signing/tax-number/confirmation` (rate limit `tax-number-confirmations`, `RateLimits:TaxNumberConfirmations`,
  20 an hour per person): the server's verifier checks it like a document signature (`SignatureEvidence.Enveloped`:
  the content must be the challenge, a detached one is refused; the certificate is judged at the receipt and the
  signing time the computer wrote is not required — `SignatureEvidence.AtReceipt`, review R2-W03), and
  `SignerTaxNumbers.ConfirmAsync` records `User.TaxNumberConfirmedAt` with a new concurrency stamp (a save of the account
  loaded before it fails instead of writing the confirmation away: review R2-W03) atomically with the audit entry
  `signing.tax-number-confirmed` (no number in it; the unique partial index `ix_users_confirmed_tax_number` over
  confirmed numbers; 409 `tax_number_taken` when another account confirmed it — told only after the key proved the
  number, and audited in the platform's trail as `signing.tax-number-taken` with both accounts, the certificate's issuer
  and serial number, no number: review R2-Q01; 400 `tax_number_challenge_invalid` for a token that is changed,
  expired, of another account, of a number or an e-mail changed since, or used already — the SHA-256 of every kept
  statement is unique, `ix_tax_number_confirmations_statement_hash`, review R2-W03). The same transaction
  (review R2-W02) keeps the evidence — `TaxNumberConfirmation` (master, `tax_number_confirmations`, rows only added:
  the signed statement, its SHA-256 and the signature, all `[AuditMask]`, the certificate's issuer and serial number) — and queues
  `AccountEmails.TaxNumberConfirmedElsewhere` to the other accounts holding the number unconfirmed, only at an address
  their owner proved (review R2-Y02) and at most `SignerTaxNumbers.MaxNotices` (10) of them (review R2-Y03: a mass
  import must not make the save unbounded) (`IEmailOutbox.Enqueue`, written by the same save; it names neither the
  confirming account nor the number, nor an organization or a time); the audit entry counts the holders and names the
  accounts told. A platform administrator (`administration.all`) resolves a shared number (review R2-V03): the users
  list and its export filter by the exact number, refused to anyone else and sent only in the body of a POST
  (`POST /api/v1/users/searches`, `POST /api/v1/user-exports`; the GETs know no number, so no proxy's log keeps it: review
  R2-Z01), the card lists the other
  holders (`UserDetailsDto.TaxNumberHolders`) and the signed statements are read and their signatures downloaded at
  `GET /api/v1/signing/tax-number-evidence/{userId}` and `…/{id}/signature`, each reading audited as
  `signing.tax-number-evidence-read`; their refusal of a taken number names the account holding it. The card shows
  whether and when the owner bound the number (`TaxNumberConfirmed`, `TaxNumberConfirmedAt`) with the number's
  visibility. Administrators' own `tax_number_taken` refusals (card, import, profile) bind nothing and are not audited. A document signature and a file of the
  signing tool **require** a confirmed number (`SignerTaxNumbers.RequireConfirmedAsync`, before the signature is read:
  409 `tax_number_unconfirmed`, the same answer whatever other accounts hold, so a stooge account learns nothing);
  the turn needs only a number; a number changed on the card is unconfirmed again. An administrator is refused a number
  (409 `tax_number_taken`: `UserDirectory.ValidateTaxNumberAsync`, the import per file and against the accounts) only
  when it changes (review R2-V03: `ValidateTaxNumberChangeAsync`; a row or card repeating the stored number is not
  checked — unless the administrator may not see that account's number (`GetAccountsWithVisibleTaxNumberAsync`):
  then it counts as a change, so saving a shared account's positions with a guessed number is refused alike and an
  import row answers alike whether the guess is right; reviews R2-V02, R2-W01) and an account they may see and manage
  holds it (`FindVisibleTaxNumberHoldersAsync`: the same reads
  whoever holds it; a platform administrator every account; an organization's administrator only the people of their
  organizations who work nowhere else and hold no more than they do), so neither the card nor a trial import tells whose
  number it is in another organization (review R2-V02), and nobody occupies another person's number: the owner's
  confirmation binds it. `ix_users_tax_number` only indexes the numbers. The import counts what its accounts that
  work elsewhere hold everywhere in one pass (`IAccountPermissions.GetCompleteUnionsAsync`: one read per organization,
  review R2-Q06). The import is a background job
  (check, then confirm), limited by `RateLimits:Exchange` and `Jobs:*`. The demo accounts are seeded with numbers (the director 1234567899) and their addresses counted as proven (they get a
  password from the settings instead of the activation). ECDSA/RSA with SHA-2 are verified
  by .NET with the chain to the CA certificates of the trust list (`QualifiedCertificateTrust`: only CA certificates of
  the bundle are anchors, plus `Signing:AdditionalTrustAnchors`; `CertificateStatus` when `Signing:CheckRevocation`: an OCSP request of our own per signature — only the good state of a certificate the trust list holds byte for byte, an authority's or a time-stamping service's, is remembered for an hour (`CertificateStatus.ListedKept`, review R3-C06) —, its nonce and age checked, a CRL of the last day only without an OCSP server — .NET on Linux took a cached CRL first, audit SIG-05 —; outside Development the start refuses extra anchors or no revocation check, `SigningSettings`; a downloaded
  list that brings a CA certificate or a server of a provider (`CAs.json`: the hosts the relay and the library
  contact) nobody trusted before — not in the shipped copy, the current list or the operator's approvals — is held in
  `App_Data/eusign/pending` until the operator approves it (review R3-T06): `TrustDecisions` keeps the approvals in the
  master database (`TrustApproval`, table `trust_list_approvals`: certificates, servers, the provider list's digest),
  so one decision holds for every server — another server takes the approved list at its next readiness check or
  refresh —; `TrustListStore`, `ITrustListApproval`, operator command `trust-list [approve TAG]` (the tag covers both
  files), audit `signing.trust-list-approved` (in the same transaction as the approvals, each written with
  `INSERT … ON CONFLICT (kind, value) DO NOTHING`, so an approval racing another one that shares a certificate keeps
  the rest, and the list becomes current only after every approval it needs is read back: review R5-V08), readiness
  degraded; removals need no
  approval; the download uses HTTPS straight to the publisher, no system proxy, no redirect and public addresses only — the publisher signs neither file, so the channel and the approvals vouch for a list and a bundle that carries a signature is refused, review L14); the
  national algorithms (ДСТУ 4145, ГОСТ 34.311, ДСТУ 7564) by the IIT native library on the server
  (`IitSignatureVerifier`, `Signing:Iit:*`; it runs offline — but it asks the CA's OCSP server about a XAdES signature without
  validation data whatever its settings say, before it compares the value: `MayBeAskedAsync` keeps it from internal addresses, and an
  error of the status there verifies nothing, `ValueOutcome` — and goes online only for a revocation check whose servers
  are plain host names resolving to public addresses only, review R3-V04, `Native/iit/README.md`; `EU_SIGN_INFO` is read through the packed `IitSignInfo`, whose layout
  `IitSignInfoLayoutTests` pins). **The IIT library is pinned by SHA-256** (`src/ODC.Web/Native/iit/manifest.json`, a text
  file git diffs, embedded as `IitManifest`; groups `browser`, `linux-x64`, `windows-x64`; the `*.ini` settings and `*.cap` caches the native library writes (the caches removed before every load)
  are left out; no settings file is shipped but an empty `ospus.ini`: the server names its own per process under
  `Signing:Iit:StorePath`; on Linux `LD_LIBRARY_PATH` names the modules' folder; `tools/SampleSigner` checks the same manifest): the server loads no native module that differs from it, `SigningLibraryIntegrity` makes readiness
  degraded for changed browser files (a `.br` or `.gz` copy, which a publish writes beside each, counts as intact when
  it unpacks to the checked file: `IitManifest`), and the client builds the browser group's hashes in
  (`__EUSIGN_LIBRARY__`):
  the worker fetches every script, checks it and runs it only from a `blob:` URL of the checked bytes, under the
  workers' own CSP (`/assets/workers/`: `script-src blob:`, `connect-src 'self'`); the worker hands
  the library only a trust list whose SHA-256 is the entity tag the server sent with it (`shared/signing/trustList.ts`,
  review R6-V02). Where the files come from — the browser files from the ID.GOV.UA widget, the native modules from
  IIT's archive — is recorded in `Native/iit/provenance.json` and checked by `node tools/IitProvenance/verify.mjs`
  (reviews R7-V06, R7-Z02), which the workflow `iit-provenance.yml` runs on every change of
  those files or of the tool and by hand (review R7-W06). A new release: replace the files, record their source,
  run `IitManifestTests` with `ODC_UPDATE_IIT_MANIFEST=1`, review the diff (`src/ODC.Web/Native/iit/README.md`).
  **XAdES** (`XadesSignature`: a standalone file — detached over the files beside it, or holding them in objects — and
  the signatures file of ASiC-S/E, where a XAdES signature of an appended container is the one no earlier version
  holds, and every earlier one stays whole): every reference is one of the signed files (an outside URI by name, an object by its content) or the
  signature's own signed properties and key information, resolved only by an identifier exactly one element has
  (signature wrapping; `XadesDocument` indexes the identifiers once), the signed properties covered and naming the signer's certificate by its digest. All
  XML (the XAdES file, an ASiC container's signatures file and manifest, an enveloped signature's document) is read
  within limits (review R3-Q03, `XadesLimits`/`XadesBudget`, like the PDF's): no DTD, entities or resolver, at most
  32 Mi characters beyond the signed files as base64, two million nodes per check, depth 64, 256 references, objects
  and certificates per signature, 256 MB plus eight times the signed files processed — every byte base64 decoded,
  canonicalized, hashed or compared counts (`XadesBudget.Processed`), and the clock is read at every step (review
  R3-V02) —, 10 s per stage — beyond them 400 `signature_unreadable` ("too complex") —; two references to one element
  are refused, a reference of the signed properties' type (or to any signed properties) to anything but the signature's
  own signed properties fails at once, an object is decoded once; every signature — a national one too, before the IIT
  library gets a byte of it (review R3-W05) — passes `XadesSignature.Cover` within the budget: each reference
  resolved to its octets by the transforms the server understands, the own signed properties covered, the canonical
  `SignedInfo` (else 400 `signature_invalid`); a signatures file of the previous version of an appended ASiC stays
  whole — as it was (the IIT library appends a signatures file of its own) or with the new signature inserted among
  its root's children, only white space around it, the rest byte for byte (`XadesDocument.Inserted`, decoded strictly
  in the same encoding; the root, its namespaces, the order and the text between the signatures unchanged), and the
  inserted signature takes no identifier of the file's (`OwnsIdentifiers`; review R3-V03; else `signature_chain`);
  `XadesInspection` (singleton) runs at most half the processors' XML checks at once and answers 503
  `signature_busy` after 10 s in the queue (the IIT library is asked between the stages, outside that gate); SHA-2 with
  ECDSA/RSA is verified by .NET (canonical `SignedInfo`, every digest, a signature time-stamp over the canonical
  `SignatureValue`), ДСТУ 4145 by the IIT library (`EUXAdESVerifyData`, `INationalSignatures.VerifyXmlAsync`), another
  method is refused (`signature_algorithm`). What the server cannot verify (a national algorithm without the
  library) is refused with 503 `signature_unverifiable` in every environment (there is no mode that keeps a
  signature only the browser checked; `SignatureCheck.Library` marks only signatures an earlier version accepted, and
  the card shows them as not verified); `/health/ready` is degraded while the IIT library does not work.
  **From the audit of 2026-12-22**: the level is read from the signature (`SignatureLevels`: verified stamps, validation
  data about the signer's own certificate), never taken from the request, kept as found and refused below the route's
  (SIG-02); a CA certificate or a namesake of one a signature carries anywhere must be in the trust list byte for byte
  (`CarriedCertificates`, `ListedCertificates.MayBeCarried`) before the IIT library gets anything, and an issuer is matched
  by its key where the signature is SHA-2 (SIG-04); CMS signed attributes exactly once, the signing certificate named
  (`CmsSignedAttributes`, SIG-06; one named by a national digest beside an ECDSA/RSA key is compared through the IIT
  library, `INationalSignatures.HashAsync`, review R3-C03); a CMS file is its one object and no byte after it
  (`DocumentSignatureVerifier.Decode`: `SignedCms` ignores what follows, so the same signature with a tail was another file
  to every digest and was imported twice — security test S9-01; 400 `signature_unreadable`); ASiC entries only by the names the library writes
  (`AsicEntries`, SIG-07), and nothing unsigned in the container (`AsicMetadata`, `PackageManifest`): every signature
  file is read, holds signatures only and ends with them, every manifest belongs to a signature and names the data files
  exactly, `META-INF/manifest.xml` gives media types only, else 400 `signature_container` (an unreadable or incomplete
  manifest: `signature_unreadable`; review R3-C02); the ZIP file is nothing but the entries its directory lists
  (`SafeZip.HoldsNothingElse`: no hidden entry, other name in the local header or an extra field, comment — an imported one may name
  its own media type there —, folder or spare byte) and a XAdES signature in
  it holds no `ds:Object` its references do not cover (`XadesSignature.CoversItsObjects`; review R3-D03), else 400
  `signature_container`; a manifest names an entry as it is or percent-encoded (`AsicReference.Entry`, review R3-D01); keys and
  digests by `SignatureAlgorithms` (SIG-08); one signature per person under way (policy `document-signatures`) and a
  server-wide lane (`DocumentSignatureChecks`, `Signing:DocumentSignatures:*`), the turn checked before the upload is
  read, everything awaited (RATE-02). `SignatureSampleTests` holds every rule to the real samples. Error codes:
  `signature_unreadable`, `signature_signers`, `signature_chain`, `signature_document_mismatch`, `signature_pdf_changed`,
  `signature_coverage`, `signature_timestamp`, `signature_timestamp_untrusted`, `signature_busy`, `signature_invalid`, `signature_level`, `signature_container`, `signature_algorithm`, `signature_time`, `signing_busy`, `document_changed`, `certificate_usage`, `certificate_not_qualified`, `certificate_other_person`,
  `certificate_expired`, `certificate_untrusted`, `certificate_revoked`, `certificate_status_unknown`, `tax_number_required`,
  `tax_number_taken` (the number is bound to another account); administration: `tax_number_taken`.
- Before signing a document the browser checks the file's SHA-256 against the registered one. A PDF is read in the cabinet
  (`src/ODC.Client/src/shared/pdf`, pdf.js in a worker) only from bytes that passed the same check — the signing window
  shows the registered bytes, whose checksum was compared: the first signer signs these, a later one the newest signed
  version, which `previousVersion.ts` checked to hold the same document (review R6-C05) —, and nothing in the file is active: no scripts, links or form fields. The viewer also
  reads every opened file with the strict reader (`shared/pdf/pdfAgreement.ts`, `readsAlike`): pdf.js rebuilds a damaged
  cross-reference without a word and may show another sum than PDFium, so a file that reader refuses is shown under a
  danger alert, on the card and in the signing window alike (review R6-C01), and so is one whose page tree or stream
  filters programs are known to read in two ways (R6-D03: a list of known disagreements, not a proof).
- **Signature chain** (`SignatureChain`, `Document.AddSignature`): the author sets the route's signature
  (`Document.SetSignatureProfile`: format, packaging, level; only a cumulative format — XAdES and ASiC-S stay only
  where an earlier version chose them —, PAdES only for a PDF, packaging a choice of CAdES only) and every signer signs with it (the
  signing session returns it, the wizard has no parameters step for a document; the signer chooses only the algorithm
  of a ДСТУ key, which the server never sees). The levels (`SignatureChain.LevelsOf`): CAdES `XL-CSK`, `XL`,
  `C`, `T`, `BES` (CAdES-X Long with the CA's data … CAdES-BES), XAdES and PAdES `B-LTA`, `B-LT`, `B-T`, `B-B`, ASiC
  either — a CAdES level puts CAdES inside the container, a baseline one XAdES (`InsideOf`); defaults (`DefaultLevelOf`)
  XL-CSK for CAdES and ASiC-S, B-LT for the rest. Another format, packaging or kind of signature inside an ASiC
  container annuls the chain (`AnnulmentReason.FormatChanged`, `SignatureChain.Continues`), another level keeps it; in the cumulative formats (CAdES, PAdES, ASiC-E) every next signature is added to the newest signed version
  (`BaseSignatureId` must equal `LatestSignature`), so the newest signature file holds the document with all signatures
  ("Document with all signatures" on the card). XAdES and ASiC-S have no append in the IIT library (ASiC-S: "operation not supported"): independent signatures, base null.
  The worker appends with `CtxAppendSign` / `CtxPDFSignData` on the signed PDF / `CtxASiCAppendSign` after checking the
  previous version (signature count, same document, a PDF signed to its last byte by a range that is a signature's).
  The PDF is read as a viewer reads it, never by searching its text (review R6-Q01, M25: `shared/signing/pdfStructure.ts`
  and `pdfSignatures.ts`, the client's twin of `PdfFile`/`PdfUpdate`/`PdfIncrement`): through `startxref` and its
  cross-reference sections (tables, cross-reference streams with PNG predictors, `/Prev`, the `/XRefStm` of a hybrid
  file, object streams; Flate through the browser's `DecompressionStream`), within the server's `PdfLimits` (no
  recursion, depth, values, bytes of strings, objects, sections, inflated bytes, a 10 s deadline; no object inside
  another, each built once per reading: R3-V01). A number a newer section frees while an older one defines it (an
  incremental save of Acrobat frees deleted objects) is free and stays readable, but its newest definition in use is
  kept (`PdfFile.everUsed`, `lastDefinition`, `lastInUse`): PDFium frees nothing for a classic table's free row,
  whatever its generation (review R6-Z05), so for it that definition stands (a cross-reference stream's free entry does
  free it there; the reading keeps it in both cases), and a definition of the number after the newest
  signature is a change of that object, compared with it, never a new object (whatever the generation of the free
  row; review R3-X01), written only under the generation of that last definition (review R6-Y02); the references of
  the file and the objects laid beside one another take that last definition too, opening its object stream when it
  stands in one (`scanReferences`, `checkAlone`; reviews R6-Y01, R6-Y04), and every trailer after the signed version
  keeps a direct integer `/Size` never below the signed version's and above every number in use (R6-Y03, as
  `PdfIncrement.TrailersKeep`); in a hybrid file the `/XRefStm`
  decides over its table (a number the table frees and the stream places is in use, but the file is unreadable when
  anything refers to it: `checkFreedByTable`, R6-A02), and a
  table that places a number elsewhere than its stream, or one the stream frees, is unreadable (`PdfFile.merge`); every
  slot of an object stream is read (`readSlots`, R6-A01) and an update hides no object and no trailer
  (`checkNothingHidden`), as on the server; a
  linearization's header counts in any real form (`1.`), its `/L` by its value when whole (`12345`, `12345.0`,
  `+12345`), and a `/L` that is no number or no whole number (`12345.5`) is refused, never truncated (R3-X02); no
  array is spread into a call (R6-X03: `pushEach`). Its signature dictionaries are the
  values of the form's signature fields and every object in use that is one; a signature's `/ByteRange` starts at 0
  and leaves out exactly its `/Contents <hex>` string, written inside the bytes it covers. What follows the newest
  signature is read revision by revision, every object listed by its cross-reference exactly where it stands (an
  object hidden in another stream's data, a definition listed twice or not at all, an entry pointing at an older
  definition, a `startxref` in a comment, a last `%%EOF` before the last `startxref`: unreadable, R6-V01), and may only be the validation data a B-LT signer appends — new objects that are no page,
  annotation, field or signature, the catalog with nothing but its `/DSS` changed, the document information — and the
  document time-stamps of B-LTA (`/SubFilter /ETSI.RFC3161`, `/Type /DocTimeStamp` or none, covering the file before it,
  their update changing nothing the signed version shows, the XMP metadata only its dates, tools and history:
  `pdfMetadata.ts`, the twin of `PdfMetadata`, in time proportional to the XML and within the deadline: R6-X01), as
  `PdfIncrement.CheckLongTerm` rules, every new object of validation data reached from a `/DSS` the update writes (or
  the update's own cross-reference and object streams, a new document information, an unreferenced copy of the
  information with only its producer, creator and dates, as IIT writes, only while nothing — the update, a trailer, the
  signed version, a freed number's last definition — refers to it: `servesTheStore`, reviews R3-X01, R7-Y05);
  `tests/fixtures/pdf-parity` holds files both readers decide alike (its `manifest.json` names the client's verdict
  and the server's error; written by `src/test/pdfParity.ts` with `ODC_UPDATE_PDF_PARITY=1`, read by
  `pdfParity.test.ts` and `PdfParityTests`), and `pdfRealSamples.test.ts` reads every real PAdES sample of the IIT
  library (`Fixtures/signed`) as readable and signed to its end (review R6-N02);
  every signature
  dictionary the reading finds must be one the library counts — `agreesWithLibrary`: its count of signatures, or of
  signatures and time-stamps —, so a dictionary nobody signed fails the check. A structure the reader cannot read
  (encrypted, broken, beyond its limits) decides nothing: the worker refuses to append to it, and the tool's
  verification shows «Будову PDF не вдалося перевірити» (`structureUnchecked`) instead of «Підписи дійсні». The server
  accepts only "previous version + exactly one signature + its long-term data" (`DocumentSignatureVerifier`). Removing
  a signer from the route drops the whole cumulative chain.
- **The route: stages and roles** (`RouteRules`, `ParticipantRole`): a route is a list of stages; the people of one stage
  act in any order, the next opens once everybody the stage waits for has acted. A participant signs (`Sign`), approves
  (`Approve`), acknowledges (`Acknowledge`) or is told (`Inform`, never waited for: `Informed` as their stage opens). At
  most 50 people, nobody twice; a role left out is refused, never taken for a signer. **Only a participant who acts with a key (`RouteRules.ActsWithKey`: `Sign`, `Seal`)** takes
  the signing turn: a signer needs `documents.sign` and a taxpayer number, a keeper of the seal `documents.seal`
  (a member is accepted as a signer only while they hold `documents.sign` here: `DocumentService.GetPossibleSignersAsync`; a route
  waiting for someone who may not sign would never end); the others need `documents.view`
  (`DocumentService.PermissionOf`). Ask `Document.IsAwaiting(userId, role)` with the role, or an approver would be let to
  the signing turn. A route ends `Signed` when it has a signer or a seal, else `Approved` (a status that promises no signature); a
  document is sent only when somebody is waited for, and only while everybody it would ask may still take part. Sent again, it keeps the signatures of an unchanged file and asks
  every approval and acknowledgement anew; a signature of a person who is no `Sign` participant any more is annulled (the
  whole cumulative chain). The entities keep their former names (`DocumentSigner`, `SavedRouteSigner`,
  `SentVersionSigner`) with `Role` and `Stage`.
- **Types of documents** (`DocumentTypes/` of the module Documents, table `document_types` of the organization's database, so
  nested organizations share them; there is no `DocumentKind`): a document has a `DocumentTypeId`, and the answers carry
  `type` (`id`, `name`). `documents.types` keeps them (`/api/v1/document-types`, audited as `documents.type-created`,
  `documents.type-updated`, `documents.type-deleted`; the predefined roles "head of the
  organization" and "records clerk" have it); whoever sees documents reads the list, a guest only the names of the types of the documents they see. Twelve are
  built in (`BuiltInDocumentTypes`: fixed identifiers, codes and names; `HasData` wrote them once and **no later migration
  may write them again**, since the organization changes the rest of them): they are deactivated, never deleted, and their
  names are translated on display (`DocumentTypeNames`). At most 100 per database (400 `document_type_limit`); a code is set
  once; code and name are unique whatever the case (409 `document_type_taken`); one a document or a sent version has is not
  deleted (409 `document_type_in_use`), nor one a shared route is written for or names in a condition (409
  `document_type_in_route`, with the number of the routes; the deletion locks the type's row, and the save of a route takes a key
  share of it, so neither misses the other); an inactive one stays on its documents and is not chosen anew. The default route is
  a base route the browser offers: the server never applies it.
  - **Own fields** (`DocumentFields`, the one validator): at most 20 of a type — text (500), multiline text (4000), number,
    date, choice (50 options), flag —, each with a key that never changes. A document keeps every value with the label and
    the kind it was given under (`fields`, jsonb), so a later change of the type rewrites nothing; an unknown key is refused.
  - **Numbers** (`NumberTemplates`, `DocumentNumberGenerator`): a template of `{n}` (exactly once, six digits at least),
    `{yyyy}`, `{yy}`, `{mm}`, `{code}`, `{unit}`, `{yyyy}/{n}` by default. Types share the organization's sequence unless one
    counts on its own (`document_type_counters`, per Kyiv year, so its template names the year): that counter moves in the
    transaction that registers the document and leaves no gap, while the shared sequence may. A number already taken is
    passed over. A type may leave the number to its registration journal ("Registration" below). Two types whose templates read the same are refused as soon as either counts on its own (409
    `document_type_template_taken`). A document keeps its number whatever becomes of its type.
  - **Tags** (`DocumentTag`): at most 10 of 40 characters, compared without case; the register's filter asks for all of them,
    and the suggestions (`GET /documents/tags`) come only from documents the person sees, none for a guest.
  - Type, fields and tags are a part of `SentVersion`: the card, the register with its filters and the export show whoever
    takes part what they were sent while the author corrects the document.
  - **Links** (`Documents/Links`, `DocumentLinkKind`: related, replaces, annex to, answer to, supplement to, act to, `DisagreementsTo`, `SettlementTo`, and `Annuls`, which only the cabinet makes; at most 50 per document; 409
    `document_link_exists`; audited as `documents.linked`, `documents.unlinked`):
    they give no access and tell nothing — a linked document the reader does not see is neither listed nor counted. Only the
    author adds or removes one, from the document that made it, while that document may be edited, and only to a document
    they see. During a correction the participants keep the links they were sent; one added since waits for the next sending.
- **Deadlines** (`Documents/Deadlines`): a stage may have 1 to 365 calendar days (`DaysLimit`, kept with the route, a saved
  route and the sent version), counted from its opening; it ends with the last Kyiv day (`DeadlineRules`). Each participant
  of the open stage has `WaitingSince` and `DueAt`, begun anew when the document is sent again; documents sent before the
  migration have neither, so they are never overdue. **A deadline decides nothing**: it blocks, signs and refuses nothing.
  `PUT /documents/{id}/deadline` (the author with `documents.create`, or whoever manages the document) moves that of the
  current stage, or gives it one, with a reason: the request names the sending and the stage shown (409 `document_changed`),
  the change is kept (`document_deadline_changes`, the reason masked in the audit trail), audited as
  `documents.deadline-moved`, shown in the history to participants too and told to them and, when somebody else moved it, to
  the author. `DeadlineReminderService` (`Documents:Deadlines:*`) reminds in every ready organization ahead, on the last day,
  then daily up to a limit, never on the day the document reached the person or its deadline moved: a mark per participant,
  deadline and day (`document_deadline_notices`, unique) is written in the save that raises `DocumentDeadlineDue`, so several
  servers and a crash neither repeat nor lose one. An invited person without an account is reminded by e-mail (below, "Signing
  without an account"). The author is reminded only of the overdue. The overview
  (`GET /documents/overview`, 30, 90 or 365 days) needs `documents.manage` and counts the units where a position grants it.
- **Decisions without a signature** (`RouteDecisions`: `POST /api/v1/documents/{id}/approval`, `/approval-refusal`,
  `/acknowledgement`; `documents.view`): nothing binds them to the bytes of the file, so the request carries `submittedAt`,
  the sending the person was shown: another one is 409 `document_changed`, not awaited in that role 409, not seen 404. A
  refused approval returns the document like a refused signature. Audited as `documents.approved`,
  `documents.approval-declined`, `documents.acknowledged`.
- **A document with annexes** (`Documents/Packages`): an annex is a document of its own (`package_id` names the main one, one
  level, at most 20, `RateLimits:DocumentAnnexes` 60 a minute) with its own file, number (`<main>/<n>`), type, fields and signatures; the
  unit, the author, the route and the signature profile are the main document's. **Whatever moves a document goes through
  `DocumentPackage`** (`DocumentPackages.LoadAsync`): `Submit` or `Approve` on one document of a package leaves the others behind. A
  stage advances only when every document finished it (`WaitsForPackage`). Signatures stay per document. Taken off, a signed annex
  becomes a document of its own and an unsigned one is deleted with its file, for the participants too. What a registered incoming document
  was received with stays (`DocumentAnnexes.FindReceivedAsync`); one added after the registration may be taken off (review R9-F02). An operation on an annex
  that is the package's answers 409 `document_in_package`.
- **Substitutes, groups and replacement** (`Substitution`, `SignerGroups`, `Documents/Reassignment`): `RouteActing` decides who may
  act on a step — the person's own first, else that of an absent colleague they stand in for. A substitute acts as themselves (own
  account, key, taxpayer number and permission) and every record names both. Absences: Kyiv days, 366 at most, no overlaps, no
  chains (409 `absence_overlap`, `substitute_absent`, `absence_of_substitute`); an administrator never names themselves, and
  records no absence of a person who holds more than they do (`AccountPowers`; for anybody else than oneself it asks for the step-up); the person and
  the substitute are told (`AbsenceRecorded`; review R2-E02). A step may be
  **addressed** to a position or a group (`DocumentRouteAddress`): its holders become participants when the stage opens (50 at most),
  one acts, the others become `Superseded`; with nobody found the stage waits and `RouteUpkeepService` looks again
  (`Documents:Substitution:Period`, 5 min). A replacement (`documents.manage`, step-up) takes up to 500 documents, a save each, and
  never changes what is done.
- **Signing without an account** (`Documents/External`, `Documents:External:Enabled`, off; outside Development it needs
  `SenderDomainVerified`, after `email domain`): an `InvitedSigner` is a step of the role `Sign` without a `Member` (10 at most,
  no annexes, never in a saved route), so **`UserId` of a signature, an annulled one and a refusal may be null: ask `InvitedName`**,
  and a list of participants or a check of "everybody acted" adds `InvitedSigners`. The e-mailed code (`ORG-` and 125 bits, only
  its SHA-256 kept, in the fragment of `/sign#…`) opens a visit: a scheme of its own (`__Host-Http-odc.ext`), no permissions, only the
  addresses of `ExternalSurface` (`ExternalSurfaceTests`). The document opens after a signed statement whose certificate carries
  the numbers the author named (5 wrong keys lock it for an hour, 20 end it), and the same certificate signs. Codes
  `invitation_unavailable`, `external_identification_required`, `external_challenge_invalid`, `external_key_mismatch`, `external_signing_off`,
  `external_invitation_limit`; audited as `documents.external-*`. **Reminders of a deadline** (`ExternalReminders`, the same service and
  settings as the participants'): one letter a day at most (`external_deadline_notices`, unique for the person and the day, written
  with `ExternalSignerDeadlineDue`), none on the day of a letter with a code, counted among the day's letters of the invitation, the
  author and the organization. `ExternalInvitations.RemindAsync` asks everything again before it queues the letter, which holds
  **neither the code nor a link** (only the hash of the code is kept) and leads to the invitation the person already has; never make a
  new code for a reminder, it would end the former one.
- **The organization's seal** (`Documents/Seals`, role `Seal`, permission `documents.seal`): one per stage, three per route, through the
  addresses of a signature; the server decides by the role awaited. The certificate must be a seal's (`QualifiedStatements.IsSeal`)
  with the ЄДРПОУ of the organization of the document's unit (`organization_units.edrpou`; a root's code asks for the step-up):
  409 `organization_code_required`, `seal_other_organization`. The keeper's taxpayer number is not compared. A personal key never
  passes as a seal nor the reverse; moving the document to another organization annuls its seals. The journal of uses names a
  document's title only to whoever may open it.
- **Imported documents** (`Documents/Import`, `documents.import`; `DocumentOrigin.Imported`): checked by the verifier's own readers with
  verdicts of their own (`ImportVerdict`), stored `Signed` without a route, never sent, signed, changed or deleted, only archived;
  the received file stays byte for byte and enters a database once (409 `document_already_imported`). **Never show such a signature
  as one the cabinet accepted.** The type's own fields and the counterparties are checked as at a creation; a trial asks for no
  required field yet. Limits: `Documents:Import:*` (500 files a day, 120 MB a request), 20 files, 100 signatures each.
- **Conditional stages** (`StageConditions`, `RouteConditions`; `conditional_stages`, jsonb): a stage of a shared route has at most
  3 conditions, all of which must hold: `$unit` (it or any above it), `$type`, `$amount` (a contract's, in UAH) or a number, choice or
  flag of the route's own type. **Judged once, by the server, at every sending**; the step tables hold only the resolved route, the
  document keeps the skipped stages with the reason, and a corrected document gets the whole route again. An empty value or a
  field the type lacks refuses the sending; **an amount that is not known, or is in another currency, keeps the stage**. A document
  has only conditions of a shared route or those it already has (400 `route_condition_unknown`). A route left with nobody to wait for is
  refused, an invited person never stands on such a stage, and a guest is told of neither conditions nor skips.
- **Annulment by agreement** (`Documents/Annulment`, `DocumentStatus.Annulled`): a completed document is neither changed nor
  deleted. Its author or manager (`documents.create`, never a guest) gives a reason, and the cabinet sends an **act**, a text file
  and a document of its own, to the parties: everybody who signed as `Sign`, invited people too, or everybody who approved a
  document of status `Approved`; keepers of the seal are no parties. The save of the last signature annuls the original with its
  annexes; a refusal or withdrawal leaves it in force. **Whatever may end a route saves through
  `RegistrationCompletion.SaveAsync`**, which calls `AnnulmentOutcome.SettleAsync` and gives the document the number it waited for
  (signatures, those of invited people too, approvals, `RouteUpkeep`); a refusal or a withdrawal calls `SettleAsync` before its
  own save. An imported document, an act, an annex alone, an archived
  document and one whose case is in a destruction act are refused; 409 `annulment_in_progress`,
  `annulment_parties_unavailable`, `annulment_limit` (`Documents:Annulment:AttemptsPerDocument`, 5). The reason is masked in the audit
  trail (`documents.annulment-started`, `-declined`, `documents.annulled`); the public page tells only `annulledAt`. Both pointers
  between act and original are foreign keys with `SET NULL`: a destruction deletes rows in the database, never tracked entities.
- **Deal rooms** (`Deals`; «Угода» in the texts; `deals.manage`): one place of one organization for the people of several around
  one deal: documents, a chat, offered files, a timeline. At most 500 open rooms per database, 50 members, 200 documents. A
  `Member` or a `Lead`, who must be an employee with `deals.manage`; whoever keeps the deals of the room's unit sees it without a place and
  leads it only when nobody else can. A change of the room carries `revision`. `DealRoomGround.PlacesOf` is the one rule of who is in a
  room: a guest opens no archived one, nor one they were in before they left the organization.
  - **A room opens its documents to its members for reading, guests included** (`DocumentVisibility.DealtGround`; the owner's decision of 2027-01-02),
    and gives nothing else: no comment, no signature, no step. Only what was sent, or a draft the room shows (`ShowsDraft`); during a
    correction the version sent. History and comments count from the moment the person and the document met in the room. Only who
    manages a document puts it there; an annex follows its main document. Leaving the room takes the access and the text of the
    notifications (`ItemWithheld`).
  - The chat is Communication's, through `IRoomChats`: its people and its name change with the room alone, and it is closed with it.
  - **Offered files** (`DealRoomOffer`, category `deals`): a member, a guest too, offers a file, which passes every check of an upload
    and the malware scan; only the person and the leads open it. It is no document: a lead with `documents.create` makes a draft of their own
    of it, hidden in the room until they show or send it, or declines it with a reason. 20 files and 200 MB may wait in a room;
    `DealRoomOfferExpiryService` deletes what nobody decided on in 30 days. Names and reasons go with an erased person (`DealRoomTraces`).
  - The timeline (`DealRoomTimeline`) is worked out from `deal_room_events` and the histories of the documents **the reader sees**, since
    they came; its export is the job `documents.deal-timeline`, closed to guests.
  - Closed to API keys, MCP and invited signers. 409 `deal_room_closed`, `deal_room_document_unavailable`, `deal_room_offer_decided`; 400
    `deal_room_limit`, `deal_room_offer_limit`; audited as `deals.*`. No text calls it a protected data room.
- **Citizens' appeals** (`Appeals`; not the requests to the support, `Tickets`; `appeals.manage`, `appeals.view`): appeals and requests for
  public information with legal deadlines, all in `AppealDeadlines` (a month from the day it came in, 15 days, 45 at most, as the law counts: never from the registration; 5 working
  days, 48 hours, 20 working days at most), which the organization checks against the law in force. A deadline only reminds.
  `AppealReader` decides who reads what: `appeals.view` shows the applicant only of appeals its unit answers, the executor and an absent
  one's substitute read theirs whole, a guest and an API key nothing; `isMine` narrows the register to what one carries out, and
  `AppealDuties` tells the menu of it (`duties` of the auth context) where no permission does; **names travel only in bodies, and no notification names the
  applicant**. The answer is a document of the organization (`AnswersOfAppeals` settles the appeal once it is signed or approved,
  never when it is refused; an annulled, imported or older one is no answer); scans enter as
  incoming documents (20 at most). Four journals of their own (`IsForAppeals`, hidden from every other query of the
  journals by a query filter). A change carries `revision` (409 `concurrency`). The applicant is
  erased by hand (step-up) or by `AppealRetentionService` `Documents:Appeals:RetentionYears` (5) after closing, never while a legal hold covers a document of theirs: the subject and the
  linked documents stay. Codes `appeal_executor`, `appeal_topic_taken`, `appeal_topic_in_use`, `appeal_topic_limit`,
  `non_working_day_taken`; audited as `appeals.*`.
  - **Returned, set aside, extended** (the check against the acts: `docs/reviews/2026-12-26-appeals-legal-check.md`): an appeal,
    never a request, may be returned to its applicant (10 days from the receipt when it is drawn up wrongly, 5 when data for a
    decision is missing: `AppealDeadlines.ReturnBy`) or set aside (a repeated one whose first was closed, a late complaint; who
    decided and when the applicant was told). A late return or forwarding is recorded as late (`FinishBy`), never refused: the
    journal shows what happened. An extension is judged by the day the person was told, not by the day it is entered; a request
    is extended once, with a written notice within five working days of the receipt (`ExtensionNoticeBy`, kept as a day), an
    urgent one never. A deadline on a non-working day is not moved: the card shows the last working day before it. Reminders
    have subjects (`AppealDueSubject`: the answer, the return, the first review, the notice of an extension), one mark per
    subject, deadline and day. The cabinet reminds and records; no text says it ensures compliance with the law.
- **Registration** (`Registration`; `documents.register`, `documents.journals`): a journal gives an index and a day to documents of one
  `DocumentFlow`; its counter moves in the transaction, so no gaps. **`RegistrationNumber` may be null**: of a type numbered at
  registration (`numberedAt: OnRegistration`) the route's end registers it, and a journal that cannot never blocks the signature.
  The index replaces a number given at the creation. A registered document is never deleted, and its line outlives a destroyed
  one. One correspondent, number and date is 409 `registration_duplicate`. The built-in journals (`IN`, `OUT`, `INT`) are written
  by one migration, like the types.
- **Resolutions** (`Resolutions`; `documents.resolve`, `documents.control`): on a main document in signing, signed or approved; 100 per
  document, 5 levels, 20 people, one of them responsible, never a guest. Reports are accepted by the author alone; a change carries
  the `revision` shown (409 `concurrency`). A substitute may report, never accept or hand on. Read them through `ResolutionReader` or
  `ResolutionRegister`. Reminders follow `Documents:Deadlines:*` (`ResolutionReminders`).
  - **Signed by the author alone**: a statement (enveloped CAdES, a Data Protection token of 10 minutes), never the document, with
    the confirmed taxpayer number. `Wording` grows with every change of the people or the day, `SignedWording` is the one signed;
    different means "changed after signing". A type with `requires_signed_resolutions` makes new ones drafts nobody is told of until
    signed. Statements and reasons of control are evidence: erasing a person keeps them. 400 `resolution_statement_invalid`.
  - **Working days**: one calendar (weekends, `non_working_days`) for appeals and resolutions; 1 to 250 working days become a day
    at the save and only the day is kept (400 `resolution_due`). A notification's `Code` is `yyyy-MM-dd;N`; the day alone (older
    rows) is read too. Taking a resolution off control needs a reason (`resolution_control_changes`).
- **Acquaintance** (`Acquaintance`; `documents.acquaint`, the author, `documents.manage`): a round sends a completed main document to up to
  2 000 employees, never guests; notifications go in batches of 200. A confirmation names the SHA-256 of the file shown; the
  signed form signs a statement, never the document. No substitute confirms for another. Closing takes the access of whoever did
  not confirm.
- **Contracts and counterparties** (`Documents/Contracts`, `Counterparties`): the terms are a card of a main document whose type
  `IsContract`; whoever sees the document sees them, a guest or a reader of the version sent does not. They are information, the
  signed file decides; nothing is taken from a supplement by itself, and without `documents.manage` one counts only when every
  party of the contract completed it too (`ContractParties`). 409 `contract_changed` (`shownChangedAt`), `contract_closed`;
  reminders by `Documents:Contracts:RemindDays` (60, 30, 7) of the end and of the last day to refuse a prolongation, on that day and
  after a missed one too; whoever manages the documents gets them once the author and the responsible person are gone. A counterparty is a record, not an account: at most 10 per
  document, a part of `SentVersion`, never shown to a guest, its taxpayer number whole only for `counterparties.manage`; one in use is
  made inactive (409 `counterparty_in_use`).
  - **Disagreements** (`ContractDisagreements`): a protocol is an ordinary document linked as `DisagreementsTo` or `SettlementTo`.
    The state (`None`, `Raised`, `Settled`) is worked out from the protocols **the reader sees**: never store it or write it into
    the contract's history, either would reveal a hidden protocol. A completed protocol, or a settlement completed after it, settles;
    a refused one does not; an annulled, destroyed or unfinished archived one counts for nothing. They block nothing: only the
    client asks before a contract is closed. A new state of a route is placed there deliberately. A reminder's `code` ends in
    `+disagreements` only for whoever sees an unsettled protocol. The note is masked in the audit trail.
- **Files the cabinet makes** (`Templates`, `Composition`): from a type's .docx template (20 per type) or a text written in the editor
  (always a PDF, by our own writer). **Every save sets `AwaitsFile`, only the composition clears it, and `Submit` refuses while it
  stands.** The same content keeps the file and its signatures. A format of the text is in `SanitizeDocument`, the client's
  editor and the PDF writer alike. A .docx becomes a PDF only with `Documents:Conversion:Command` (LibreOffice in the operator's
  isolating wrapper) or in the processing service (`Processing:Url`; the command is not used then). Either way
  `ConverterProcess` starts the program and takes only a real .docx: what does not begin like an archive is refused, and
  `--infilter` names the one format LibreOffice may read it as (else a text or a page of HTML became a PDF). **Packs**
  (`Packs`: `hr`, `education`) create ordinary types and a route from code, never change what
  exists, and are never called approved forms.
  - **Letterheads** (`Letterheads`, `documents.types`, at most 50; `/admin/document-types/letterheads`): only a text of the editor is
    printed on its type's letterhead, never an uploaded file or a .docx template. A change of one, or of the type's choice, touches no
    file: it is made again when the author composes the document again (an `AnswerTo` link of a type that prints the
    reference asks for it). `letterhead` left out of a type's request takes it off. Fields of the type win by their keys
    (`addressee`, `place`, `reference_number`, `reference_date`, `executor_phone`; in `LetterheadTextReader` and the client's
    `lib/letterheads.ts` alike). The same content gives the same bytes. The layout follows the scheme of ДСТУ 4163:2020; no text calls a letterhead approved
    or official. 409 `letterhead_taken`, `letterhead_in_use`, 400 `letterhead_limit`.
- **Search in the texts** (`Documents/Search`, `document_texts`): a text belongs to a file (document and SHA-256), so a version not shown
  to the reader never matches; the query starts from the documents they see, and a guest does not search. Extracted by
  `DocumentIndexingService` (1 MB a file, configuration `simple`), in the database unencrypted,
  never logged or audited, nor are the words searched. Snippets are plain text with U+E000 and U+E001 around the hits.
  A row is written only while the document names the file, and a file that went with its document or was replaced is passed over;
  one the document still names is a lost file: a warning, tried again 10 times (`SearchedFiles`).
  - **A PDF is read as viewers read it, not as the check of a signature does** (`PdfBudget.Tolerant`, set by `PdfTextReader` alone;
    found on eleven thousand real documents, `docs/reviews/2027-01-02-text-corpus.md`): a table that begins at 1 with the free
    row, a key written twice, a stream whose length is wrong — what scanners write — are read, and a file protected only from
    copying is opened with the empty password (`PdfCipher`: RC4, AES-128, AES-256); one that asks a password stays
    `encrypted`. Never read so where something is decided by the file: a signature's check keeps the strict reading.
  - **The forms of a word are added to the query, never to the index** (`SearchTerms`, `IWordForms` of the platform): a word of the
    Ukrainian dictionary is looked for in every form, any other (a name, a number, half a word) and one with an asterisk by its
    beginning, a phrase in quotes as it was typed (`<->`, so only within the 16 383 words whose places PostgreSQL keeps; the
    parts of a word with an apostrophe are asked for with `&` and found anywhere); a text with the typed form ranks higher
    (`ExactQuery`). The dictionary is
    Hunspell's `uk_UA`, embedded as its authors publish it with a supplement of what it does not link («дитина», «діти»): one
    copy per process, read in the background as a process that answers requests starts (`WordFormsWarmup`; elsewhere at the
    first search), nothing on the PostgreSQL server, and a new version indexes nothing again.
    Replace it by the steps of `src/ODC.Platform/Infrastructure/Morphology/README.md`; `SnippetText` marks what the query finds.
  - **The search takes look-alike letters for one another** (`SearchFolding`, in the index's expression and in the typed words
    alike): «ґ» as «г», a Latin letter as the Cyrillic one its capital looks like. A change of it is a migration (the generated
    column `content`).
  - **Scans** (`Documents:Search:Recognition:*`, off by default, needs `Processing:Url`): the text of a JPG or PNG and of a PDF
    without text or with next to none, or so damaged that our reader gives it up (`Scans`), is recognized by Tesseract in the
    processing service, never in this process (`RemoteTextRecognizer`, which mends the known misreadings: `RecognizedWords`). `DocumentIndexer` marks the scans whether or not it is on, so turning it on reads those of
    before; `ScanIndexingService` (the worker) reads a **part** of one scan of each organization in turn — a request reads what the
    service's limits allow and names the page the next goes on with, up to `MaxPages` (300) pages of a scan and the 1 MB the
    search keeps of a file (`DocumentText.RecognizedPages`; a scan not begun goes before the next part of a long one) —, at most `FilesPerDay` (200) of one in
    24 hours. A service that is down or busy costs a scan nothing; one without an answer is tried 10 times, one refused is
    left alone (`unrecognized`). Such a text is `DocumentTextSource.Recognized` and its snippet `isRecognized`: it may hold
    mistakes, so only the search and the proposals of `Capture` use it, and no code writes a value from it. A greater
    `DocumentText.CurrentVersion` reads every file again.
- **Data for a card read from its file** (`Documents/Capture`, `Documents:Capture:*`; the research:
  `docs/reviews/2026-12-26-document-capture-research.md`): fixed rules, no AI — patterns, check digits, the directory of
  counterparties, keyword signs of a type (`DocumentType.Signs`, null = `BuiltInTypeSigns`), the `Meaning` of a type's own field.
  **The server only proposes; a person takes each value in the form**: nothing read is stored, logged or audited, the slices are
  queries alone, and there is no "take all". Levels are named with their reasons, never percentages; a value recognized in a scan
  (`Scans:Enabled`, off, needs `Processing:Url`) is never `Reliable`. Taxpayer numbers are masked, in snippets too, without
  `counterparties.manage`. Checks (requisites, the amount against the contract, a possible duplicate) compare only values people
  entered, count only documents the reader sees, block nothing and say "not found in the text", never "wrong". The requisite
  lists stand only in `RequisiteLists` (to be reviewed by an accountant and a lawyer). Only `Search` and `Capture` read
  `DocumentTexts` (`DocumentTextBoundaryTests`). The addresses are closed to API keys and guests.
- **Cases and destruction** (`CaseFiles`; `documents.casefiles`, `documents.destroy`): completed documents are filed into cases with a
  retention period. A closed case whose period is over is destroyed only by an act of **three different people** (who draws it up,
  the expert, the head), with the step-up at the approvals and the execution. **A legal hold wins** at every step (409 `legal_hold`), and
  no case is destroyed with a contract nobody closed whose term is not over (409 `casefile_contract_in_force`). `DocumentDestruction`
  deletes a package and records it in one transaction, the files after it; `DestructionService` finishes what was begun and begins
  nothing. An act that cannot go on stops no other: an error of the log, and after a day the health check `documents-destruction`. The act and the record of every document stay for ever. A new state of unfinished work belongs into `Document.CanBeFiled` and
  `CaseFileDesk.FindUnfinishedAsync`, a new holder of a document's file into `DestroyedFiles.KeysOf` and
  `DocumentFiles.FindUsedAsync` (`DestructionBoundaryTests`). `CaseFileIntegrityService` (`Documents:LongTerm:Enabled`, off) reads the
  kept files again and degrades the readiness over a damaged one until it is noted.
  - **Evidence records** (`CaseFiles/Preservation`, RFC 4998; `Documents:LongTerm:TimeStamps:Enabled`, off): a hash tree over the files of
    every closed case, time-stamped and renewed while the case is kept. It proves that the files existed and have not changed
    since; **it extends no signature (no LTA level) and no text may say more**. Only a token the cabinet verified is kept;
    ДСТУ stamps are left out (the IIT library names no end of the authority's certificate). A damaged file is never stamped anew, but does
    not put off a due renewal. **Never write `case_evidence.record` or `inventory` by other code**: every later stamp covers their very
    bytes. A new kind of file kept for a document goes into `EvidenceFiles` as well as `DestroyedFiles.KeysOf`. A destruction deletes the
    record. 409 `evidence_missing`; `casefiles.evidence-*`; health check `documents-evidence` (a renewal overdue; every process asks the databases). `docs/SIGNING.md`.
  - **Long-term copies** (`CaseFiles/Preservation/Copies`; `Documents:LongTerm:Copies:Enabled`, off; the research:
    `docs/reviews/2026-12-26-long-term-signatures-research.md`): beside a signed file of a closed or transferred case whose
    retention outlasts the time its signatures can be verified, a copy that gets validation data and an archive time-stamp, renewed
    before the last stamp's certificate ends; **the original never changes** and no private key is needed. A PDF gets them by
    appended bytes that pass `PdfIncrement` (`PadesCopyBuilder`: a `/DSS`, then a document time-stamp). **Archival CAdES**
    (`CadesArchiveStamp`, `archive-time-stamp-v3`): validation data and one time-stamp per signer are spliced between the
    file's bytes, never through `SignedCms`, and `CmsAddition` proves that nothing else changed; the verifier computes every such
    stamp itself, the level is `E-A`, never B-LTA, no route asks for it, and the signing path refuses such a copy
    (`signature_chain`): only `ICadesCopyVerifier` takes it. **XAdES and ASiC** (`XadesArchiveStamp`, `AsicContainer`): the server
    computes what an `xadesv141:ArchiveTimeStamp` covers (`XadesSignature.ArchiveInput`), and only one over those bytes counts for
    B-LTA; a copy gets data and one time-stamp per signature spliced into the text, never serialized again, which
    `XadesAddition` proves, and a container keeps every entry but its signature file byte for byte. ASiC-E with CAdES and ДСТУ
    stamps get no copy; `Copies:Formats` is PAdES alone by default, each other format is turned on after a trial. A version is stored, read back and verified before a row names it;
    nothing is stamped without an answer that the certificates stand, or after the last stamp's certificate ended (`Lapsed`). Not
    in `EvidenceFiles`: a copy changes at every renewal; it is destroyed with its document. `casefiles.copy-*`; health check
    `documents-long-term-copies`. No text may say "valid forever", "qualified preservation" or anything about the EU.
- **Permissions of the above**: new cabinets give them to the predefined roles (`SystemRoles`), `documents.seal`,
  `integrations.use` and `integrations.manage` to the system administrator alone. The seeding adds nothing to the roles of a
  cabinet that exists (but every permission to the system administrator's, at each start). **A permission added after the
  first release needs a migration of its own** that gives the predefined roles, found by their codes, what `SystemRoles`
  gives a new cabinet, once, and touches neither a role an organization made itself nor what a role already holds (the
  one written before the release, `NewPermissionsOfPredefinedRoles`, went with the squash of 2026-12-26: `git show
  f016fd72:src/ODC.Web/Migrations/Master/20261225162839_NewPermissionsOfPredefinedRoles.cs` is the pattern), with the roles and codes written out (a migration never reads `SystemRoles`), or the
  administrators grant it; a migration writes no audit entry (an entry outside the chain would break the trail), so the
  release notes say what it gave.
- **Several documents at once are the client's work** (up to 50 of the tab «Очікують на мене»): there is no bulk endpoint and
  no shortcut on the server, each goes through the requests, checks, audit entries and limits of a single one, one after
  another (`document-signatures` and `document-decisions` let one request of a person run at a time).
  `DocumentListItemDto.CanAct` (the document waits for the person and they hold the permission of that role) and
  `SubmittedAt` (the sending a decision names) serve it. `RateLimits:Api` (400) and `RateLimits:EuSignProxy` (480 a minute)
  leave room for fifty signatures, each up to eight messages to the providers: `SeveralDocumentsTests` holds them to that.
- **Verification of a document** (`Documents/Verification`): the protocol (`GET /documents/{id}/verification`) reads the
  stored evidence of every signature, annulled ones apart, and **verifies nothing again**; where the evidence does not tell
  the source of the signing time, it says so. The public code opens `{Email:SiteUrl}/verify/{ORG}-XXXX-…` (a QR code, drawn
  on the server, on the sheet of signatures) to anybody. One code in force per document (a unique partial index): created by a
  member who sees a signed document (409 `verification_unsigned` before any signature), never by a guest; revoked at once and for
  good by the author or whoever manages the document. 160 random bits in Crockford's base 32: the database keeps the SHA-256
  for the lookup and the code encrypted (Data Protection, `ODC.Documents.VerificationCode.v1`) for the sheet, both masked in
  the audit trail (`documents.verification-code-created`, `documents.verification-code-revoked`).
  `GET /api/v1/verification/{code}` is anonymous, writes nothing and answers `VerifiedDocumentDto` **and nothing else** — the
  organization's name, the number, the day, the state, the file's size and SHA-256, the built-in type's name (null for an
  organization's own type: its vocabulary is not told to strangers), since when it is annulled, the signatures' names, roles, times, certificates' issuer
  and serial number, levels, and the number of annulled ones; of each annex the number, size, SHA-256, count of signatures and the
  address of its own page (never its title), of an annex the main document's number, and of an imported document what the
  server found in its signatures; `DocumentVerificationTests` pins the fields, a new one is a
  decision. Whatever leads nowhere (an unknown or suspended organization, a wrong or revoked code, any other text) is the same
  404 `verification_not_found`; an active organization that is not ready answers 503, since a 404 would call a genuine copy a
  forgery. During a correction it shows the file and type last sent. The code is a secret of the paper: a new place that
  writes addresses goes through `SecretPaths`.
- **A change of a document names its revision** (`Document.Revision`): `PUT /documents/{id}` and that of an annex carry the
  `revision` the form was opened with, and another one is 409 `concurrency` with nothing changed, so a form left open in a
  second window never writes the former text back. `Document.Revise` counts it once per save (a replaced participant
  too, and a file made anew by the composition); the card and the annexes tell it only to the author while they may change the
  document. A new change of what the form holds calls it. **Sending a saved document names what is sent**: `PUT
  /documents/{id}/status` to `InSigning` carries the `revision` and, of a document with annexes, `annexRevisions` (every annex
  in its order with its revision, as the card's `annexRevisions` lists them), and a `PUT /documents/{id}` that also sends carries
  `annexRevisions` beside its `revision`: a missing revision is 400 `validation`, another state 409 `concurrency` with nothing sent
  (`DocumentPackage.IsAt`). A document created and sent by one request compares nothing. The terms of a contract have a
  comparison of their own (`shownChangedAt`).
- **A change of a record names its revision** (review R11-E01): the `PUT` of a user, a role, a unit, a unit type, a sign-in provider, a
  webhook, a type of documents, a letterhead, a journal, a saved route, a group of signers, a counterparty and a case carries the `revision`
  the record was read with (an opaque text: the row's version, a stamp or a fingerprint of what the form holds). None is 400 `validation`,
  another one 409 `concurrency` with nothing changed. The revision covers everything the form edits, the rows of its lists too, and
  nothing the form does not (a delivery that failed, a document filed). A new editor of a saved record does the same;
  `OutdatedFormTests` holds every one over HTTP.
- **What stands around a document** (`Documents/Register`, `History`, `Views`, `Comments`): a read of it asks
  `DocumentAccess.FindAsync`, which answers the document and since when the person may read about it: the author and whoever
  sees it by a unit or an organization everything, a participant or a guest only from their `AdmittedAt`. `DocumentRegister`
  alone filters and sorts the register (it honours the version sent, so a filter tells nothing of a correction; `exclude`
  leaves out up to 50 documents, as the pickers do with the one they are opened from); a guest
  filters by days alone and exports nothing. The export (`POST /api/v1/document-exports`, formulas neutralized; its limits
  are `ReportLimits`) is audited with its filters, of a search only that there was one. The history is worked out from the document
  and its audit entries (`HistoryTimeline.Actions`, and the approvals and acknowledgements that stand on the route; a participant is told only the
  sending, the signatures and other decisions, the refusals and the end — of a signed route and an approved one alike). Who opened a document is shown to its author and whoever manages it; a download is audited once an hour per person
  and kind of file, and a record that fails never spoils it. Comments are plain text, taken while a document is in signing,
  signed, approved or refused (else 409 `comments_closed`), changed by their author, deleted by them or whoever manages the document,
  masked in the audit trail; `DocumentCommentPosted` carries identifiers only.
- **Annulled signatures** (`AnnulledSignature`, review M7): a signature that stops counting (a new file, the signer
  taken off the route) is kept with its file and the document version it signed (`Document.Annul`); the card lists them
  ("Анульовані підписи") with both downloads (`/annulled-signatures/{id}/file` and `/document`). They and the former refusals
  are shown whole to the author, the unit's readers and the route; on any other ground only since the admission, like the
  history (`DocumentAccess.FindFormerSinceAsync`, review R2-E03). A previous file is
  deleted only when nothing refers to it (`Document.Uses`). A refusal outlives the route it stopped the same way
  (`DocumentRefusal`, kept when the author changes the route or submits again: audit OBJ-10; «Попередні відмови»). Only a document nobody ever signed is deleted
  (`Document.CanBeDeleted`): a draft with annulled signatures is archived instead (`CanBeArchived`), so their files stay.
  An archived document is only on the list's «Архів» tab (`DocumentScope.Archive`; no other scope shows it) and
  remembers the status it had (`Document.ArchivedFrom`), which `RestoreDocument` gives back to whoever may archive it.
- **Saved routes** (`SavedRoute`, `ODC.Modules.Documents/SavedRoutes`, `/api/v1/saved-routes`, all with
  `documents.create`): the stages with their participants and roles, and optionally the signature (format, packaging and level together, or
  none: the file's type decides) under a name, in the organization's database. Applying one is the client's work: a
  document keeps a route of its own and nothing links the two. A personal route is its owner's alone (404 to anyone
  else, whatever their permissions); a shared one — a base route of the organization in the interface (`IsShared`) — is
  offered to every author before their own and kept by `documents.routes` (head of the organization, records clerk,
  administrator), and whoever takes it back to a personal one becomes its owner. Names are unique per owner and among the shared ones (two partial
  indexes; 409 `saved_route_name_taken`), at most 50 personal and 100 shared (400 `saved_route_limit`).
  `SavedRouteSigner.UserId` is deliberately no foreign key: a person of another organization may have no copy here yet,
  and saving or listing a route copies and admits nobody (`ExternalParticipants.DescribeEligibleAsync`); only a
  document's route does. Who may take part, and in which role, is one rule for both
  (`DocumentService.GetPossibleParticipantsAsync`, `CheckParticipantsAsync`): the list marks the others (`CanTakePart`), a save
  refuses them. Unlike a draft, a saved route always asks somebody for something. Only a shared route's stages may carry conditions
  ("Conditional stages" below), and `ForTypeId` names the type it is written for (no foreign key).
- **Signing turn** (`Document.BeginSigning`, `SignatureChain.TurnDuration` = 10 min): the browser takes it when the signing
  window opens (`POST /api/v1/documents/{id}/signing-session`, 409 code `signing_turn` while someone else holds it — the
  window polls every 5 s), renews it right before signing, and gives it up on close (`DELETE`). `Document` also has an
  `xmin` concurrency token; the `AddSignature` slice reloads on `DbUpdateConcurrencyException`, and a stale base is rejected
  ("sign the latest version again"). A verified signature stands only under the file it was verified against
  (`SignedFileSha256`; else 409 `document_changed`), and after a reload access, turn and the bound number are checked
  again; while another person holds the turn the author neither withdraws the document nor replaces its file, and a turn
  is renewed for 30 min at most (`SignatureChain.LongestTurn`; audit SIG-01) — one turn, not one person: the same signer may
  take a new one at once after it (review R3-C06).
- 2FA is mandatory; TOTP codes are single-use (the marker is saved through `AccountSaves`: after a lost race the code
  is checked again on the stored marker); secrets are encrypted with Data Protection. Authentication is JWT access
  tokens + rotating refresh tokens (see "Identity tables and authentication"): only ES256, or RS256 of a
  configured RSA key, with server-fixed `typ`/`iss`/`aud`/`kid`/lifetime is accepted, tokens live in `__Host-` `HttpOnly` `Secure` `SameSite` cookies (never
  readable by scripts), refresh token reuse revokes the family, the security stamp stays on the server. Do not weaken
  rotation (RFC 9700 §2.2.2 MUST for browser-held refresh tokens). Re-issuing the tokens of the current browser:
  `SignInManager.RefreshSignInAsync(user)` (password, language, photo, sign-out elsewhere) — it keeps `auth_time`, so it
  never extends the absolute lifetime.
- State-changing API requests need the `X-CSRF-TOKEN` header (`AntiforgeryEndpointFilter`, which `ApiEndpoints.MapModules` puts on every address; the token comes with the auth
  context and is bound to the identity). Exempt are only a request whose identity is of the scheme `ApiKey` or a SCIM connection's — never one that
  merely carries the header — and the addresses marked `WithoutAntiforgeryAttribute` with their reason.
- **What a person types as an address the server calls** (a webhook's) is https to a public DNS name on
  `Integrations:Webhooks:AllowedPorts`, connected through `PublicAddresses.ConnectAsync` without a proxy, redirects or
  cookies; only the status of the answer is kept and only the host is logged or audited (an address may carry a token).
  `PublicAddresses` and `AddressRefusedException` are the platform's (`ODC.Platform/Infrastructure/Net`), shared by the
  webhooks, the relay and the other calls of the module Documents: never copy the check into a module.
- Private files (documents, signatures) live outside `wwwroot` (`App_Data/storage`) and are served only through the API
  after an access check.
- Administration is scoped to the organizations of the administrator's positions (`AdministrationScope`); `roles.manage`
  is cabinet-wide; `audit.view` reads the organization's own trail (every trail only with `administration.all`).
  An account that also works in another organization (a membership elsewhere) is changed as a whole (e-mail, name,
  status, password, authenticator) only by a platform administrator; an organization's administrator changes its
  positions there. Nobody manages an account that holds more anywhere than they do here; an active organization of
  that account that does not answer refuses the change (503, `IAccountPermissions.GetCompleteUnionAsync`); the import
  counts the same union for accounts that work elsewhere. The user card (`GetUser`) offers editing and the security
  actions only where these commands allow them, and shows the tax number only to the person and to whoever may change
  the account as a whole (anyone who manages the person sees whether it is missing: `HasTaxNumber`).
  Platform-wide permissions are handed out only by holders of `roles.manage`; the code of an organization (its root unit) changes only with
  `administration.all` (`OrganizationBoundaryTests`).
- **Somebody can always administer the platform** (audit findings TEN-03, TEN-04; `PlatformAdministrators`): an active
  account with a password that holds `administration.all`, by a role or individually, in an active organization. Every
  change that could take the last one away — the card's positions and individual permissions, an import, blocking, a
  password reset, a role's permissions, a suspension — takes the rule's lock before it reads what it changes
  (`HoldAsync`; 409 `administrators_busy`), asks `CheckAsync` right before its save (400 `last_administrator`; 503 when an
  organization the answer depends on is silent; read from the databases, never a cache) and holds the lock until it is
  saved. An import, whose change is whole in itself, takes the lock only right before the check and the saves, only when
  it touches a holder of `administration.all`, and gives it back before the invitations (review R2-C03); without the
  lock it looks again as the last statement of the accounts' transaction (whoever it blocks or gives other positions;
  one who administers the platform by now rolls it back whole) and once more, the members read, right before it writes
  the positions (review R2-D05). A new path of that kind does the same. A cabinet already locked out:
  `grant-administrator` (`AdministratorGrants`): it always gives the account a new concurrency stamp, so a change that
  read the account before loses its save, and unblocks one blocked while it worked (R2-D05).
- **An address used elsewhere tells nothing more than that it cannot be used** (audit finding TEN-05;
  `AccountAddresses` of the platform: the card, the import and one's own profile, there only after the right code of the
  authenticator, review SF-1): looked up after everything else is valid; held by an account
  without a position in the administrator's organizations it answers `address_unavailable`, audited as
  `users.addresses-refused` in the platform's trail (never the address), at most `RateLimits:ForeignAddresses` (100) a
  day per person, then 429 `too_many_addresses` for every address.

## Logging

Serilog (`Logging/LoggingExtensions.cs`, `LoggingOptions`): console, daily rolling file `App_Data/logs/odc-YYYYMMDD.log`
(31 days; a new file after 100 MB, at most 200 files: `Logs:RetainedDays`, `MaxFileMegabytes`, `RetainedFiles`; audit RATE-06), PostgreSQL table `logs` (Warning and above, `Logs:DatabaseMinimumLevel`; in `ConnectionStrings:Logs` when set,
else the master as its owner, with a pool of its own; auto-created, 90-day retention). No e-mail addresses in logs. One line per request (`UseRequestLogging`): pages and
API at Information (a refusal by the limit of an address at Debug), static files, images and the SignalR connection at Debug, >3 s Warning, failures Error — but a 503 the server answered on purpose, with no exception reaching the log (`server_busy`, `image_busy`, `session_renewal_skipped`, `signing_unavailable`), is one Warning a minute for each code of the answer, with the number of answers it stands for in `Refusals`, and an ordinary line otherwise (`LoggingExtensions.LevelOf`, review R4-C06: an Error and a row of `logs` for each filled the log whenever a lane was full). Levels in
`Serilog:MinimumLevel`. Use `[LoggerMessage]` partial methods for new log statements.
With `Logs:FileFormat=Json` the file is CLEF, the template and the rendered text both (`CompactEventFormatter`); every
event names its process in `Service` (`all`, `web`, `worker`: `ServiceNames`), and an empty `Logs:DatabaseTable` means
no table and no connection. In the stack Fluent Bit carries those files to OpenSearch, which the cabinet itself cannot
reach; the audit trail never goes there (`docs/OBSERVABILITY.md`, `LogStackSamplesTests`).
The text sinks write an event on one line of its own (`SingleLineSink`, audit WEB-03: control characters of the values are escaped, the lines of
an exception indented). A line anybody can cause without a sign-in goes through `LogThrottle` (one a minute per kind, with the count; audit RATE-06).
Every command and query also goes through `LoggingDecorator` (category `ODC.Platform.Messaging`): a scope with
`Request`, `RequestKind`, `UserId` and `Organization` for everything logged inside it, the request's safe values at Debug
(`RequestValues`: identifiers, enums, numbers, flags, moments and list sizes — never text, which may hold a password, a
code or personal data), then the outcome: a command at Information, a query at Debug, a failed result with its error
type and code (a refusal, a limit or an unavailable service as a warning), anything over a second as a warning, an
exception by its type (the exception handler logs it once). Domain event handlers are logged at Debug.

**One identifier finds a request everywhere** (the audit of logging and audit of 2026-12-22, `docs/OBSERVABILITY.md`):
the W3C trace of the request (32 hex digits, `OdcTelemetry.CurrentTraceId`) is in every log event (Serilog reads the
current activity: `{TraceId}` in the text template, `@tr` in `Logs:FileFormat=Json`, the columns `trace_id`/`span_id`
of the `logs` table with an index — `PrepareLogTableAsync` adds them to an older table), in every audit entry the
request wrote (`AuditEntry.TraceId` and `UserAgent`, copied to the platform's copy; the audit page's search finds an entry
by it and a button on the page of an event shows every entry of that request) and in every problem answer as `traceId`
(`CustomizeProblemDetails`, `ApiExceptionHandler`; the client's `ApiError.traceId`, shown after a 5xx message as «Код
запиту для підтримки»). The request line is a canonical line (`UseRequestLogging`): the command or query that handled it,
its error code, the number and time of its database commands (`RequestStatistics`, an `AsyncLocal` fed by
`LoggingDecorator`, `DatabaseCommandCounter` — an interceptor of both contexts — and the problem answers), the route,
the organization and the user agent. The code of a printed copy never reaches the log, the traces or an error's line
(`SecretPaths`: the last part of `/verify/…` and `/api/v1/verification/…` becomes `***`, in the reports of the browsers
about the CSP too; `IncomingAddressRedactor` for the
spans). Reading the audit log is audited (`audit.viewed`, PCI DSS 10.2.1.3: in the platform's trail, and a read of one
organization's trail in that trail too, so its auditors see who read it — `AuditLog.RecordReadAsync`; the filters,
never the searched text, and of one entry its trail and identifier; left out of an unfiltered list). **OpenTelemetry** (`src/ODC.Web/Telemetry`,
`ODC.Platform/Infrastructure/Telemetry`): the activity source and meter `ODC` (`OdcTelemetry`, `OdcMetrics`: `odc.request.duration`,
`odc.outbox.deliveries`, `odc.outbox.lost`, `odc.email.sent`/`dead`, `odc.audit.entries`, `odc.files.recognized`,
`odc.files.orphans`, `odc.log.failures`; bounded tags only, never a
person or an organization on a metric), a span per command and query (`LoggingDecorator`) and per outbox delivery,
continuing the trace of the change that raised the event (`OutboxMessage.TraceParent`); ASP.NET Core (the API only),
HttpClient and Npgsql under them; a root client span (background polling, the log's sink) is never sampled
(`ScopedSampler`); a statement with a password loses its text (`SecretStatementRedactor`), and an outgoing request's
span keeps only the scheme, host and port (`OutgoingAddressRedactor`, review R4-C05: the breached-password check's
address holds a part of the password's hash); incoming `traceparent` is
ignored unless `Telemetry:TrustIncomingTraceContext` and nothing propagates out (`ClosedPropagator`). The traces exist
without a collector; `OTEL_EXPORTER_OTLP_ENDPOINT` sends traces, metrics and (Serilog's OTLP sink) logs, all three under one
resource (`TelemetryResource`: the instance is `<machine>-web` or `<machine>-worker` when the roles are apart), and a
signal's own variable goes before it; outside Development a collector on another machine is https or the start is refused
(`OtlpSettings`, `TelemetrySettings`). A sink that
fails reports through `SelfLog` (`LogSinkReports`, `LogSinkHealth`: the error stream, `odc.log.failures`, `/health/ready`
degraded for 15 minutes); only the PostgreSQL sink's account of its retention ("Deleted N log entries older than …", in
the very form the package writes it) is no failure — it came after every batch and kept the readiness degraded for good. New spans: `OdcTelemetry.Source.StartActivity`, attributes by the semantic conventions or `odc.*`.

## Gotchas learned the hard way

Client-only gotchas (CSS modules, CSP and Vite, Vitest cache, the manual) are in `src/ODC.Client/CLAUDE.md`.


- **Query splitting:** the contexts read with single queries (the EF default); an object with several collections
  (`Document`: signers, signatures, annulled signatures; `Member`: positions, permission overrides) would repeat the rows of
  each for every row of the others, so it is read through `context.FirstOrDefaultSplitAsync(query, predicate, ct)`
  (`SplitReads`): one statement per collection in one repeatable-read transaction (`ModelRules.InSnapshotAsync`), so
  the parts of a graph come from one moment (inside a transaction already open it joins it). A list that projects a costly
  per-row subquery pages first (`ToPagedResultAsync(rows => rows.Select(…), request, ct)` counts and cuts the rows, then
  projects the page's). `SqlRecorder` (unit tests) shows the SQL a test sends. **`Document` includes `Addresses` and
  `InvitedSigners` by itself** (`DocumentConfiguration`), so a plain read of documents that needs neither says
  `.IgnoreAutoIncludes()` (`DocumentAccess`), or it joins both collections. A `Distinct()` loses the order before it:
  its own `OrderBy` comes after it and before `Take` (`AppealFacts`, `ExternalUpkeep`), or the rows taken are any.
- **Banned APIs** (`Microsoft.CodeAnalysis.BannedApiAnalyzers`): `src/BannedSymbols.txt` (every server project) and
  `src/BannedSymbols.Outside.txt` (modules and host) hold what the tenancy forbids — building an organization's context by
  hand, choosing the organization of a unit of work, the private folder, connections and secrets outside the platform;
  RS0030 is an error, and a place allowed to break a rule says why in `#pragma warning disable RS0030 // reason`.
- **PostgreSQL practices** (the audit of 2026-12-23): both contexts retry through `DatabaseExecutionStrategy` — a broken
  connection or a deadlock, never a timeout (of a command, the pool or a lock), which would multiply the load of a server
  that cannot keep up —; a limit of how many rows there may be (webhooks, API keys, saved routes, types, templates,
  journals, links, resolutions: "at most N") is counted under its lock — `CountLimits.LockAsync(db, name, owner, ct)`
  inside the transaction of the count and the save, with `db.DiscardChanges()` and `audit.Discard()` at the top of
  the repeated body —, or parallel requests count the same rows and pass it together (security test S5-01); a transaction that
  creates something takes the overload of `ModelRules.InTransactionAsync` with `wasSaved`: the answer to a `COMMIT` may be lost
  after the database committed, and the body run again would create it twice (review R9-E09); what still fails for a passing reason answers 503 `database_busy` with `Retry-After`
  (`ApiExceptionHandler.IsDatabaseBusy`), logged as an error. A `catch (DbUpdateException)` names what it expects
  (`DatabaseErrors.IsRace`, `IsUniqueViolation`, `IsForeignKeyViolation`): a bare one hides a real failure. What failed is logged by the cabinet, not by EF
  (`UseFailureLog`): a unique index that decided a race by its name at Information, every other failure as an error. A retention
  deletes with `ExecuteDeleteInBatchesAsync` (`BatchedDeletes`), in the order of the index that finds the rows. Nothing waits
  for another server inside a transaction (`IdentityService.ChangePasswordAsync` asks about breaches before it). The pools
  are named by their work — `odc`, `odc-org`, `odc-log`, `odc-lock` (`DatabaseOptions.NameOf`) —, which is Npgsql's tag of
  their metrics too. A whole verification of a trail sets its own `statement_timeout` (`SET LOCAL`: the role's two minutes
  cut it off); a restore ends with `ANALYZE`; every start warns when `fsync`, `full_page_writes`, `autovacuum` or
  `track_counts` is off (`DatabaseInitializer.ReportUnsafeSettingsAsync`). An index given a model name
  (`HasIndex(…, "name")`) needs `HasDatabaseName` too, or the naming convention renames it in the database. After the first
  release a migration of a large table builds its indexes `CONCURRENTLY` (outside a transaction) and adds constraints
  `NOT VALID`, validated by a later statement.
- **A failure swallowed by the code under test**: set `ODC_TEST_LOG` to a file and `FileLogProvider` (`ODC.Testing`) writes there the
  warnings and errors of the tested code. The test worlds register an empty `IConfiguration`, since options that bind lazily (the
  delivery planner's) read it: a test of a setting configures the options itself.
- **EF Core:** filter before projecting into a record (`Where` on a projected record's property cannot be translated).
  Calling .NET methods (e.g. `Texts.T`, `StoredText.Display`) is fine only in the final projection. The unit and
  integration tests run every query on PostgreSQL, so a query that cannot be translated fails its test.
- PAdES has no signing-time attribute; verification shows the signature time-stamp, else the PDF `/M` time.
- Cumulative signing could only be checked structurally here: producing real signatures needs a qualified key, so test
  append flows with the user (CAdES detached/enveloped, PAdES, ASiC-S/E, signers in one stage and in several).
  A PDF without `/ByteRange` has no signatures (the library would report "damaged data").
- The audit log category filter uses the address parameter `category` (the API's `Action` prefix), not `action`; the
  trail filter uses `trail` (`platform` or an organization's code: its trail and the platform's entries about it).
- **An endpoint's parameters**: never read the body before it is needed — an endpoint that reads it itself binds nothing of
  it (`RelayMessageEndpoint`), and a service among the parameters must be registered, else the framework takes it for the
  body. `IFormFileCollection` holds every file of the form, whatever its field is called: take those of a field with
  `GetFiles("files")`. A required value left out is a `BadHttpRequestException` (`RouteHandlerOptions.ThrowOnBadRequest`), which
  `ApiExceptionHandler` turns into 400 `bad_request`.
- **Record contracts**: validation attributes go on the primary constructor parameters (`[Required] string Body`), never
  `[property: Required]`. An enum of a request contract is nullable (`[Required]` where the request must name it): one left
  out would arrive as its first value. So is a flag: `false` for one left out switched things off without a word (review R4-B03);
  the few that may stay `bool`, since leaving them out asks for less, stand with their reasons in `FlagsLeftOut` of
  `ApiContractTests`. No review or audit reference in the XML comments of a contract: they are the public description of the
  API (a `//` comment holds it). `[MaxLength]`/`[MinLength]` only on a text or a list with a count
  (`RequestContracts.Applies`; review R4-A02). `ApiContractTests` checks every contract.
- **API JSON**: enums are serialized as names and numbers strictly as numbers, a property named twice is refused (400; audit WEB-09), for endpoints, SignalR and
  the OpenAPI document alike (`ConfigureJson` in `WebServiceCollectionExtensions`); otherwise the generated types say
  `number | string`. An optional
  filter of an `[AsParameters]` contract is nullable, a computed value is a get-only property or a method, and enum schemas stay free of `null` (`NonNullableEnumSchemaTransformer`).
- **The Lingui macro runs before the React Compiler** (`vite.config.ts`, the order of the plugins): the other way round the
  compiler hoisted a static element inside `<Trans>` and renamed variables, the macro made messages with other identifiers
  than the catalog has, and the page showed an id like `OFoRj4`. `pnpm build` ends with `scripts/check-messages.mjs`, which
  fails on such a message.
- **Bash heredocs** with Ukrainian text and backticks break in this shell (a TypeScript template literal is executed as
  a command substitution): write edit scripts with the Write tool and run them with `node`.
- **Antiforgery tokens are bound to the `sub` claim and its `Issuer`.** Every identity of a signed-in user (validated
  JWT, the one issued during a refresh) must carry the token issuer (`urn:odc`), or a token issued in one request fails
  with 400 in the next. Testing token refresh: run the app with
  `--Authentication:Jwt:AccessTokenLifetime=00:00:10 --Authentication:Jwt:ClockSkew=00:00:01` after `--`.
- **Every token key has a factory of its own** (`JwtKeyFile.AsSecurityKey`): the token library's shared
  `CryptoProviderFactory` keeps what signs and checks by the key's thumbprint for the whole process, so two objects of
  one key (two hosts of the integration tests, the private and the public half) were used in each other's place, also
  after one was disposed. Never set a key's factory back to the default one.
- **One clock for tokens**: `JwtTokenService` issues with the injected `TimeProvider` and checks lifetimes with the same
  one (its own `LifetimeValidator`; the IdentityModel handler would read the system clock). Identity's lockout reads the
  same `TimeProvider` (and `AccountLockout` with it).
- **JWT clock skew and SignalR**: a token past its expiry but within the skew is renewed on requests that can set
  cookies (`JwtAuthenticationHandler`); otherwise a SignalR connection opened with it closes at once and reconnects in
  a loop until the skew runs out.

## Verifying changes

1. Build + tests with your configuration; for the client `pnpm typecheck && pnpm lint && pnpm test && pnpm build`.
2. For UI changes start `odc-web-verify` (7181) via the preview tools; the JWT cookies are shared with 7180 (same host, same signing key in `App_Data/keys`).
   If the pane is signed out, ask the user to sign in in the Browser pane (2FA) — do not use their credentials.
   To test sign-in or activation end to end without touching the user's data, run against a separate database with
   its own key: `ConnectionStrings__Database` (same server, another database name), `Authentication__Jwt__SigningKeyPath`
   (a throwaway P-256 PEM — a different database means different Data Protection keys, and without a PEM the app would
   regenerate and overwrite `App_Data/keys/jwt-signing-key.bin` shared with 7180), `Email__PickupDirectory`,
   `Seed__DemoData=false`. Activate the seeded admin with the code from the `.eml` file and compute TOTP codes from the key
   shown on the setup page. Never print the connection string.
3. Check console/server errors (`preview_logs`), use `javascript_tool` for computed state and `find`/refs for clicks.
4. Report what was and was not verified; restore emulated viewports; stop your verification server.
