# CLAUDE.md — ODC.Web

The host of the server and the guide to its code. The server is several projects (docs/ARCHITECTURE.md): this one
(`Program`, hosting, the hub, the composition and the migrations), the shared kernel (`src/ODC.SharedKernel`), the
platform (`src/ODC.Platform`) and a project per module with its contracts (`src/Modules/ODC.Modules.<Module>`,
`src/Modules/CLAUDE.md`). The code is organized as **vertical slices** with CQRS everywhere: every use case is a folder
(`<Feature>/Commands/<UseCase>/` or `<Feature>/Queries/<UseCase>/`) with its request (`<UseCase>Command` /
`<UseCase>Query`), its handler (`<UseCase>Handler`) and its address (`<UseCase>Endpoint`, a minimal API endpoint: ADR 0007), a
file each; `<Feature>/Endpoints/` lists the addresses of a feature. REST API under `/api/v1`, the SignalR hub, JWT authentication,
security middleware, images, the signing proxy and trust list, and hosting of the React client (`src/ODC.Client`) at
`/`. No server-rendered pages. The rules below (slices, domain, persistence) hold in every server project; a namespace
is the project's assembly name followed by its folders. The host sees no project's internals: it composes the modules
through their public `IModule` and the platform's public types.

## Layout

| Project / folder | What lives there |
| --- | --- |
| **this project** `Program.cs` | the start: logging, `ModuleCatalog.Use(ApplicationModules.All)`, `AddProcessRole` (first: the registrations ask it) → `AddApplication` → `AddInfrastructure` → `AddHostServices` (`AddWebServices` or, for a worker, `AddWorkerServices`), the settings check, the operator commands |
| `Composition/ApplicationModules.cs` | the seven modules in the order of their dependencies (services and seeds go in this order) |
| `Hosting/` | `WebServiceCollectionExtensions` (JSON, OpenAPI, the general rate limits — a module adds its own policies and its own health checks, tagged `HealthCheckTags.Ready` —, auth, SignalR), `WorkerServiceCollectionExtensions` (`AddHostServices`, and the few services of a worker), `WebApplicationExtensions` (`UseHostPipeline`: `UseWebPipeline`, the pipeline order and mapping — `MapModules(…)` —, `UseAuthPipeline`, the authentication server's — both take the middleware from the one `UseRequestSecurity`, never a second copy of the order —, or `UseWorkerPipeline`, the two health addresses alone), `StartReport` (the role and the number of processes in the log), `BrokerSettings` and `OutboxSettings` (the checks of `Broker:*` and `Outbox:Delivery`), `ApiExceptionHandler`, `DatabaseHealthCheck`, `ReadinessReport` (`/health/ready`, kept 5 s), `RuntimeVersion` (outside Development the start and the operator commands exit 2 on a runtime older than 11.0.1; `Runtime:MinimumVersion` only raises it), `SettingsValidation`, `StartPurpose` (a start or an operator's command, which needs no common signing key), `ServiceCredentials` (systemd's secrets), `DataFolders` (the folders' account), `StorageHealthCheck`, `JwtKeyHealthCheck` (a signing key in hardware), `AntivirusHealthCheck` (degraded while clamd does not answer), `BackupHealthCheck` (the newest scheduled backup failed or is old), `ObjectStorageSettings` (the check of `Storage:S3`), `OperatorCommands` (a part per command, `EmailDomain` and `Storage` among them) |
| `Limits/` | the rate limits of the host: `AddressRateLimitMiddleware` (by the address, before the sign-in), `GeneralRateLimits` (by the person; the activation's limit too, whose policy only marks the endpoint), `TooManyRequests` (the answer), `UntrustedProxyMiddleware` (the warning of an unconfigured proxy) |
| `Reports/` | `CspReports`: `POST /csp-reports` |
| `Realtime/` | `LiveHub` at `/api/v1/live` (untyped: the modules' senders name the client's methods; typing asks `Communication.Contracts.GetChatMemberIds`), `LiveMessages` (the platform's `ILiveMessages`: sent in the background, a failure only logged), `SubjectUserIdProvider`, `HubOriginMiddleware` (own-origin connections only), `LiveConnections` with `LiveConnectionLimitMiddleware` and `TypingSignals` (a person's connections and typing signals), the platform's `ILiveSignIns` (`LiveConnections`: the connections of an ended sign-in close) with `LiveSignInCheckService` (those ended on another server, every 30 s); the messages between several servers over Redis (`BackplaneExtensions`, `RedisBackplane`, `RealtimeOptions`, `RealtimeSettings`, `BackplaneHealthCheck`, `LiveBackplaneMiddleware` (503 `realtime_unavailable` for a negotiation while it is not connected); off without `Realtime:Redis:ConnectionString`, which a cabinet of several processes needs to start); the senders are the modules' (`LiveChatEvents`, `LiveNotificationEvents`; the news discussion has no live updates) |
| `Logging/` | Serilog: console, daily file (text or JSON), the `logs` table with the trace columns, the collector's sink, the canonical request line (`LoggingExtensions`, `LoggingOptions`, `TraceColumnWriter`), the line of the JSON file (`CompactEventFormatter`) and the name of the process in every event (`ServiceNames`), the health of the sinks (`LogSinkReports`: `SelfLog`, every report a failure but the PostgreSQL sink's account of its retention; `LogSinkHealth`), `SingleLineSink` (the text sinks: an event stays on its line), `SecretPaths` (the code of a printed copy left out of a logged address) |
| `Telemetry/` | OpenTelemetry (`TelemetryExtensions`: resource, traces, metrics, the OTLP exporter when `OTEL_EXPORTER_OTLP_ENDPOINT` is set; `ScopedSampler`, `SecretStatementRedactor`, `OutgoingAddressRedactor` (an outgoing request's span keeps only the scheme, host and port), `IncomingAddressRedactor` (an incoming one's loses what `SecretPaths` hides), `ClosedPropagator`, `OtlpSettings` (the collector's addresses, a signal's own before the common one), `TelemetrySettings` (https to another machine, or the start is refused), `TelemetryResource` (the one resource of the three signals), `TelemetryOptions`) |
| `Spa/` | hosting of the React client (`SpaHostingExtensions`, `SpaOptions`) |
| `Migrations/Master`, `Migrations/Organization` | the migrations of both databases (`ModelRules.MigrationsAssembly` names this assembly) |
| `wwwroot/lib/eusign`, `Native/iit` | the vendored IIT signing library (17 MB, do not edit); the vendor's IIT library for the server-side verification of the national algorithms (the build copies the target platform's to `iit/` next to the app) |
| **`src/Modules/ODC.Modules.<Module>`** | A module (docs/ARCHITECTURE.md): `<Module>Module.cs` (`IModule`: its services, the implementations of its contracts, its entities in `Data`) and its features; its contracts are the project `…<Module>.Contracts`; it references the platform and the contracts it uses (`src/Modules/CLAUDE.md`) |
| `<Feature>/` of a module | The slices of a feature in `Commands/<UseCase>/` and `Queries/<UseCase>/` (`Documents/Documents/Commands/CreateDocument/`, `Communication/Chats/Commands/PostChatMessage/`, …) with the DTOs only they use, `Dtos/` (records several slices share, named `…Dto`: the OpenAPI schema names the client uses), `Services/` (the logic several of its handlers share: `DocumentService`, `TicketService`, `ChatService`, `NewsService`, `UserDirectory`), `Domain/` (the feature's own entities and domain events), `Persistence/` (their EF Core configurations), `EventHandlers/`, `Endpoints/` (the groups that list the addresses), `Options/` and sub-features (`src/Modules/CLAUDE.md`, "Folders") |
| `PublicApi/` of a module | The implementations of its contracts' interfaces (`DocumentFacts`, `RouteFacts`, `AcquaintanceFacts`, `ResolutionFacts`, `ContractFacts`, `AppealFacts`, `DocumentReader`, `TrustListApproval`, `CommunicationFacts`, `NewsFactsReader`, `TicketFactsReader`) |
| `ODC.Modules.Notifications/Notifications/EventHandlers/` | Event handlers that turn the events of the other modules into notifications |
| **`src/ODC.SharedKernel`** | `Domain/` (`Entity`, `AuditableEntity`, `Guard`, `DomainException`), `Results/` (`Result`/`Result<T>`/`Error`/`IOutcome`), `Events/` (`IDomainEvent`, `IIntegrationEvent`), `Messaging/` (the request markers), `Access/` and `Security/` (the permission catalog and attributes), `Localization/` (`Texts`, `Languages`), `Dtos/`, `Paging/`, `Media/` (`src/ODC.SharedKernel/CLAUDE.md`) |
| **`src/ODC.Platform`** `Shared/Domain/` | The platform's entities, which the infrastructure and every module use: `Users` (`User : IdentityUser`, `Member` — the organization's copy with `StaffPosition`s), `Access` (`Role`, `SystemRoles`), `Organization` (`OrganizationUnit`, `UnitType`), `Tenancy`, `Media`, `Audit` (`AuditEntry`, `AuditActions`) |
| `Shared/…` | Cross-module services and ports: `Access` (`IAccessScope`, `AdministrationScope`, `PermissionResolver`, `PermissionHolders`, `Catalog`, `PositionDirectory`), `Identity` (`ICurrentUser`, `IIdentityService`), `Email` (`EmailLayout`, `AccountEmails`, `IEmailOutbox`), `Files` (`FileRules`, `FileSignatures`, `UploadRequestLimits`), `Media` (`MediaLibrary`), `Realtime` (`ILiveMessages`), `Errors` (`DomainErrors`), `Text`, `Localization` (`LanguageCultureProvider`, the translations `en/*.json`) |
| `Modules/` | `IModule`, `ModuleData` (the entities of a module and what the platform must know of them), `ModuleCatalog`, `IModuleSeed`, `HealthCheckTags`, the process's role (`ProcessRoles`, `IProcessRole`) and the places of the background work (`BackgroundWork`, `WorkPlace`), `AddApplication()` (the pipeline, the shared services, every module's `AddServices`) |
| `Messaging/` | Our own mediator (no MediatR): `IRequestHandler<,>`, the decorators, domain event delivery, `AddMessaging(assemblies)` (the request markers are in the shared kernel) |
| `Endpoints/` | `IEndpoint`, `ApiEndpoints` (`MapModules`: secure by default; `MapEndpoint`, `RequirePermission`, `LimitRequestSize`, `WithLongAnswer`), the filters of a request (`AntiforgeryEndpointFilter`, `NulCharacters`, `RequestContracts`), `RequestBodies` (the refusals of a body), `ResultHttpExtensions` (`ToOk`, `ToCreated`, `ToNoContent`, `ToFile`, `ToProblem`), `NonNullableEnumSchemaTransformer` |
| `Infrastructure/` | Implementations: `Persistence` (`Contexts/`: `MasterDbContext`, `OrganizationDbContext` — the platform's sets only —, `DataPlacement`, `ModelRules`; `Interceptors/`: `MemberSync`, `AuditableEntityInterceptor`; `Configurations/`; `Seeding/DatabaseInitializer`), `Tenancy` (`Routing/` — the organization of a request —, `Authorization/` — permissions per organization —, `Registry/`, `Databases/` — roles, connections, backups —, `Lifecycle/` — creation and removal —, `Members/` — memberships, member copies, guests —, `Across/` — work across organizations), `Identity` (`SignIn/` — sign-in manager, claims —, `Accounts/`, `Passwords/`, `TwoFactor/`, JWT + refresh tokens in `Tokens/`, authentication handlers in `Authentication/`), `Email` (outbox → SMTP / pickup folder), `Files`, `Media` (libvips → AVIF, cleanup), `Text`, `Auditing`, `Outbox`, `Broker` (pointers to the outbox and signals between the processes), `Processing` (the client of the processing service), `Scanning` (`UploadScan`, clamd), `Spreadsheets` (the guarded reading of a workbook); scheduled backups in `Tenancy/Backups`; `AddInfrastructure()` |
| `Security/` | `SecurityHeadersMiddleware` (strict CSP), `AccountSetupMiddleware` (photo required), permission policies, `CurrentUser`, `RateLimitOptions` and `RateLimitPolicies` (the shared limits), `PersonRateLimits`, `RateLimitShare` (a server's share of the cabinet's limits), `StrictTransportSecurityMiddleware`, `ClientAddress` |

A folder of the kernel, the platform or the host holds files or folders, never both (`Program.cs` and a layer's
`DependencyInjection.cs` aside; `FolderLayoutTests`).

## A slice

```csharp
// ODC.Modules.Communication/Chats/Commands/RenameChat/ (namespace …Chats.Commands.RenameChat), a file per type:
public sealed record RenameChatCommand(Guid ChatId, string? Title) : ICommand<Result>;   // RenameChatCommand.cs (public)

internal sealed class RenameChatHandler(ChatService chats)            // RenameChatHandler.cs: rules, EF Core, Result
    : IRequestHandler<RenameChatCommand, Result> { … }

internal sealed class RenameChatEndpoint : IEndpoint                  // RenameChatEndpoint.cs: HTTP ↔ command, nothing else
{
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/title", HandleAsync);              // + its own permission, rate limit, request size

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id, ChatTitleRequestDto title, IRequestHandler<RenameChatCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RenameChatCommand(id, title.Title), cancellationToken)).ToNoContent();
}

// ODC.Modules.Communication/Chats/Endpoints/ChatsEndpoints.cs: what the addresses of the feature share, and their list
public static void MapChats(this IEndpointRouteBuilder endpoints)
    => endpoints.MapGroup($"{ApiRoutes.Root}/chats").WithTags("Chats").RequirePermission(Permissions.Chats.Use)
        .MapEndpoint<RenameChatEndpoint>()…;                          // called by CommunicationModule.MapEndpoints
```

- **To find an endpoint**: its tag in `docs/API.md` and OpenAPI is its group (`Chats` → `ChatsEndpoints`), which lists the
  endpoint classes; each stands in its use case (`RenameChatEndpoint` → `Commands/RenameChat/`) and begins with its method and address in the
  documentation. An endpoint only turns the request into a command or a query and the result into HTTP; rules live in the
  handler. Its class keeps no state, and one nobody lists in a group fails `EndpointConventionsTests`. The root of the
  addresses, cache headers and the general rate limits come from the platform (`ApiRoutes`, `CachePolicies`,
  `RateLimitPolicies`), what one use case needs lives in its slice or its service (`ActivationCookie`). A command with two
  addresses has two endpoint classes in its folder; an address without a command (`GetSessionEndpoint`) has a folder like any other.

- A command changes something (`ICommand<T>`, under `Commands/`), a query only reads (`IQuery<T>`, under `Queries/`).
  A slice with several requests of one screen keeps them in one folder (`Queries/ListTickets/`: `ListMyTicketsQuery`,
  `ListAllTicketsQuery`, `ListTicketHandlersQuery` and their handlers). Constants a slice needs
  live on its handler (`AddSignatureHandler.AllowedClockSkew`).

- An endpoint takes the handler interface as a parameter (no dispatcher, no `ISender`): the dependency stands beside the
  address that uses it. A handler may call another slice's public request the same way (`ListNews` from the home page, the hub's
  `GetChatMemberIds`); a request of another module must come from its contracts.
