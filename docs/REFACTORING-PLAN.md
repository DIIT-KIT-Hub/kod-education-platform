# План: CQRS по папках, імена, детальні логи й аудит «до / після», одна міграція

Запит (2026-12-06): CQRS + власний медіатор, як у LMS, + Result; детальні логи; аудит змін у детальному форматі (сутність
до і після); `Dto` в кінці імен DTO; усе по папках, як вимагає CQRS; спільна логіка обробників — у звичайних сервісах;
`Async` у кінці кожного асинхронного методу; зрозумілі імена методів (Get, List, Create/Add, Update, Save, Delete, …);
наприкінці — одна міграція `InitialCreate` на кожну базу, старі бази `odc` видалити. Кожен крок — коміт і пуш, позначка
тут.

## 0. Що вже є (порівняно з LMS)

Медіатор уже власний і такий самий, як у LMS (`src/ODC.Platform/Messaging` ≡ `Knowledge.Platform/Messaging`):
`IRequestHandler<TRequest, TResponse>` впроваджується напряму, декоратори
`Logging(Authorization(DomainEvents(handler)))`, маркери `ICommand<T>` / `IQuery<T>`, `Result` / `Result<T>` / `Error`
у `ODC.SharedKernel`, доменні й інтеграційні події, transactional outbox. MediatR немає. Тож етап 1 — не новий медіатор,
а розкладка CQRS, імена та правила, які це закріплюють.

Знахідки сканування (2026-12-06): 392 файли C# у модулях; слайс = один статичний клас (`GetDocument`) з вкладеними
`Query`/`Command`, `Handler`, `Endpoint`; 110 записів-відповідей без суфікса (`DocumentDetails`, `TicketListItem`,
`LoginResponse`, `*Facts` у контрактах); 8 асинхронних методів без `Async`; «столи» (`DocumentDesk`, `TicketDesk`,
`NewsDesk`, `ChatRoom`) — спільна логіка обробників під неусталеними іменами. Аудит пише `Action`, `EntityType`,
`EntityId` і текст `Details` вручну (`IAuditLogger.Add`, 32 виклики в модулях): значень «до» і «після» немає.

## 1. Дослідження (зроблено)

