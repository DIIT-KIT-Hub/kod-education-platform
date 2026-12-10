# Архітектура: модульний моноліт

Стан на 2026-12-06: модульний моноліт збудовано за взірцем LMS (`military-faculty-lms`); код усередині модулів
розкладено за CQRS (розділ 6), запити мають детальний журнал, а аудит — записи «до / після». Рішення й причини — в
[ADR](adr/). Подробиці коду — у `CLAUDE.md` кожного проєкту.

## 1. Одним абзацом

Кабінет — **один процес**. Сервер поділено на **6 модулів** (бізнес-можливостей), **платформу** й **хост**, і кожен
модуль — окрема збірка. Межі тримає компілятор:
- модуль посилається лише на платформу й `Contracts` модулів, тож чужих типів, сутностей і наборів просто не бачить;
- платформа не посилається на жоден модуль: модулі приносять свої сутності, служби, засів і кінцеві точки через
  `IModule`;
- події між модулями йдуть через **transactional outbox**: записуються разом зі зміною й доставляються щонайменше
  один раз кожному обробнику.

База даних на організацію, REST API, SignalR і клієнт від цього не змінилися.

## 2. Проєкти

| Проєкт | Що в ньому | На що посилається |
| --- | --- | --- |
| `src/ODC.SharedKernel` | `Entity`, `AuditableEntity`, `Result`/`Error`, `Guard`, доменні й інтеграційні події, маркери запитів (`IRequest`/`ICommand`/`IQuery`), атрибути й каталог дозволів (`Permissions`, `[RequirePermission]`, `[NoPermission]`), переклади `Texts`/`Languages`, моделі, сторінки, адреси зображень `MediaUrls` | ні на що свого (BCL і фреймворк ASP.NET Core — лише заради `AuthorizeAttribute` і `BindNever`) |
| `src/Modules/ODC.Modules.<Module>.Contracts` (6) | інтерфейси фактів, запити, записи, інтеграційні події модуля | лише ядро |
| `src/ODC.Platform` | конвеєр (`Messaging`), правила API (`Endpoints`), безпека, контексти EF і тенантність, ідентичність і токени, файли, медіа, пошта, аудит, outbox, сутності платформи (`Shared/Domain`), спільні служби (`Shared`), `IModule`, `ModuleData`, `ModuleCatalog`, `IModuleSeed`, старт баз (`DatabaseInitializer`), переклади (`Shared/Localization/en`) | ядро |
| `src/Modules/ODC.Modules.<Module>` (6) | реалізація модуля: слайси, сутності, конфігурації EF, реакції, засів, реєстрація (`<Module>Module`) | платформа й контракти модулів, якими він користується |
| `src/ODC.Web` | хост: `Program`, конвеєр ASP.NET Core і SPA (`Hosting`), SignalR (`Realtime`), склад модулів (`Composition/ApplicationModules` — у порядку залежностей), міграції обох баз, нативні модулі IIT, бібліотека підпису в `wwwroot` | платформа й усі модулі |
| `src/ODC.Client` | React SPA, розрізана за функціями так само | — |

Спільне для платформи й модулів (ASP.NET Core і глобальні `using` веб-SDK) — `src/ODC.Server.props`. **Простір імен —
назва збірки й далі тек** (`ODC.Modules.Communication.Chats`, `ODC.Platform.Infrastructure.Tenancy`). **Внутрішнє будь-якої
збірки бачать лише тести** (`InternalsVisibleTo`): хост складає модулі через їхній публічний `IModule` (служби, сутності,
засів, власні кінцеві точки поза групою `/api/v1` — `MapEndpoints`) і публічні типи платформи; те, що потрібно модулям
чи хосту (`Catalog`, `PositionDirectory`, `MediaLibrary`, `OrganizationProvisioning`, проміжне ПЗ безпеки, обробники
автентифікації, …), публічне. Політики обмеження частоти своїх кінцевих точок модуль додає сам (`activation`,
`eusign-proxy`). Живі повідомлення модулі шлють через порт платформи `ILiveMessages`, який хост реалізує хабом SignalR;
хаб типів модулів не знає (сигнал «друкує» питає контракт `GetChatMemberIds`).

## 3. Модулі