- The interface resolves to `Logging(Authorization(AuditScope(DomainEvents(handler))))`:
  - `LoggingDecorator` logs the request name, the time and the error code of a failed result, and at Debug
    the request's safe values (`RequestValues`) — never its texts (they may hold passwords, codes or personal data);
  - `AuthorizationDecorator` checks `[RequirePermission(…)]` on the request type (defence in depth behind the
    endpoint's `RequirePermission`; object-level checks stay in the handler), then `[RequiresStepUp]`: a second factor
    confirmed in this sign-in within ten minutes, else 403 `step_up_required` (root `CLAUDE.md`, "Dangerous changes");
  - `AuditScopeDecorator` marks a command's scope for the audit: every save in it that changes data leaves an entry
    (root `CLAUDE.md`, "Every command is audited");
  - `DomainEventsDecorator` delivers domain events after the handler succeeded (below).
- Contracts: records; validation attributes on the primary constructor parameters (`[Required] string Email`), never
  `[property: …]`. The platform's `RequestContracts` (a filter of every endpoint, after the antiforgery token and
  U+0000) checks every bound contract of every module, nested ones too, and answers 400 `validation` with the message
  `Guard` would give (400 `bad_request` for a number that names no value of an enum); the framework's `AddValidation` is not used (its generator sees only the assembly that calls it).
  Every annotated field has a Ukrainian `[Display(Name = "…")]` (translated in the message: add it to a catalog), only
  annotations the filter knows (`IsSupported`) and no `ErrorMessage`; a `[Required]` value type is nullable (an
  identifier may stay `Guid`: an empty one counts as missing), so is every enum (left out, it would arrive as its first
  value) and every flag (left out, it would switch something off; review R4-B03, the exceptions in `FlagsLeftOut`), and a length stands only on a text or a list with a count (`Applies`; review R4-A02) — `ApiContractTests`. A limit of a contract must fit what
  the server itself issues (a token's length). Optional query values
  are nullable (one that was not sent can be told from a zero) — `PageRequest` normalizes them in
  `CurrentPage`/`CurrentPageSize` (page at most `MaxPage`). Every paged order ends with the identifier
  (`.ThenById()` on an EF query, `ThenBy(x => x.Id)` in memory), so equal keys never repeat or skip a row between
  pages. A list merged from several databases (audit, notifications) reads every row up to the end of the page in
  each, so a page past `PageRequest.MaxMergedRows` in one database or, after the first page, `MaxMergedRowsInAll` in all of them is refused (`TooFarForMerge`, 400 `page_too_far`). A filter is bound
  with `[AsParameters]`, a form with `[FromForm]`; their computed values are get-only properties or methods
  (`PhotoCropFormDto.ToCrop()`). Files are separate
  `IFormFile`/`IFormFileCollection` parameters; a larger request is allowed by `LimitRequestSize(…)` in the endpoint's `Map` (one that
  follows the settings reads them there: `SaveSignedFileEndpoint`).