- Вертикальні слайси + CQRS: кожна команда й запит — окремий слайс у папці свого сценарію; поділ на `Commands` і
  `Queries` усередині фічі; DTO окремо від домену; спільне — у сервісах фічі
  ([Milan Jovanović: vertical slices + CQRS](https://milanjovanovic.tech/blog/combining-vertical-slices-cqrs),
  [feature folders](https://milanjovanovic.tech/blog/feature-folders-dotnet),
  [Telerik: VSA в ASP.NET Core](https://www.telerik.com/blogs/practicing-vertical-slice-architecture-aspnet-core),
  [Anton Martyniuk: як структурувати VSA](https://dev.to/antonmartyniuk/vertical-slice-architecture-the-best-ways-to-structure-your-project-3p2c)).
- Аудит змін: `SaveChangesInterceptor` читає `ChangeTracker` і пише знімок старих і нових значень у JSON; Added — «до»
  порожнє, Modified — лише змінені властивості, Deleted — «після» порожнє; ключі, які генерує база, читати після збереження;
  масові операції (`ExecuteUpdate`/`ExecuteDelete`) інтерсептор не бачить
  ([Milan Jovanović: audit logging з інтерсепторами](https://milanjovanovic.tech/blog/audit-logging-ef-core),
  [Microsoft: interceptors](https://learn.microsoft.com/ef/core/logging-events-diagnostics/interceptors),
  [codewithmukesh: audit trail](https://codewithmukesh.com/blog/audit-trail-implementation-in-aspnet-core),
  [oneuptime: audit logs з інтерсепторами](https://oneuptime.com/blog/post/2026-01-25-audit-logs-ef-core-interceptors/view)).
- Чутливі дані: за замовчуванням знімок містить усе (хеші паролів, ключі, особисті дані) — потрібні виключення й
  маскування за атрибутом (`[AuditIgnore]` / `[AuditMask]`, як в AuditTrail.Core), у логах — політика деструктуризації
  Serilog ([AuditTrail.Core](https://www.nuget.org/packages/AuditTrail.Core),
  [Serilog.Enrichers.Sensitive](https://github.com/serilog-contrib/Serilog.Enrichers.Sensitive)).

## 2. Цільова розкладка

```
ODC.Modules.<Module>/<Feature>/
  Commands/<UseCase>/<UseCase>Command.cs      record : ICommand<Result<…>> (+ атрибут дозволу)
                     <UseCase>Handler.cs      internal sealed class : IRequestHandler<…>
                     <UseCase>Endpoint.cs     internal sealed class : IEndpoint (+ форми запиту: …Form / …Request)
  Queries/<UseCase>/<UseCase>Query.cs, …Handler.cs, …Endpoint.cs
  Dtos/<Name>Dto.cs                           усе, що віддає API або контракт (records)
  Services/<Feature>Service.cs                спільна логіка обробників (колишні Desk/Room), …Service за призначенням
  Domain/, Persistence/                       як були (сутності, події, конфігурації EF)
```

Правила, які закріплюють тести архітектури (`ModuleArchitectureTests`, нові тести імен):

- запит `…Command` / `…Query` лежить у `Commands/` / `Queries/`, обробник — `…Handler`, ендпоінт — `…Endpoint`;
- кожен публічний record, що повертає ендпоінт або контракт, закінчується на `Dto` (події — ні: `DocumentSigningProgressed`
  лишається подією; тіла запитів — `…Request` / `…Form`);
- кожен метод, що повертає `Task` / `ValueTask`, закінчується на `Async` (крім `HandleAsync` інтерфейсу — він уже так);
- методи сервісів починаються з дієслова зі списку (Get, List, Find, Create, Add, Update, Save, Delete, Remove, Change,
  Set, Check, Ensure, Send, Build, Map, …), без «хаос-імен».

Клієнт: OpenAPI бере імена схем з типів, тож `Schemas["DocumentDetails"]` стає `Schemas["DocumentDetailsDto"]` —
перегенерувати `schema.d.ts` і замінити імена в клієнті (скриптом), тести клієнта мають зловити пропуск на `tsc`.

## 3. Етапи

| # | Етап | Стан |
| --- | --- | --- |
| R1 | План і дослідження (цей файл) | ✅ |
| R2 | Інструмент розкладки (Roslyn, у scratchpad): з кожного слайса — `Command`/`Query`, `Handler`, `Endpoint` окремими файлами в `Commands/`/`Queries/<UseCase>/`, перейменування вкладених типів у `<UseCase>Command` тощо; виправлення посилань у модулях, хості й тестах | ✅ |
| R3 | Розкладка модулів по одному: Organizations, People, Identity, Documents, Communication, Notifications (+ платформа: її слайсів немає, лише сервіси) — збірка, юніт- та інтеграційні тести після кожного | ✅ |
| R4 | `Dto` у кінці імен (сервер, контракти, `schema.d.ts`, клієнт), DTO фічі — у її папці `Dtos/`; тест імен (`NamingConventionTests`), знімок OpenAPI | ✅ |
| R5 | Сервіси замість «столів» (`DocumentDesk` → `DocumentService` тощо, у `<Feature>/Services/`), ~150 імен методів (дієслова, `Async`; Roslyn-перейменування з усіма посиланнями); тест `Async` | ✅ |
| R6 | Детальні логи: `LoggingDecorator` — scope запиту (назва, команда/запит, користувач, організація), безпечні значення запиту (`RequestValues`: ідентифікатори, числа, прапорці, розміри списків — без тексту), тривалість, тип і код помилки, рівень за наслідком; доставка доменних подій (Debug); тести | ✅ |
| R7 | Аудит «до / після»: `AuditEntry.Changes` (jsonb) — кожна сутність, яку дія додала, змінила чи видалила, цілком до й після зі списком змінених полів, з `PendingAuditInterceptor` обох баз; `[AuditIgnore]`/`[AuditMask]` для секретів; `AuditChangeDto` в API журналу, діалог «Зміни» на сторінці аудиту, посібник; трансформер OpenAPI для nullable-значень словників; тести (`AuditChangesTests`, інтеграційний, клієнт) | ✅ |
| R8 | Одна міграція `InitialCreate` на кожен контекст (старі видалити), видалити старі бази `odc` і `odc_org_*` з їхніми ролями; перевірка старту з нуля, `has-pending-model-changes` | ✅ |
| R9 | Документи (`CLAUDE.md` усіх проєктів, `docs/ARCHITECTURE.md`, ADR про розкладку й аудит), видалити цей план | ⬜ |

Після кожного етапу: збірка без попереджень, юніт- й інтеграційні тести, для клієнта typecheck/lint/test/build, коміт і
пуш у `KOD/full-refactoring`.
