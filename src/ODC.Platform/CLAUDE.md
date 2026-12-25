# CLAUDE.md — ODC.Platform

The platform of the modular monolith (docs/ARCHITECTURE.md): what every module builds on — the pipeline (`Messaging`),
the API's conventions (`Endpoints`), security (`Security`), the platform's entities and shared services (`Shared`), the
composition of the modules (`Modules`) and the implementations (`Infrastructure`: the two EF contexts with the
platform's sets, tenancy, identity and tokens, files, media, e-mail, audit, the outbox, and the start of the databases
in `Persistence/Seeding`). The folders, rules and gotchas are described in `src/ODC.Web/CLAUDE.md` and the root
`CLAUDE.md`. Namespaces are `ODC.Platform.<folders>`; a folder holds files or folders, never both (a layer's
`DependencyInjection.cs` aside; `FolderLayoutTests`).

Rules of this project:

- **It knows no module.** No reference to a module project, no module namespace in its code (the compiler sees to it:
  `ModuleArchitectureTests.Every_project_references_only_what_its_layer_may_use`). The host passes the modules to
  `ModuleCatalog.Use` (the tests' `TestEnvironment` too) before `AddApplication`; `DataPlacement` takes their entities
  from `IModule.Data`, `ModelRules` applies the configurations of `ModuleCatalog.Assemblies`, the
  handlers are found in the same assemblies, a module maps its endpoints itself (`IModule.MapEndpoints`), the outbox finds integration events in `ModuleCatalog.WithContracts`.
  Reading the catalog before `Use` throws. Nor does it name a table, a folder or a policy of a module in a constant: the
  module declares it (`ModuleData.AppendOnly`, `Work`, `PlatformFileCategories`), and the names of the tables come from the EF
  model (`MasterTables`), where an entity without a table stops the start.
- **The endpoints** (`Endpoints/`, ADR 0007): `IEndpoint` (an address of a slice) and `ApiEndpoints` (`MapModules`: one
  group for every address of the modules — a signed-in person, the antiforgery token, U+0000, the contracts' annotations and
  the refusals of a body, `RequestBodies` —; `MapEndpoint<T>`, `RequirePermission`, `LimitRequestSize`, `WithLongAnswer`). A request that
  cannot be read, also a number that names no value of an enum, answers 400 `bad_request`, a media type that is not taken 415 `unsupported_media_type`
  (`RequestBindingTests`). What several endpoints share has a place of its own, never a constant of an endpoint
  (`EndpointConventionsTests`): `ApiRoutes.Root`, `CachePolicies`, `RateLimitPolicies` (`Security`) and
  `UploadRequestLimits` (`Shared/Files`) here hold only what several modules use; a limit, a policy or a file rule of one
  module is that module's (`src/Modules/CLAUDE.md`). `PersonRateLimits` (`Security`) makes the per-person limits of the modules, each server its share of those over time (`RateLimitShare`: a limit of a window made elsewhere takes its share there too). Marks an endpoint may carry
  (`Security`): `LongAnswerAttribute` (a download: `WithLongAnswer`), `WithoutSignInAttribute` (its cookies are not read), `WithoutAntiforgeryAttribute` (called by the browser itself or by a mail program's one-click unsubscribe, which know no token; the reason in it, listed in `EndpointSecurityTests`), `ScimAttribute` (authenticated by the token of a provisioning connection alone, `ScimDefaults`: that token opens nothing else, and its identity has neither an account nor a permission). `AddMessaging` throws for a
  request with neither `[RequirePermission]` nor `[NoPermission]`, those of the tests of this project too.
- When the platform needs something a module knows, it defines a port and the module answers it: `IModuleSeed`
  (Communication: the demo news), `IPlatformFileReferences` (Communication: the files of the requests),
  `IParticipationEvidence` (what a guest still takes part in), `IAccountTraces` (Notifications: what it keeps of an account
  that is erased), `IMemberTraces` (Documents: what an organization's database keeps of an erased person beside the platform's
  tables, in the notes of absences), `ICredentialCopies` (Integrations: the API keys a restored master brings back, which must end). A port nobody in the platform calls is no port: it belongs to the
  module that uses it. The host answers `ILiveMessages` (`Shared/Realtime`: a change pushed to the open pages over its SignalR
  hub; the chats and the notifications send through it) and `ILiveSignIns` (the connections of an ended sign-in closed;
  called by `SignInStandings`).
- `Infrastructure/Net/PublicAddresses` connects only to public addresses, checked after the name is resolved
  (`AddressRefusedException` otherwise): every call to an address that comes from outside goes through it.
- **Files of people**: `Infrastructure/Scanning/UploadScan` is called by every module path that takes a file, before it is
  processed or stored and never inside a transaction (root `CLAUDE.md`, "The malware scan"). `Infrastructure/Spreadsheets`
  (`WorkbookGuard`, `WorkbookReader`, `SpreadsheetLane`) is the only way a workbook is read: the import of people and that of the
  counterparties both use it.
- **Where files lie**: `IBlobStore` (`FolderBlobStore`, `S3BlobStore`, chosen by `Storage:Provider`) under `LocalFileStorage` and the
  media storage; the encryption is above it. Nobody else opens a file of the storage, and `StorageCopy` moves them all.
- **The start** (`Infrastructure/Persistence/Seeding/DatabaseInitializer`): refuses a server older than
  PostgreSQL 19 (`MasterLocks.TakeAsync`, by the version it tells on connecting, before any query: review R5-A01), migrates
  the master as its owner, then prepares the master's application role (`PrepareMasterRoleAsync`; the operator's commands run it too, under the start's lock `MasterLocks.Start`, only adding what is missing: `RepairMasterRoleAsync`, reviews R4-X03, R5-Z05) before anything
  else opens `MasterDbContext`, which connects as that role (`MasterDatabase`), and migrates every organization
  (the migrator: roles, privileges, an interrupted creation or deletion, the members' copies), writes the addresses accounts kept before the cabinet's rule of addresses in its form (`StoredAddresses`, review R1-Z04), creates the platform's
  own data (roles, unit types, the first organization and administrator, with `Seed:DemoData` the demo people) and runs
  every `IModuleSeed` in the modules' order (`SeedDemoAsync`, with the demo data only), each step on its own: a failure is
  logged and the next start tries again.
- The migrations live in the host (`ModelRules.MigrationsAssembly = "ODC.Web"`): every place that builds context
  options passes `MigrationsAssembly(ModelRules.MigrationsAssembly)` (the contexts, `OrganizationDatabaseAdmin`).
- A type the modules or the host use is `public` (with its XML documentation); the rest stays `internal`, visible to the
  tests only. Integration events of the platform's own (`LeftOrganization`, `GuestsAdmitted`) live in `Shared/Domain`.
- The interface translations of every project live here (`Shared/Localization/en/*.json`, embedded by
  `Directory.Build.props`).
- References the shared kernel and the packages of the infrastructure (EF Core and Npgsql, Identity, Data Protection,
  JWT, MailKit, HtmlSanitizer, Markdig, NetVips, OpenAPI, ClosedXML, AWSSDK.S3, DnsClient); imports `src/ODC.Server.props` (ASP.NET Core and the web
  SDK's global usings).
