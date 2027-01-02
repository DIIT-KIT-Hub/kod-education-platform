# CLAUDE.md — src/Modules (the modules and their contracts)

Two kinds of projects (docs/ARCHITECTURE.md):

- `ODC.Modules.<Module>` (7: Organizations, People, Identity, Communication, Documents, Notifications, Integrations) — the
  implementation of a module: `<Module>Module.cs`, its feature folders and `PublicApi/` (below). The rules of slices,
  entities and persistence are in `src/ODC.Web/CLAUDE.md`.
- `ODC.Modules.<Module>.Contracts` (one per module) — what other modules (and the host) may use of a module.

Namespaces are the assembly's name followed by the folders (`ODC.Modules.Communication.News.Discussion.Services`,
`ODC.Modules.Documents.Contracts.Events`).

## Folders (ADR 0005, `FolderLayoutTests`)

- The root of a module holds `<Module>Module.cs`, its feature folders and `PublicApi/` (the implementations of its
  contracts' interfaces: `DocumentFacts`, `CommunicationFacts`, `TicketFactsReader`). The main feature has a folder of
  its own like the others: `Documents/Documents`, `Notifications/Notifications`, `Organizations/Organizations`.
- A feature folder holds only:
  - `Commands/<UseCase>/` and `Queries/<UseCase>/`: a slice: its request, its handler, its address (`<UseCase>Endpoint`) and
    the types only it uses (its request and response DTOs, `SendChatMessage`);
  - `Dtos/`: types several slices or a service share, enums of filters included;
  - `Domain/`: entities, their values and domain events;
  - `Persistence/`: EF Core configurations, `*Data` sets, the seed;
  - `Services/`: logic its handlers share, interfaces, background services;
  - `EventHandlers/`: `IDomainEventHandler<T>` reactions;
  - `Endpoints/`: the groups of the feature's addresses (`ChatsEndpoints`, `UsersEndpoints` with `UserImportsEndpoints` and
    `UserExportsEndpoints`): the shared beginning of the address, the tag, the shared permission and the list of the endpoints;
  - `Options/`: options classes;
  - sub-features laid out the same way (`News/Discussion`, `Auth/Activation`, `Structure/Units`).

  A loose file in a feature folder or a folder inside a folder of one kind fails the test.
