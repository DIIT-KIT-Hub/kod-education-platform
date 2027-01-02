# Архітектура: модульний моноліт

Модульний моноліт збудовано 2026-12-06 за взірцем LMS (`military-faculty-lms`); код усередині модулів розкладено за
CQRS (розділ 6), запити мають детальний журнал, а аудит — записи «до / після». Рішення й причини — в [ADR](adr/). Подробиці коду — у `CLAUDE.md` кожного проєкту.

## 1. Одним абзацом

Кабінет — **одна програма**, що працює одним процесом або трьома ролями: вебом, сервером автентифікації й воркером. Сервер поділено на **7
модулів** (бізнес-можливостей), **платформу** й **хост**, і кожен модуль — окрема збірка. Межі тримає компілятор:
- модуль посилається лише на платформу й `Contracts` модулів, тож чужих типів, сутностей і наборів просто не бачить;
- платформа не посилається на жоден модуль: модулі приносять свої сутності, служби, засів і кінцеві точки через
  `IModule`;
- події між модулями йдуть через **transactional outbox**: записуються разом зі зміною й доставляються щонайменше
  один раз кожному обробнику.

База даних на організацію, REST API, SignalR і клієнт від цього не змінилися.

Довкола моноліту можуть стояти служби, жодна з яких не потрібна для роботи одним процесом: брокер RabbitMQ, окрема служба
обробки чужих файлів, Valkey для живих повідомлень, ClamAV, OpenSearch для журналів
([ADR 0009](adr/0009-services-around-the-monolith.md); усе разом у Docker — [STACK.md](STACK.md)).

![Архітектура системи: люди й програми, nginx, процеси auth, web і worker, внутрішні служби, зовнішні системи, бази, файли, копії та журнали](images/architecture.svg)

Схему малює `node tools/ArchitectureDiagram/draw.mjs`: після зміни складу системи виправте скрипт і запустіть його.
Вивантаження, друковані аркуші й імпорт таблиць роблять сервіс звітів і сервіс завантаження
([ADR 0012](adr/0012-loading-and-reports.md)).

## 2. Проєкти

| Проєкт | Що в ньому | На що посилається |
| --- | --- | --- |
| `src/ODC.SharedKernel` | `Entity`, `AuditableEntity`, `Result`/`Error`, `Guard`, доменні й інтеграційні події, маркери запитів (`IRequest`/`ICommand`/`IQuery`), атрибути й каталог дозволів (`Permissions`, `[RequirePermission]`, `[NoPermission]`), переклади `Texts`/`Languages`, моделі, сторінки, адреси зображень `MediaUrls` | ні на що свого (BCL і фреймворк ASP.NET Core — лише заради `AuthorizeAttribute`) |
| `src/Modules/ODC.Modules.<Module>.Contracts` (7) | інтерфейси фактів, запити, записи, інтеграційні події модуля | лише ядро |
| `src/ODC.Platform` | конвеєр (`Messaging`), правила API (`Endpoints`), безпека, контексти EF і тенантність, ідентичність і токени, файли, медіа, пошта, аудит, outbox, брокер (`Infrastructure/Broker`), фонові завдання (`Infrastructure/Jobs`), сервіс звітів і PDF (`Infrastructure/Reporting`, `Pdf`), сутності платформи (`Shared/Domain`), спільні служби (`Shared`), `IModule`, `ModuleData`, `ModuleCatalog`, `IModuleSeed`, старт баз (`DatabaseInitializer`), переклади (`Shared/Localization/en`) | ядро, `ODC.Processing.Core`, `ODC.Channels.Core` |
| `src/ODC.Channels.Core` | Bot API Telegram (межі, строки, читання команд) і протокол шлюзу сповіщень: спільні для кабінету й шлюзу | ні на що свого |
| `src/ODC.Processing.Core` | обробка чужих файлів: кодування зображень (libvips → AVIF), запуск LibreOffice, формат розпізнаного тексту, перевірка готових зображень, протокол і межі служби обробки, закріплений центр сертифікації | ні на що свого |
| `src/Modules/ODC.Modules.<Module>` (7) | реалізація модуля: слайси, сутності, конфігурації EF, реакції, засів, реєстрація (`<Module>Module`) | платформа й контракти модулів, якими він користується; Documents — ще й `ODC.Processing.Core`, Notifications — `ODC.Channels.Core` |
| `src/ODC.Web` | хост: `Program`, конвеєр ASP.NET Core і SPA (`Hosting`), SignalR (`Realtime`), склад модулів (`Composition/ApplicationModules` — у порядку залежностей), міграції обох баз, нативні модулі IIT, бібліотека підпису в `wwwroot` | платформа й усі модулі |
| `src/ODC.Client` | React SPA, розрізана за функціями так само | — |
| `services/processing/src/ODC.Processing` | окрема служба обробки файлів («Служба обробки файлів» нижче) | лише `ODC.Processing.Core` |
| `services/gateway/src/ODC.Gateway` | окремий шлюз каналів сповіщень («Шлюз сповіщень» нижче) | лише `ODC.Channels.Core` і `ODC.Processing.Core` |

Спільне для платформи й модулів (ASP.NET Core і глобальні `using` веб-SDK) — `src/ODC.Server.props`. **Простір імен —
назва збірки й далі тек** (`ODC.Modules.Communication.Chats`, `ODC.Platform.Infrastructure.Tenancy`). **Внутрішнє будь-якої
збірки бачать лише тести** (`InternalsVisibleTo`): хост складає модулі через їхній публічний `IModule` (служби, сутності,
засів, кінцеві точки) і публічні типи платформи; те, що потрібно модулям
чи хосту (`Catalog`, `PositionDirectory`, `MediaLibrary`, `OrganizationProvisioning`, проміжне ПЗ безпеки, обробники
автентифікації, …), публічне. Політики обмеження частоти своїх кінцевих точок модуль додає сам (наприклад,
`activation`, `eusign-proxy`, `exchange`, `integration-changes`). Живі повідомлення модулі шлють через порт платформи `ILiveMessages`, який хост реалізує хабом SignalR; через `ILiveSignIns` платформа закриває з'єднання завершених входів; між кількома процесами живі повідомлення передає сервер із протоколом Redis (`Realtime/BackplaneExtensions`; у стеку — Valkey);
хаб типів модулів не знає (сигнал «друкує» питає контракт `GetChatMemberIdsQuery`).

### Монорепозиторій на три рішення

- `OrganizationalDocumentsCabinet.slnx` — кабінет, `services/processing/ODC.Processing.slnx` — служба обробки файлів,
  `services/gateway/ODC.Gateway.slnx` — шлюз каналів сповіщень. Версії
  пакетів, аналізатори й правила коду спільні, з кореня репозиторію.