| Модуль | Що входить | База | Контракти для інших |
| --- | --- | --- | --- |
| **Organizations** | адміністрування організацій: список, картка, призупинення, відновлення, видалення, ротація паролів | master | `IOrganizationContent` (лічильники вмісту; реалізують Documents і Communication) |
| **People** | структура (підрозділи, типи), користувачі (+ імпорт і експорт), ролі, каталог дозволів, журнал аудиту, `UserDirectory` | master + org | `ListUnitOptions` (дерево підрозділів для фільтрів), подія `people.left-organization` |
| **Identity** | вхід, 2FA, активація (`ActivationChallenge`, `ActivationCleanupService`), мова, сесії, профіль, фото, коди відновлення | master | — (поточний користувач — платформа; `Identity.Contracts` порожній, доки іншим щось не знадобиться) |
| **Documents** | документи й маршрути підпису, перевірка підписів (`DocumentSignatureVerifier`, IIT), підписані файли інструмента підпису (з квотами), проксі EUSign, список довірених, головна сторінка | org | `IDocumentFacts`, подія `documents.signing-progressed` |
| **Communication** | чати (+ `ChatOffboarding`), новини (+ обговорення, індекс новин усього кабінету, `NewsSeed`, `NewsRemoval`), звернення (+ `TicketMail`), зображення новин | org + master | `ICommunicationFacts`, `ITicketFacts`, `ListNews`, `GetChatMemberIds`, події `communication.*` |
| **Notifications** | сповіщення, реакції на події, `Notifier`, `NotificationInbox`, живі повідомлення сповіщень | org | доменна подія `ItemSeen` (річ побачено) |

```mermaid
flowchart TB
    Organizations["Organizations<br/>реєстр і життя організацій"]
    People["People<br/>структура, користувачі,<br/>ролі, аудит"]
    Identity["Identity<br/>вхід, 2FA, активація,<br/>профіль"]
    Documents["Documents<br/>документи, підписи,<br/>головна"]
    Communication["Communication<br/>чати, новини, звернення"]
    Notifications["Notifications<br/>сповіщення"]

    Communication -->|ListUnitOptions| People
    Communication -->|ItemSeen| Notifications
    Documents -->|ListNews| Communication
    Documents -->|ItemSeen| Notifications
    Notifications -->|ICommunicationFacts, ITicketFacts| Communication
    Notifications -->|IDocumentFacts| Documents
    Documents -.->|IOrganizationContent| Organizations
    Communication -.->|IOrganizationContent| Organizations
```

Суцільна стрілка — читання чи синхронна дія через контракт постачальника (стрілки збігаються з посиланнями проєктів на
`Contracts`). Пунктир — модуль реалізує контракт іншого: картка організації питає лічильники в усіх реалізацій
`IOrganizationContent` у scope цієї організації.

## 4. Події між модулями

```mermaid
flowchart LR
    Documents -- "documents.signing-progressed" --> OB[(outbox_messages)]
    Communication -- "communication.chat-messages-posted<br/>communication.news-comment-posted<br/>communication.ticket-*" --> OB
    People -- "people.left-organization" --> OB
    P["платформа: ExternalParticipants"] -- "organizations.guests-admitted" --> OB
    OB --> D["OutboxDelivery /<br/>OutboxDispatcher"]
    D --> Notifications
    D --> TM["Communication: TicketMail,<br/>ChatOffboarding"]
    D --> GA["платформа: GuestAdmission"]
```

- **Запис.** Подія, на яку реагує інший модуль, — інтеграційна (`IIntegrationEvent` +
  `[IntegrationEvent("module.event")]`). `OutboxInterceptor` пише її в `outbox_messages` тієї бази, яку зберігають
  (база організації або master для звернень), у тому самому збереженні. Подію, піднято після останнього збереження,
  `DomainEventsDecorator` пише окремим збереженням одразу після успішного запиту. Події однієї зміни йдуть у порядку
  `IntegrationEventOrder`: `[IntegrationEvent(First = true)]` (допуск гостя) — першими. Це залежність, а не лише
  порядок запису: усі повідомлення одного scope (запиту, реакції) мають спільний `batch` (`OutboxLedger.Batch`), перше
  позначене `goes_first`, і решта його партії в тій самій базі чекає (без лічби спроби, `OutboxMessage.Postpone`), доки
  перше не опрацьоване чи не мертве; мертвий допуск нікого не тримає.