- Results: return `Result`/`Result<T>` from handlers (never throw for expected failures) and turn them into HTTP with
  `ToOk`/`ToCreated`/`ToNoContent`/`ToProblem`. Problem details carry `code` (= error code); the client switches on it,
  keep codes stable; `ApiExceptionHandler` gives every unexpected exception a code too (`validation`, `bad_request`,
  `forbidden`, `concurrency` and `duplicate` 409 for a row version or a unique key another request wrote first,
  `database_busy` 503 for a database that timed out or broke off, `internal_error`). `ErrorType.TooManyRequests` → 429, `Unavailable` → 503. A `DomainException` becomes a validation
  error through `DomainErrors.RunGuardedAsync`.
- Security is on by default: every endpoint requires a signed-in user and the `X-CSRF-TOKEN` header for every
  state-changing method (`ApiEndpoints.MapModules`); an anonymous one says `.AllowAnonymous()` and must be on
  the list in `EndpointSecurityTests`. Permission checks: `.RequirePermission(Permissions.…)` on the endpoint (or its
  group) plus `[RequirePermission(…)]` on the request; a request that needs none says why with `[NoPermission("…")]`
  (`ModuleArchitectureTests` fails for a request with neither). Data visibility goes through `IAccessScope` /
  `AdministrationScope` — administration is scoped to the organizations of the admin's positions; only
  `roles.manage` is cabinet-wide (`audit.view` reads the organization's own trail; every trail needs
  `administration.all`). An account with a membership elsewhere is changed as a whole only by a platform administrator
  (`UserDirectory.CanChangeWholeAccountAsync`).
