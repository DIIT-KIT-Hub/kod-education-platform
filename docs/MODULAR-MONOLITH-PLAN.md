# План: модульний моноліт ODC

Чернетка від 2026-12-05, на погодження. Взірець — той самий перехід у LMS (`military-faculty-lms`, етапи 0–6,
листопад 2026): ті самі правила модуля, той самий порядок, ті самі перевірки. Тут він пристосований до ODC.

Система лишається **одним процесом** (без брокера, без Redis, без окремих сервісів, без окремої бази на модуль).
Робимо три речі:

1. **Модулі з явними межами**, які тримає компілятор (окремі збірки) і архітектурні тести.
2. **Читання між модулями лише через контракти** (`*.Contracts`): інтерфейси, DTO, інтеграційні події.
3. **Transactional outbox** для подій між модулями: реакція (сповіщення, лист, участь гостя) не губиться, якщо процес
   упаде між збереженням і реакцією.

Чого **не** робимо: кілька копій застосунку, брокер повідомлень, окремі бази модулів, зміну таблиць чи REST API.
Етап 0 LMS (обговорення новин без SignalR) в ODC уже зроблено.

## 1. Звідки починаємо

- Один проєкт `ODC.Web` (~48 тис. рядків C# без міграцій), 12 фіч у `Features/`: Admin (Audit, Organizations,
  PermissionCatalog, Roles, Users), Auth (+ Activation), Chats, Documents, Home, Media, News (+ Discussion),
  Notifications, Profile, Signing, Structure (Units, UnitTypes), Tickets.
- Межі тримає `SliceArchitectureTests` (6 дозволених ребер: Admin/News → Structure.Units, Home → Documents + News,
  Notifications → домени Chats/Documents/News/Tickets, Profile → Auth, Signing → Documents.Domain).
- Сутності фіч уже лежать у `Features/<Фіча>/Domain` з конфігураціями в `Persistence/`. У `Shared/Domain` — ядро
  платформи: `Users` (`User`, `Member`, `StaffPosition`), `Access` (ролі, дозволи), `Organization` (підрозділи, типи),
  `Tenancy` (реєстр, членства, участі), `Audit`, `Media`, `Reactions`.
- **Читання чужих таблиць** (підрахунок за `db.<Набір>` перед цим планом):

  | Хто читає | Чужі набори | Навіщо |
  | --- | --- | --- |
  | Notifications | `Documents`, `NewsArticles`, `NewsComments`, `Chats`, `ChatMembers`, `ChatMessages`, `Tickets` | реакції на події читають джерело (назва, учасники) |
  | Admin/Organizations (`GetOrganization`) | `Documents`, `NewsArticles`, `Chats` | лічильники вмісту організації |
  | Home (`GetDashboard`) | `Documents` + обробники `DocumentQuery`, `ListNews` | головна сторінка |
  | Infrastructure/Tenancy | `GeneralArticles` (News) | індекс новин усього кабінету |

- **Платформа знає фічі** (`using ODC.Web.Features…` поза `Features/`): `DataPlacement`, обидва контексти,
  `ModelRules`, `DatabaseInitializer` (демо-новини), `DocumentSignatureVerifier` (Documents), `AccessScope`,
  `Realtime` (чати, сповіщення), `Hosting` (налаштування Signing, Activation), `Infrastructure/DependencyInjection`.
- Доменні події доставляються в процесі після успішного запиту (`DomainEventsDecorator`). Збій між збереженням і
  реакцією губить сповіщення, лист нового звернення або запис участі гостя (`GuestsAdmitted` — це записано в
  CLAUDE.md як відомий виняток: «a crash in between loses it»). Outbox закриває саме цю діру.

## 2. Цільові модулі

Модуль — бізнес-можливість зі своїми даними, правилами й API. Тенантність, файли, пошта, аудит, автентифікація
запитів — це **платформа**, не модуль.