- **Доставка.** Повідомлення запиту доставляються одразу після нього (`OutboxDelivery`). Кожен обробник виконується в
  scope свого (`OrganizationScopes.RunAsServerAsync`: як система, з організацією повідомлення, зі своїми контекстами),
  а облік — стан повідомлення й inbox — живе в окремому контексті й зберігається після кожного повідомлення: обробник,
  що впав чи почистив свій `ChangeTracker`, не губить ні облік, ні інших обробників. `OutboxDispatcher` кожні 5 с
  відвідує лише бази, де план (`OutboxSchedule`: збереження з повідомленнями, наступна спроба невдалої доставки,
  наступне повідомлення після візиту) чекає повідомлення, а раз на хвилину обходить master і кожну готову організацію
  одним індексованим читанням (чекають, мертві, наступне) — так бачить залишене іншими серверами, оновлює лічильники для
  `/health/ready` і прибирає старе. Візит бере `pg_try_advisory_lock` на базу й до 100 повідомлень; залишки беруться
  після хвилини очікування й повторюються з паузами 5 с, 30 с, 2 хв, 10 хв, далі щогодини. Після 10 спроб повідомлення
  мертве: запис у журналі й `/health/ready` degraded. Скасування (сервер зупиняється) — не спроба. Опрацьовані
  прибираються через 7 днів, мертві — через 30.
- **Inbox** (`inbox_messages`: повідомлення + обробник) не дає обробникові виконатися двічі. Обробник отримує лише те,
  що несе подія (немає поточного користувача — `OutboxTests` це перевіряє), і має витримувати повтор: те, що він
  пише в іншу базу, позначається повідомленням (`DeliveredMessage.Id`; сповіщення зберігають його як `OriginId`, а
  унікальний частковий індекс `(origin_id, user_id, kind)` робить це атомарним: дві одночасні доставки лишають одне
  сповіщення). Читання payload і створення обробників відбуваються для кожного повідомлення окремо: збій там — одна
  невдала спроба цього повідомлення, а збій раунду master не зупиняє раунди організацій. Збереження реакції
  аудитуються як система з назвою події (`PendingAudit.BeginReaction`).
- **Отримувачі сповіщень** (`NotificationRecipients`): про організацію чують лише її члени й допущені гості (одне
  читання позицій і участей на організацію); відповіді під новинами — і відвідувачі; звернення до платформи — усі
  адресати. Сповіщення зберігаються `Notifications:Retention` (прочитані 180 днів, непрочитані 365), далі їх видаляє
  `NotificationRetentionService` у кожній готовій організації.
- **Пошта** (`IEmailOutbox`): лист потрапляє в `email_outbox` (зашифрований) у збереженні master разом зі зміною
  (`Enqueue`) або окремим збереженням до відповіді запиту (`SendAsync`); `SmtpEmailSender` бере його з таблиці, а
  `EmailQueue` у пам'яті лише будить відправника.
- **Поза outbox.** `ItemSeen` (річ побачено) лишається доменною подією в процесі: втрата коштує лише непрочитаної
  позначки. Живі повідомлення (`ILiveMessages`) — прямі.

## 5. Дані

- **Master і база кожної організації** (див. кореневий `CLAUDE.md`, «Databases»). Два контексти EF (`MasterDbContext`,
  `OrganizationDbContext`, платформа) мають набори лише платформи; модель збирають із сутностей платформи
  (`DataPlacement`) і модулів (`IModule.Data`: сутності кожної бази), конфігурації беруть зі збірок
  `ModuleCatalog.Assemblies`. Модулі читають і пишуть свої сутності через `Set<T>()` (розширювальну властивість не можна
  вжити в дереві виразів запиту).
- **Міграції** — у хості (`ModelRules.MigrationsAssembly = "ODC.Web"`), `InitialCreate` на кожен контекст і
  додані після неї (2026-12-09: попередні зведено в одну, бази, створені раніше, не мігруються — їх видаляють і запуск створює нові);
  `has-pending-model-changes` для обох контекстів порожній (CI).