- Services (`<Feature>/Services/<Feature>Service`) are `internal sealed` classes shared by the handlers of **one** module
  (loading with access checks, mapping, file handling); a handler never calls another handler for that. Another module
  cannot even see them; it uses the module's contracts or an integration event.
- Names (`NamingConventionTests`): `…Command` / `…Query` / `…Handler` and `…Endpoint` in their use case folder, `…Endpoints` in `Endpoints`, `…Dto` for
  every type the API reads or writes, `Async` at the end of every method that returns a task, and methods named by a
  verb (`Get`, `List`, `Find`, `Create`, `Add`, `Update`, `Save`, `Delete`, `Remove`, `Set`, `Is`/`Can` for a
  question, …).

## Domain and domain events

- Entities keep their invariants: private setters, state changes through methods (`Member.SetPositions`,
  `Document.AddSignature`, `Ticket.Comment`), `DomainException` with a translated message for a broken rule. EF Core
  needs a private parameterless constructor; collections are private `List<T>` fields exposed read-only. Mapping
  (tables, lengths, indexes, `xmin`) lives in `Persistence/` configurations, never as attributes on entities.
  `Domain/` folders reference neither EF Core nor HTTP nor the pipeline nor another module (contracts aside; checked by
  `ModuleArchitectureTests`); ASP.NET Core Identity base types are the domain's own (`User : IdentityUser<Guid>`).
