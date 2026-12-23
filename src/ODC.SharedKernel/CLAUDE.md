# CLAUDE.md — ODC.SharedKernel

The shared kernel of the modular monolith (docs/ARCHITECTURE.md): the vocabulary every server project and every module's
contracts may use, and what depends on nothing of the cabinet. Namespaces follow the folders (`ODC.SharedKernel.Domain`,
`.Results`, `.Events`, `.Messaging`, `.Security`, `.Access`, `.Localization`, `.Dtos`, `.Paging`, `.Media`); the root holds no
file (`FolderLayoutTests`).

| Folder | What lives there |
| --- | --- |
| `Domain/` | `Entity` (Guid v7 `Id`, `Raise`, `TakeDomainEvents` / `TakeIntegrationEvents`), `AuditableEntity`, `IAuditable`, `Guard`, `DomainException`, `Backoff` (`Doubling`: a pause that doubles each round up to a limit, saturating instead of overflowing) |
| `Results/` | `Result` / `Result<T>` / `Error` / `ErrorType` / `IOutcome` |
| `Events/` | `IDomainEvent`, `IIntegrationEvent` + `[IntegrationEvent("module.event")]` |
| `Messaging/` | the request markers `IRequest<T>`, `ICommand<T>`, `IQuery<T>` (the pipeline, the handlers and the decorators are the platform's) |
| `Security/` | `[RequirePermission]` (an `AuthorizeAttribute` with the policy prefix `perm:`) and `[NoPermission("why")]`: every request type carries one; `[RequiresStepUp]`: a command that also needs a recent second factor |
| `Access/` | the permission catalog (`Permissions` with a class per `AppModule`, `PermissionDefinition`; its `PermissionDto` is in `Dtos/`): contracts name permissions, the platform checks them |
| `Localization/` | `Texts` (the lookup of the interface translations: it reads the `odc-i18n:` resources of every loaded assembly) and `Languages`; the catalogs (`src/ODC.Platform/Shared/Localization/en/*.json`) and the culture provider are the platform's |
| `Dtos/`, `Paging/`, `Media/` | small records several modules' contracts carry (`UserRefDto`, `UnitRefDto`, `UnitOptionDto`, `PositionDto`, `PermissionDto`, …), `PageRequest` / `PagedResult<T>`, `MediaUrls` (the `/media/{id}` addresses) |

Rules:

- **No reference to another project of the cabinet and no package**
  (`ModuleArchitectureTests.Every_project_references_only_what_its_layer_may_use`). The framework reference to ASP.NET
  Core is there only for `AuthorizeAttribute` and `BindNever`; a type that needs EF Core, the request or a service
  belongs to the platform (`DomainErrors`, `ICurrentUser`).
- Nothing a single module owns: an event, a request or a value of a module lives in that module's contracts.
- The same StyleCop, analyzers and XML documentation rules as everywhere (`Directory.Build.props`); a `Texts.T(…)`
  literal here needs its English translation in the platform's `Shared/Localization/en/*.json` too (`LocalizationTests`
  scans every server project).