- **Сутності платформи** лежать у `ODC.Platform/Shared/Domain`: облікові записи (`User`), копії профілів у базі
  організації (`Member`, посади, індивідуальні дозволи), ролі, підрозділи й типи, реєстр організацій, членства й участі,
  аудит, зображення, outbox. Від них залежать автентифікація, дозволи на організацію, `MemberSync`, засів і міграції.
  Сутності модуля чужий модуль навіть не може назвати.
- **Порти платформи, які реалізують модулі:** засів (`IModuleSeed`: демо-новини й індекс новин — Communication),
  видалення організації (`IOrganizationRemoval`: індекс і зображення новин — Communication).
- **Старт.** `DatabaseInitializer` платформи мігрує master і кожну організацію, створює дані платформи (ролі, типи
  підрозділів, перша організація й адміністратор, демо-люди) і запускає засів модулів у порядку `ApplicationModules.All`.

## 6. Код усередині модуля: CQRS, імена, журнал, аудит

Рішення — [ADR 0003](adr/0003-cqrs-layout-and-naming.md), [ADR 0004](adr/0004-audit-change-record.md) і
[ADR 0005](adr/0005-folders-by-feature-and-kind.md).

```
ODC.Modules.<Module>/
  <Module>Module.cs                        IModule: сервіси, дані, додаткові кінцеві точки
  PublicApi/                               реалізації інтерфейсів контрактів (DocumentFacts, …)
  <Feature>/                               і головна функція: Documents/Documents, Notifications/Notifications
    Commands/<UseCase>/<UseCase>Command.cs record : ICommand<Result<…>> + [RequirePermission] / [NoPermission]
                       <UseCase>Handler.cs internal sealed class : IRequestHandler<…>
                       <UseCase>Endpoint.cs internal sealed class : IEndpoint
                       <Name>Dto.cs        запит і відповідь, потрібні лише цьому сценарію
    Queries/<UseCase>/…                    так само
    Dtos/<Name>Dto.cs                      типи, спільні для кількох сценаріїв чи сервісу
    Domain/                                сутності, значення, доменні події
    Persistence/                           конфігурації EF Core, множини контекстів, засів
    Services/                              логіка кількох обробників, інтерфейси, фонові служби
    EventHandlers/                         реакції на події
    Endpoints/                             кінцеві точки поза слайсами, групи маршрутів
    Options/                               параметри
    <SubFeature>/                          той самий устрій (News/Discussion, Auth/Activation)
ODC.Modules.<Module>.Contracts/
  Dtos/, Events/, Queries/, Services/      записи й переліки, інтеграційні події, запити, інтерфейси фактів
```

- **Медіатор власний** (`ODC.Platform/Messaging`, як у LMS): обробник `IRequestHandler<TRequest, TResponse>`
  впроваджується напряму, без MediatR; декоратори `Logging(Authorization(AuditScope(DomainEvents(handler))))`. Команда змінює
  (`ICommand<T>`), запит лише читає (`IQuery<T>`); відповідь — `Result` / `Result<T>` з `Error` (тип і код), кінцева
  точка перетворює її на HTTP (`ToOk`, `ToNoContent`, problem details).
- **Імена** (`NamingConventionTests`): `…Command` / `…Query` у теці свого сценарію, `…Handler` поруч із запитом,
  `…Dto` — кожен тип, який читає чи пише API (так звуться й схеми OpenAPI, якими користується клієнт), `Async` у кінці
  кожного методу, що повертає задачу; методи сервісів починаються з дієслова (Get, List, Find, Create, Add, Update, Save,
  Delete, Remove, Set, Check, Ensure, Send, …).
- **Журнал запитів** (`LoggingDecorator`): кожна команда й запит відкривають scope (`Request`, `RequestKind`,
  `UserId`, `Organization`) для всього, що записано всередині; на Debug — безпечні значення запиту (`RequestValues`:
  ідентифікатори, переліки, числа, прапорці, моменти, розміри списків — жодного тексту, бо в ньому може бути пароль, код
  чи особисті дані); далі наслідок: команда — Information, запит — Debug, невдача — з типом і кодом помилки (відмова,
  ліміт, недоступна служба — Warning), довше за секунду — Warning, виняток — за його типом.