- A module owns its entities (`ODC.Modules.Documents/Documents/Domain`) and declares them per database in `IModule.Data`;
  entities several modules use are the platform's (`ODC.Platform/Shared/Domain`). The contexts are the units of work (no
  repositories): slices query `OrganizationDbContext` for the organization's data and `MasterDbContext` for accounts,
  catalogs and requests (root `CLAUDE.md`, "Databases"); a query never joins the two. A module reads its own entities
  with `db.Set<T>()` (the contexts keep only the platform's sets) and never another module's (it cannot name them).
  Role names, unit types and people's positions on the organization's side come from `Catalog` and `PositionDirectory`.
- **Domain events** decouple features: an entity raises one (`Raise(new TicketSubmitted(…))`) or a handler raises one
  through the scoped `DomainEvents` (`domainEvents.Raise(new ItemSeen(me, id))` for "the user saw it", or a batch of
  chat messages). `DomainEventsDecorator` takes them from the tracked entities and `DomainEvents` **after the handler
  returned a successful result** (its changes are saved) and runs every `IDomainEventHandler<T>` in the same scope;
  a failed result or an exception drops them. Only the outermost request of a scope delivers: a request a handler sends
  on its way leaves its events to the outer one, which may still fail (`DomainEventDispatcher.Depth`). The delivery runs
  after the save, so it uses the application's stopping token with a 30 s limit, not the request's (a client that went
  away still gets its notifications sent). A failing reaction is logged and never fails the request. Reactions may
  raise further events (a few rounds at most).
- Events another module reacts to are **integration events** (`IIntegrationEvent`,
  `[IntegrationEvent("module.event")]`, in the raising module's contracts or, for the platform's own, in
  `Shared/Domain`): `OutboxInterceptor` writes them into the `outbox_messages` of the database being saved in the same
  save (those raised after the last save are written by the decorator), `OutboxDelivery` delivers the request's
  messages at once — every handler in a scope of its own as the system, the bookkeeping (message state, an inbox row
  per handler) in a context of its own —, and `OutboxDispatcher` delivers what is still due after
  `OutboxMessage.Grace` (a crash, a failed handler) in the scope of the database's organization, visiting only the
  databases `OutboxSchedule` expects a due message in and sweeping all of them once a minute. So their handlers never
  use `ICurrentUser` (`OutboxTests` checks it), the event carries the actor, and a handler bears a second delivery.
  `ItemSeen` (`Notifications.Contracts`) stays in-process (a lost read mark costs nothing). docs/ARCHITECTURE.md,
  section 4, lists the events and their subscribers.
- Reactions (`EventHandlers/` of their feature): `ODC.Modules.Notifications/Notifications/EventHandlers/*` (notifications), `TicketMail` (e-mail to the handlers of
  requests), `ChatOffboarding` (a person who left the organization leaves its group chats) and the platform's
  `GuestAdmission` (the participations of people of other organizations, written only after the change that admitted
  them was saved), `DocumentCommentNotifications` (a comment, never its text) and `DocumentWebhooks` of Integrations (queues
  the deliveries of the organization's webhooks; the sending is a background service's).

## Persistence

- Schema: snake_case names, `citext` for case-insensitive text, PostgreSQL `xmin` as the concurrency token. Two
  databases. A new entity goes into its module's `Data` (or the platform's `DataPlacement`) and gets its own
  configuration class (a class configures entities of one database only). Migrations live in this project; add them
  per context:
  `dotnet ef migrations add <Name> --project src/ODC.Web --configuration Lead --context MasterDbContext --output-dir Migrations/Master`
  (and the same with `OrganizationDbContext` / `…/Organization`) with the environment variable `SkipClientBuild=true`
  (`-p:` is not passed through `dotnet ef`). Check `dotnet ef migrations has-pending-model-changes … --context <X>` for
  both after moving or renaming entities: the snapshot names entity types by their full CLR name.
