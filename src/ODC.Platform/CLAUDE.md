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
  `IStoredFileReferences` (Documents, Communication: which stored files their rows name, for `OrphanSweep`; a singleton given
  the database),
  `IParticipationEvidence` (what a guest still takes part in), `IAccountTraces` (Notifications: what it keeps of an account
  that is erased), `IMemberTraces` (Documents: what an organization's database keeps of an erased person beside the platform's
  tables, in the notes of absences), `ICredentialCopies` (Integrations: the API keys a restored master brings back, which must end), `IPersonalDuties` (Documents: the citizens' appeals a person carries out, for the menu). A port nobody in the platform calls is no port: it belongs to the
  module that uses it. The host answers `ILiveMessages` (`Shared/Realtime`: a change pushed to the open pages over its SignalR
  hub; the chats and the notifications send through it) and `ILiveSignIns` (the connections of an ended sign-in closed;
  called by `SignInStandings`).
- `Infrastructure/Net/PublicAddresses` connects only to public addresses, checked after the name is resolved
  (`AddressRefusedException` otherwise): every call to an address that comes from outside goes through it.
- **Files of people**: `Infrastructure/Scanning/UploadScan` is called by every module path that takes a file, before it is
  processed or stored and never inside a transaction (root `CLAUDE.md`, "The malware scan"). `ITableReader`
  (`Infrastructure/Spreadsheets`: `LocalTableReader` in the `SpreadsheetLane`, or `RemoteTableReader` with `Processing:Url`;
  the parsing is `ODC.Processing.Core/Workbooks`) is the only way a table of a person is read.
- **Files the cabinet makes of its data** (lists, sheets, protocols, templates) are written only by `IReportWriter`
  (`Infrastructure/Reporting`: rows in `ReportSpool` on the disk, the division of a long list in `ReportFileLimits`; the PDF writer in `Infrastructure/Pdf`; root `CLAUDE.md`, "Reports, exports and imports").
- **Background jobs** (`Infrastructure/Jobs`): `AddReportJob` / `AddImportJob` register a kind, `IReportDesk` orders an
  export (every one is a job), `BackgroundJobService` (worker) runs the rows of `background_jobs` as their owner by sealed orders, long
  exports by a consumer of their own (`JobLane`); the job's
  files are the storage category `jobs`, and `JobTraces` / `PreparedFiles.ExpireAllAsync` take them away on erasure.
- **Where files lie**: `IBlobStore` (`FolderBlobStore`, `S3BlobStore`, chosen by `Storage:Provider`) under `LocalFileStorage` and the
  media storage; the encryption is above it. Nobody else opens a file of the storage, and `StorageCopy` moves them all.
- **The place of the background work** (`Modules/`): `AddBackgroundWork<T>(WorkPlace.Worker | Web | Auth | Every,
  DuringMaintenance.Continues | Pauses)` is the only way to register a hosted service (`AddHostedService` is banned:
  `src/BannedSymbols.txt`). One that pauses awaits `MaintenancePause.WaitAsync` before each round. Every process registers the
  whole table and runs its part (`IProcessRole`). A service that is a singleton of its own already runs as that very
  instance.
- **Two ways of delivery** (`Infrastructure/Outbox`, `Outbox:Delivery`): `IIntegrationEventOutbox` is `OutboxDelivery`
  (inline) or, in the mode `Broker` of a process that answers requests, `BrokerOutbox`: the rows are written as always,
  then pointers to them are sent, at most 200 rows each, the first messages of a batch before the others. What a
  reaction raises is delivered where it runs (`DeliveredMessage.Depth`). Both ways end in `OutboxDelivery.ProcessAsync`:
  the inbox, the order, the attempts and the audit are the same, and a change of the rules is made there.
- **The broker's client** (`Infrastructure/Broker`; registered always, connected only with `Broker:Host`):
  `BrokerService` keeps the connection (reconnecting after 1 s, doubling to 30 s), `BrokerNames` names the objects,
  `BrokerOutgoing` is a bounded queue per kind (2 048) that drops when it is full or nothing is connected — with a
  throttled line, a metric and the readiness, never a failed request —, `PointerDelivery` delivers the rows a pointer
  names under the dispatcher's advisory lock. One delivery of a process works in a database at a time (`OutboxGate`,
  shared with the dispatcher): the others wait for their turn without a connection, since whoever waits for the
  advisory lock itself holds one of that database's pool — eight pointers of a busy organization took the whole pool
  and left the handlers none (found live in the stack). A worker always takes pointers, a process of the role `All` only in the
  mode `Broker`. The objects are the operator's: a process declares its own queue of signals and nothing else. A message
  holds identifiers only: a new field with content is a wrong turn. An operator command sends nothing.
- **Signals** (`ISignals`): `Publish(name, ids)` after the commit, `Subscribe(name, handler)` in a singleton. The
  handler returns at once, never publishes the same signal and believes nothing: the signal may be lost, repeated or
  forged, so it only makes the work look at the database earlier. The sending process is not told. A new name goes into
  `SignalNames`, and its work keeps a round of its own.
- **Maintenance** (`Infrastructure/Maintenance`, `Shared/Domain/Maintenance`; root `CLAUDE.md`, "Maintenance mode"): `MaintenanceState` answers
  from memory (no request asks the database), `MaintenanceAdministration` alone changes a window, `MaintenanceMiddleware` with
  `MaintenanceRefusal` is the gate, `MaintenanceBypass` the administrator's cookie.