- **Аудит «до / після»** (`AuditEntry.Changes`, jsonb): доки запис аудиту чекає збереження, `PendingAuditInterceptor`
  обох баз записує кожну сутність, яку дія додала, змінила чи видалила, — ключ, стан, усі значення до й після, список
  змінених полів (`AuditChanges` із `ChangeTracker`). Не записуються таблиці інфраструктури, похідні поля Identity,
  токени конкурентності й `[AuditIgnore]` (стан прочитання: сповіщення, прочитане в чаті, останній вхід); секрети —
  хеш пароля, штамп безпеки, токени входу, `[AuditMask]` — видно лише як змінені (`***`); значення до 500 символів,
  запис до 64 КБ. Журнал аудиту показує запис у діалозі «Зміни».
- **Аудит кожної команди** (`AuditScopeDecorator`): поки виконується команда й реакції на її події, кожне збереження,
  що змінює дані й не знайшло запису, який чекає, пише власний: з дією першого запису команди (наступний крок тієї самої
  дії, як друга фаза зміни паролів бази) або `data.changed` з назвою команди; запис називає сутність, яку змінило саме
  це збереження. Складні властивості записуються під шляхом (`Certificate.SerialNumber`); що записує тип, читається з моделі
  раз (`AuditChanges.ShapeOf`); вміст, якого аудиторові не треба (тексти коментарів і звернень, назви файлів, підписи),
  маскується, а сутності, яких пишуть дуже багато (повідомлення чату, реакції, перегляди), мають короткий запис
  `[AuditBrief]` (ключі й назви змінених полів). Журнал лише доповнюється: тригер `audit_entries_append_only` у master і
  в кожній базі організації відхиляє оновлення, обрізання й видалення, крім видалення старих записів в одній транзакції
  із записом `audit.archived` — так працює лише архів оператора (`audit-archive`, `AuditArchives`: зашифрований файл,
  звірений, потім видалення; [ADR 0004](adr/0004-audit-change-record.md)).

## 7. Що перевіряють тести

| Тест | Правило |
| --- | --- |
| `ModuleArchitectureTests.Every_project_references_only_what_its_layer_may_use` | за файлами проєктів: ядро — нічого свого, платформа й контракти — лише ядро, модуль — ядро, платформу й контракти, хост — усе |
| `ModuleArchitectureTests.Every_assembly_uses_only_what_its_layer_may_use` | те саме за скомпільованими збірками |
| `ModuleArchitectureTests.The_host_takes_a_module_only_through_its_module_class` | хост знає з модуля лише клас `<Module>Module` (контракти можна) |
| `ModuleArchitectureTests.Only_the_tests_see_the_internals_of_a_server_assembly` | `InternalsVisibleTo` лише для тестів |
| `ModuleArchitectureTests.Every_module_project_is_a_registered_module_with_its_contracts` | кожен проєкт модуля зареєстровано, у кожного є контракти, простір імен і збірка відповідають назві |
| `ModuleArchitectureTests.Every_type_lives_in_the_namespace_of_its_assembly` | простір імен типу починається з назви збірки |
| `ModuleArchitectureTests` (решта) | обробники й кінцеві точки модулів `internal sealed`, кожен запит має дозвіл чи причину без нього, рівно один обробник і реєстрацію; `Domain/` без EF, HTTP, конвеєра й інших модулів |
| `LayerArchitectureTests` | усередині платформи: `Shared` знає з інфраструктури лише контексти, `Shared` і `Infrastructure` не знають `Endpoints` |
| `TenancyArchitectureTests` | правила тенантності тримає компілятор (`Microsoft.CodeAnalysis.BannedApiAnalyzers`, `src/BannedSymbols.txt` і `src/BannedSymbols.Outside.txt`; виняток — `#pragma warning disable RS0030` з причиною): базу організації будує лише її адміністрування, організацію обирають лише конвеєр і scope сервера, до приватної теки веде лише сховище, модулі й хост не знають з'єднань і секретів; тест перевіряє, що кожен проєкт читає списки і що кожен запис називає наявний символ |
| `DataPlacementTests` | кожна сутність має базу; лише аудит і outbox в обох базах |
| `OutboxTests`, `OutboxDeliveryTests` | запис разом зі збереженням, доставка раз, повтор, мертве повідомлення, диспетчер у scope організації |
| `IsolationMatrixTests`, `OrganizationLifecycleTests` | межі організацій (головна сітка безпеки, не змінювалася) |
| `NamingConventionTests` | розкладка CQRS і імена: `…Command`/`…Query` у теці сценарію, `…Handler` поруч, `…Dto` для API, `Async` для задач |
| `FolderLayoutTests` | простір імен = збірка + теки; корінь модуля — лише `<Module>Module.cs`, функції й `PublicApi`; у функції лише сценарії, теки одного виду й підфункції; контракти за видом; у ядрі, платформі, хості й тестових проєктах тека містить файли або теки, не те й інше; сутність у `Domain`, конфігурація в `Persistence`, реакція в `EventHandlers`, `IEndpoint` у сценарії, `…Options` в `Options`, `…Dto` у `Dtos` чи сценарії |
| `RequestLoggingTests` | scope запиту, рівні за наслідком, код помилки, без тексту запиту |
| `AuditChangesTests` | «до / після» для доданого, зміненого й видаленого, маскування секретів, обидві бази, тимчасові ключі |