- A contracts project groups its types: `Dtos/` (with the contract's enums and constants), `Events/`, `Queries/`,
  `Services/`.

## A module project

- References `src/ODC.Platform` and the contracts of the modules it uses — never another module
  (`ModuleArchitectureTests.Every_project_references_only_what_its_layer_may_use` and
  `Every_assembly_uses_only_what_its_layer_may_use`). The compiler refuses the rest; a new dependency on a module is a
  new `ProjectReference` to its `Contracts` (and an arrow in docs/ARCHITECTURE.md).
- Imports `src/ODC.Server.props` (ASP.NET Core and the web SDK's global usings). Packages only it needs go into its
  project (`QRCoder` in Identity and Documents; `AllowUnsafeBlocks` in Documents for the IIT library); the rest comes with
  the platform.
- **An export makes no file itself, and no request answers with one**: its endpoint orders a job (`IReportDesk.OrderAsync`, 202), registered with
  `AddReportJob<TQuery>(kind)`, so the query holds plain values alone. Its handler gives `ReportExports.MakeAsync` the way to read a part
  of the rows (`RowRange`, a stable order) and what the table is: a `ReportTable` of typed values, the filters in words as facts
  (`ReportFactList`: never a searched text or a taxpayer number). There is no limit of rows. A refusal the person should hear at once is an
  `IReportOrderCheck<TQuery>`. A printed sheet is a `ReportPaper` read by the very classes its page reads (`Documents/PrintedForms`,
  `PrintAcquaintanceSheet`) and says no more than the page does; its `GET` with `inline=true` only shows it for printing.
- **An import is a job** (`IImportJob`, `AddImportJob`; `ImportUsers`, `ImportCounterparties`): a command of the module run
  twice by the worker — the check, then `apply` — as the person who ordered it. It reads the file with `ITableReader`,
  reports problems per row, saves all at once and bears a second run; it has no upload address of its own.
- `<Module>Module : IModule` (public, the one type the host names:
  `ModuleArchitectureTests.The_host_takes_a_module_only_through_its_module_class`) registers its services, the
  implementations of its contracts and of the platform's ports, its options with their validation, its background
  services, its seed and its rate limit policies (`AddServices`), declares its entities per database (`Data`:
  `ModuleData`, which also says what the platform must know of them without naming them: rows that are only added —
  `AppendOnly` —, rows that are somebody's work — `Work` — and the storage categories of the platform's files) and maps its
  groups of endpoints (`MapEndpoints`). The host lists it in `ApplicationModules.All` in the order of
  the dependencies; handlers and EF configurations are found in its assembly (`ModuleCatalog`), endpoints are listed by hand.
- Reads and writes its entities with `db.Set<T>()` (the contexts keep only the platform's sets; an extension property
  cannot appear in a query's expression tree). Another module's entities cannot be named.
- **Background work declares its place and what it does during a maintenance** in `AddServices`:
  `AddBackgroundWork<T>(WorkPlace.Worker, DuringMaintenance.Pauses)`, or `Web` / `Every`
  when it keeps something of this very process (root `CLAUDE.md`, "Processes and services"; `BackgroundWorkTests`), and
  `Continues` when it finishes what is already saved ("Maintenance mode"). A
  health check of such work is registered only where it runs (`services.FindProcessRole().RunsBackgroundWork`:
  `CaseFileServices`), one of what the requests use only where they are answered (`DocumentsModule`). One that reads its
  answer from the databases may stand in every process, so a stopped worker does not hide it (`PreservationServices`:
  `OrganizationAlertsHealthCheck`).
- **A reaction may run in another process than the request that raised its event**, and later. It takes what it needs
  from the event and the database: no singleton the request filled, no file under a temporary folder, no `HttpContext`.
  A cache or a queue of a module that another process must notice publishes a signal after the commit (`ISignals`:
  `WebhookSchedule`, `DocumentIndexQueue`, `DestructionSignal`), and its service still looks by itself in its own round.
- **An endpoint is refused during a maintenance unless it says why not**: a read sent by POST (a search; an export writes a job, so it is refused) or a mark of
  what was read adds `.WorksWhileReadOnly("why")` in its `Map` (`MaintenanceSurfaceTests`).
- **Strangers' bytes are not parsed by a new native library here**: such work goes to the processing service
  (`services/processing`), like `RemoteDocumentConverter` beside `LibreOfficeConverter` (`IDocumentConverter`), or
  `RemoteTextRecognizer` (`ITextRecognizer`), which has no counterpart in this process.
- **A constant stands beside the only code that uses it** and goes up only when several at that level do: a limit of one use
  case in its slice (`ListChatsHandler.MaxChats`), of a feature in its `Domain` or `Services`
  (`Attachments/Services/AttachmentRules`, `DocumentFileRules`, `DeadlineRules`, `NumberTemplates`, `Oids`), the length of a column on its entity
  (`…MaxLength`, used by the EF configuration and the contract), an error code several slices answer on what refuses
  (`TaxNumber.TakenCode`, `EmailCodeRefusal`). A closed set of values is an enum (`SignInStep`, `ContentKind`), stored and sent by
  its name; an open vocabulary or a name that is part of a contract — permissions, audit events, claim types, policies —
  stays a constant.
- The module Documents, by folder (what each promises in full: the root `CLAUDE.md`, "Security invariants"):

  | Folder | In one line |
  | --- | --- |
  | `Documents/` `Register`, `History`, `Views`, `Comments`, `Deadlines`, `Links`, `Verification` | what stands around a document |
  | `Documents/Packages` | a document with annexes moves as one: through `DocumentPackage` |
  | `Documents/External` | a person without an account signs by an invitation; only `ExternalSurface` is open to them |
  | `Documents/Seals` | the organization's seal, a step of its own role |
  | `Documents/Import` | files signed elsewhere, with verdicts of their own |
  | `Documents/Contracts`, `Counterparties` | a contract's terms and reminders; records of the other side |
  | `Documents/Reassignment`, `Substitution`, `SignerGroups` | who acts instead of whom: `RouteActing` |
  | `Documents/Search` | the texts of files, by their SHA-256, within `DocumentVisibility`; the forms of a word are added to the query (`SearchTerms`) |
  | `Documents/Capture` | proposals for a card read from its file by rules, and checks that only warn; stores nothing |
  | `DocumentTypes`, `Packs`, `SavedRoutes` | what the organization prepares for its authors |
  | `Templates`, `Composition` | files the server makes: `AwaitsFile` until composed |
  | `Letterheads` | what a text of the editor is printed on, by its type |
  | `Registration` | journals and indexes without gaps |
  | `Documents/Annulment` | an act the parties sign ends a completed document: `RegistrationCompletion.SaveAsync` (or `AnnulmentOutcome`) on every path that ends a route |
  | `Deals` | deal rooms: documents opened to members and guests for reading (`DealRoomGround`), a chat through `IRoomChats`, offered files, a timeline |
  | `Appeals` | citizens' appeals: legal deadlines, returns and extensions, `AppealReader`, `AppealDuties` for the menu, the applicant erased |
  | `Resolutions`, `Acquaintance` | tasks after a document; who has read it |
  | `CaseFiles` | cases, retention, holds, destruction by three people, the check of the kept files |
  | `CaseFiles/Preservation` | evidence records of closed cases (RFC 4998): `EvidenceFiles` says what they cover |
  | `CaseFiles/Preservation/Copies` | renewed copies of signed files of closed cases; a format is an `ILongTermCopyBuilder` |
  | `Signing`, `Home` | the verifier, the relay, the trust list and the signing tool; the home page |

- Other modules by their newer features: Identity `Auth/Sso` (sign-in through an organization's provider), `Auth/Saml` (through a SAML 2.0 one: the same rules, another message) and `Auth/Ldap` (with a directory's password), Notifications `Push` and
  `Telegram` (channels that quote nothing; Telegram is reached through `ITelegramTransport` alone, by this process or by the gateway `services/gateway`), Integrations `Mcp` (reads through `IDocumentReader` only) and
  `Scim` (writes accounts through `IAccountProvisioning` of People only; its token opens `/api/v1/scim/v2` alone), Organizations the page of
  the backups.
- A new read of a document's type, fields or tags asks what the reader was sent (`SentVersion`), like its texts.
- Its internals are visible to the tests only (`ModuleArchitectureTests.Only_the_tests_see_the_internals_of_a_server_assembly`).

## A contract project

Holds what other modules may use, and nothing else:

- interfaces of facts (`IDocumentFacts`, `IRouteFacts`, `IAcquaintanceFacts`, `IResolutionFacts`, `IContractFacts`, `IAppealFacts`, `IDealRoomFacts`, `ICommunicationFacts`, `INewsFacts`, `ITicketFacts`, `IOrganizationContent` — implemented by
  the modules whose content an organization's card counts), implemented inside a module and registered by its `IModule`;
- the records they answer (`DocumentSigningFactsDto`, `ChatMessageFactsDto`, `NewsReplyFactsDto`, `TicketFactsDto`,
  `ContentCountDto`, `NewsListItemDto`, …), the enums several modules share (`TicketStatus`,
  `DocumentSigningStage`, `ContentKind`);
- `IDocumentReader`: the module's own queries run as the current person, answered in records made for a program (MCP);
- requests other modules send (`ListNewsQuery`, `GetChatMemberIdsQuery`; their handlers are
  in the module);
- the events the module raises: integration events (`IIntegrationEvent` + `[IntegrationEvent("module.event")]`: they go
  through the outbox; a change of shape is a new name) and the in-process `ItemSeen` of Notifications (its `ItemDeleted`, `ContentDeleted` and `ItemWithheld`, raised by the module that deletes or withholds something, go
  through the outbox).

`ODC.Modules.Identity.Contracts` and `ODC.Modules.Integrations.Contracts` are empty: no other module needs anything of
Identity (the current user is the platform's) or of Integrations. Keep them: a new contract of either goes there.

Rules:

- **Only the shared kernel is referenced** — no other project, no package — so a contract cannot reach the module's
  insides or another module.
- **Records, never entities**; nothing with EF Core, HTTP or the pipeline.
- A new contract type: add it here, implement it in the module, register it in `<Module>Module.AddServices`.

StyleCop, analyzers and XML documentation as everywhere (`Directory.Build.props`); a new project goes into
`OrganizationalDocumentsCabinet.slnx` and the references of the projects that use it (a module: the host's
`ODC.Web.csproj` and `ApplicationModules`, with its contracts project next to it; `ModuleArchitectureTests` learns its
layer from its name).