- **Renewing a sign-in** (`Infrastructure/Identity/BackChannel`): `SignInRenewal` asks `ISignInRenewals` —
  `LocalSignInRenewals` where the process issues tokens, `RemoteSignInRenewals` in a web process, which sends the
  refresh token, the browser's address and agent to the authentication server (`AuthServerClient`: mutual TLS, the
  pinned authority, no proxy or redirect) and never throws for a server that is down: `SignInUnavailableException`
  becomes 503 `sign_in_unavailable`. After a connection that failed it asks nothing for two seconds; an answer that only
  took too long counts for that once three different sign-ins in a row waited in vain, since one alone may wait for the
  database of its person's organization. A token waits a second at most for the permissions in one organization
  (`IAccountPermissions.GetPromptUnionAsync`) and is issued without them after it. The messages (`RenewalRequest`, `RenewalResponse`, `BackChannelJson`: strict,
  every value required) print no token. `JwtTokenService.CanIssue` tells whether this process has the private key;
  `JwtVerificationKeys` holds the public halves of a process that has none. A new call between the two processes is a
  route of `BackChannelRoutes` with a contract here, never a second way around the proxy.
- **What lives in the memory of one process** and must not be relied on in another: `OrganizationRegistry`,
  `AccessCache` and `SignInStandings` (caches, dropped elsewhere by a signal, else by their time), `OrganizationSchema`
  (the marks `Failed` and `Deferred`; each process looks again at its own), `OutboxStatus` (the events it lost),
  `OutboxSchedule`, `EmailQueue` and the other queues that only wake a service, `SignInThrottle`, `RenewalLimiter`, the rate
  limits (each server its share: `RateLimitShare`) and every lane, the live connections. What another process must know is a
  row in a database (the queue of the members' copies is one: `member_repairs`); a signal only says that it is there.
- **The client of the processing service** (`Infrastructure/Processing`):
  `ProcessingClient.SendAsync(route, content, length, maxAnswer, headers, …)` over `ProcessingHandler` (mutual TLS, the
  pinned authority, the server's name checked, no proxy, redirect or cookies; made anew every ten minutes, so replaced
  certificates are taken without a restart). It never throws for a service that is down: the answer says `Unavailable`,
  which becomes `ProcessingErrors.Unavailable` (503 `processing_unavailable`). `RemoteImageProcessor` checks every
  rendition (`RenditionCheck`) and logs one it refuses as critical: whoever answers so is not our service. The routes,
  headers and limits are in `src/ODC.Processing.Core/Protocol`, one definition for both sides.
- **The client of the European validation service** (`Infrastructure/Validation`, off without `Validation:Url`): `IEuropeanValidator` (`RemoteEuropeanValidator`) over
  the same `ProcessingHandler`, but by HTTP/1.1. Every answer is a result (made, unavailable, could not be made), never an exception, and is checked before
  it is believed; settings by `EuropeanValidationSettings`, the readiness by `EuropeanValidationHealthCheck`. What DSS concluded is passed on in its own terms.
- **The client of the notification gateway** (`Infrastructure/Gateway`, off without `Gateway:Url`): `GatewayClient.AskAsync<TRequest, TBody>(route, body, …)`
  over the same `ProcessingHandler`; the status 0 is a gateway that did not answer. It knows no messenger: the records are in
  `src/ODC.Channels.Core/Protocol`, the meaning of an answer in the module Notifications. The settings are checked by
  `GatewaySettings`, the readiness by `GatewayHealthCheck`.
- **The start** (`Infrastructure/Persistence/Seeding/DatabaseInitializer`): refuses a server older than
  PostgreSQL 19 (`MasterLocks.TakeAsync`, by the version it tells on connecting, before any query: review R5-A01), migrates
  the master as its owner, then prepares the master's application role (`PrepareMasterRoleAsync`; the operator's commands run it too, under the start's lock `MasterLocks.Start`, only adding what is missing: `RepairMasterRoleAsync`, reviews R4-X03, R5-Z05) before anything
  else opens `MasterDbContext`, which connects as that role (`MasterDatabase`), and migrates every organization
  (the migrator: roles, privileges, an interrupted creation or deletion, the members' copies), writes the addresses accounts kept before the cabinet's rule of addresses in its form (`StoredAddresses`, review R1-Z04), creates the platform's
  own data (roles, unit types, the first organization and administrator, with `Seed:DemoData` the demo people of `DemoPopulation` — `Seed:DemoVolume`: `Basic`, which the tests rely on, or `Full`, three organizations and over a hundred people, whose documents and the rest `tools/DemoData` then makes through the API —) and runs
  every `IModuleSeed` in the modules' order (`SeedDemoAsync`, with the demo data only), each step on its own: a failure is
  logged and the next start tries again.
- The migrations live in the host (`ModelRules.MigrationsAssembly = "ODC.Web"`): every place that builds context
  options passes `MigrationsAssembly(ModelRules.MigrationsAssembly)` (the contexts, `OrganizationDatabaseAdmin`).
- A type the modules or the host use is `public` (with its XML documentation); the rest stays `internal`, visible to the
  tests only. Integration events of the platform's own (`LeftOrganization`, `GuestsAdmitted`) live in `Shared/Domain`.
- The interface translations of every project live here (`Shared/Localization/en/*.json`, embedded by
  `Directory.Build.props`).
- References the shared kernel, `src/ODC.Channels.Core`, `src/ODC.Processing.Core` (which brings NetVips, ClosedXML and CsvHelper) and the packages of the infrastructure
  (EF Core and Npgsql, Identity, Data Protection, JWT, MailKit, HtmlSanitizer, Markdig, OpenAPI,
  QRCoder, AWSSDK.S3, DnsClient, RabbitMQ.Client); imports `src/ODC.Server.props` (ASP.NET Core and the web
  SDK's global usings).