- Служба обробки бере від кабінету лише бібліотеку `src/ODC.Processing.Core`, а шлюз — її (заради взаємного TLS) і `src/ODC.Channels.Core`. Ядра, платформи й модулів
  у ній немає: процес, що розбирає чужі байти, не повинен мати навіть коду, який знає бази й ключі. Спільне ж —
  кодування, запуск перетворювача, межі й протокол — написано один раз, тож кабінет без служби робить те саме у своєму
  процесі, а обидва боки не розходяться в протоколі. Межу тримає
  `ModuleArchitectureTests.A_separate_service_takes_nothing_of_the_cabinet_but_the_leaf_libraries`.

### Ролі процесу

`Hosting:Role` вирішує, що робить процес: `All` (типово) — усе, `Auth` — впускає людей і видає токени, `Web` — відповідає на решту
запитів, `Worker` — виконує фонову роботу ([ADR 0010](adr/0010-authentication-server.md)).
Збірки, образ і міграції ті самі. Кожна фонова служба називає своє місце під час реєстрації —
`AddBackgroundWork<T>(WorkPlace.…, DuringMaintenance.…)`; `AddHostedService` заборонено (`src/BannedSymbols.txt`), а таблицю тримає
`BackgroundWorkTests`.

| Місце | Фонова робота |
| --- | --- |
| `Every` — кожен процес | `DeferredOrganizationsService` і `MaintenanceWatchService` (їхній стан — у пам'яті саме цього процесу), `BrokerService` (лише з `Broker:Host`) |
| `Auth` — де видають токени | `JwtKeyMonitor` |
| `Web` — де запити кабінету | `LiveSignInCheckService`, `UnscannedUploadsNotice`, `SignatureAgeService`, `TrustListRefreshService`, `SigningLibraryCheckService`, `ConversionCheckService` |
| `Worker` — платформа | `MemberRepairService` (черга — таблиця `member_repairs`), `OutboxDispatcher`, `SmtpEmailSender`, `OrganizationCreationService`, `BackupService`, `AuditCheckpointService`, `MediaCleanupService`, `StoredFileOrphanService`, `RefreshTokenCleanupService`, `SignInGuardCleanupService` |
| `Worker` — Identity, Integrations | `ActivationCleanupService`; `WebhookDeliveryService`, `ApiKeyRetentionService` |
| `Worker` — Notifications | `NotificationDeliveryService`, `NotificationDigestService`, `NotificationRetentionService`, `TelegramPollingService` |
| `Worker` — Documents | `DeadlineReminderService`, `RouteUpkeepService`, `ExternalUpkeepService`, `DocumentIndexingService`, `DestructionService`, `CaseFileIntegrityService`, `CaseEvidenceService`, `LongTermCopyService`, `AppealRetentionService`, `SignedFileRetentionService` |

- **Воркер** не має ні API, ні входу, ні ключа підпису токенів: з адрес відповідає лише `/health`. Усі ролі відкривають усі
  бази й мають ключі Data Protection, бо всі читають і пишуть зашифроване.
- **Сервер автентифікації** (`Auth`) обслуговує те, що модуль реєструє в `IModule.MapAuthEndpoints`: `/api/v1/auth`,
  `/api/v1/profile` і `/api/v1/sign-in-providers`. Решту, також `PUT /api/v1/profile/photo`, обслуговує `Web`; `All` — усе. Адреси
  розводить проксі, а те, що його правила й код збігаються, тримає `EndpointPlacementTests`.
- **Токени.** Підписує лише `Auth` (або `All`), `Web` має самі відкриті ключі. Поновлення йде через `ISignInRenewals`: у процесі, що
  видає токени, це звичайний виклик, а у `Web` — запит службовим каналом (`POST /internal/v1/renewals`, HTTP/2, взаємний TLS). Він не
  розриває жодної транзакції: родину refresh-токенів змінює сервер автентифікації у спільній базі. Немає відповіді — 503
  `sign_in_unavailable`, cookie не змінюються.
- **Кількість процесів.** `Organizations:Servers` — скільки процесів обслуговують API кабінету, `Organizations:AuthServers` — скільки
  видають токени (на ці числа діляться ліміти), `Organizations:Processes` — скільки всього відкривають бази (бюджет з'єднань). Роль
  `Web`, `Auth` чи `Worker`, за якої `Processes` не більше за перші два разом, зупиняє запуск: решту роботи не робив би ніхто.
- **Живі повідомлення.** Сповіщення народжується у воркері, а з'єднання браузера тримає веб, тож більш ніж один процес без
  `Realtime:Redis:ConnectionString` не стартує (`RealtimeSettings`). Через Valkey ідуть лише живі повідомлення; там нічого не
  зберігається. Поки він недоступний, спиняються тільки вони: дані лишаються правильними через REST.
- **Обслуговування** ([ADR 0011](adr/0011-maintenance-mode.md)). Стан — один рядок `maintenance_windows` у майстер-базі, а фазу кожен
  процес обчислює сам із цього рядка й годинника (`MaintenanceState`). Запити перевіряє одна брама, `MaintenanceMiddleware`;
  адреса, що працює попри обслуговування, називає причину (`WorksWhileReadOnly`, `WorksDuringMaintenance`). Кожна фонова служба під час
  реєстрації каже, чи вона тоді триває, чи чекає: `AddBackgroundWork<T>(WorkPlace.…, DuringMaintenance.Continues | Pauses)`.

### Шлюз сповіщень

Токен бота Telegram і розмову з Telegram можна винести з процесу, що тримає бази й ключі. З `Gateway:Url` це робить
`services/gateway` ([ADR 0013](adr/0013-notification-gateway.md)); без нього кабінет говорить з Telegram сам, тим самим кодом
(`ODC.Channels.Core`). У модулі Notifications обидва шляхи стоять за `ITelegramTransport` (`DirectTelegramTransport`,
`GatewayTelegramTransport`), клієнт шлюзу — `ODC.Platform/Infrastructure/Gateway`. Кличе лише кабінет; шлюз не має бази, нічого не
пам'ятає й не вирішує, кому що казати. Протокол і межі — `services/gateway/CLAUDE.md`.

### Перевірка за списками довіри ЄС

Із `Validation:Url` вебпроцес під час імпорту питає `services/validation` ([ADR 0014](adr/0014-european-validation-service.md)) про підписи, видавця яких кабінет не
знає. Це EU DSS на Java, окремий процес без бази й ключів; збирає його Maven, а не рішення .NET. Клієнт —
`ODC.Platform/Infrastructure/Validation` (`IEuropeanValidator`), у модулі Documents — `EuropeanChecks` в `Documents/Import`. Висновок і звіти
зберігаються поруч із власним результатом кабінету й не змінюють його. Протокол і межі — `services/validation/CLAUDE.md`.
З `Documents:External:European:Enabled` та сама служба дає довіру до видавця для запрошених підписантів із сертифікатом, виданим у ЄС
(`EuropeanSignatureVerifier` у `Signing/Services`, [ADR 0015](adr/0015-signers-with-eu-certificates.md)): файл перевіряє кабінет, а служба лише каже, чи кваліфікований сертифікат.

### Служба обробки файлів

Зображення, .docx і таблиці для імпорту (XLSX, CSV) — чужі байти. З `Processing:Url` їх розбирає `services/processing`: процес
без бази, ключів кабінету й коду, що їх знає. Без `Processing:Url` усе відбувається в процесі кабінету. Текст сканів розпізнає
лише ця служба (Tesseract); просить про це воркер, коли розпізнавання ввімкнено.

- **До служби** кабінет сам перевіряє розмір, тип, підпис вмісту й місце, сканує файл антивірусом (якщо його налаштовано) і
  ділить чергу між людьми (`FairImageProcessor`, `ConversionLane`).
- **Служба** слухає лише порт 8443 (HTTP/2, TLS 1.2 або 1.3) і впускає лише клієнта з сертифікатом закріпленого центру й
  дозволеним ім'ям (`ClientGate`, `Tls:AllowedClients`). Адрес п'ять: зображення, .docx → PDF,
  розпізнавання тексту, читання таблиць для імпорту, `/health/live`.
- **Відповіді кабінет не довіряє**: зображення перевіряє `RenditionCheck` (будова AVIF, розміри, обсяг; без libvips), PDF —
  той самий суворий читач, що й свої (`ConvertedPdf`).
- Служба, що не відповідає, — 503 `processing_unavailable` з `Retry-After: 30` для фото й перетворень; решта працює.

### Журнали

Процеси стеку пишуть події рядками JSON (CLEF) у власні томи, Fluent Bit читає їх, маскує й передає в OpenSearch. Кабінет не має
до OpenSearch ні мережі, ні пароля й не помічає, що той не працює: буфер — сам файл. Подробиці —
[OBSERVABILITY.md](OBSERVABILITY.md), «Журнали в OpenSearch».

## 3. Модулі

| Модуль | Що входить | База | Контракти для інших |
| --- | --- | --- | --- |
| **Organizations** | адміністрування організацій: список, картка, призупинення, відновлення, видалення, ротація паролів, перелік резервних копій і запит нової | master | `IOrganizationContent` (лічильники вмісту; реалізують Documents і Communication) |
| **People** | структура (підрозділи, типи), користувачі (+ імпорт і експорт), ролі, каталог дозволів, журнал аудиту, `UserDirectory` | master + org | `IAccountProvisioning` (облікові записи із системи організації, для SCIM); піднімає подію платформи `people.left-organization` (`LeftOrganization` у `ODC.Platform/Shared/Domain`) |
| **Identity** | вхід, 2FA, активація (`ActivationChallenge`, `ActivationCleanupService`), мова, сесії, ключі доступу, повторне підтвердження (step-up), вхід через провайдера організації: OpenID Connect (`Auth/Sso`), SAML 2.0 (`Auth/Saml`), або з паролем її каталогу (`Auth/Ldap`): замінюють пароль, не другий фактор, профіль, фото, коди відновлення, кольори інтерфейсу | master | — (поточний користувач — платформа; `Identity.Contracts` порожній, доки іншим щось не знадобиться) |
| **Documents** | документи, їхні види з власними полями й нумерацією, теги, зв'язки, маршрути з етапами й ролями та збережені маршрути, строки етапів із нагадуваннями й огляд виконання, протокол і публічна перевірка паперових копій, реєстр із фільтрами й вивантаженням, історія, перегляди й коментарі документа, додатки (`Packages`), реєстрація в журналах (`Registration`), пошук у текстах файлів (`Search`), шаблони й тексти, з яких сервер робить файл (`Templates`, `Composition`), готові набори видів (`Packs`), контрагенти й договори, імпорт документів, підписаних деінде, підписання за запрошенням без облікового запису (`External`), печатка організації (`Seals`), заступники, групи й заміна учасника, ознайомлення працівників, доручення, анулювання за згодою сторін (`Annulment`), звернення громадян (`Appeals`), справи зі строками зберігання та знищенням, перевірка підписів (`DocumentSignatureVerifier`, IIT), підписані файли інструмента підпису (з квотами), проксі EUSign, список довіри, підтвердження РНОКПП, головна сторінка | org + master (підтвердження списку довіри й РНОКПП) | `IDocumentFacts`, `IRouteFacts`, `IAcquaintanceFacts`, `IResolutionFacts`, `IContractFacts`, `IAppealFacts`, `IDocumentReader` (запити модуля від імені власника ключа: MCP), `ITrustListApproval` (список довіри, що чекає рішення; ним користується команда оператора `trust-list` хоста), події `documents.signing-progressed`, `documents.comment-posted`, `documents.deadline-due`, `documents.deadline-moved`, `documents.external-deadline-due`, `documents.task-taken`, `documents.step-unfilled`, `documents.registered`, `documents.acquaintance-*`, `documents.resolution-*`, `documents.contract-*`, `documents.annulled`, `documents.appeal-*` |
| **Communication** | чати (+ `ChatOffboarding`), новини (+ обговорення, `NewsSeed`), звернення (+ `TicketMail`), зображення новин | org (чати) + master (новини, звернення) | `ICommunicationFacts` (чати), `INewsFacts`, `ITicketFacts`, `ListNewsQuery`, `GetChatMemberIdsQuery`, події `communication.*` |
| **Notifications** | сповіщення, реакції на події, `Notifier`, `NotificationInbox`, живі повідомлення сповіщень; доставка поза кабінет (`Delivery`): налаштування людини, негайні листи й щоденний дайджест, відписка, сповіщення в браузері (Web Push) і Telegram | org (сповіщення й черга доставки) + master (налаштування, дайджести, облік листів і повідомлень, браузери, зв'язки з Telegram) | доменна подія `ItemSeen` (річ побачено), інтеграційні `ContentDeleted` і `ItemWithheld` (процитований текст стирається), `ItemDeleted` (річ видалено) |
| **Integrations** | особисті ключі API (схема автентифікації `ApiKey`, перелік дозволених адрес), читання для ШІ-асистентів (`Mcp`), облікові записи із системи організації (`Scim`) і вебхуки організації (черга доставок і відправник), адреси фонових завдань вивантаження та імпорту (`Exchange`); [ADR 0008](adr/0008-integrations-and-api-keys.md), [INTEGRATIONS.md](INTEGRATIONS.md) | master (ключі, з'єднання SCIM) + org (вебхуки й доставки) | — (`Integrations.Contracts` порожній, доки іншим щось не знадобиться) |

```mermaid
flowchart TB
    Organizations["Organizations<br/>реєстр і життя організацій"]
    People["People<br/>структура, користувачі,<br/>ролі, аудит"]
    Identity["Identity<br/>вхід, 2FA, активація,<br/>профіль"]
    Documents["Documents<br/>документи, підписи,<br/>головна"]
    Communication["Communication<br/>чати, новини, звернення"]
    Notifications["Notifications<br/>сповіщення, листи"]
    Integrations["Integrations<br/>ключі API, вебхуки"]

    Communication -->|ItemSeen, ItemDeleted, ContentDeleted| Notifications
    Documents -->|ListNewsQuery| Communication
    Documents -->|ItemSeen, ItemDeleted, ItemWithheld| Notifications
    Notifications -->|ICommunicationFacts, INewsFacts, ITicketFacts| Communication
    Notifications -->|"IDocumentFacts, IRouteFacts,<br/>IAcquaintanceFacts, IResolutionFacts,<br/>IContractFacts, IAppealFacts"| Documents
    Integrations -->|"IDocumentFacts, IAcquaintanceFacts,<br/>IDocumentReader"| Documents
    Documents -.->|IOrganizationContent| Organizations
    Communication -.->|IOrganizationContent| Organizations
```

Суцільна стрілка — читання чи синхронна дія через контракт постачальника (стрілки збігаються з посиланнями проєктів на
`Contracts`). Пунктир — модуль реалізує контракт іншого: картка організації питає лічильники в усіх реалізацій
`IOrganizationContent` у scope цієї організації.

## 4. Події між модулями

```mermaid
flowchart LR
    Documents -- "documents.signing-progressed<br/>documents.comment-posted<br/>documents.deadline-*<br/>documents.task-taken<br/>documents.step-unfilled<br/>documents.registered<br/>documents.acquaintance-*<br/>documents.resolution-*<br/>documents.contract-*<br/>documents.annulled<br/>documents.appeal-*<br/>notifications.content-deleted<br/>notifications.item-deleted<br/>notifications.item-withheld" --> OB[(outbox_messages)]
    Communication -- "communication.chat-messages-posted<br/>communication.chat-message-edited<br/>communication.news-comment-posted<br/>communication.news-comment-edited<br/>communication.ticket-*<br/>notifications.item-deleted<br/>notifications.content-deleted" --> OB
    People -- "people.left-organization" --> OB
    DP["платформа: Departures (запуск)"] -- "people.left-organization" --> OB
    P["платформа: ExternalParticipants"] -- "organizations.guests-admitted" --> OB
    OB --> D["OutboxDelivery /<br/>OutboxDispatcher"]
    D --> Notifications
    D --> TM["Communication: TicketMail,<br/>ChatOffboarding"]
    D --> SF["Documents: SignedFileOffboarding"]
    D --> NO["Notifications: NotificationOffboarding"]
    D --> WH["Integrations: DocumentWebhooks,<br/>AcquaintanceWebhooks"]
    D --> GA["платформа: GuestAdmission"]
```

Хто на що реагує: `Notifications` — на `documents.signing-progressed`, `documents.comment-posted`, `documents.deadline-due`
(нагадування фонової служби) і `documents.deadline-moved`, `documents.task-taken` (крок виконав інший), `documents.step-unfilled`,
`documents.acquaintance-*`, `documents.resolution-*`, `documents.contract-reminder-due`, `documents.annulled`, `documents.appeal-*`, `communication.chat-messages-posted`,
`communication.chat-message-edited`, `communication.news-comment-posted`, `communication.news-comment-edited` (цитата
оновлюється), `communication.ticket-*` (подано, коментар, стан, виконавець) і на власні події, які
піднімають Documents і Communication: `notifications.item-deleted` (сповіщення про видалене зникають),
`notifications.content-deleted` і `notifications.item-withheld` (цитата стирається); `TicketMail` — на
`communication.ticket-submitted`; `RemindersOfInvitedSigners` (Documents: лист запрошеному без облікового запису) — на
`documents.external-deadline-due`; `DocumentWebhooks` (Integrations: доставки вебхукам організації) — на
`documents.signing-progressed` і `documents.registered`, `AcquaintanceWebhooks` — на `documents.acquaintance-completed`; `ChatOffboarding`, `SignedFileOffboarding` (строк копій підписів людини, що
пішла) і `NotificationOffboarding` (сповіщення, які вона отримала до звільнення, видаляються) — на `people.left-organization`; `GuestAdmission` — на `organizations.guests-admitted`.

- **Запис.** Подія, на яку реагує інший модуль, — інтеграційна (`IIntegrationEvent` +
  `[IntegrationEvent("module.event")]`). `OutboxInterceptor` пише її в `outbox_messages` тієї бази, яку зберігають
  (база організації або master для звернень і новин), у тому самому збереженні — і події сутностей, і ті, що слайс підняв
  через `DomainEvents` перед збереженням (повідомлення чату). Лише вдале збереження передає свої повідомлення запиту
  (`OutboxLedger`); повідомлення збереження, що не вдалося, важать, лише якщо їх запише наступне. Подію, піднято після
  останнього збереження, `DomainEventsDecorator` пише окремим збереженням одразу після успішного запиту (слабша
  гарантія, тому слайси піднімають події до збереження). Події однієї зміни йдуть у порядку `IntegrationEventOrder`:
  `[IntegrationEvent(First = true)]` (допуск гостя) — першими.
  Це залежність, а не лише порядок запису: усі повідомлення одного scope (запиту, реакції) мають спільний `batch`
  (`OutboxLedger.Batch`, стовпець `batch`; повідомлення, яке запуск пише сам, — `Departures`, — партія з одного), перше
  позначене `goes_first`, і решта його партії в тій самій базі відкладається до його наступної спроби (без лічби
  спроби, `OutboxMessage.Postpone`), доки перше не опрацьоване чи не мертве; мертвий допуск нікого не тримає. Візит диспетчера
  додає до своєї сторінки (100 повідомлень) перші повідомлення її партій, навіть якщо вони на неї не потрапили: інакше
  партія, чий допуск записано після цілої сторінки інших її повідомлень, відкладалася б без кінця (R4-V01).
  Ціна цієї залежності (R4-V05): допуск, що падає щоразу, тримає всю партію — кожне повідомлення того самого scope в тій самій базі — протягом пауз його дев'яти невдалих спроб (5 с + 30 с + 2 хв + 10 хв + 5 × 1 год ≈ 5 год 12 хв 35 с). Після десятої він мертвий, і решта партії доставляється без гостя: участі немає, тож `NotificationRecipients` пропускає гостя, і його сповіщення про цю зміну не прийдуть ніколи — `outbox retry` мертвого допуску потім запише участь, але вже опрацьованих сповіщень не повторить; гостя допускає знову лише наступне збереження маршруту чи чату. Мертвий допуск видно в `outbox dead` і на `/health/ready` (`Degraded`).
- **Доставка.** Повідомлення запиту доставляються одразу після нього (`OutboxDelivery`; щонайбільше 30 с і з токеном
  зупинки застосунку, а не запиту, тож клієнт, що пішов, нічого не скасовує). Кожен обробник виконується в
  scope свого (`OrganizationScopes.RunAsServerAsync`: як система, з організацією повідомлення, зі своїми контекстами),
  а облік — стан повідомлення й inbox — живе в окремому контексті (диспетчера або новому для повідомлень запиту) й
  зберігається після кожного повідомлення: обробник, що впав чи почистив свій `ChangeTracker`, не губить ні облік, ні
  інших обробників. Реакції на реакції доставляються одразу до глибини 3 (`OutboxDelivery.MaxDepth`), глибші —
  диспетчером (захист від циклу). `OutboxDispatcher` кожні 5 с
  відвідує лише бази, де план (`OutboxSchedule`: збереження з повідомленнями, наступна спроба невдалої доставки,
  наступне повідомлення після візиту, а також через 5 с — база, візит до якої не вдався: R4-Q07) чекає повідомлення, а раз на хвилину обходить master і кожну готову організацію
  одним індексованим читанням (чекають, мертві, наступне) — так бачить залишене іншими серверами, оновлює лічильники для
  `/health/ready` і прибирає старе. Візит бере `pg_try_advisory_lock` на базу й до 100 повідомлень; залишки беруться
  після хвилини очікування й повторюються з паузами 5 с, 30 с, 2 хв, 10 хв, далі щогодини. Після 10 спроб повідомлення
  мертве: критичний запис у лозі й `/health/ready` degraded; оператор бачить мертві повідомлення
  (`outbox dead КОД|platform|--all`, без вмісту), повертає їх у доставку (`outbox retry КОД|platform ID|--all`: спроби
  забуто, працюючий сервер бере їх під час наступного обходу) або вилучає (`outbox discard КОД|platform ID --yes`) —
  `OutboxAdministration`, кожна зміна в журналі аудиту тієї бази (`outbox.retried`, `outbox.discarded`; R4-Q06); про вилучене повідомлення
  журнал організації має лише тип події й назву винятку, весь текст помилки — журнал платформи й лог (R4-W05).
  Скасування (сервер зупиняється) — не спроба. Опрацьовані повідомлення прибираються через 7 днів, мертві — через 30
  (під час обходу, щонайбільше раз на годину для бази), а рядки inbox живуть, доки живе їхнє повідомлення, і йдуть
  разом із ним (R4-W04: раніше вони зникали через 7 днів, і `outbox retry` мертвого повідомлення в ці тижні вдруге
  запускав обробників, що вже впоралися); `outbox discard` вилучає й рядки inbox повідомлення.
- **Доставка через брокер** (`Outbox:Delivery=Broker`, потребує `Broker:Host`; типово `Inline`, як вище). Книга подій та сама —
  `outbox_messages` у PostgreSQL, — а RabbitMQ лише каже воркерові, де дивитися. Після збереження запит кладе в пам'ять
  **вказівник** (`OutboxPointer`: база, партія, до 200 ідентифікаторів; жодного вмісту) і йде далі (`BrokerOutbox`), а
  `BrokerService` публікує його в `odc.outbox` з підтвердженням. Воркер бере його з кворумної черги `odc.outbox.deliver`,
  читає рядки зі своїми правами під замком диспетчера цієї бази й віддає їх тому самому `OutboxDelivery` (`PointerDelivery`):
  порядок партії, inbox, спроби й аудит не змінюються. Вказівнику не вірять: він лише називає рядки, а доставлені, мертві
  й ті, що чекають паузи після невдачі, пропускаються. Те, що не є вказівником, іде в чергу `odc.dead`.
  Вказівник, що не дійшов, — не невдала спроба: рядки лежать у базі, і їх доставить обхід `OutboxDispatcher` після хвилини
  очікування. Веб у такому разі нічого не доставляє сам. Перевірено наживо 2026-12-26: із зупиненим RabbitMQ запити
  працювали, а події доходили приблизно за 60 с.
- **Сигнали** (`ISignals`, `SignalNames`, обмін `odc.signals`): підказки між процесами — розбудити роботу (пошта, outbox, вебхуки,
  створення організації, резервна копія, індексація, знищення) або забути прочитане (реєстр, дозволи, завершені входи). Сигнал
  можна загубити, повторити чи підробити: отримувач лише читає базу знову, а кожна робота має й власний періодичний обхід.
- **Inbox** (`inbox_messages`: повідомлення + обробник) пам'ятає, які обробники вже отримали повідомлення, тож повтор
  (невдалий обробник, обхід після збою, `outbox retry`) не запускає вдруге того, хто вже впорався. Від двох одночасних
  доставок він не захищає (R4-T06): це робить сам обробник. Обробник отримує лише те,
  що несе подія (немає поточного користувача — `OutboxTests` це перевіряє), і має витримувати повтор: те, що він
  пише в іншу базу, позначається повідомленням (`DeliveredMessage.Id`; сповіщення зберігають його як `OriginId`, а
  унікальний частковий індекс `(origin_id, user_id, kind)` робить це атомарним: дві одночасні доставки лишають одне
  сповіщення). Читання payload і створення обробників відбуваються для кожного повідомлення окремо: збій там — одна
  невдала спроба цього повідомлення, а збій раунду master не зупиняє раунди організацій. Збереження реакції
  аудитуються як система з назвою події (`PendingAudit.BeginReaction`).
- **Отримувачі сповіщень** (`NotificationRecipients`): про організацію чують лише її члени й допущені гості (одне
  читання позицій і участей на організацію); відповіді під новинами кабінету й звернення до платформи — усі
  адресати, кожен у своїй організації. Видалену новину забувають сповіщення всіх активних організацій. Сповіщення зберігаються `Notifications:Retention` (прочитані 180 днів, непрочитані 365), далі їх видаляє
  `NotificationRetentionService` у кожній готовій організації — одразу після старту й далі кожні 6 годин (R4-Q07).
- **Сповіщення поза кабінетом** (`Notifications/Delivery`): обробники подій нічого про це не знають. `DeliveryPlanner` додає рядок
  `notification_deliveries` у те саме збереження, що й сповіщення; `NotificationDeliveryService` щохвилини бере їх на
  оренду, ще раз перевіряє (непрочитане, вибір людини, підтверджена адреса) і ставить лист у `email_outbox` разом із
  ключем `notification_emails`, тож повтор після збою не дає другого листа; `NotificationDigestService` збирає щоденний
  дайджест. Новий канал — реалізація `INotificationChannel`.
- **Вебхуки** (`Integrations/Webhooks`): `DocumentWebhooks` перетворює `documents.signing-progressed` на рядки
  `webhook_deliveries` бази організації, `WebhookDeliveryService` надсилає їх із власними повторами (10 спроб): приймач,
  що не відповідає, не затримує outbox.
- **Пошта** (`IEmailOutbox`): лист потрапляє в `email_outbox` (зашифрований) у збереженні master разом зі зміною
  (`Enqueue`: код активації, повідомлення про зміну адреси чи скидання пароля, блокування другого фактора; `Discard`
  забирає листи відхиленої зміни) або окремим збереженням до відповіді запиту (`SendAsync`: запрошення, лист служби
  підтримки про нове звернення). `SmtpEmailSender` бере листи з таблиці на оренду 15 хв (`FOR UPDATE SKIP LOCKED`, до
  50 через одне з'єднання), зберігає наслідок кожного, щойно сервер відповів, і зупиняє пакет за 5 хв до кінця оренди;
  `EmailQueue` у пам'яті лише будить відправника (без підказки — кожні 15 с). Невдача повторюється з дедалі довшою
  паузою до 10 разів; відмову SMTP розрізняє `SmtpRefusals` (R4-V03): відмова адресата чи вмісту робить лист мертвим,
  тимчасова повторюється. Клас відмови вирішує сесія, а не один лист: та сама остаточна відмова (команда, код, розширений
  код — не текст) двом і більше різним адресатам однієї сесії (для відмови про скриньку, 5.1.x/5.2.x, — різним доменам,
  тож помилкові адреси однієї організації лишаються своїми) — це сервер відмовляє кабінету (ретранслятор не пускає
  зовнішніх адресатів, політика проти відправника): помилка в лозі, ці листи повторюються з паузою, решта сесії йде далі.
  Так само повторюється лист, відмовою якому сервер закрив сесію, що ще нічого не доставила (R4-A02): чия це відмова,
  вона не показала. Решта пакета чекає до наступної спроби цього листа, а в наступних пакетах він іде після інших
  (R4-B03): сервер, що прийняв інший лист, показує, що відмова стосувалася адресата. Пакет обривається й тоді, коли
  після його взяття в черзі з'явився терміновіший лист (код входу; R4-C06): решта повертається в чергу без лічби спроб
  і йде за ним, а з двох обривів поспіль другий спершу надсилає найдавніші листи решти.
  Спершу вирішує команда (MailKit її називає, R4-X01): відмова на `RCPT TO`, `DATA` чи сам лист після прийнятого
  відправника завжди стосується лише того листа — остаточна (скринька, адреса, зокрема `504 5.5.2` Postfix на адресу без
  повного домену, вміст, політика) або тимчасова (коди нашої сторони: вхід, відправник, протокол) — і не затримує інших.
  Збій самої сесії до прийняття відправника — з'єднання, TLS, привітання, вхід, відмова `MAIL FROM` (і тимчасова, 4xx:
  R4-Y03), обірване з'єднання —
  рахує спробу лише листу, на якому стався (тож лист, що його спричиняє, не тримає чергу вічно), а невипробувані листи
  пакета відкладає до його наступної спроби без лічби (`OutboxEmail.Postpone`), і до того відправник не відкриває сесій
  (R4-W01); сесія, що вже доставила лист, черги не зупиняє: лист, на якому стався збій, рахує спробу, а решта пакета
  одразу знову в черзі (R4-X01). Збій, після якого з'єднання живе, теж стосується одного листа (R4-Y01): адресу, яку
  MailKit не може записати або яку відхиляє його перевірка SMTPUTF8, — лист одразу мертвий, решта йде далі
  (`IsUnsendable`; серверові без SMTPUTF8 адреса йде як є, і вирішує його відповідь); інший непередбачений збій рахує
  спробу лише цьому листу, а сесія йде далі, щойно сервер відповів на `NOOP` (R4-Z04). Кабінет і не зберігає таких адрес (`EmailAddress.Normalize`: до «@»
  лише ASCII, домен — в ASCII-формі IDNA), тож його листи не потребують SMTPUTF8. Мертвий лист (усі спроби, остаточна
  відмова, не читається чи адресу не можна записати або надіслати)
  лишається 30 днів для оператора: `email dead` (лише домен адресата, без адреси й вмісту), `email retry ID|--all`
  (спроби забуто, одразу), `email discard ID --yes`; листам, що чекають після збою сервера пошти, `email resume`
  повертає чергу одразу, і працюючі сервери це помічають (R4-X05): паузу відправника закінчує лише її час або знак
  оператора — новий запис `email.resumed` чи `email.retried` у журналі платформи, хоч би що показували годинники машин
  (R4-A01, R4-A02) — `EmailAdministration`, кожна зміна в журналі платформи
  (`email.retried`, `email.resumed`, `email.discarded`), а `/health/ready` відповідає `Degraded` протягом доби після того, як лист став
  мертвим (`DatabaseHealthCheck`, `EmailAdministration.AlertWindow` за `failed_at`; R4-W02, R4-Y05). `Message-ID` листа —
  ідентифікатор рядка, а листи реакції на подію мають ідентифікатори, виведені з повідомлення outbox
  (`EmailOutbox.KeyOf`): повторно надісланий лист поштові програми показують один раз, а повторна доставка реакції не
  ставить у чергу те, що ще чекає (R4-Q04).
- **Поза outbox.** `ItemSeen` (річ побачено) лишається доменною подією в процесі: втрата коштує лише непрочитаної
  позначки. Живі повідомлення (`ILiveMessages`) — прямі.

## 5. Дані

- **Master і база кожної організації** (див. кореневий `CLAUDE.md`, «Databases»). Два контексти EF (`MasterDbContext`,
  `OrganizationDbContext`, платформа) мають набори лише платформи; модель збирають із сутностей платформи
  (`DataPlacement`) і модулів (`IModule.Data`: сутності кожної бази), конфігурації беруть зі збірок
  `ModuleCatalog.Assemblies`. Модулі читають і пишуть свої сутності через `Set<T>()` (розширювальну властивість не можна
  вжити в дереві виразів запиту).
- **Міграції** — у хості (`ModelRules.MigrationsAssembly = "ODC.Web"`), `InitialCreate` на кожен контекст
  (2026-12-26: попередні зведено в одну; бази, створені раніше, не мігруються — їх видаляють, і запуск створює нові) і
  додані після неї;
  `has-pending-model-changes` для обох контекстів порожній (CI).
- **Сутності платформи** лежать у `ODC.Platform/Shared/Domain`: облікові записи (`User`), копії профілів у базі
  організації (`Member`, посади, індивідуальні дозволи), ролі, підрозділи й типи, реєстр організацій, членства й участі,
  аудит, зображення, outbox. Від них залежать автентифікація, дозволи на організацію, `MemberSync`, засів і міграції.
  Сутності модуля чужий модуль навіть не може назвати.
- **Порти платформи, які реалізують модулі:** засів демоданих (`IModuleSeed`: новини — Communication), підстави участі
  гостя (`IParticipationEvidence`: Documents, Communication, Notifications), посилання на файли платформи
  (`IPlatformFileReferences`: звернення — Communication), які збережені файли названо в рядках модуля
  (`IStoredFileReferences`: Documents, Communication; решту платформа видаляє за 30 днів, і лише доки журнал аудиту цієї бази цілий), сліди стертого облікового запису в майстер-базі
  (`IAccountTraces`: Notifications), допуски без входу, які завершує відновлення майстер-бази (`ICredentialCopies`: ключі
  API — Integrations). У `ModuleData` модуль називає ще таблиці, які лише
  доповнюються (`AppendOnly`), сутності, що є роботою людей (`Work`), і теки своїх файлів платформи
  (`PlatformFileCategories`).
- **Старт.** `DatabaseInitializer` платформи мігрує master і кожну організацію, створює дані платформи (ролі, типи
  підрозділів, перша організація й адміністратор, демо-люди) і, лише з `Seed:DemoData`, запускає засів модулів у порядку `ApplicationModules.All`.

## 6. Код усередині модуля: CQRS, імена, журнал, аудит

Рішення — [ADR 0003](adr/0003-cqrs-layout-and-naming.md), [ADR 0004](adr/0004-audit-change-record.md) і
[ADR 0005](adr/0005-folders-by-feature-and-kind.md); кінцеві точки у слайсах —
[ADR 0007](adr/0007-endpoints-in-slices.md) (замінив контролери з [ADR 0006](adr/0006-controllers.md)); модуль інтеграцій —
[ADR 0008](adr/0008-integrations-and-api-keys.md); ролі процесу, брокер і служби довкола —
[ADR 0009](adr/0009-services-around-the-monolith.md), сервер автентифікації — [ADR 0010](adr/0010-authentication-server.md),
режим обслуговування — [ADR 0011](adr/0011-maintenance-mode.md), вивантаження, друковані аркуші й імпорт — [ADR 0012](adr/0012-loading-and-reports.md).

```
ODC.Modules.<Module>/
  <Module>Module.cs                        IModule: сервіси, дані, політики обмеження частоти, групи кінцевих точок
  PublicApi/                               реалізації інтерфейсів контрактів (DocumentFacts, …)
  <Feature>/                               і головна функція: Documents/Documents, Notifications/Notifications
    Commands/<UseCase>/<UseCase>Command.cs record : ICommand<Result<…>> + [RequirePermission] / [NoPermission]
                       <UseCase>Handler.cs internal sealed class : IRequestHandler<…>
                       <UseCase>Endpoint.cs internal sealed class : IEndpoint — адреса, її дозвіл і ліміти
                       <Name>Dto.cs        запит і відповідь, потрібні лише цьому сценарію
    Queries/<UseCase>/…                    так само
    Dtos/<Name>Dto.cs                      типи, спільні для кількох сценаріїв чи сервісу
    Domain/                                сутності, значення, доменні події
    Persistence/                           конфігурації EF Core, множини контекстів, засів
    Services/                              логіка кількох обробників, інтерфейси, фонові служби
    EventHandlers/                         реакції на події
    Endpoints/<Name>Endpoints.cs           спільне для адрес функції (початок, тег, дозвіл) і їх перелік
    Options/                               параметри
    <SubFeature>/                          той самий устрій (News/Discussion, Auth/Activation)
ODC.Modules.<Module>.Contracts/
  Dtos/, Events/, Queries/, Services/      записи й переліки, інтеграційні події, запити, інтерфейси фактів
```

- **Медіатор власний** (`ODC.Platform/Messaging`, як у LMS): обробник `IRequestHandler<TRequest, TResponse>`
  впроваджується напряму, без MediatR; декоратори `Logging(Authorization(AuditScope(DomainEvents(handler))))`. Команда змінює
  (`ICommand<T>`), запит лише читає (`IQuery<T>`); відповідь — `Result` / `Result<T>` з `Error` (тип і код), кінцева
  точка перетворює її на HTTP (`ToOk`, `ToNoContent`, problem details).
- **Імена** (`NamingConventionTests`): `…Command` / `…Query` у теці свого сценарію, `…Handler` і `…Endpoint` поруч із запитом,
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
  в кожній базі організації відхиляє оновлення, обрізання й видалення, крім видалення власником таблиці (роль
  `<база>_owner`, у master — його власник `ConnectionStrings:Database`, тоді як запити master обслуговує роль
  `<master>_app` без права змінювати журнал; R5-Q05) старих записів в одній транзакції із записом
  `audit.archived` — так працює лише архів оператора (`audit-archive`, `AuditArchives`: зашифрований файл,
  звірений, потім видалення; [ADR 0004](adr/0004-audit-change-record.md)). Кожен запис зв'язано з попереднім ланцюжком
  хешів із ключем (`AuditChain`), тож зміну журналу в обхід застосунку видно (`audit-verify`,
  [ORGANIZATION-DATABASES.md](ORGANIZATION-DATABASES.md)).

## 7. Що перевіряють тести

| Тест | Правило |
| --- | --- |
| `ModuleArchitectureTests.Every_project_references_only_what_its_layer_may_use` | за файлами проєктів: ядро — нічого свого, платформа й контракти — лише ядро, модуль — ядро, платформу й контракти, хост — усе |
| `ModuleArchitectureTests.Every_assembly_uses_only_what_its_layer_may_use` | те саме за скомпільованими збірками |
| `ModuleArchitectureTests.The_host_takes_a_module_only_through_its_module_class` | хост знає з модуля лише клас `<Module>Module` (контракти можна) |
| `ModuleArchitectureTests.Only_the_tests_see_the_internals_of_a_server_assembly` | `InternalsVisibleTo` лише для тестів |
| `ModuleArchitectureTests.Every_module_project_is_a_registered_module_with_its_contracts` | кожен проєкт модуля зареєстровано, у кожного є контракти, простір імен і збірка відповідають назві |
| `ModuleArchitectureTests.Every_type_lives_in_the_namespace_of_its_assembly` | простір імен типу починається з назви збірки |
| `ModuleArchitectureTests.A_separate_service_takes_nothing_of_the_cabinet_but_the_leaf_libraries` | служба з `services/` посилається лише на бібліотеки `ODC.Processing.Core` і `ODC.Channels.Core` |
| `ModuleArchitectureTests` (решта) | обробники й кінцеві точки модулів `internal sealed`, кожен запит має дозвіл чи причину без нього, рівно один обробник і реєстрацію, а обробник беруть лише за інтерфейсом; команди з `[RequiresStepUp]` — рівно названі в тесті, а адміністративна команда без нього має причину; `Domain/` без EF, HTTP, конвеєра й інших модулів |
| `LayerArchitectureTests` | усередині платформи: `Shared` знає з інфраструктури лише контексти, `Shared` і `Infrastructure` не знають `Endpoints` |
| `TenancyArchitectureTests` | правила тенантності тримає компілятор (`Microsoft.CodeAnalysis.BannedApiAnalyzers`, `src/BannedSymbols.txt` і `src/BannedSymbols.Outside.txt`; виняток — `#pragma warning disable RS0030` з причиною): базу організації будує лише її адміністрування, організацію обирають лише конвеєр і scope сервера, до приватної теки веде лише сховище, модулі й хост не знають з'єднань і секретів; тест перевіряє, що кожен проєкт читає списки і що кожен запис називає наявний символ |
| `DataPlacementTests` | кожна сутність має базу; лише аудит із ланцюжком, outbox з inbox і резерв місця в обох базах; те, що лише додається (`AppendOnly`) чи є чиєюсь роботою (`Work`), — у своїй базі |
| `OutboxTests`, `OutboxDeliveryTests` | запис разом зі збереженням, доставка раз, повтор, мертве повідомлення, диспетчер у scope організації, допуск перед рештою партії (і на сторінці диспетчера), команди оператора для мертвих повідомлень |
| `BackgroundWorkTests`, `ProcessRoleTests` | кожна фонова служба має одне місце, а веб і воркер разом роблять рівно те, що один процес |
| `MaintenanceSurfaceTests` | які адреси працюють під час обслуговування і чому |
| `PointerDeliveryTests`, `BrokerMessageTests`, `SignalTests` | вказівник без даних, доставка воркером один раз, порядок партії, підроблений вказівник нічого не робить, без брокера доставляє обхід |
| `RealBrokerTests` | те саме на справжньому RabbitMQ ([DEVELOPMENT.md](DEVELOPMENT.md)) |
| `ProcessingConnectionTests`, `RenditionTests`, `ODC.Processing.Tests` | взаємний TLS з обох боків, відмова зміненому зображенню, межі служби |
| `StackSamplesTests`, `LogStackSamplesTests`, `ContainerSamplesTests`, `ProcessingImageTests` | мережі, секрети, права й образи в `deploy/` |
| `EmailTests`, `SmtpRefusalTests` | лист у збереженні зміни, `Discard`, оренда й повтор, класи відмов SMTP |
| `AuditArchiveTests` | архів журналу оператором, тригер лише доповнюваного журналу, архів видаленої організації та перешифрування її архівів |
| `IsolationMatrixTests`, `OrganizationLifecycleTests` | межі організацій (головна сітка безпеки, не змінювалася) |
| `NamingConventionTests` | розкладка CQRS і імена: `…Command`/`…Query` у теці сценарію, `…Handler` поруч, `…Dto` для API, `Async` для задач |
| `FolderLayoutTests` | простір імен = збірка + теки; корінь модуля — лише `<Module>Module.cs`, функції й `PublicApi`; у функції лише сценарії, теки одного виду й підфункції; контракти за видом; у ядрі, платформі, хості й тестових проєктах тека містить файли або теки, не те й інше; сутність у `Domain`, конфігурація в `Persistence`, реакція в `EventHandlers`, кінцева точка у сценарії, група — в `Endpoints`, `…Options` в `Options`, `…Dto` у `Dtos` чи сценарії |
| `EndpointConventionsTests` | кожен клас кінцевої точки відображено рівно один раз, без стану, з розділом API; тіло іншого типу й завелике мають свої коди |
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
  Identity веде вхід, активацію й профіль. Виняток — ключі API: схему `ApiKey` реєструє модуль Integrations, а
  платформа знає лише, як ключ пред'являють і як він звужує дозволи (`ApiKeyDefaults`).

## 9. Чого не робимо

Переглянемо, коли з'явиться конкретна потреба ([ADR 0001](adr/0001-modular-monolith.md)):
- мікрослужби за модулями й брокер як місце, де живуть події: вхід, підпис і документи змінюють дві бази в одному запиті, а
  книга подій — outbox у PostgreSQL ([ADR 0002](adr/0002-transactional-outbox.md)); RabbitMQ несе лише вказівники на неї
  ([ADR 0009](adr/0009-services-around-the-monolith.md)); сервер автентифікації — роль тієї самої програми з тими самими базами, а не
  мікрослужба ([ADR 0010](adr/0010-authentication-server.md));
- окрема база на кожен модуль (бази вже окремі — на організацію);
- винесення перевірки підписів в окремий процес (обробку зображень і .docx уже можна винести: розділ 2);
- перевірка антивірусом через чергу: з'явився б стан «збережено, але не перевірено»;
- кілька процесів без Redis чи Valkey для живих повідомлень (запуск відмовляє; [DEPLOYMENT.md](DEPLOYMENT.md), «Кілька серверів: Redis»).

## 10. Ризики і як їх тримаємо

| Ризик | Що робимо |
| --- | --- |
| Модель EF змінюється непомітно | `has-pending-model-changes` у CI для обох контекстів |
| Сповіщення приходять із затримкою | Повідомлення запиту доставляються одразу після нього; диспетчер бере лише залишки |
| Брокер недоступний або загубив вказівник | Рядки в базі; обхід воркера доставляє їх після хвилини очікування, `/health/ready` degraded |
| Воркер зупинився | Запити працюють, а листи, сповіщення й фонова робота чекають у базі, доки він повернеться (перевірено 2026-12-26: лист пішов за 58 с після повернення). Веб цього у своїй готовності не показує: стежте за воркером окремо |
| Outbox росте | Прибирання опрацьованих (7 днів) і мертвих (30 днів); мертві повідомлення роблять `/health/ready` degraded |
| Обробник, що постійно падає, блокує outbox | Обробник у власному scope, облік в окремому контексті: спроби рахуються, повідомлення стає мертвим, новіші йдуть далі |
| Диспетчер навантажує сотні баз | План `OutboxSchedule` і хвилинний обхід одним індексованим читанням на базу |
| Лист губиться при перезапуску | Лист у `email_outbox` до відповіді запиту; пам'ять лише будить відправника |
| Сповіщення й журнал аудиту ростуть без меж | `Notifications:Retention`; архів журналу оператором (`audit-archive`), за замовчуванням журнал не видаляється |
| Подія змінює форму | Нова назва події; невідому назву диспетчер вважає невдалою спробою, а не втратою |
| Одна база організації недоступна | Диспетчер і читання між організаціями пропускають її (`OrganizationScopes.TryRunAsync`), інші працюють |
| Аудит розкриває секрет нової сутності | `[AuditIgnore]` / `[AuditMask]` на новій сутності з секретом; `AuditChangesTests` |
| Межі розмиваються | Архітектурні тести розділу 7; посилання проєктів у `CODEOWNERS` |