- EF Core: filter before projecting into a record; .NET calls (`Texts.T`, `StoredText.Display`) only in the final
  projection. The tests run every query on PostgreSQL: a query that cannot be translated fails its test.
- Secrets at rest go through Data Protection (application `ODC`, purposes `ODC.*`); keys live in the database and are
  protected by a certificate (required in production; `DataProtection:PreviousCertificates` during a rotation) or,
  elsewhere, DPAPI. Identity changes go through `UserManager` (validators, security stamp); never write `PasswordHash`. Accounts are created without a password (`IIdentityService.CreateAsync`), resets remove it.
  A change of the request person's own account holds only while their sign-in stands (`SignInEndedException` → 401, review
  R1-A02): save it through `IIdentityService`, or call `AccountSaves.EnsureSignInStandsAsync` in the transaction of a
  statement of your own.
- Side effects after the save: domain events (notifications, mail), `IEmailOutbox` (`Enqueue` adds the message to the
  master's unit of work, so it is stored encrypted in `email_outbox` with the change; `SendAsync` stores it at once —
  either way before the request answers; sent in the background with retries; check `outbox.IsEnabled`), `IAuditLogger`.
  A concurrent write of the same unique key is a race, not a failure: `DatabaseErrors.IsUniqueViolation` / `IsRace`,
  read again and retry (`Memberships`); otherwise `DomainErrors.RunGuardedAsync` answers 409 `duplicate`. Aggregates that
  several people change carry an `xmin` row version (`Document`, `Chat`, `Ticket`, `NewsArticle`,
  `OrganizationUnit`, `Organization`): a lost update answers 409 `concurrency`, and a slice that can redo its change
  on the newest state retries (`CommentOnTicket`). Files stored for rows are deleted after a failure only when the rows
  were not saved (`ChatService.DeleteMessageFilesAsync`, `CreateDocument`): a failure after the commit keeps them. E-mails:
  `EmailLayout.InLanguage(recipient.Language, …)` so texts follow the recipient; never secrets or codes in the subject;
  addresses are never logged.