Тести, що читають код чи збірки, беруть усі проєкти сервера (`ServerAssemblies`: ядро, платформа, контракти, модулі,
хост), тож правило тримається, куди б код не переїхав.

## 8. Що свідомо не в модулях

- **Каталоги дозволів і подій аудиту** (`Permissions` у ядрі, `AuditActions`, `SystemRoles` у платформі) — один словник:
  його читають ролі, політики безпеки, контекст автентифікації й клієнт, а частину дозволів перевіряє сама платформа
  (`administration.all`, дозволи на всю платформу).
- **Тенантність і життя організацій** (реєстр, бази й ролі PostgreSQL, створення, призупинення, резервні копії,
  мігратор) — інфраструктура платформи: секрети баз і файлів знає лише вона (`TenancyArchitectureTests`). Модуль
  Organizations веде сторінки адміністрування й кличе `OrganizationProvisioning`; People створює організацію разом із
  кореневим підрозділом через `IOrganizationProvisioning`.
- **Автентифікація запитів** (JWT, токени оновлення, антифорджері, дозволи на організацію) — платформа; модуль
  Identity веде вхід, активацію й профіль.

## 9. Чого не робимо

Переглянемо, коли з'явиться конкретна потреба ([ADR 0001](adr/0001-modular-monolith.md)):
- брокер повідомлень (RabbitMQ, Kafka): outbox у PostgreSQL дає ту саму гарантію ([ADR 0002](adr/0002-transactional-outbox.md));
- окрема база на кожен модуль (бази вже окремі — на організацію);
- винесення перевірки підписів чи обробки зображень в окремі процеси;
- кілька копій застосунку без SignalR backplane (Redis).

## 10. Ризики і як їх тримаємо

| Ризик | Що робимо |
| --- | --- |
| Модель EF змінюється непомітно | `has-pending-model-changes` у CI для обох контекстів |
| Сповіщення приходять із затримкою | Повідомлення запиту доставляються одразу після нього; диспетчер бере лише залишки |
| Outbox росте | Прибирання опрацьованих (7 днів) і мертвих (30 днів); мертві повідомлення роблять `/health/ready` degraded |
| Обробник, що постійно падає, блокує outbox | Обробник у власному scope, облік в окремому контексті: спроби рахуються, повідомлення стає мертвим, новіші йдуть далі |
| Диспетчер навантажує сотні баз | План `OutboxSchedule` і хвилинний обхід одним індексованим читанням на базу |
| Лист губиться при перезапуску | Лист у `email_outbox` до відповіді запиту; пам'ять лише будить відправника |
| Сповіщення й журнал аудиту ростуть без меж | `Notifications:Retention`; архів журналу оператором (`audit-archive`), за замовчуванням журнал не видаляється |
| Подія змінює форму | Нова назва події; невідому назву диспетчер вважає невдалою спробою, а не втратою |
| Одна база організації недоступна | Диспетчер і читання між організаціями пропускають її (`OrganizationScopes.TryRunAsync`), інші працюють |
| Аудит розкриває секрет нової сутності | `[AuditIgnore]` / `[AuditMask]` на новій сутності з секретом; `AuditChangesTests` |
| Межі розмиваються | Архітектурні тести розділу 7; посилання проєктів у `CODEOWNERS` |
