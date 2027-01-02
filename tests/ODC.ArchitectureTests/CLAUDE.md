# CLAUDE.md — ODC.ArchitectureTests

The rules of the whole server, read from its assemblies, its sources and its real pipeline: `Api/`, `Layers/`,
`MigrationHistory/` (with the pinned `MigrationList.txt`), `Localization/`, `Licenses/`, `Operations/` (`nuget.config`, the
events `docs/INCIDENT-RESPONSE.md` names). The commands, the PostgreSQL
databases, the helpers and the rules every test project shares are in `tests/CLAUDE.md`.

```bash
dotnet build tests/ODC.ArchitectureTests/ODC.ArchitectureTests.csproj -c Lead -v q -nologo -p:SkipClientBuild=true
dotnet test tests/ODC.ArchitectureTests -c Lead --no-build
```

## What is tested

- `ModuleArchitectureTests` (project and assembly references per layer: the kernel and the two leaf libraries nothing of the cabinet, a service of `services/` those libraries alone, the platform
  and the contracts only the kernel, a module the platform and contracts, the host everything; the host takes a module
  only through its module class; `InternalsVisibleTo` only for the tests; every module registered with its contracts;
  namespaces start with the assembly's name; handlers/endpoints of the modules internal and sealed, every request with
  its permission, handled once and registered; `Domain/` free of EF Core/HTTP/pipeline/other modules, read on the IL:
  the Web SDK's implicit global usings make a source's usings say nothing);
- `LayerArchitectureTests` (NetArchTest on the platform's IL: `Shared` knows of the infrastructure only the database
  contexts, `Shared` and `Infrastructure` know nothing of `Endpoints`; each exception is listed with its reason and must
  still exist);
- `TenancyArchitectureTests` (the rules themselves are the compiler's — `Microsoft.CodeAnalysis.BannedApiAnalyzers` with
  `src/BannedSymbols.txt` and `src/BannedSymbols.Outside.txt`: an organization's database is built by hand only in its
  administration, only the pipeline, the server scopes and the hub filter choose an organization, modules and the host
  know no connections, database or file secrets, the private folder is reached only through the storages; the test
  checks that every server project reads the lists, every entry is the documentation comment ID of a symbol that exists
  — computed by reflection, parameters included — and every overload of a banned member, a new constructor of
  `OrganizationDbContext` say, is banned too, with a check of the check on a type of its own: review R7-Q02);
- `DataPlacementTests` (every entity placed in one database, each model holds exactly its entities, no foreign key or
  table shared across the databases, what is only added or counts as work placed in its database);
- `ModelWarningTests` (the models are built without a warning of Entity Framework Core);
- `DestructionBoundaryTests` (what may delete a completed document and its files);
- `StoredFileCategoryTests` (every storage category answered for by one `IStoredFileReferences`, every column with a storage key listed);
- `MaintenanceSurfaceTests` (the addresses that answer during a maintenance, read from the real pipeline: every one marked
  `WorksDuringMaintenance` or `WorksWhileReadOnly` is on the list with its method, nothing else is, every mark gives a reason, the
  activation and the profile stay closed and no plain read carries the read-only mark; a failure prints the lines to add or remove);
- `EndpointSecurityTests` (every endpoint of `RealPipeline`: anonymous only on the list — sign-in, activation, the
  client's page, health, OpenAPI —, the signing library's public files under `/lib/eusign/` only, antiforgery on every
  state-changing method; an endpoint mapped without methods counts as `*`);
- `EndpointPlacementTests` (a cabinet split into an authentication server and a web process: every address a module maps is
  sent by the expressions of `deploy/nginx/odc.conf` to the process that answers it, and one process that does everything
  answers both sets with nothing twice);
- `ApiReferenceTests` (the REST API table of `docs/API.md` between `<!-- api-table:start -->` and `<!-- api-table:end
  -->` is generated from the endpoints of `RealPipeline`; a changed endpoint fails it — rewrite it with
  `ODC_UPDATE_DOCS=1`, below — and a new OpenAPI tag needs a Ukrainian title in `Sections`);