## Roles, background work and health checks

- `Hosting:Role` (`All`, `Web`, `Auth`, `Worker`; root `CLAUDE.md`, "Processes and services") is read once, by
  `ProcessRoles.Read` in `Program`. A registration that depends on it asks `services.FindProcessRole()`
  (`ServesRequests`: the cabinet; `IssuesTokens`: the sign-in; `AnswersRequests`: either; `RunsBackgroundWork`), running code injects `IProcessRole`; only the log
  reads the setting itself (`ServiceNames`).
- **An authentication server** (`Auth`) has the services of a web process (`AddWebServices`) and maps only what the modules
  give in `IModule.MapAuthEndpoints` (`/api/v1/auth`, `/api/v1/profile` but the photo, `/api/v1/sign-in-providers`), the
  health and a 404. **A web process** maps `MapEndpoints`, holds only public keys, and answers those addresses 404 with a
  throttled warning (`AuthServerAddresses`: the proxy is wrong). A new address of the sign-in outside the expressions of
  `deploy/nginx/odc.conf` fails `EndpointPlacementTests`.
- **A worker** (`AddWorkerServices`) has the handlers of every module and nothing that answers a request: no API, no
  sign-in schemes, no antiforgery, no rate limits, a request body of 0 bytes. It registers SignalR for the backplane
  alone — the type `LiveHub`, mapped nowhere, names the channels, with the web process's JSON (`ConfigureJson`) —, so
  `ILiveMessages` works there. `JwtSigningKey` throws when anything asks for it. A service that a reaction or a
  background service needs is registered for both roles (`WorkerHostTests` starts a worker).
- **A new background service** is registered where its feature is — the platform's in `AddInfrastructure`, a module's in
  its `AddServices`, the host's own in **both** `AddWebServices` and `AddWorkerServices` (`LiveSignInCheckService`), so
  every process knows the same table of places — with `AddBackgroundWork<T>(WorkPlace.…, DuringMaintenance.…)`. The place is
  `Worker` unless it keeps something of this very process: the rule is in the root `CLAUDE.md`, the exceptions in
  `BackgroundWorkTests`; whether it waits during a maintenance: "Maintenance mode" there.
- **The gate of the maintenance** (`MaintenanceMiddleware`) stands in both pipelines, a web process's and the authentication
  server's, after the sign-in and the limits and before `OrganizationMiddleware`. What the host maps itself (health, the client's
  page, `/csp-reports`) carries `WorksDuringMaintenance`, the live connection `WorksWhileReadOnly`.
- The settings of several processes are checked with the others: `SettingsValidation.OrganizationSettings` (`Servers`,
  `AuthServers`, `Processes`, the role), `JwtSettings` (the private key for who issues, public ones alone for a web process), `RealtimeSettings` (Redis with more than one process), `BrokerSettings` (a host name alone, an
  account, TLS to another machine, a readable authority), `OutboxSettings` (`Broker` needs `Broker:Host`), the
  platform's `ProcessingSettings`, `GatewaySettings` and `EuropeanValidationSettings` (https without a path, three readable files), `TelegramSettings` of Notifications (the bot's
  token or the gateway, never both).