| # | Модуль | Що входить | База | Контракти для інших |
| --- | --- | --- | --- | --- |
| 1 | **Organizations** | `Admin/Organizations` (список, картка, призупинення, відновлення, видалення, ротація паролів) | master | `IOrganizationLifecycle` (створення й перейменування за кореневим підрозділом, замість `IOrganizationProvisioning` у слайсах Structure), `IOrganizationContent` (лічильники вмісту — реалізують Documents і Communication) |
| 2 | **People** | `Structure` (Units, UnitTypes), `Admin/Users` (+ імпорт/експорт), `Admin/Roles`, `Admin/PermissionCatalog`, `Admin/Audit`, `UserDirectory` | master + org | `ListUnitOptions`/`UnitOption`, подія `LeftOrganization` |
| 3 | **Identity** | `Auth` (вхід, 2FA, активація, мова, сесії), `Profile` (профіль, фото, коди відновлення), `SignInThrottle`, `ActivationChallenge` | master | — (поточний користувач — платформа) |
| 4 | **Documents** | `Documents`, `Signing` (журнал підписання файлів, проксі EUSign, список довірених, IIT), `DocumentSignatureVerifier`, `Home` (головна: документи на підпис + свіжі новини через контракт) | org | `IDocumentFacts` (для сповіщень), подія `DocumentSigningProgressed` |
| 5 | **Communication** | `Chats` (+ `ChatOffboarding`), `News` (+ Discussion, `GeneralArticle`, `NewsDesk`), `Tickets` (+ `TicketMail`), `Media` (зображення новин) | org + master | `ICommunicationFacts` (чат, повідомлення, відповідь у новинах), `ITicketFacts`, `ILatestNews` (для головної), `GetChatMemberIds` (для хаба), події `ChatMessagesPosted`, `NewsCommentPosted`, `TicketSubmitted`/`Commented`/`StatusChanged`/`Assigned` |
| 6 | **Notifications** | `Notifications` (+ `Reactions`, `Notifier`, `NotificationInbox`) | org | `INotificationMarks.SeenAsync` (замість доменної події ядра `ItemSeen`) |

**Платформа** (`ODC.Platform` + `ODC.SharedKernel`): `Shared/Kernel`, `Messaging`, `Endpoints`, `Security`,
`Infrastructure` (контексти, тенантність, файли, медіа, пошта, аудит, автентифікація запитів JWT, ключі),
`Shared/{Access,Auditing,Domain,Email,Files,Identity,Localization,Media,Models,Paging,Signatures,Text}`.
**Хост** `ODC.Web`: `Program`, `Hosting`, `Realtime` (хаб), склад модулів, міграції, засів, SPA.

Чому саме такі межі:
- **Signing у Documents.** Кожен підпис, який перевіряє сервер, — підпис документа; журнал підписання файлів пише
  формати документів. Ребро `Signing → Documents.Domain` стає внутрішнім.
- **Home у Documents.** Головна — це документи на підпис і лічильники; новини беруться контрактом `ILatestNews`.
  Окремий модуль на один слайс не потрібен.
- **Chats, News, Tickets разом (Communication)**, як у LMS: спільні `AttachmentStore`, санітайзер, реакції,
  `Media`. Окремо вони б мали майже порожні контракти один до одного, а залежать усі від тих самих платформних
  частин.
- **`User`, `Member`, `StaffPosition`, ролі, підрозділи, реєстр лишаються платформою** (як у LMS): від них залежать
  автентифікація, дозволи на організацію (`OrganizationPermissions`), `MemberSync`, засів і міграції. Пишуть їх лише
  модулі-власники (People, Identity, Organizations) — це перевірить тест «хто пише яку таблицю» (етап 2).

Залежності модулів (лише через `Contracts`): Documents → People, Communication; Communication → People;
Notifications → Documents, Communication; Organizations → —; Identity → —; People → Organizations
(`IOrganizationLifecycle`).

## 3. Правила модуля (як у LMS)

1. **Збірки.** `ODC.Modules.<Name>` — реалізація, усе `internal` (слайси, сутності, конфігурації EF, desks);
   `ODC.Modules.<Name>.Contracts` — публічне API (інтерфейси, DTO, інтеграційні події), посилається лише на
   `ODC.SharedKernel`. Модуль посилається на платформу й на `Contracts` інших модулів — більше ні на що.
2. **Реєстрація.** `IModule`: `Name`, `AddServices(IServiceCollection)`, `Data` (`ModuleData`: сутності master і
   організації), `MapEndpoints`. Конфігурації EF, слайси, обробники й кінцеві точки знаходяться скануванням збірки
   модуля. Дозволи (`Permissions`) і аудитні дії лишаються словником платформи: їх читають ролі, політики, контекст
   автентифікації й клієнт одним списком.