- `ApiContractTests` (annotations on the constructor parameters of records; every annotated field of a contract named by
  `[Display]` and held only to annotations `RequestContracts` knows, a required one able to be missing, every enum of a
  bound contract nullable and a length only on what has one — review R4-A02 —, every flag nullable too but those of
  `FlagsLeftOut` with their reasons — review R4-B03 —, none on an endpoint's own parameters);
- `NamingConventionTests` (`…Command`/`…Query` in their use case folders, `…Handler` beside them, `…Dto` for every type
  the API reads or writes, `Async` on every method that returns a task);
- `FolderLayoutTests` (a namespace is the assembly and its folders; a module's root holds its module class, features and
  `PublicApi`; a feature only slices, folders of one kind and sub-features; contracts by kind; entities, configurations,
  reactions, endpoints, options and DTOs in the folder of their kind; in the test projects a namespace follows the
  folders and a folder holds files or folders, never both);
- `MigrationSourceTests` (migrations use only .NET, EF Core and Npgsql and no type of the cabinet; the newest migration
  writing the audit trigger writes `AuditArchives.AppendOnlySql`; the migrations folder holds exactly `<id>.cs` and
  `<id>.Designer.cs` of every migration of `MigrationList.txt` in its database's folder and the two model snapshots — no
  other file, none missing — and no other source declares a migrations namespace — reviews R5-W01, R5-X01, like the CI
  gate);
- `MigrationAssemblyTests` (read from the portable PDB of `ODC.Web` — `DebugType` portable in every configuration —:
  every method of a migration or a model snapshot comes from that migration's own two files or the snapshot's file,
  every `Migration`/`ModelSnapshot` subclass, `[Migration]` or `[DbContext]` type of the server assemblies is a listed
  migration or one of the two snapshots, and the check refuses a synthetic list of every wrong case — review R7-Y02;
  every document the PDB names is a source of the project on this disk with the same SHA-256, or a generated file, and
  no source is missing from it — review R7-Z01; the IL of every migration and snapshot, read from the assembly's file,
  calls and names only .NET, EF Core, Npgsql, the type itself and what the compiler writes for it, so a call an
  interceptor replaced is found wherever the interceptor came from, with a check of the check on sample classes — review
  R7-A01; it reads the compiler's own output in `src/ODC.Web/obj`, checked by its MVID against the loaded assembly
  (review R7-B02), and no server type around the migrations bears the name of a type of .NET, EF Core or Npgsql (review
  R7-B01));
- `CompiledSourceTests` (review R7-Z01: no C# source of the server holds a directive that could name another file in the
  PDB, `#line` and `#pragma checksum` first — only the harmless ones pass, wherever the compiler sees a line begin —,
  every one is UTF-8, no source names an interceptor (`InterceptsLocation`, its escapes decoded) — review R7-A01 —, and
  no build file changes what is compiled under which name, turns interceptors on or reaches a build file the check does
  not read; the rules of the CI gate's `compiled-sources.mjs` on the working tree; no `global using`, no alias and no
  `<Using>` item but the listed ones, review R7-B01);
- `MigrationOperationsTests` (the SHA-256 of the operations every migration builds, up and down, against
  `MigrationOperations.txt`; append with `ODC_UPDATE_MIGRATION_LIST=1`, after a squash `rewrite`; review R7-B01);
- `LocalizationTests` (every `T`/`In`/`ErrorMessage`/`[Display]`/Guard literal has English; texts follow the UI culture) and
  `AuditNamesTests` (every entity and field an audit record may hold has a name in the client's
  `shared/i18n/auditNames.ts`).

## Rules

- `LocalizationTests`, `ModuleArchitectureTests` and `TenancyArchitectureTests` find the repository root by
  `OrganizationalDocumentsCabinet.slnx` and scan the sources of every server project (`ServerAssemblies.SourceProjects`).
- A new anonymous endpoint or a state-changing one without the antiforgery token must be added to the lists in
  `EndpointSecurityTests` on purpose; a new or changed endpoint rewrites the table of `docs/API.md`:
  `ODC_UPDATE_DOCS=1 dotnet test tests/ODC.ArchitectureTests -c Lead --no-build -- --filter-class ODC.ArchitectureTests.Api.ApiReferenceTests`; a new project of the server needs its layer in `ModuleArchitectureTests.MayReference` (a module or contracts project gets it from its name).
- `MigrationListTests` pins the migrations of both databases against `MigrationHistory/MigrationList.txt`: a new migration
  is appended with `ODC_UPDATE_MIGRATION_LIST=1` (same command shape as `ODC_UPDATE_DOCS`), a removed, renamed or
  reordered one always fails, and only a deliberate squash rewrites the file (`ODC_UPDATE_MIGRATION_LIST=rewrite`).
  `LicenseNoticesTests` keeps `THIRD-PARTY-NOTICES.md`, `licenses/` and their publication by `ODC.Web.csproj` together.
- `TestProjectTests`: every test project is in the solution, in `tests/UnitTests.slnf` (the integration tests aside) and
  among the friends of `src/TestAssemblies.props`: a new one is added to all three.
- The folder of the migrations' tests is not called `Migrations`: `.editorconfig` takes such folders for generated code.
