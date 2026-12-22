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
  from `IModule.Data`, `ModelRules` applies the configurations of `ModuleCatalog.Assemblies`, the pipeline and the
  controllers are found in the same assemblies, the outbox finds integration events in `ModuleCatalog.WithContracts`.
  Reading the catalog before `Use` throws.
- **The controllers** (`Endpoints/`, ADR 0006): `ApiControllerBase` (`[ApiController]`, `[Authorize]`) and `ApiControllers`
  (`AddApiControllers`: MVC without views and data annotations, with the cabinet's reading of a request —
  `PlainNamesConvention`, `RequestMetadata`, `InvariantFormValues` — and its description — `ContractDescriptions`,
  `FormModelsConvention` —; `MapApiControllers`: the antiforgery token, U+0000, the contracts' annotations). A request that
  cannot be read answers 400 `bad_request`, a media type that is not taken 415 `unsupported_media_type`
  (`RequestBindingTests`). What several controllers share has a place of its own, never a constant of a controller
  (`ControllerConventionsTests`): `ApiRoutes.Root`, `CachePolicies`, `RateLimitPolicies` (`Security`),
  `UploadRequestLimits` (`Shared/Files`). `PersonRateLimits` (`Security`) makes the per-person limits of the modules. Marks an endpoint may carry
  (`Security`): `[LongAnswer]` (a download), `WithoutSignInAttribute` (its cookies are not read). `AddMessaging` throws for a
  request with neither `[RequirePermission]` nor `[NoPermission]`, those of the tests of this project too.
- When the platform needs something a module knows, it defines a port and the module answers it: `IModuleSeed`
  (Communication: the demo news), `INewsImageAccess` (Communication: who sees the images of an article),
  `ICertificateTrust` (Documents: the trust list). The host answers `ILiveMessages` (`Shared/Realtime`: a change pushed to the open pages over its SignalR
  hub; the chats and the notifications send through it).
- **The start** (`Infrastructure/Persistence/Seeding/DatabaseInitializer`): refuses a server older than
  PostgreSQL 16 (`MasterLocks.TakeAsync`, by the version it tells on connecting, before any query: review R5-A01), migrates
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
  JWT, MailKit, HtmlSanitizer, Markdig, NetVips, OpenAPI); imports `src/ODC.Server.props` (ASP.NET Core and the web
  SDK's global usings).