3. **Дані.** Кожна сутність належить одному модулю (`DataPlacement`: база + модуль). Контекстів два (master і org),
   їх модель збирається з частин модулів. **Таблиці й міграції не змінюються**: `has-pending-model-changes` для обох
   контекстів після кожного етапу — «змін немає». Модуль пише й читає лише свої набори; чуже — через контракти.
4. **Взаємодія.** Синхронно — виклик інтерфейсу з `Contracts` у процесі (повертає DTO, ніколи сутності, пакетно без
   N+1). Асинхронно — інтеграційна подія через outbox. Доменні події всередині модуля лишаються як є.
5. **Тенантність і права без змін.** Кожен запит працює в `OrganizationContext`; `[RequirePermission]` /
   `[NoPermission]` на кожному запиті; `IsolationMatrixTests` і `OrganizationLifecycleTests` — головна сітка безпеки.
6. **REST API, SignalR і клієнт не змінюються.** Документ OpenAPI (`/openapi/v1.json`) і таблиця API в README після
   кожного етапу ідентичні знятим до початку (крім навмисних змін, яких план не передбачає).

## 4. Читання між модулями

| Постачальник | Контракт | Що дає | Кому |
| --- | --- | --- | --- |
| Documents | `IDocumentFacts` | назва, автор, підписанти документа (для тексту сповіщення) | Notifications |
| Communication | `ICommunicationFacts` | чат і його учасники, повідомлення, відповідь у новинах | Notifications |
| Communication | `ITicketFacts` | звернення, автор, виконавець, `CounterpartsOf` | Notifications |
| Communication | `ILatestNews` | останні новини, які людина може читати | Documents (Home) |
| Communication | `GetChatMemberIds` | учасники чату | хост (хаб, `Typing`) |
| Documents, Communication | `IOrganizationContent` (контракт Organizations, реалізують постачальники) | лічильники документів за станом, новин, чатів | Organizations (`GetOrganization`) |
| People | `ListUnitOptions` | дерево підрозділів для фільтрів | Communication (News) |
| Organizations | `IOrganizationLifecycle` | створити / перейменувати організацію за кореневим підрозділом | People (Structure) |
| Notifications | `INotificationMarks` | позначити сповіщення про річ прочитаними | Documents, Communication |

## 5. Transactional outbox

Як у LMS (ADR 0002 там), з тими самими рішеннями:
- **Таблиці** `outbox_messages` (id uuid v7, `type` зі стабільною назвою `communication.ticket-submitted.v1`,
  `payload` jsonb, `occurred_at`, `attempts`, `next_attempt_at`, `processed_at`, `error`) і `inbox_messages`
  (`message_id` + `handler`) — в master і в базі кожної організації. Міграція `Outbox` для обох контекстів (додає
  таблиці; `_app` отримує права через default privileges, як на решту даних).
- **Запис.** Подія — тип з `Contracts`, позначений `IIntegrationEvent`. `OutboxInterceptor` пише її в тому самому
  `SaveChanges`, що й зміну. Події, які слайс піднімає після свого збереження, конвеєр пише окремим збереженням одразу
  після успішного запиту (слабша гарантія, записуємо явно).
- **Доставка.** Конвеєр доставляє повідомлення запиту одразу в його scope (сповіщення не запізнюються, юніт-тести на
  InMemory проходять справжній шлях). `OutboxDispatcher` (кожні 5 с) добирає залишене після `Grace` (1 хв) у master і
  в кожній готовій організації (`IAcrossOrganizations`), у контексті організації події; inbox не дає обробникові
  виконатися двічі. Повтори з наростаючою паузою, після 10 спроб — мертва подія й запис у журналі. Прибирання:
  опрацьовані через 7 днів, мертві через 30.
