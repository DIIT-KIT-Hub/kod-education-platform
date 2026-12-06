# CLAUDE.md — src/Modules (the modules and their contracts)

Two kinds of projects (docs/ARCHITECTURE.md):

- `ODC.Modules.<Module>` (6: Organizations, People, Identity, Communication, Documents, Notifications) — the
  implementation of a module: `<Module>Module.cs` and its features (slices in `Commands/` and `Queries/`, `Dtos/`,
  `Services/`, `Domain/`, `Persistence/`). The rules of slices, entities and persistence are in `src/ODC.Web/CLAUDE.md`.
- `ODC.Modules.<Module>.Contracts` (one per module) — what other modules (and the host) may use of a module.

Namespaces are the assembly's name followed by the folders (`ODC.Modules.Communication.News.Discussion`,
`ODC.Modules.Documents.Contracts`).

## A module project

- References `src/ODC.Platform` and the contracts of the modules it uses — never another module
  (`ModuleArchitectureTests.Every_project_references_only_what_its_layer_may_use` and
  `Every_assembly_uses_only_what_its_layer_may_use`). The compiler refuses the rest; a new dependency on a module is a
  new `ProjectReference` to its `Contracts` (and an arrow in docs/ARCHITECTURE.md).
- Imports `src/ODC.Server.props` (ASP.NET Core and the web SDK's global usings). Packages only it needs go into its
  project (`ClosedXML` and `CsvHelper` in People, `QRCoder` in Identity; `AllowUnsafeBlocks` in Documents for the IIT
  library); the rest comes with the platform.
- `<Module>Module : IModule` (public, the one type the host names:
  `ModuleArchitectureTests.The_host_takes_a_module_only_through_its_module_class`) registers its services, the
  implementations of its contracts and of the platform's ports, its options with their validation, its background
  services, its seed and its rate limit policies (`AddServices`), declares its entities per database (`Data`:
  `ModuleData`) and maps the endpoints that are not slices of the `/api/v1` group (`MapEndpoints`: Documents' signing
  relay and trust list, Communication's media endpoints). The host lists it in `ApplicationModules.All` in the order of
  the dependencies; handlers, endpoints and EF configurations are found in its assembly (`ModuleCatalog`).
- Reads and writes its entities with `db.Set<T>()` (the contexts keep only the platform's sets; an extension property
  cannot appear in a query's expression tree). Another module's entities cannot be named.
- Its internals are visible to the tests only (`ModuleArchitectureTests.Only_the_tests_see_the_internals_of_a_server_assembly`).

## A contract project

Holds what other modules may use, and nothing else:

- interfaces of facts (`IDocumentFacts`, `ICommunicationFacts`, `ITicketFacts`, `IOrganizationContent` — implemented by
  the modules whose content an organization's card counts), implemented inside a module and registered by its `IModule`;
- the records they answer (`DocumentSigningFactsDto`, `ChatMessageFactsDto`, `NewsReplyFactsDto`, `TicketFactsDto`,
  `ContentCountDto`, `NewsListItemDto`, …), the enums several modules share (`TicketStatus`, `NewsCategory`,
  `DocumentSigningStage`) and shared names (`ContentKinds`);
- requests other modules send (`ListUnitOptionsQuery`, `ListNewsQuery`, `GetChatMemberIdsQuery`; their handlers are
  in the module);
- the events the module raises: integration events (`IIntegrationEvent` + `[IntegrationEvent("module.event")]`: they go
  through the outbox; a change of shape is a new name) and the in-process `ItemSeen` of Notifications.

`ODC.Modules.Identity.Contracts` is empty: no other module needs anything of Identity (the current user is the
platform's). Keep it: a new contract of Identity goes there.

Rules:

- **Only the shared kernel is referenced** — no other project, no package — so a contract cannot reach the module's
  insides or another module.
- **Records, never entities**; nothing with EF Core, HTTP or the pipeline.
- A new contract type: add it here, implement it in the module, register it in `<Module>Module.AddServices`.

StyleCop, analyzers and XML documentation as everywhere (`Directory.Build.props`); a new project goes into
`OrganizationalDocumentsCabinet.slnx` and the references of the projects that use it (a module: the host's
`ODC.Web.csproj` and `ApplicationModules`, with its contracts project next to it; `ModuleArchitectureTests` learns its
layer from its name).