- **Health checks** are registered where what they watch is used, tagged `HealthCheckTags.Ready`:

  | Where | Checks |
  | --- | --- |
  | every process | `databases`, `backups`, `log`, `documents-destruction`, `documents-evidence` and `documents-long-term-copies` (each of the last three asks the organizations' databases once a minute where no round of the process counted: `OrganizationAlertsHealthCheck`); with their settings `live-backplane` (`BackplaneHealthCheck`), `broker` (`BrokerHealthCheck`: not connected, or a pointer refused within the last minute), `processing` (`ProcessingHealthCheck`), `gateway` (`GatewayHealthCheck`), `validation` (`EuropeanValidationHealthCheck`) |
  | where the cabinet is served | `storage`, `antivirus` (`AntivirusHealthCheck`), `signing` |
  | where the tokens are issued | `jwt-key` |
  | a web process beside an authentication server | `auth-server` (`AuthServerHealthCheck`) |
  | where the background work runs | `storage`, `documents-integrity` |

  They degrade the readiness while the cabinet goes on working; only a master database that does not answer makes it
  Unhealthy (503). A check that cannot ask answers Degraded, it does not throw: an exception is logged as an error at
  every probe.

## Other rules

- XML documentation on every type and member (it becomes the OpenAPI document the client types are generated from;
  the generator reads the modules' documentation files, so a description keeps the indentation of its continuation
  lines). After changing an endpoint or a contract: build, run the app, regenerate `schema.d.ts` (`pnpm api:types`, or
  `openapi-typescript <file> --root-types --root-types-no-schema-prefix`) and make the client typecheck.
- Rate limits: the general ones in `Limits/` (host; root `CLAUDE.md`, "Hosting") with the numbers from `RateLimits:*`
  (`RateLimitOptions`, platform), the policies `people-search` (the pickers) and `expensive-reads` (exports, the audit
  log) per person in `AddRateLimiting()`; an endpoint that streams a file says `WithLongAnswer()` (not counted among the
  requests under way at once), one that takes more than 1 MB `LimitRequestSize(…)`; a module adds the named policies of its own endpoints in `AddServices`
  (`activation` — Identity, `eusign-proxy` — Documents, `exchange` — Integrations: ordering, confirming and fetching jobs
  per person, `RateLimits:Exchange`; the comments and views of a document — Documents; the settings and the unsubscribe link of
  notifications — Notifications; `integration-changes` — Integrations) and applies them with `RequireRateLimiting`. Its numbers are an options class of the feature
  (`Options/<Feature>RateLimitOptions`, bound to the same section `RateLimits`), its policy names stand beside its services
  (`Services/<Feature>RateLimitPolicies`).
- API keys: `WebServiceCollectionExtensions` forwards a request that presents one (`ApiKeyDefaults.IsPresented`) to the
  scheme `ApiKey` of the module Integrations. A new address is closed to keys; opening it is a line of `ApiKeySurface` with
  its scope, and needs a reason (root `CLAUDE.md`, "API keys").
- Settings: a new options class gets `AddOptions<T>().ValidateDataAnnotations().ValidateOnStart()` where it is
  registered — the platform's and the host's in `Hosting/SettingsValidation`, a module's in its `AddServices`
  (`ActivationOptions`, `SigningOptions`) — and an `IValidateOptions<T>` when a value is unsafe outside Development;
  `Program` runs the checks right after `Build()`, before migrations, seeding and operator commands. Whatever fails up to
  there is a setting: the start and a command alike name it and exit 2 (`OperatorCommands.DescribeRefusal`, review R4-W05), which
  systemd does not repeat (`StartRefusalTests`); a later failure of the start (a database that does not answer) is logged as fatal and ends with exit 1, which is repeated — never an
  exception nobody handles: that is an abort, and the system may write the memory of an aborted process to a file. The first
  line of `Program` tells Linux not to dump the process at all (`MemoryDumps` of `ODC.Processing.Core`, which the processing
  service calls too; `ODC_ALLOW_MEMORY_DUMPS=true` leaves the dumps on; security test W4A-02).
- Cookies: `__Host-Http-` prefix (RFC 10017 §6.1.3.2: set only by the server; a browser that does not know it applies the
  rules of `__Host-`), `Secure`, `HttpOnly`, `Path=/` (written out: the default is `/o/{code}` there, which a browser
  refuses; review PIPE-01, `CookieTests`), `SameSite=Strict`, never `Lax` (the owner's
  decision of 2026-12-23: the client's page is served without a sign-in and makes every request itself) — but for
  `__Host-Http-odc.sso`, which must come back with the redirect of an identity provider and opens nothing by itself, and `__Host-Http-odc.saml`
  (`None`), which must come with the form the page of a SAML provider posts and opens nothing either; token cookies are written only by the JWT handler / sign-in
  manager, the activation cookie by the endpoints of the activation (`ActivationCookie`).
- Messages: Ukrainian `Texts.T("…")` with a literal key; English in `src/ODC.Platform/Shared/Localization/en/*.json`
  (the file names still follow the former projects: `domain`, `application`, `infrastructure`, `web`, `common`). Guard
  field names (`Guard.Text(value, max, "Назва")`) are translated too. A new permission: `Permissions` module class
  (shared kernel), system role seeding, the client (`shared/session`, `moduleNames`) and the manual. A new audit event:
  `AuditActions` + the client (`auditActionNames`).
- Logging: `[LoggerMessage]` partial methods.
- `UserSecretsId` is `odc-web-3b8f9c52-…`; the user's secrets live under that id (changing it loses them).