- **Які події йдуть через outbox:**

  | Подія | Джерело | Підписники |
  | --- | --- | --- |
  | `DocumentSigningProgressed` | Documents | Notifications |
  | `ChatMessagesPosted`, `NewsCommentPosted` | Communication | Notifications |
  | `TicketSubmitted` / `Commented` / `StatusChanged` / `Assigned` | Communication (master) | Notifications, `TicketMail` |
  | `LeftOrganization` | People | Communication (`ChatOffboarding`) |
  | `GuestsAdmitted` | Documents, Communication (через `ExternalParticipants`) | платформа (`GuestAdmission` → `Participation` у master) |

- **Не через outbox:** `ItemSeen` стає синхронним контрактом `INotificationMarks.SeenAsync` (частий, затримка помітна,
  втрата = лише непрочитана позначка). Живі повідомлення чатів (`IChatEvents`) лишаються прямими.
- **Моніторинг:** лічильники pending/dead у `/health/ready` (degraded при мертвих подіях) і рядок у журналі.

## 6. Етапи

Після **кожного** етапу: збірка (`-c Lead`), юніт- і інтеграційні тести, `has-pending-model-changes` для обох
контекстів, OpenAPI без змін, клієнт (`typecheck`, `lint`, `test`, `build`) — якщо зачеплено. Коміт на гілці
`KOD/full-refactoring` після кожного етапу (або кількох комітів на етап), повідомлення в стилі репозиторію.

### Етап 0 — точка відліку
- Зняти: кількість тестів і час, покриття (unit/integration), документ OpenAPI, таблицю API README, список
  крос-читань (скрипт у scratchpad).
- Переконатися, що збірка й обидва набори тестів зелені на поточному коміті.

### Етап 1 — каркас модулів у тому самому проєкті
- `IModule`, `ModuleCatalog`, список модулів у `Program`.
- Перенесення фіч у `Modules/<Name>` за таблицею розділу 2 скриптом (`git mv`, простори імен
  `ODC.Web.Modules.<Name>…`) — лише переміщення, без зміни логіки. `DocumentSignatureVerifier` → Documents.
- `DataPlacement` знає модуль кожної сутності.
- `SliceArchitectureTests` → `ModuleArchitectureTests`: модуль бачить лише `Contracts` інших модулів і платформу;
  внутрішні ребра (Admin → Structure, Profile → Auth, Signing → Documents) стають внутрішніми; решта — список боргів
  з причиною, який лише меншає (застарілий запис валить тест).

Як зроблено (2026-12-05):
- **Точка відліку (етап 0):** 692 юніт- і 62 інтеграційні тести зелені; покриття рядків 28 % / 70 % (без виключення
  міграцій); документ OpenAPI знято тимчасовим тестом (не в репозиторії) і далі порівнюється з відсортованими ключами
  (порядок шляхів залежить від порядку типів).
- **Перенесення скриптом** (`git mv`, простори імен `ODC.Web.Modules.<Name>…` у сервері й тестах): Admin/Organizations →
  Organizations; Structure, Admin/{Users,Roles,PermissionCatalog,Audit} → People; Auth, Profile → Identity;
  Documents, Signing, Home, `Infrastructure/Signatures` → Documents; Chats, News, Tickets, Media → Communication;
  Notifications → Notifications.
- **`IModule`** (`Name`, `AddServices`) і `ApplicationModules.All`; `AddApplication` реєструє платформу й кличе модулі.
- **Ребра стали контрактами:** `ListUnitOptions` → `People.Contracts` (обробник — `Structure/Units/UnitOptions`);
  події `DocumentSigningProgressed` → `Documents.Contracts`, `ChatMessagesPosted`, `NewsCommentPosted`, `Ticket*` і
  `TicketStatus` → `Communication.Contracts`. Admin → Structure, Profile → Auth, Signing → Documents стали внутрішніми.
- **Борги етапу 2** у `ModuleArchitectureTests.Debts`: Documents (головна) → `Communication.News`, Notifications →
  `Documents.Domain` і `Communication.Tickets.Domain`. Читання чужих наборів через `OrganizationDbContext` без назви
  простору імен (Notifications, `GetOrganization`) тест за текстом не бачить — його ловитиме `DataOwnershipTests`.
- **IDE0005** (зайвий `using`) тепер помилка збірки, щоб `using` модуля називали саме те, від чого він залежить.
- `has-pending-model-changes` — змін немає; OpenAPI — без змін.

### Етап 2 — читання через контракти
По одному споживачу за коміт: Organizations (`IOrganizationContent`), Documents/Home (`ILatestNews`, власні документи
— внутрішньо), Notifications (`IDocumentFacts`, `ICommunicationFacts`, `ITicketFacts`), `ItemSeen` →
`INotificationMarks`, `LeftOrganization`/`ChatOffboarding`, індекс новин (`GeneralArticles` читає й пише лише
Communication; платформа питає через порт).
- Новий тест `DataOwnershipTests`: модуль читає й пише лише свої набори та набори платформи; платформні таблиці пише
  лише модуль-власник (`members`, `staff_positions` — People; `organizations` — Organizations; `refresh_token_families`,
  `activation_challenges` — Identity/платформа автентифікації). Борги — у списку з причиною.
- Наприкінці етапу список боргів порожній.

Як зроблено (2026-12-05):
- **`DataOwnershipTests`** знаходить кожне читання набору (ім'я, яке файл дає контексту, + назва набору) і власника
  набору за простором імен сутності. Перший прогін показав 10 чужих читань у модулях (Notifications — чати, новини,
  документи, звернення; `GetOrganization` — документи, новини, чати) і 3 у платформі.
- **Контракти:**
  - `Organizations.Contracts.IOrganizationContent` (+ `ContentCount`, `ContentKinds`) — реалізують `DocumentFacts`
    і `CommunicationFacts`; картка організації питає всі реалізації в scope організації;
  - `Documents.Contracts.IDocumentFacts.SigningAsync` (`DocumentSigningFacts`, `DocumentSigningStage`);
  - `Communication.Contracts.ICommunicationFacts` (`ChatMessageAsync`, `NewsReplyAsync`) і `ITicketFacts`
    (`TicketFactsReader` на master: номер, тема, `CounterpartsOf`);
  - `Communication.Contracts.ListNews` (запит) з `NewsListItem` і `NewsCategory` — головна сторінка шле його, як
    раніше; обробник і кінцева точка — `News/NewsList`.
- **`ItemSeen`** переїхав з ядра в `Notifications.Contracts` і лишився доменною подією в процесі (як у LMS:
  `INotificationMarks` нічого б не додав — подія й так доставляється після успішного запиту, а збій реакції не валить
  запит).
- `ModuleArchitectureTests.Debts` і `DataOwnershipTests.ForeignReads` порожні. `PlatformReads` (етап 4):
  `OrganizationProvisioning` → `GeneralArticles`, `RefreshTokenCleanupService` → `ActivationChallenges`,
  `DatabaseInitializer` → `NewsArticles`.
- Реакції на зниклий документ, чат, відповідь чи звернення тепер просто нічого не роблять (раніше `FirstAsync` кидав
  виняток, який конвеєр лише записував у журнал).
- 699 юніт- і 62 інтеграційні тести зелені; OpenAPI і модель EF без змін.

### Етап 3 — outbox
- Таблиці й міграція `Outbox` (master і org), `IIntegrationEvent`, реєстр типів, `OutboxInterceptor`,
  `OutboxDispatcher`, inbox; переведення подій розділу 5.
- Тести: запис разом зі зміною; доставка рівно один раз; доставка після «падіння» лише після `Grace`; повтор без
  повтору інших обробників; мертва подія після 10 спроб; подія організації обробляється в її контексті; збій однієї
  організації не блокує інших; `GuestsAdmitted` після «падіння» все ж записує участь.
- `DatabaseInitializer` і `OrganizationDatabaseAdmin`: нові таблиці в правах `_app` (перевірка тестом прав ролей).

Як зроблено (2026-12-05):
- **Ядро:** `IIntegrationEvent : IDomainEvent` і `[IntegrationEvent("module.event")]`; `Entity.TakeIntegrationEvents`,
  `DomainEvents.TakeIntegrationEvents`. Інтеграційні: `DocumentSigningProgressed` (тепер з `ActorId`: реакція більше не
  питає `ICurrentUser`), `ChatMessagesPosted`, `NewsCommentPosted`, чотири події звернень, `LeftOrganization`,
  `GuestsAdmitted`. `ItemSeen` лишився в процесі.
- **`Infrastructure/Outbox`:** `OutboxMessage` / `InboxMessage` (таблиці `outbox_messages`, `inbox_messages` в обох
  базах, міграція `Outbox` для кожного контексту; `DataPlacement` — в обох, як `AuditEntry`), `IntegrationEvents`
  (реєстр імен, JSON з enum-назвами), `OutboxInterceptor` (у тому ж збереженні: події сутностей і, для бази організації
  або master без організації, події `DomainEvents`), `OutboxLedger` + `OutboxDelivery` (доставка запитом одразу, inbox,
  збій обробника — його незбережені зміни відкидаються, повідомлення повторюється; збій самої доставки чи запису не валить
  запит), `OutboxDispatcher` (кожні 5 с master і кожна готова організація у своєму scope, `pg_try_advisory_lock` на базу
  для кількох серверів, паузи 5 с / 30 с / 2 хв / 10 хв / 1 год, мертве після 10 спроб, чистка 7 / 30 днів),
  `OutboxStatus` → `/health/ready` degraded при мертвих повідомленнях.
- `DomainEventsDecorator` пише пізні інтеграційні події й доставляє outbox, решту — як раніше; `InProcessOutbox` для
  контейнерів без бази (тести слайсів).
- Права ролей: нові таблиці отримують права `_app` через default privileges власника — перевіряє інтеграційний тест,
  бо диспетчер працює під роллю `_app`.
- **Тести:** `OutboxTests` (PostgreSQL, 11: запис зі зміною й доставка один раз, провал до збереження, подія після
  останнього збереження, повтор лише збійного обробника, провал після збереження → доставка після `Grace`, мертве після
  10, невідома подія, чистка, блокування іншим сервером, імена й JSON усіх подій, реакції без `ICurrentUser`) і
  інтеграційний `OutboxDeliveryTests` (повідомлення, залишені в outbox двох організацій, доставляє запущений диспетчер
  у scope кожної; `GuestsAdmitted` таки записує участь). Не покрито окремим тестом: організація, чия база впала, не
  блокує раунд інших (`try/catch` у `RunOnceAsync`) — лишається для плану тестів.
- 710 юніт- і 63 інтеграційні тести зелені; OpenAPI без змін; обидві моделі відповідають міграціям.

### Етап 4 — окремі збірки
- `src/ODC.SharedKernel` (ядро без посилань: `Entity`, `Result`/`Error`, `Guard`, `IDomainEvent`,
  `IIntegrationEvent`, маркери запитів, `Texts`), `src/ODC.Platform`, `src/Modules/ODC.Modules.<Name>` і
  `…<Name>.Contracts` (6 + 6), `src/ODC.Web` — хост.
- Платформа не знає модулів: контексти беруть сутності з `IModule.Data` (`Set<T>()` у модулях), засів демо-даних —
  `IModuleSeed` у модулях (з `DatabaseInitializer` 792 рядки → платформа лишає міграції, адміністратора й порядок),
  живі повідомлення — порт платформи `ILiveMessages` (хост реалізує хабом), налаштування Signing/Activation
  перевіряються в модулях.
- Простори імен = назви збірок і тек (`ODC.Platform.…`, `ODC.Modules.<Name>.…`, `ODC.Web.…`); знімки моделі EF за
  новими іменами типів, модель не змінюється.
- `InternalsVisibleTo` лише для тестів. Вбудовані переклади (`odc-i18n:`) і `LocalizationTests` читають усі збірки.
- `ODC.Web.csproj` лишає збірку клієнта; `Directory.Build.props`, `Directory.Packages.props`, `packages.lock.json`
  кожного проєкту, CI (`ci.yml`: збірка, `has-pending-model-changes`, CodeQL), `.github/CODEOWNERS` (нові шляхи
  тенантності, ідентичності, підписів), `slnx`.
- Тести архітектури: посилання проєктів (контракти → лише ядро; модуль → платформа + контракти; хост → модулі лише
  через клас модуля), простір імен = збірка + тека, лише тести бачать internal, кожен модуль має контракти.

Як зроблено (2026-12-05), двома комітами:
- **Платформа перестала знати модулі** (ще в одному проєкті): `IModuleSeed` (демо-новини й індекс новин — `NewsSeed`
  у Communication), порт `IOrganizationRemoval` (видалення організації прибирає індекс і зображення новин —
  `NewsRemoval`), `ILiveMessages` (хост шле через `IHubContext<LiveHub>`; `ILiveClient` зник), `ActivationCleanupService`
  і налаштування Activation/Signing з перевіркою — у своїх модулях, кінцеві точки модулів (`MapEndpoints`: проксі EUSign,
  список довірених, зображення), сканування збірок через `ModuleCatalog`.
- **Збірки** (скрипт: `git mv`, простори імен = збірка + тека, `using` і повні імена, зокрема в знімках моделі EF):
  `ODC.SharedKernel` (`Entity`, `Result`/`Error`, `Guard`, події, маркери запитів, атрибути дозволів і каталог
  `Permissions`, `Texts`/`Languages`, моделі, сторінки, `MediaUrls`; посилання на фреймворк ASP.NET Core лише заради
  `AuthorizeAttribute` і `BindNever`), `ODC.Platform`, 6 модулів і 6 контрактів (`Identity.Contracts` поки порожній:
  іншим модулям від Identity нічого не треба), хост `ODC.Web` (`Program`, `Hosting`, `Realtime`,
  `Composition/ApplicationModules`, міграції — `ModelRules.MigrationsAssembly = "ODC.Web"`). Спільне для серверних
  проєктів — `src/ODC.Server.props` (фреймворк і глобальні `using` web SDK). Типи платформи, які беруть модулі чи хост,
  стали `public`; `InternalsVisibleTo` — лише тестам.
- **Тести:** `ServerAssemblies` (усі збірки й теки сервера) для всіх сканувань — тести, що читали одну збірку чи
  `src/ODC.Web`, інакше мовчки перевіряли б лише платформу. `ModuleArchitectureTests`: посилання проєктів і збірок за
  шаром, хост бере модуль лише через клас модуля, лише тести бачать internal, простір імен = збірка, кожен модуль має
  контракти. `DataOwnershipTests` видалено: чужий набір чи сутність тепер не компілюється. `LayerArchitectureTests`
  лишив правила всередині платформи.
- Обидві моделі без змін; OpenAPI той самий, крім відступів у 11 багаторядкових описах (XML-документацію збірок модулів
  генератор читає з файлів і лишає відступ рядків).

### Етап 5 — документи
- `docs/ARCHITECTURE.md` (проєкти, модулі, контракти, потоки подій, дані, тести-охоронці) і ADR:
  `0001-modular-monolith`, `0002-transactional-outbox`.
- `CLAUDE.md` кореня, `src/ODC.Web` (тепер хост), нових `src/ODC.Platform`, `src/ODC.SharedKernel`, `src/Modules`;
  README (архітектура, кількість тестів), `CONTRIBUTING.md`, `docs/threat-model.md` (нова межа — outbox як черга подій,
  що несе ідентифікатори людей).
- Цей план видаляється (як у LMS), його висновки переходять в ARCHITECTURE.md.

## 7. Ризики

| Ризик | Що робимо |
| --- | --- |
| Переміщення ламає поведінку | Етап 1 — лише `git mv` скриптом; повні тести після кожного етапу; ізоляційні матриці не змінюються |
| Знімок моделі EF бачить перейменування типів | `has-pending-model-changes` після кожного етапу; якщо щось з'явиться — міграція з порожнім `Up`, перевірена очима |
| Змінюється API або SignalR | Порівняння `/openapi/v1.json` і таблиці README до/після; клієнтські тести |
| Контракти повільніші за прямі запити | Пакетні методи; `IQueryable` там, де споживач вбудовує фільтр в один SQL (як `CadetsAway` у LMS) |
| Outbox у кожній базі організації | Диспетчер обходить лише готові організації, по 4 разом (`IAcrossOrganizations`); одна недоступна не блокує інших |
| Нова міграція `Outbox` | Звичайна додаткова міграція, без перестворення баз; `InitialCreate` не чіпаю |

## 8. Обсяг

| Етап | Орієнтовно |
| --- | --- |
| 0 | короткий |
| 1 | великий (скрипт переміщення + тести архітектури) |
| 2 | середній (≈ 9 контрактів) |
| 3 | середній |
| 4 | найбільший (збірки, простори імен, засів, CI) |
| 5 | короткий |

Кожен етап лишає систему робочою; зупинитися можна після будь-якого.
