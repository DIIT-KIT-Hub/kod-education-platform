# Поділ на служби: аналіз і план

> **Стан на 2026-12-26: виконано.** Є ролі `Web` і `Worker` одного застосунку, RabbitMQ з вказівниками на outbox, ізольована
> служба обробки файлів (`services/processing`, власне рішення), Valkey, ClamAV, журнали в OpenSearch через Fluent Bit і
> стек `deploy/stack`; усе запущено разом на одній машині. Рішення — [ADR 0009](adr/0009-services-around-the-monolith.md),
> чинна будова — [ARCHITECTURE.md](ARCHITECTURE.md), розгортання — [STACK.md](STACK.md). Далі — аналіз, як його написано до
> змін; оновлено лише стан знахідок у [додатку](#додаток-знахідки-поза-завданням). Пізніше вхід і видачу токенів теж винесено
> в окрему роль `Auth` ([ADR 0010](adr/0010-authentication-server.md)): ключ підпису токенів більше не в `web`. [ADR 0012](adr/0012-loading-and-reports.md) додав фонові завдання вивантаження
> та імпорту й переніс читання таблиць XLSX і CSV у службу обробки (нижче про `WorkbookReader` написано до цього).
> [ADR 0013](adr/0013-notification-gateway.md) дав токенові бота Telegram окремий процес, шлюз `services/gateway`: у стеку `worker` токена більше не має
> (нижче про `TelegramClient` і токен написано до цього).
> [ADR 0014](adr/0014-european-validation-service.md) додав службу на Java, `services/validation`: перевірку імпортованих документів за списками довіри ЄС.

Цей документ — аналіз сервера станом на 2026-12-25 (гілка `KOD/full-refactoring`, коміт `64b5a98d`) і план, як із
одного процесу зробити кілька окремо розгорнутих. Власник просив: монорепозиторій на кілька рішень, винести те, що
варто винести («авторизацію, завантаження, пошту тощо»), налагодити зв'язок між службами й обрати чергу, запустити
Redis, ClamAV та інше в Docker, перенести журнали в OpenSearch, написати Dockerfile і compose для всього й
обґрунтувати обрану архітектуру.

**Як читати.** Усе про код тут прочитано в коді, а не взято з пам'яті: біля кожного твердження стоїть файл або тип.
Нічого не збирали й не запускали — аналіз статичний, тож усе, що можна перевірити лише запуском, позначено
«**не перевірено запуском**», а оцінки пам'яті й навантаження — «**оцінка**». Чинний стан описують
[ARCHITECTURE.md](ARCHITECTURE.md), [CONTAINERS.md](CONTAINERS.md) і [DEPLOYMENT.md](DEPLOYMENT.md); цей документ їх не
замінює, а каже, що в них зміниться.

**Висновок одним абзацом.** Не мікросервіси, а **ядро, робітник і ізольований обробник**. Ядро (`odc-web`) лишається
модульним монолітом і далі веде вхід, запити, перевірку підписів і живі повідомлення. Усю фонову роботу — доставку подій,
пошту, сповіщення, вебхуки, резервні копії, нагадування — забирає **робітник** (`odc-worker`): той самий образ і ті самі
збірки, запущені в іншій ролі. Розбір чужих байтів нативним кодом (зображення через libvips, .docx → PDF через
LibreOffice) переїздить у **нову окрему службу** `odc-processing` без бази, ключів і виходу в інтернет. Між ядром і
робітником — **RabbitMQ**, але істиною лишається outbox у PostgreSQL: брокер лише будить і розподіляє роботу. Журнали
йдуть у **OpenSearch через Fluent Bit із файлів JSON**. Вхід, запис пошти в транзакції зміни, журнал аудиту й сховище
файлів **не виносимо**: кожен із них став би гіршим (розділ 2).

Зміст: [1. Інвентар](#1-інвентар) · [2. Кандидати](#2-кандидати-в-служби) · [3. Зв'язок](#3-звязок-між-службами) ·
[4. Журнали](#4-журнали-в-opensearch) · [5. Репозиторій](#5-розкладка-репозиторію) · [6. Docker](#6-топологія-docker) ·
[7. План](#7-план-переходу) · [8. Висновок](#8-висновок) · [9. Питання до власника](#9-питання-до-власника) ·
[Додаток: знахідки поза завданням](#додаток-знахідки-поза-завданням)

Скорочення шляхів: `P/` = `src/ODC.Platform/`, `PI/` = `src/ODC.Platform/Infrastructure/`, `W/` = `src/ODC.Web/`,
`M.<Модуль>/` = `src/Modules/ODC.Modules.<Модуль>/`.

## 1. Інвентар

### 1.1. Один виконуваний файл, жодного перемикача ролей

`W/Program.cs` робить три речі тим самим складом служб: веб-хост, старт баз (`InitializeDatabaseAsync`: міграції, ролі
PostgreSQL, підготовка організацій під `MasterLocks.Start`) і **команди оператора** — `OperatorCommands.Parse` відділяє
команду, `OperatorCommands.RunAsync` виконує її й виходить, **не запускаючи хост** (без Kestrel і без фонових служб).
Тобто «той самий образ в іншій ролі» кабінет уже вміє — це й буде основою робітника.

Фонових служб **30**, і всі реєструються **безумовно**: 10 у `PI/DependencyInjection.cs` (рядки 97–321), одна в
`PI/Scanning/ScanningServices.cs:26`, 11 у модулі Documents, 4 у Notifications, 2 в Integrations, 1 в Identity, 1 у хості
(`W/Hosting/WebServiceCollectionExtensions.cs:94`). Налаштування на кшталт «не запускати фонову роботу в цьому процесі»
немає: є лише вимикачі можливостей (Telegram, перевірка цілісності справ, розклад копій). Тому перший крок поділу — саме
перемикач (розділ 7, крок 1).

### 1.2. Фонові служби

«Копії» — як служба не робить роботу двічі, коли процесів кілька. «HTTP» — чи потрібен їй хост запитів: жодна не бере
`HttpContext` (`OrganizationScopes.RunAsync` працює як система без запиту), тож відповідь скрізь «ні», крім двох, що
стережуть сам веб-процес. «Місце» — де вона працюватиме після поділу: **Р** — робітник, **В** — веб, **К** — кожен
процес, якого стосується.

| # | Служба (модуль) | Що читає й пише | Бази | Назовні | Копії | Місце |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | `OutboxDispatcher` (платформа, `PI/Outbox`) | `outbox_messages`, `inbox_messages`; запускає обробників усіх модулів | головна + організацій | що обробники | `pg_try_advisory_lock` на базу | Р |
| 2 | `SmtpEmailSender` (`PI/Email`) | `email_outbox` (`FOR UPDATE SKIP LOCKED`, оренда 15 хв), знаки оператора в `audit_entries` | головна | SMTP | оренда рядків | Р |
| 3 | `OrganizationCreationService` (`PI/Tenancy/Lifecycle`) | `organizations`; створює й видаляє бази та ролі, мігрує, вивозить журнал у `BackupRoot` | головна + організацій; облікові записи власника й адміністрування | — | замок життя організації | Р (частину — К, див. нижче) |
| 4 | `MemberRepairService` (`PI/Tenancy/Members`) | черга `MemberRepairs` **лише в пам'яті** → `members` | організацій | — | своя черга в кожного | К |
| 5 | `AuditCheckpointService` (`PI/Auditing`) | ланцюжок журналу, `audit_checkpoints`, якорі в `BackupRoot/audit/chain` | головна + організацій (ролі застосунку) | — | запис ланцюжка під замком; сама перевірка повторюється в кожному | Р |
| 6 | `BackupService` (`PI/Tenancy/Backups`) | `backup_runs`; `pg_dump`, файли | головна + організацій; власники | — | `MasterLocks.BackupWork` | Р |
| 7 | `MediaCleanupService` (`PI/Media`) | `media_files`, сховище зображень | головна | — | ідемпотентна | Р |
| 8 | `JwtKeyMonitor` (`PI/Identity/Tokens`) | вік і заміна ключа підпису токенів, аудит | головна | файл ключа / HSM | — | В |
| 9 | `RefreshTokenCleanupService` | `refresh_token_families`, `two_factor_redemptions` | головна | — | ідемпотентна | Р |
| 10 | `SignInGuardCleanupService` | `sign_in_guards` | головна | — | ідемпотентна | Р |
| 11 | `UnscannedUploadsNotice` (`PI/Scanning`) | один рядок журналу на старті | — | — | — | В |
| 12 | `LiveSignInCheckService` (хост, `W/Realtime`) | які входи відкритих з'єднань ще чинні | головна | — | свої з'єднання | В |
| 13 | `ActivationCleanupService` (Identity) | `activation_challenges` | головна | — | ідемпотентна | Р |
| 14 | `ApiKeyRetentionService` (Integrations) | `api_keys` | головна | — | `FOR UPDATE` на ключ | Р |
| 15 | `WebhookDeliveryService` (Integrations) | `webhook_deliveries`, `webhook_subscriptions` | організацій | одержувачі, HTTPS | замок + `SKIP LOCKED`, оренда 5 хв | Р |
| 16 | `NotificationRetentionService` (Notifications) | `notifications` | організацій | — | ідемпотентна | Р |
| 17 | `NotificationDeliveryService` | `notification_deliveries`; пошта в `email_outbox`, push, Telegram | організацій + головна | push-служби, Telegram | `SKIP LOCKED`, оренда 5 хв, запис на повідомлення | Р |
| 18 | `NotificationDigestService` | `notification_digests`, `email_outbox`; читає всі організації людини | головна + організацій | — | заявка `ON CONFLICT` | Р |
| 19 | `TelegramPollingService` | `telegram_bots`, `telegram_links` | головна | Telegram | оренда 90 с у `telegram_bots` | Р |
| 20 | `DeadlineReminderService` (Documents) | нагадування строків, зокрема запрошеним без облікового запису, а також ознайомлень, резолюцій, договорів і звернень | організацій | — | унікальні позначки | Р |
| 21 | `RouteUpkeepService` | заміщення відсутніх, адресовані кроки | організацій | — | версія рядка документа | Р |
| 22 | `ExternalUpkeepService` | запрошення зовнішніх підписувачів, листи | організацій + `email_outbox` | — | версія рядка | Р |
| 23 | `DocumentIndexingService` | файли документів → `document_texts` | організацій | — | замок на організацію | Р |
| 24 | `DestructionService` | акти знищення: рядки, потім файли | організацій | — | замок, `FOR UPDATE` | Р |
| 25 | `CaseFileIntegrityService` | повторне читання збережених файлів | організацій | — | замок на організацію | Р |
| 26 | `AppealRetentionService` | стирання заявників старих звернень | організацій | — | замок | Р |
| 27 | `SignedFileRetentionService` | копії підписаних файлів тих, хто пішов | організацій | — | замок | Р |
| 28 | `TrustListRefreshService` | довірчий список у теці процесу; схвалення в `trust_list_approvals` | головна | видавець списку | свій список у кожного | В |
| 29 | `SigningLibraryCheckService` | файли IIT у `wwwroot/lib/eusign` проти маніфесту | — | — | — | В |
| 30 | `ConversionCheckService` | залишки конвертацій, проба конвертера | — | — | — | В |

Три застереження до таблиці:

- **`OrganizationCreationService` має два обов'язки.** Перший — завершувати створення й видалення організацій (робітник).
  Другий — готувати організації, які *старт цього процесу* відклав (`DatabaseInitializer.PrepareDeferredAsync`, позначки
  `OrganizationSchema.Deferred` у пам'яті процесу). Другий треба лишити кожному процесові, що виконує старт баз, тож
  службу доведеться розділити.
- **`MemberRepairs` — єдина черга без запасного шляху.** Вона живе лише в пам'яті (`PI/Tenancy/Members/MemberRepairs.cs`),
  наповнює її `MemberCopies` у процесі, що зберіг обліковий запис, і втрачене лагодить аж наступний старт. Тому служба
  мусить працювати в кожному процесі, що зберігає `User`. Краще зробити чергу таблицею — це окрема дрібна робота
  (додаток).
- **Стан здоров'я фонових служб — у пам'яті того процесу, що їх виконує**: `OutboxStatus`, `IntegrityAlerts`
  (`M.Documents/CaseFiles/Services`), розриви, які пам'ятає `AuditTrails`. Після поділу `/health/ready` веб-процесу їх не
  побачить, тож робітник мусить мати власну перевірку готовності.

### 1.3. Стан і сигнали, що зупиняються на межі процесу

Кабінет уже розрахований на **кілька однакових серверів** (`Organizations:Servers`). Він не знає серверів із *різними
ролями* — саме їх створює поділ.

**Кеші: втрата коштує лише часу.**

| Що | Де | Скільки живе | Що буде в іншому процесі |
| --- | --- | --- | --- |
| `OrganizationRegistry` | `PI/Tenancy/Registry` | знімок на 1 хв; `Invalidate()` діє лише тут | нова організація відповідає 404 до хвилини. Призупинення тримає сам PostgreSQL (`NOLOGIN`), не кеш |
| `AccessCache` | `PI/Tenancy/Authorization` | 1 хв; `Changed()` діє лише тут | читання до хвилини зі старими дозволами; **зміна завжди питає базу** (PIPE-06) |
| `SignInStandings` | `PI/Identity/Tokens` | 5 с для читань | завершений вхід ще 5 с читає; зміна питає базу |
| `FileKeys` / `FileKeyRing` | `PI/Files` | ключі платформи 1 хв | безпечно, але `FileKeyRotation` чекає 3 хв, поки *кожен* процес перечитає ключ: нова служба з файлами мусить тримати те саме правило |
| `AuditChainKeys`, `VapidKeys` | `PI/Auditing`, `M.Notifications/Push` | життя процесу | однаковий рядок `platform_secrets` для всіх |
| `JwtSigningKey` | `PI/Identity/Tokens` | читається раз | режиму «лише перевірка» немає: процес завжди завантажує або **створює** ключ підпису |
| `TrustListStore` | `M.Documents/Signing/Services` | файли на процес, оновлення раз на 12 год | два процеси можуть короткий час довіряти різним спискам; схвалення спільні (`trust_list_approvals`) |
| `CertificateStatus`, `SsoDirectory`, `StorageUsage`, `ReadinessReport` | різні | від 5 с до доби | свої в кожного, шкоди немає |

**Сигнали пробудження: робота лежить у базі, пам'ять лише пришвидшує.**

| Сигнал | Справжнє джерело | Якщо автор в іншому процесі |
| --- | --- | --- |
| `EmailQueue` (`PI/Email`) | `email_outbox` | лист іде не одразу, а до **15 с** пізніше — це коди активації й підтвердження |
| `OutboxSchedule` (`PI/Outbox`) | `outbox_messages` | реакція на подію: пільговий час `OutboxMessage.Grace` (1 хв) плюс обхід раз на хвилину — **до двох хвилин** |
| `OrganizationCreationQueue` | `organizations.state = Creating` | до 30 с |
| `BackupQueue` | `backup_runs` | до 1 хв |
| `WebhookSchedule` (`M.Integrations/Webhooks/Services`) | `webhook_deliveries` | до 1 хв |
| `DocumentIndexQueue`, `DestructionSignal` (`M.Documents`) | неіндексовані файли, акти | до 5 хв |

**Стан, від якого залежить правильність, а живе він лише в пам'яті.**

| Що | Наслідок для поділу |
| --- | --- |
| `MemberRepairs` | див. 1.2 |
| `OrganizationSchema` — позначки «не вдалося» й «відкладено» (`PI/Tenancy/Registry`) | знімає їх лише старт того самого процесу або відновлення роботи організації, оброблене ним. `OrganizationSchema.Latest` береться з міграцій у збірці, і порівняння точне: **процеси з різним набором міграцій уважають організації недоступними**, тож усе, що ходить у бази організацій, випускається разом |
| Пули Npgsql і типи після відновлення з копії | `ClearPoolsOf` чистить лише свій процес; після відновлення «інші сервери перезапускаються» — тепер це стосується й робітника |
| `LiveConnections` (`W/Realtime`) | сокети не поділиш: завершений вхід закриває з'єднання одразу лише у своєму процесі, в інших — за 30 с (`LiveSignInCheckService`) |
| `SignInThrottle` (`M.Identity/Auth/Services`), `RenewalLimiter` | лічать на процес і **не діляться** на `Servers`; жорстку межу тримає спільна таблиця `sign_in_guards` |

**Смуги й обмеження.** Смуги одночасної роботи (`PasswordLane`, `RelayLane` з `RelayBody`, `PdfInspection`,
`XadesInspection`, `IitGate`, `DocumentSignatureChecks`, `SignedFileChecks`, `ConversionLane`, `SpreadsheetLane`,
`ImageFairness` із семафорами `VipsImageProcessor`, `JwtHardwareLane`) захищають пам'ять і процесори *своєї* машини, тому
на кількість серверів не діляться — і це правильно. Обмеження в часі діляться: `RateLimitShare`
(`P/Security/RateLimitShare.cs`) дає кожному серверові частку «межа / `Organizations:Servers`».

**`Organizations:Servers` робить дві різні речі**, і після поділу їх треба розвести:

1. ділить обмеження частоти (`RateLimitShare`, `PersonRateLimits`, `SubmissionLimits`, `ImportLimits`, `ApiKeyLimits`);
2. рахує з'єднання PostgreSQL: `CONNECTION LIMIT` ролей (`OrganizationOptions.AppConnectionLimit()`,
   `DatabaseOptions.ApplicationConnectionLimit`) і попередження про `max_connections`.

Робітник відкриває з'єднання, але запитів не обслуговує. Якщо порахувати його сервером — обмеження веб-процесу
зменшаться вдвічі без причини; якщо не порахувати — PostgreSQL відмовить у з'єднаннях. Потрібне друге налаштування
(розділ 7, крок 1).

**Як кабінет уже дає раду кільком серверам:** рядки з орендою й `SKIP LOCKED`, дорадчі замки PostgreSQL, опитування як
запасний шлях для кожного сигналу, спільні таблиці для того, що мусить бути спільним (`sign_in_guards`,
`two_factor_redemptions`, `storage_reservations`, `trust_list_approvals`), і Redis лише для живих повідомлень SignalR
(`W/Realtime/BackplaneExtensions.cs`, `Realtime:Redis:ConnectionString`). **Каналу між процесами для скидання кешів і
пробудження немає взагалі**: усе тримається на часі життя й опитуванні. І ще одне: за `docs/OPEN-QUESTIONS.md`, запуск із
двома серверами й справжнім Redis досі ніхто не пробував.

### 1.4. Інтеграційні події

Подій **31**. Запис і доставка — `PI/Outbox`: `OutboxInterceptor` пише рядок `outbox_messages` у тому самому збереженні,
що й зміна; після успішного запиту `DomainEventsDecorator` → `DomainEventDispatcher.DeliverRaisedAsync` →
`IIntegrationEventOutbox.DeliverAsync` (реєстрація — `PI/DependencyInjection.cs:150`, реалізація `OutboxDelivery`)
**запускає обробників у процесі запиту, і запит на них чекає**; `OutboxDispatcher` бере лише залишки.

| Хто публікує | Події | У чиєму outbox | Хто реагує |
| --- | --- | --- | --- |
| Communication, чати | `communication.chat-messages-posted`, `chat-message-edited` | організації | Notifications (`ChatNotifications`) |
| Communication, новини й запити | `news-comment-posted`, `news-comment-edited`, `ticket-submitted`, `ticket-commented`, `ticket-status-changed`, `ticket-assigned` | головної | Notifications (`NewsNotifications`, `TicketNotifications`); сам модуль — `TicketMail` (листи) |
| Documents | `documents.signing-progressed` | організації | **шість**: Notifications (`DocumentNotifications`, `DocumentDeadlineNotifications`, `DocumentTaskNotifications`), Integrations (`DocumentWebhooks`), сам модуль (`AnswersOfAppeals`, `InvitationsOfSentDocuments`) |
| Documents | `registered`, `annulled`, `acquaintance-completed` | організації | Integrations (`DocumentWebhooks`, `AcquaintanceWebhooks`); `annulled` — ще й Notifications |
| Documents | `comment-posted`, `deadline-due`, `deadline-moved`, `step-unfilled`, `task-taken`, `acquaintance-requested`, `acquaintance-reminder-due`, `acquaintance-closed`, `appeal-progressed`, `appeal-due`, `contract-reminder-due`, `contract-terms-changed`, `resolution-progressed`, `resolution-due` | організації | Notifications |
| Documents | `external-deadline-due` | організації | сам модуль: `RemindersOfInvitedSigners` (лист у чергу) |
| Communication і Documents (контракт належить Notifications) | `notifications.item-deleted`, `content-deleted`, `item-withheld` | організації (новини — головної) | Notifications (`DeletedItems`, `DeletedContent`) |
| Платформа | `organizations.guests-admitted` (**єдина з `First = true`**) | організації | платформа: `GuestAdmission` пише `Participation` у **головну** |
| Платформа, People | `people.left-organization` | організації | Communication (`ChatOffboarding`), Documents (`SignedFileOffboarding`), Notifications (`NotificationOffboarding`) |

Що важливо для вибору транспорту:

- **Події тонкі.** Майже кожна несе лише ідентифікатори; обробник читає таблиці автора назад через інтерфейс фактів
  (`IDocumentFacts`, `ICommunicationFacts`, `ITicketFacts` …). Ці факти — не просто довідка: вони ще й вирішують, кому
  *досі* можна казати (видимість, допущені гості, аудиторія чату). «Товста» подія заморозила б це рішення на мить, коли
  її породили.
- **Організації в навантаженні немає** (крім `GuestsAdmitted`): її визначає база, де лежить рядок.
- **Три події несуть текст**: `TicketSubmitted.Description`, `TicketCommented.Preview` (тіло повідомлення, можливо з
  персональними даними) і `DocumentStepUnfilled.Step` (назва посади чи групи). У брокері вони лежали б відкритим текстом.
- **Порядок — це залежність, а не побажання** (R4-Q01): рядок несе `Batch` і `GoesFirst`; доставка спершу виконує «перші»
  повідомлення, а решту пачки відкладає без зарахованої спроби (`OutboxDelivery.FindWaitedForAsync`, `PostponeAsync`).
  Поза цим нічого не гарантовано, і обробники читають теперішній стан.
- **Ідемпотентність уже є**: `inbox_messages` (повідомлення, обробник) не дає повторити обробника, що встиг; від двох
  одночасних доставок захищають власні ключі обробників — `Notification.OriginId` = `DeliveredMessage.Id`,
  унікальний ключ `webhook_deliveries (SubscriptionId, EventId, EventType)`, `EmailOutbox.KeyOf` для листів.
- **Події перетинають бази**: `GuestsAdmitted` іде з бази організації в головну, новини й запити — з головної в бази
  багатьох організацій.

**Пастка, яку поділ мусить обійти.** `OutboxDelivery.RunHandlersAsync` (`PI/Outbox/OutboxDelivery.cs:425`) обходить
обробників, **зареєстрованих у цьому процесі** (`EventHandlerCatalog.HandlersOf` повертає порожній список, якщо їх
немає), і за відсутності помилок позначає повідомлення опрацьованим — для всіх. `processed_at` один на повідомлення, а не
на споживача. Отже, процес без модуля Notifications мовчки «доставив» би подію нікому. Поки доставляє лише той, хто має
**всі** модулі, цього не станеться; щойно котрийсь модуль справді піде в інший процес, потрібен стан доставки на
споживача (розділ 3.5).

Подій у пам'яті процесу дві: `ItemSeen` (Notifications; її породжують і GET-запити — читання документа пише в сповіщення
ще до відповіді) і `DocumentFileStored` (Documents → `DocumentIndexQueue`).

### 1.5. Синхронні виклики між модулями

| Контракт | Хто кличе | Шлях |
| --- | --- | --- |
| `IDocumentFacts`, `IRouteFacts`, `IAcquaintanceFacts`, `IResolutionFacts`, `IContractFacts`, `IAppealFacts` (`M.Documents/PublicApi`) | обробники Notifications і Integrations | реакція на подію |
| `ICommunicationFacts`, `INewsFacts`, `ITicketFacts` (`M.Communication/PublicApi`) | обробники Notifications | реакція на подію |
| `IDocumentReader` (`M.Documents/PublicApi/DocumentReader.cs`) | Integrations, `Mcp/Services/McpTools.cs` | **запит**: кожен виклик інструмента MCP; запити модуля йдуть конвеєром від імені власника ключа |
| `ListNewsQuery` | Documents, `Home/Queries/GetDashboard` | **запит**: головна сторінка |
| `GetChatMemberIdsQuery` | хост, `W/Realtime/LiveHub.cs:86` | **живе з'єднання**: кожен сигнал «друкує» |
| `IOrganizationContent` | Organizations, `GetOrganizationHandler` | **запит**: картка організації |
| `ITrustListApproval` | хост, `OperatorCommands` | команда оператора |

Справжніх викликів між модулями на шляху запиту — **чотири**. Решта відбувається в реакціях на події. Контракти
утворюють цикли на рівні збірок контрактів (Notifications ↔ Communication, Notifications ↔ Documents), бо три події
належать своєму споживачеві.

Порти, які визначає платформа: `ILiveMessages` і `ILiveSignIns` (відповідає хост), `IActivationRequests` (Identity;
викликається **всередині транзакції того, хто кличе** — `IdentityService`, `UpdateUserHandler`, `UpdateProfileHandler`),
`IParticipationEvidence`, `IPlatformFileReferences`, `IAccountTraces`, `IMemberTraces`, `ICredentialCopies`, `IPersonalDuties`
(Documents; питає `GET /api/v1/auth/context`), `IModuleSeed` (старт і команди оператора).

### 1.6. Таблиці, ролі PostgreSQL і секрети

**Хто чим володіє** (`IModule.Data`, `PI/Persistence/Contexts/DataPlacement.cs`):

| Власник | Головна база | База організації |
| --- | --- | --- |
| Платформа | облікові записи (`users`, `user_logins`, `user_tokens`, `passkeys`), `roles`, `unit_types`, `refresh_token_families`, `sign_in_guards`, `two_factor_redemptions`, реєстр (`organizations`, `memberships`, `participations`), `media_files`, `email_outbox`, `outbox_messages`, `inbox_messages`, чотири таблиці журналу аудиту, `data_protection_keys`, `platform_secrets`, `backup_runs`, `storage_reservations` | `members`, `staff_positions`, `permission_overrides`, `organization_units`, журнал аудиту, outbox, inbox, `storage_reservations` |
| Identity | `activation_challenges`, `user_palettes`, `identity_providers`, `identity_provider_domains` | — |
| Communication | запити й новини (8 таблиць) | чати (6 таблиць) |
| Documents | `trust_list_approvals`, `tax_number_confirmations` | близько 70 таблиць |
| Notifications | 9 таблиць (налаштування, дайджести, push, Telegram) | `notifications`, `notification_deliveries` |
| Integrations | `api_keys` | `webhook_subscriptions`, `webhook_deliveries` |
| People, Organizations | **нічого** | **нічого** |

People й Organizations власних таблиць не мають: вони працюють із таблицями платформи. `users` пишуть і People
(`UserDirectory`, `ImportUsersHandler`), і Identity, і навіть Documents
(`M.Documents/Signing/Services/SignerTaxNumbers.cs:210` — підтвердження податкового номера). Розділити їх правами на
таблиці не вийде.

**Спільний мінімум кожного, хто зберігає.** Перехоплювачі контекстів (`PI/DependencyInjection.cs`, 160–186: аудит,
ланцюжок, outbox, для головної ще `MemberSync` і `EmailWakeInterceptor`) працюють у *кожному* збереженні. Тому будь-якому
процесові, що пише, потрібні: вставка в таблиці журналу й ланцюжка, outbox та inbox, читання `platform_secrets` (ключ
ланцюжка `audit-chain`) і `data_protection_keys`, реєстр, каталог ролей — і **сертифікат Data Protection**.

**Облікові записи PostgreSQL** (`PI/Tenancy/Databases`: `MasterDatabase`, `OrganizationDatabaseAdmin`,
`OrganizationDatabases`):

| Обліковий запис | Звідки | Хто ним користується сьогодні |
| --- | --- | --- |
| Власник головної бази | `ConnectionStrings:Database` | старт і міграції, копії, архіви журналу, `SaveAsOwnerAsync`; з нього **виводиться** пароль ролі застосунку (`MasterDatabase.ApplicationPasswordOf`, HMAC) і береться шаблон рядків з'єднання організацій; журнал у таблиці `logs`, якщо `ConnectionStrings:Logs` порожній |
| `<master>_app` | похідний, ніде не зберігається | усі запити й фонові служби; права — список на таблицю (`OrganizationDatabaseAdmin.MasterAccessOf`) |
| Адміністрування (`CREATEDB`, `CREATEROLE`) | `ConnectionStrings:Administration` | старт, створення, призупинення, відновлення, видалення організацій, зміна паролів — **зокрема із запитів** |
| `<db>_owner`, `<db>_app` | паролі в `organizations`, зашифровані Data Protection | власник — міграції, копії, вивіз журналу; застосунок — усе інше |

Отже, **веб-процес сьогодні тримає всі облікові записи одразу**: власника й адміністрування — з налаштувань, обидва
паролі кожної організації — розшифрувавши їх. Розшифровує все один перстень ключів Data Protection (назва застосунку
`ODC`, ключі в `data_protection_keys`): призначення (`purpose`) розділяють *використання*, а не *власників*. Хто має
сертифікат і `SELECT` на головну базу, той відкриє паролі власників організацій, ключі файлів, ключ ланцюжка аудиту й
ключі автентифікаторів. Чесний наслідок для цього плану: **сам поділ на процеси таємності не додає**. Її додають три
речі: винести розбір чужих байтів туди, де ключів немає (робимо зараз); забрати у веб-процесу облікові записи власника й
адміністрування (пізніше); розділити перстень ключів (пізніше).

**Вихідні з'єднання:**

| Куди | Хто | Через `PublicAddresses` | Шлях |
| --- | --- | --- | --- |
| SMTP | `SmtpEmailSender` | ні (адреса оператора) | фон |
| Одержувачі вебхуків | `WebhookSender` | так | фон |
| Push-служби браузерів | `PushClient` | так + список хостів | фон; пробне повідомлення — із запиту |
| Telegram | `TelegramClient` | так | фон |
| Видавець довірчого списку | `TrustListRefreshService` | так | фон |
| Надавачі довірчих послуг (OCSP, TSP, CMP) | `EuSignRelay` | так + список хостів | запит |
| OCSP і CRL | `CertificateStatus`; для національних алгоритмів — **сама бібліотека IIT відкриває сокет** | так; для IIT — лише перевірка наперед | запит |
| Постачальники входу (OIDC) | `SsoClient` | так | запит |
| Перевірка зламаних паролів | `PwnedPasswordValidator` | ні (стала адреса) | запит |
| clamd, S3, Redis, збирач OTLP | `ClamAvScanner`, `S3BlobStore`, `RedisBackplane` | ні (адреси оператора) | запит і фон |

Чотири перші рядки — фонова робота, що вже лежить у таблицях-чергах. Це природний робітник із власним виходом в
інтернет; веб-процесові після цього інтернет потрібен лише для підписів, входу через постачальника й перевірки паролів.

## 2. Кандидати в служби

Вердиктів три:

- **окрема служба** — власне рішення й власний образ; із коду кабінету в ній хіба що листова бібліотека із самим
  розбором (розділ 5), без платформи й модулів;
- **робітник** — окремий процес із тих самих збірок, в іншій ролі;
- **лишається в ядрі** — з причиною й тим, що зробити натомість.

| Кандидат | Вердикт | Коли |
| --- | --- | --- |
| Вхід і автентифікація запитів | лишається в ядрі | — |
| Антивірус | окрема служба — він нею вже є (clamd); перевірка лишається синхронною | зараз, у складі стека |
| Кодування зображень (libvips) | **окрема служба** `odc-processing` | зараз |
| .docx → PDF (LibreOffice) | **окрема служба** `odc-processing` | зараз |
| Видобування тексту для пошуку | робітник; розбирачі в `odc-processing` — пізніше | зараз / пізніше |
| Перевірка підписів (бібліотека IIT, читачі PDF і XAdES) | лишається в ядрі; окрема служба — другий випуск | пізніше |
| Відправлення пошти | робітник | зараз |
| Доставка сповіщень (пошта, push, Telegram) | робітник | зараз |
| Вебхуки | робітник | зараз |
| Ключі API й MCP | лишаються в ядрі | — |
| Ретранслятор підпису (`EuSignRelay`) | лишається в ядрі; окрема служба — разом із перевіркою підписів | пізніше |
| Диспетчер outbox і реакції на події | робітник | зараз |
| Резервні копії, обслуговування, життя організацій | робітник; потім окрема роль із підвищеними правами | зараз / пізніше |
| Живі повідомлення (SignalR) | лишаються в ядрі; Valkey стає обов'язковим | зараз |
| Журнал аудиту, сховище файлів | лишаються в ядрі | — |

### 2.1. Вхід і автентифікація: лишається в ядрі

Власник назвав «авторизацію» першим прикладом, тож тут докладно, чому ні.

**Що робить кожен запит** (`PI/Identity/Authentication/JwtAuthenticationHandler`, `PI/Tenancy/Routing/OrganizationMiddleware`):

1. Кукі розшифровує `TokenCookies` — це Data Protection, а не підпис JWT. Відкритого ключа ES256 іншій службі
   **недостатньо**: їй потрібен перстень ключів, який відкриває всі секрети кабінету.
2. `RefreshTokenStore.FindStandingAsync` питає головну базу, чи вхід ще чинний: читання може взяти відповідь із
   `SignInStandings` (5 с), **зміна питає завжди**. Звідти ж беруться ім'я й адреса, яких у токені навмисно немає (JWT-09).
3. `OrganizationMiddleware` для зміни читає свіжі членство, допуски, посади й індивідуальні дозволи з бази організації,
   каталог ролей із головної; якщо в токені є дозвіл на всю платформу — `KeepConfirmedAsync` обходить **кожну базу
   організацій людини** (R2-C04).
4. Команда з `[RequiresStepUp]` питає `refresh_token_families.confirmed_at`.

**Оновлення токенів відбувається всередині будь-якого запиту** (`SignInRenewal` → `RefreshTokenStore.RefreshAsync`):
родина, HMAC, `RenewalLimiter`, `UPDATE` покоління, обліковий запис, `IAccountPermissions.GetUnionAsync` (знову всі бази
організацій), підпис приватним ключем, кукі через `SignInCookies` в `OnStarting`. Щоб видати токен, службі входу потрібні
дані *організацій*.

**Транзакція, яку межа розрізала б.** `PI/Identity/Accounts/AccountSaves.cs` в одній транзакції головної бази замикає
родину токенів (`FOR UPDATE`), рядок `users`, пише `user_tokens` / `user_logins` / `passkeys`, штамп у
`refresh_token_families`, `activation_challenges`, запис і ланку журналу аудиту, лист у `email_outbox` і подію в
`outbox_messages`. Саме на цій атомарності стоять правила «жодна сесія не переживе зміни адміністратора» (R1-Z01),
«жодна зміна власного запису не переживе свого входу» (R1-A02), «лист про зміну пише те саме збереження» (R4-Q03).

**Обліковий запис пишуть не лише в Identity**: People (`UpdateUserHandler`, `CreateUserHandler`, `ImportUsersHandler` — із
компенсацією між базами), Documents (`SignerTaxNumbers.ConfirmAsync`: замок входу, `UPDATE users`, доказ у
`tax_number_confirmations`, аудит і листи в одній транзакції, а суддею — унікальний індекс підтверджених номерів),
Integrations (`CreateApiKeyHandler` замикає вхід і запис).

Окрема служба входу означала б одне з двох. Або **виклик до неї на кожну зміну** — нова точка відмови й затримка на
найгарячішому шляху, а транзакції `AccountSaves`, People й `SignerTaxNumbers` стають розподіленими. Або **обмежена
застарілість** (вірити токенові до п'яти хвилин чи розсилати список відкликаних) — а це послаблює записаний інваріант
«відкликаний вхід одразу нічого не змінює». Перше робить систему гіршою, друге заборонене умовами завдання.

**Що робити натомість.** Те, чого зазвичай хочуть від «служби авторизації», — щоб секрети входу не лежали поруч із
рештою коду, — досягається інакше: розбір чужих файлів виходить із процесу з ключами (2.2), робітник не отримує
приватного ключа JWT узагалі (крок 1), а перстень ключів згодом ділиться за зонами довіри (крок 10).

### 2.2. Завантаження й обробка файлів

Завдання просило бути конкретним щодо правила «файл перевіряється до збереження». Порядок у кожному з двох
десятків місць, що кличуть `UploadScan.RefuseAsync` (чати й запити через `AttachmentStore`, `MediaLibrary.AddAsync`,
`CreateDocumentHandler`, `UpdateDocumentHandler`, додатки, вхідні документи, шаблони, `ComposeDocumentHandler`,
`AddSignatureHandler` з рештою шляхів підпису, імпорт підписаних документів, обидва імпорти з XLSX), один за зразком: дешеві перевірки (тип, розмір, `FileSignatures`) → правила бази →
резерв місця → **`UploadScan.RefuseAsync`** → обробка або шифроване збереження → збереження в базі (одне відхилення від
зразка — у додатку). Усе це — **синхронно в запиті**; після відповіді відбувається лише індексація тексту.

**Антивірус — уже окрема служба, і перевірка лишається синхронною.** `PI/Scanning/ClamAvScanner.cs` говорить із clamd
сирим TCP (`zINSTREAM`, шматки по 64 КБ, чистим є лише точне `stream: OK`), з'єднання на файл, `MaxConcurrentScans` 4 на
сервер. Виносити нема чого — треба лише запустити clamd у стеку. А от зробити перевірку **асинхронною через чергу —
відхилено**: файл довелося б спершу зберегти, а потім перевірити, тобто з'явився б стан «збережено, але ще не
перевірено», карантин і шлях відкликання для вже показаного, підписаного чи пересланого файлу. Інваріант «спершу
перевірка, потім зберігання й обробка» цього не переживе. Вартість синхронності відома й прийнятна: поки clamd
недоступний, `WhenUnavailable=Refuse` зупиняє завантаження й підписання (503 `scanner_unavailable`).

**Зображення: окрема служба, зараз.** `IImageProcessor.ProcessAsync(Stream, long, MediaPurpose, ImageCrop?)`
(`P/Shared/Media/IImageProcessor.cs`) — чиста функція: байти, призначення й рамка на вході, два AVIF із розмірами на
виході; бази за нею немає. Реалізація `PI/Media/VipsImageProcessor` — це **нативний libvips, що розбирає чужі байти в
процесі, який тримає паролі баз, перстень ключів, приватний ключ JWT і ключі файлів**. Діра в декодері зображень сьогодні
відкриває все; у службі без бази, ключів і мережі вона відкриває чужу картинку, що якраз обробляється.

- *Що потрібно:* друга реалізація `IImageProcessor` — через HTTP — у платформі; `FairImageProcessor` та `ImageFairness`
  лишаються в ядрі (справедливість потребує ідентифікатора людини), а семафори місткості переїздять разом із libvips.
  Розгортання одним процесом і далі кодує на місці, тож сам код кодування має бути **один** — у листовій бібліотеці,
  якою користуються і платформа, і служба (розділ 5): друга копія бюджетів і меж розійшлася б із першою.
- *Що коштує:* зображення йде мережею (всередині mTLS); запит чекає ще й на мережу; служба недоступна — фото профілю не
  завантажити, а воно обов'язкове (`AccountSetupMiddleware`), тож нова людина не закінчить активацію, поки служба не
  відповість. Відповідь — 503 із `Retry-After`, як сьогодні `image_busy`.
- *Відповіді не довіряємо:* ядро перевіряє, що повернувся AVIF, що його розміри й вага в межах бюджету призначення
  (`Storage:Images`), і лише тоді зберігає. Служба повертає байти — рішень вона не ухвалює.

**.docx → PDF: окрема служба, зараз.** `IDocumentConverter.ToPdfAsync(byte[])` (`M.Documents/Composition/Services`) уже
має потрібну форму. Сьогодні `LibreOfficeConverter` запускає команду оператора (`Documents:Conversion:Command`) дочірнім
процесом веб-сервера, а ізоляція — справа обгортки оператора (DEPLOYMENT.md). У контейнері це означало б LibreOffice
всередині образу з ключами. У `odc-processing` ізоляцію дає сам контейнер: без мережі, без томів, тільки для читання.
Отриманий PDF ядро перевіряє своїм читачем, як і сьогодні.

**Видобування тексту: робітник зараз, розбирачі — пізніше.** `DocumentIndexingService` → `DocumentIndexer` →
`TextExtraction.ExtractAsync` — єдина обробка файлів, що вже асинхронна, повторювана й ідемпотентна, тож вона просто
їде з робітником. Самі розбирачі (.docx, .xlsx, .odt, текст PDF) — керований код модуля Documents із власними межами
(`PdfLimits`); перенести їх у `odc-processing` можна, але для цього читач PDF має стати окремою бібліотекою. Користь
менша, ніж від libvips, тому це пізніше.

**Книги XLSX** (`PI/Spreadsheets/WorkbookReader`): лишаються. Керований код, жорсткі межі, формули не обчислюються —
виносити мало сенсу.

**Перевірка підписів: зараз лишається, окрема служба — другий випуск.** Це найцінніший із погляду безпеки кандидат:
`IitLibrary` — нативний код (`AllowUnsafeBlocks` є лише в `ODC.Modules.Documents.csproj`), що розбирає ворожі підписи, а
поруч власні читачі PDF, XAdES, ASiC. І він придатний до винесення: `DocumentSignatureVerifier` **не має `DbContext`** —
вхід `SignatureEvidence` (формат, документ, підписані байти, попередня версія, вікно часу, очікуваний податковий номер,
рівень), вихід `VerifiedSignature` або код помилки; обробник збирає все з бази *до* виклику й перевіряє доступ, чергу,
дайджест файлу й номер *після*. Ще одна користь: `IitGate` пускає один виклик бібліотеки на процес, тож пропускну
здатність перевірки ДСТУ підняли б лише копії такої служби.

Чому не в першому випуску:

- служба мусить отримувати **схвалений** довірчий список (`TrustListStore`, схвалення в `trust_list_approvals`), додаткові
  якорі, закріплені маніфестом модулі IIT, власну теку сховища й вихід до OCSP і CRL — зокрема той, що його бібліотека
  IIT відкриває сама;
- її відповідь — рішення безпеки: канал мусить бути автентифікований, а відповідь прив'язана до дайджестів надісланих
  байтів;
- документи підуть до неї відкритим текстом — до трьох великих буферів на підпис;
- справжні підписи тут перевірити нічим: за кореневим `CLAUDE.md`, накопичувальне підписання перевіряли лише
  структурно. Переносити найвідповідальніший код одночасно з рештою поділу — зайвий ризик.

Тому в `docs/ARCHITECTURE.md`, розділ 9, пункт про зображення знімається зараз, а пункт про перевірку підписів стає
«після першого випуску поділу».

### 2.3. Пошта: робітник

`SmtpEmailSender` (`PI/Email`) бере рядки `email_outbox` з орендою, і повідомлення в них уже готове — під час відправлення
він нічого не перечитує. Це найчистіший кандидат у робітники: одна таблиця, одне призначення Data Protection
(`ODC.EmailOutbox.v1`), один пароль (`Email:Password`).

Окрема **служба пошти з власною базою — відхилено**. `IEmailOutbox.Enqueue` додає лист до того самого збереження
головної бази, що й зміна (R4-Q03): лист про скидання пароля не може існувати без самого скидання й навпаки. Служба з
власним сховищем замінила б одну транзакцію двома записами й компенсацією. Тому половина, що *пише*, лишається в
платформі, а та, що *відправляє*, їде в робітник.

Що це дає: пароль SMTP і вихід до поштового сервера є лише в робітника; пауза після збою сесії більше не живе у
веб-процесі. Що коштує: без сигналу лист чекає до 15 с (`EmailQueue` — пам'ять процесу);
сигнал через брокер повертає «одразу» (3.4).

### 2.4. Доставка сповіщень: робітник

`NotificationDeliveryService` і `NotificationDigestService` не мають сигналу в пам'яті — опитують щохвилини й беруть
рядки з орендою, тож переїздять без жодної зміни. Окремою службою їх не зробити: під час доставки `NotificationDeliveries`
перечитує живі дані **обох** баз (чи непрочитане, чи людина досі член або допущений гість, чи адреса підтверджена, який
режим обрано), а канал пошти пише `notification_emails` і `email_outbox` в одній транзакції під замком людини. Це
частина модуля Notifications, а не «універсальний відправник». Разом із нею до робітника переходять токен бота Telegram
(`Notifications:Telegram:BotToken`) і вихід до push-служб; веб-процесові лишається тільки пробне push-повідомлення
(`TestPushHandler`).

### 2.5. Вебхуки — робітник; ключі API й MCP — ядро

`WebhookDeliveryService` та `WebhookSender` мають власні таблиці й оренди — це робітник із виходом до одержувачів.
`ApiKeyAuthenticationHandler` і `POST /api/v1/mcp` — це шлях запиту: кожен інструмент MCP виконує запити модуля Documents
конвеєром від імені власника ключа (`IDocumentReader`). Окрема «служба інтеграцій» стала б фасадом, що ходить у ядро на
кожен виклик.

### 2.6. Ретранслятор підпису: зараз у ядрі

`EuSignRelay` (`M.Documents/Signing/Services`) сам бази не торкається, файлів і ключів не потребує, тримає до 30 МБ на
обмін у 16 смугах і найбільше з усіх говорить із чужими серверами. Тобто це добрий кандидат на службу без стану за тим
самим походженням (маршрут за шляхом у nginx — браузер, CSP `connect-src 'self'` і кукі не змінюються). Заважає одне: вона
мусить знати, **хто питає**. Способів три, і кожен має ціну:

| Спосіб | Ціна |
| --- | --- |
| Спільний перстень ключів: розшифрувати кукі й перевірити антифорджері | найвідкритіша до чужих серверів служба тримала б ключ до всіх секретів — **погано** |
| Короткий квиток, виданий ядром разом із сесією підписання (обліковий запис або запрошення, організація, строк, окремий ключ підпису), у заголовку | службі потрібен лише відкритий ключ; але відкликання перестає бути миттєвим (на строк квитка), а чи прийме бібліотека IIT у браузері ще один заголовок — **не перевірено запуском** |
| `auth_request` у nginx до ядра | найпростіше, але читання бази на кожне повідомлення лишаються |

Жоден не варто вводити в першому випуску: користь (ядро без виходу до надавачів послуг і без пів гігабайта пам'яті на
смуги) з'явиться повністю лише разом із винесенням перевірки підписів, бо перевірка теж ходить до OCSP. Тому
ретранслятор і перевірка підуть разом — як «служба підпису» другого випуску.

### 2.7. Диспетчер outbox і реакції на події: робітник

`OutboxDispatcher` їде в робітник. Важливіше інше: **самі реакції** сьогодні виконуються в запиті, і запит на них чекає.
Одна `documents.signing-progressed` — це шість обробників, кожен у власному scope, із читаннями фактів і записами в інші
бази. З брокером запит публікує вказівник і відповідає, а обробників запускає робітник (розділ 3). Ціну названо там
само: сповіщення з'являється через мить *після* відповіді, а не разом із нею.

### 2.8. Резервні копії, обслуговування й життя організацій: робітник, потім окрема роль

`BackupService`, `AuditCheckpointService`, `OrganizationCreationService`, усі прибирання й нагадування — робітник.
Команди оператора лишаються тим самим виконуваним файлом (у контейнері — одноразовий запуск того самого образу).

Чесне застереження: **сам переїзд не забирає у веб-процесу підвищених прав**. Він і далі тримає власника й
адміністрування, бо:

- його старт мігрує й лагодить ролі (`InitializeDatabaseAsync`);
- запити самі ними користуються: створення організації перевіряє, чи існує база (`OrganizationProvisioning.RegisterAsync`),
  призупинення замикає роль (`NOLOGIN`), **відновлення роботи виконує міграції прямо в запиті**, видалення й зміна
  паролів пишуть як власник;
- пароль `<master>_app` виводиться з пароля власника (`MasterDatabase.ApplicationPasswordOf`);
- рядки з'єднання організацій будуються з рядка власника (`OrganizationDatabases`);
- журнал у таблиці `logs` пише власник, якщо `ConnectionStrings:Logs` порожній;
- роль застосунку може прочитати `organizations.owner_password`, а її перстень ключів — розшифрувати його.

Забрати ці права — окремий крок із п'ятьма передумовами (розділ 7, крок 8). Він дає найбільший приріст безпеки з усього
плану, але це вже зміна моделі облікових записів, а не розкладки процесів. Тому він — пізніше.

### 2.9. Живі повідомлення: ядро, і Valkey стає обов'язковим

Окремий хаб — відхилено:

- `LiveHub.Typing` виконує запит модуля Communication у процесі (`GetChatMemberIdsQuery`, `W/Realtime/LiveHub.cs:86`);
- `ILiveSignIns` закриває з'єднання завершеного входу одразу лише у своєму процесі — в окремому хабі нормою стали б
  30 секунд;
- з'єднання автентифікується тими самими кукі, тобто тим самим перснем ключів.

Натомість після поділу змінюється роль Redis. Сповіщення створює обробник події — тепер у робітнику, — а
`LiveNotificationEvents` шле його через `ILiveMessages`, єдина реалізація якого (`W/Realtime/LiveMessages.cs`) стоїть над
`IHubContext<LiveHub>`. Робітник не має з'єднань, тож мусить публікувати через ту саму шину, що й веб: реєструє SignalR
із `AddBackplane` без `MapHub`. Оскільки це той самий виконуваний файл, тип хаба й, отже, назви каналів однакові
(**не перевірено запуском** — перше, що треба перевірити на кроці 2). Наслідок: **шина живих повідомлень із
необов'язкової стає обов'язковою**, щойно процесів більше за один.

Замість Redis — **Valkey**: Redis 8 поширюється під RSALv2 / SSPLv1 / AGPLv3, а Valkey — відгалуження під BSD-3 із тим
самим протоколом. Власник не хоче купувати ліцензій, тож правильніше не залежати від зміни чужих умов. Чи працює пакет
`Microsoft.AspNetCore.SignalR.StackExchangeRedis` із Valkey без застережень — **не перевірено запуском**.

Шиною ходить **повний текст повідомлень чатів** (`ChatMessageDto`), тому Valkey належить до межі довіри: TLS, окремий
користувач із правом лише на канали з префіксом кабінету, жодного збереження на диск.

### 2.10. Журнал аудиту й сховище файлів: ядро

- **Журнал аудиту.** Ланку ланцюжка пише *транзакція, що пише запис* (`AuditChainInterceptor`, `pg_advisory_xact_lock`).
  Окрема «служба аудиту» розірвала б саме те, заради чого ланцюжок існує.
- **Сховище файлів.** Під `LocalFileStorage` вже стоїть `IBlobStore` із варіантом S3 — це й є «винесене сховище». Окрема
  файлова служба мусила б тримати ключі організацій, тобто стала б ще одним місцем із усіма секретами.
- **Тексти документів (`document_texts`)** лишаються в PostgreSQL: пошук починається з документів, які людина бачить.
  OpenSearch отримує **лише журнали** (розділ 4).

## 3. Зв'язок між службами

### 3.1. Що насправді треба передавати

Після поділу між процесами ходить чотири різні речі, і в них різні вимоги:

| Що | Приклади | Вимога |
| --- | --- | --- |
| **Події** — факти, що сталися | 31 інтеграційна подія (1.4) | не загубити; повторити саме те, що не вдалося; «перші» повідомлення пачки — раніше за решту; мертві — в руки оператора |
| **Накази** — зроби роботу | лист (`email_outbox`), копія (`backup_runs`), створення організації (`organizations.state`), доставка вебхука й сповіщення | наказ мусить з'явитися **разом зі зміною**, що його дала |
| **Сигнали** — підказки | «прокинься, є лист», «реєстр змінився», «вхід завершено» | швидко; втрата нічого не ламає, бо є опитування й час життя кешу |
| **Синхронні відповіді** | закодуй зображення, перетвори .docx, перевір файл антивірусом | запит чекає; великі двійкові тіла |

Обсяг — **оцінка, вимірювань немає**: події породжують дії людей (підпис, коментар, повідомлення в чаті), тож навіть для
організації на тисячі працівників це одиниці, у піку десятки подій на секунду. Будь-який із порівнюваних транспортів має
запас у кілька порядків; пропускна здатність вибору не визначає.

### 3.2. Порівняння

| Вимога кабінету | Лише outbox у PostgreSQL | RabbitMQ | Apache Kafka | NATS JetStream | Redis / Valkey Streams |
| --- | --- | --- | --- | --- | --- |
| Зміна й подія разом | так — це і є outbox | ні: потрібен outbox перед ним | ні: потрібен outbox | ні: потрібен outbox | ні: потрібен outbox |
| Підтвердження й повтор *одного* повідомлення | так (`Attempts`, `NextAttemptAt`) | так: `ack` / `nack`, межа повторів у чергах quorum, DLX | ні: підтверджується зсув розділу; невдале повідомлення тримає розділ або потребує окремих тем повтору | так: `AckWait`, `MaxDeliver` | так: `XACK`, `XAUTOCLAIM`; межа повторів — власним кодом |
| Мертві повідомлення | так: `outbox dead / retry / discard`, з аудитом | обмін мертвих листів і черга | окрема тема, інструменти свої | чергу мертвих будують самі | власним кодом |
| «Перші» в пачці (`goes_first`) | так (`OutboxDelivery.ProcessAsync`) | ні — залежність лишається в базі | лише порядок у розділі | ні | ні |
| Маршрут за подією й організацією | умова в запиті | так: тематичний обмін, ключ маршруту | тема на подію, організація — ключ розділу | так: предмети з шаблонами | ні |
| Сигнал усім процесам | ні: лише опитування (`LISTEN/NOTIFY` — це з'єднання на кожну базу, ADR 0002) | так: обмін `fanout` | незручно: кожному процесові своя група | так | так (pub/sub, не Streams) |
| Розподіл роботи між копіями робітника | дорадчий замок на базу | так: конкурентні споживачі | так: група споживачів | так | так: група споживачів |
| Пам'ять на малому сервері (**оцінка**) | 0 — уже є | 250–350 МБ | 1–1,5 ГБ (JVM) | 50–100 МБ | 0 — Valkey уже є, але потік живе в пам'яті |
| Права на рівні служби | ролі PostgreSQL | користувачі, віртуальні хости, права на обміни й черги | ACL | облікові записи, права на предмети | ACL на ключі й канали |
| Ліцензія | PostgreSQL | MPL 2.0 | Apache 2.0 | Apache 2.0 | Valkey — BSD-3; Redis 8 — RSALv2 / SSPLv1 / AGPLv3 |
| Клієнт .NET | Npgsql (є) | `RabbitMQ.Client` 7 | `Confluent.Kafka` (нативна librdkafka) | `NATS.Net` | `StackExchange.Redis` (є) |

Що з цього випливає:

- **Жоден брокер не замінює outbox.** Гарантію «зміна й подія разом» дає лише запис у тій самій транзакції. Питання
  не «outbox чи брокер», а «чим везти те, що вже записано в outbox».
- **Kafka — відхилено.** Журнал із зсувами не вміє повторити одне повідомлення, не зупинивши розділ; потрібні були б теми
  повтору й власні мертві листи, тобто переписаний `OutboxMessage.Pauses`. Вона розрахована на навантаження, на три
  порядки більше за наше, і сама забрала б до п'ятої частини пам'яті машини розробника.
- **«Лише outbox» — чесний мінімум, і його замало рівно в одному.** Усе працювало б і без брокера: робітник опитує. Але
  тоді реакція на подію запізнюється до двох хвилин, код активації — до 15 с, а скидати кеші між процесами нема чим.
  Скоротити опитування не вихід: диспетчер уже обходить сотні баз, тому ADR 0002 і відмовився від частих обходів.
- **Valkey Streams — найменша добавка** (Valkey і так потрібен для SignalR), але в ньому немає ані маршрутів, ані мертвих
  листів, а шина живих повідомлень, якою йде текст чатів, і транспорт подій опинилися б в одній зоні довіри.
- **NATS JetStream — найсильніший суперник**: найлегший, із підтвердженнями й маршрутами за предметами. Поступається
  RabbitMQ у тому, що важить для цього проєкту: готові мертві листи з межею повторів, права до окремого обміну й черги,
  перевірений сервером автор повідомлення (`user_id`), консоль керування. Якби пам'ять була єдиним критерієм, обрали б
  його.

### 3.3. Рекомендована схема: брокер везе, PostgreSQL пам'ятає

Головна думка: **повідомлення в RabbitMQ — це не подія, а вказівник на рядки `outbox_messages`.** Стан доставки, спроби,
залежність «перших», мертві повідомлення, команди оператора й інбокс лишаються в PostgreSQL точнісінько такими, як є.

```mermaid
flowchart LR
    subgraph web [odc-web]
      H[Обробник запиту] -->|одна транзакція| DB[(зміна + outbox_messages)]
      H -->|після коміту| P[BrokerOutbox.DeliverAsync]
    end
    P -->|вказівник: база, пачка, ідентифікатори| X{{odc.outbox}}
    X --> Q[[odc.outbox.deliver]]
    subgraph worker [odc-worker]
      C[Споживач] -->|замок бази, рядки за ідентифікаторами| D[OutboxDelivery.ProcessAsync]
      D --> I[(inbox_messages, обробники)]
      S[OutboxDispatcher] -->|залишки після Grace| D
    end
    Q --> C
    DB -.-> C
    DB -.-> S
```

**Хто публікує.** Сьогодні `DomainEventDispatcher.DeliverRaisedAsync` після успішного запиту кличе
`IIntegrationEventOutbox.DeliverAsync`, і `OutboxDelivery` запускає обробників на місці. З'являється друга реалізація
інтерфейсу — `BrokerOutbox`: вона публікує вказівник і повертається. Вибір — налаштуванням (`Outbox:Delivery`):

- `Inline` — як сьогодні. Для одного процесу (чинні `deploy/container` і systemd), для модульних тестів і для
  **робітника**: події, які породжує сам робітник (нагадування, реакції на реакції), він доставляє на місці, бо має всіх
  обробників;
- `Broker` — для веб-процесу в стеку з робітником.

**Що у вказівнику.** `{ v, database, batch, messages[] }`: `database` — `master` або ідентифікатор організації; `batch` —
`OutboxLedger.Batch`; `messages` — ідентифікатори рядків. Властивості AMQP: `message_id` = пачка, `type` =
`odc.outbox.saved`, `user_id` = користувач з'єднання (RabbitMQ сам перевіряє, що він збігається зі з'єднанням), заголовок
`traceparent`. **Навантаження події в брокер не потрапляє** — тож і тексти запитів до підтримки (1.4) там не лежать.

**Що робить споживач у робітнику.**

1. Знаходить базу за `database` (організація — через `OrganizationRegistry`; ще не готова — підтверджує й лишає обходу).
2. Бере той самий дорадчий замок бази, що й `OutboxDispatcher`, — так споживач і диспетчер не доставляють одночасно.
3. Читає рядки за ідентифікаторами (не опрацьовані й не мертві) і викликає **наявний**
   `OutboxDelivery.ProcessAsync(database, here, messages, ct)` — із тими самими «першими», відкладанням пачки, інбоксом,
   scope на обробника й `PendingAudit.BeginReaction`.
4. Підтверджує повідомлення брокерові, **хоч би чим скінчилися обробники**: невдача обробника — це спроба рядка
   (`Attempts`, `NextAttemptAt`), і повторить її диспетчер робітника за наявним розкладом пауз.

Споживач **не вірить повідомленню**: із нього беруться лише ідентифікатори, а правду він читає з бази власними правами.
Підроблений вказівник може щонайбільше змусити зазирнути в базу раніше.

**Повтори й мертві листи — два шари, що не змішуються.**

| Збій | Хто відповідає | Що відбувається |
| --- | --- | --- |
| Обробник упав або база організації недоступна | PostgreSQL, як сьогодні | спроба зарахована, паузи 5 с – 1 год, після 10 спроб повідомлення мертве, `/health/ready` degraded, оператор: `outbox dead / retry / discard` |
| Робітник помер посеред доставки | RabbitMQ | не підтверджене повідомлення вручається знову; інбокс не дасть повторити обробника, що встиг |
| Повідомлення щоразу валить споживача | RabbitMQ | межа повторів черги quorum (5) → обмін `odc.dead` → черга для діагностики. Подія не втрачена: рядок лишився, його бере обхід |
| Брокер недоступний під час публікації | веб-процес | **збій брокера не є спробою доставки**: запит відповідає успіхом, збій іде в журнал (через `LogThrottle`) і в метрику, готовність degraded; рядок доставить обхід робітника після `OutboxMessage.Grace` — тобто із запізненням до двох хвилин, без втрат |

Запасного шляху «брокера немає — доставлю сам, як раніше» у режимі `Broker` **не буде**: один режим — один шлях, інакше
поведінку під час збою не вдасться ані передбачити, ані протестувати.

**Обміни й черги** (віртуальний хост `odc`; усе стале описує файл визначень, який брокер читає на старті, тож жодна служба
не має права щось оголошувати):

| Обмін | Тип | Черга | Хто пише | Хто читає |
| --- | --- | --- | --- | --- |
| `odc.outbox` | direct, сталий | `odc.outbox.deliver` — quorum, межа повторів 5, мертві → `odc.dead` | `odc_web` | `odc_worker` |
| `odc.signals` | fanout | тимчасова виключна черга на кожен процес; повідомлення не зберігаються, живуть 30 с | `odc_web`, `odc_worker` | кожен — лише свою |
| `odc.dead` | fanout, сталий | `odc.dead` — обмежена за довжиною | брокер | оператор |
| `odc.events` (**пізніше**, 3.5) | topic, сталий | черга на кожного споживача | ретранслятор outbox | служби без доступу до бази автора |

**Ключі ідемпотентності** не змінюються: `inbox_messages (MessageId, Handler)` і власні ключі обробників від
`DeliveredMessage.Id` (1.4).

**Трасування.** `OutboxMessage.TraceParent` уже зберігає слід зміни, а `OutboxDelivery.StartDelivery` продовжує його в
проміжку `process {type}` — тож слід продовжиться в робітнику без жодної участі брокера. Додається лише проміжок публікації
й заголовок `traceparent` у повідомленні. `ClosedPropagator` лишається закритим назовні: контекст сліду передається
**тільки власним службам** і тільки явно — у повідомленнях брокера й у викликах `odc-processing`.

### 3.4. Сигнали, накази й синхронні виклики

**Накази лишаються рядками PostgreSQL.** `email_outbox`, `backup_runs`, `organizations.state = Creating`,
`webhook_deliveries`, `notification_deliveries` — це вже черги з орендою, повторами, мертвими рядками й командами
оператора, і кожен рядок пишеться в транзакції зміни, що його замовила. Переносити їх у брокер означало б повернути ту
саму проблему подвійного запису, яку outbox розв'язав. Брокер їх лише **будить**.

**Сигнали** (`odc.signals`) несуть лише назву й ідентифікатори і ніколи — дані. Одержувач сприймає сигнал як підказку й
перечитує базу:

| Сигнал | Хто шле | Що робить одержувач |
| --- | --- | --- |
| `email.queued` | будь-який процес після коміту з листом (`EmailWakeInterceptor`) | робітник будить `EmailQueue` — код активації знову йде одразу |
| `webhook.due`, `creation.queued`, `backup.requested`, `index.due`, `destruction.due` | автор роботи | робітник будить відповідну чергу в пам'яті |
| `registry.changed` | хто змінив реєстр організацій | `OrganizationRegistry.Invalidate()` |
| `access.changed` | хто змінив ролі, посади, членство | `AccessCache.Changed()` |
| `sign-in.ended` | хто завершив вхід | `SignInStandings` забуває вхід; веб-процес перечитує базу й закриває його з'єднання — замість чекати 30 с |

Три останні — не обов'язкові, але це якраз той «канал скидання кешів», якого сьогодні немає (1.3), і вони прибирають
хвилинні затримки між копіями. Запасний шлях у кожного лишається: опитування й час життя кешу.

**Синхронні виклики.**

| Виклик | Протокол | Автентифікація |
| --- | --- | --- |
| веб → `odc-processing` (зображення, .docx → PDF) | HTTP/2, двійкові тіла потоком | взаємний TLS: приватний центр сертифікації стека; служба приймає лише сертифікат веб-процесу (а з кроку 11 — ще й робітника) |
| веб → clamd | наявний `INSTREAM` поверх TCP | протокол clamd не має ані автентифікації, ані шифрування — **лише ізольована мережа**, в якій є тільки веб-процес і clamd |
| веб, робітник → PostgreSQL | як сьогодні | облікові записи PostgreSQL; у стеку — сокет у спільному томі, як у чинному `deploy/container/compose.yaml` |
| веб, робітник → RabbitMQ, Valkey | AMQP і RESP поверх TLS | окремий користувач на службу з найменшими правами |
| пізніше: веб → служба підпису | HTTP/2 | взаємний TLS; відповідь прив'язана до дайджестів надісланих байтів |

Чому HTTP, а не gRPC: тіла — файли на десятки мегабайтів, потрібна потокова передача й жодних обмежень на розмір
повідомлення; gRPC приніс би генератор коду й нові цілі збирання, які `CompiledSourceTests` і шлюз CI довелося б окремо
дозволяти. Чому взаємний TLS, а не спільний секрет чи токен: служба без бази не може перевірити токен кабінету, а дати
їй для цього перстень ключів — саме те, заради уникнення чого її виносять.

### 3.5. Коли вказівника стане замало

Вказівник працює, доки споживач має доступ до бази автора — тобто доки це робітник із тими самими збірками. Якщо
колись модуль отримає власну базу чи власну команду, йому знадобиться **повна подія**. Для цього вже зараз видно, що
доведеться додати:

- **стан доставки на споживача**, а не один `processed_at` на повідомлення (пастка з 1.4): ретранслятор публікує подію в
  `odc.events` і позначає `published_at`, кожен споживач має власну чергу й власний інбокс;
- **конверт**: ідентифікатор і код організації (сьогодні їх визначає база), ідентифікатор повідомлення, назва події,
  `OccurredAt`, пачка й ознака «перше», `traceparent`, **версія схеми** (сьогодні зміна форми — це нова назва події);
- рішення щодо трьох подій із текстом і щодо «тонких» подій: або факти стають віддаленим викликом, або подія товстішає й
  заморожує рішення про видимість.

Це свідомо **не входить** у перший випуск: жоден модуль зараз не йде у власний процес, а будувати загальну шину подій на
майбутнє — робота без користувача.

### 3.6. Рекомендація

**RabbitMQ як транспорт вказівників і сигналів; outbox у PostgreSQL лишається єдиним місцем, де живе подія; накази
лишаються рядками PostgreSQL; синхронні виклики — HTTP/2 із взаємним TLS.** Це дає негайну реакцію на події без
виконання обробників у запиті, сигнали між процесами, розподіл роботи між копіями робітника й готове місце для повних
подій — і при цьому не додає жодного нового місця, де подію можна загубити чи підробити.

## 4. Журнали в OpenSearch

### 4.1. Що є сьогодні

`W/Logging/LoggingExtensions.cs` (`AddApplicationLogging`) має чотири виходи:

| Вихід | Коли | Формат | Скільки зберігає |
| --- | --- | --- | --- |
| Консоль | завжди | лише текст, через `SingleLineSink` | — |
| Файл | завжди, вимкнути не можна | `Logs:FileFormat`: `Text` або `Json` (`CompactJsonFormatter`, CLEF) | 31 день, файли до 100 МБ, щонайбільше 200 |
| OTLP (`Serilog.Sinks.OpenTelemetry`) | якщо задано `OTEL_EXPORTER_OTLP_ENDPOINT` | gRPC або `http/protobuf`; одна адреса на журнали, сліди й метрики | буфер у пам'яті |
| Таблиця `logs` у PostgreSQL | якщо є рядок з'єднання й `Logs:DatabaseTable` не порожній | стовпці з `trace_id`, `span_id` | Warning і вище, 90 днів |

Що важливо для вибору:

- **Захист, що діє до появи події, переживе будь-який шлях**: `SecretPaths` (код друкованої копії → `***`),
  `RequestValues` (із запиту в журнал ідуть лише ідентифікатори, переліки, числа, дати — ніколи текст), `LogThrottle`.
- **Захист, що діє лише в текстових виходах**: `SingleLineSink` екранує керівні символи. У JSON їх екранує саме
  кодування JSON, тож підробити рядок журналу не вдасться; але *показувати* такі значення доведеться обережно.
- **«Жодних адрес електронної пошти в журналах» — це правило для авторів коду, а не фільтр.**
- **Збій виходу помітний**: `LogSinkReports` слухає `SelfLog`, рахує `odc.log.failures` і на 15 хвилин робить
  `/health/ready` degraded (`LogSinkHealth`).
- **Таблицю `logs` не читає жоден код** — ні сторінка, ні запит, ні перевірка здоров'я. Нею користується лише оператор:
  SQL за `trace_id` (`docs/OBSERVABILITY.md`, `docs/DEPLOYMENT.md`).
- У події є стала `Application = "ODC"`, але немає нічого, що відрізняло б веб-процес від робітника.

### 4.2. Три шляхи

| | (1) Прямий вихід Serilog → OpenSearch | (2) OTLP → збирач → OpenSearch | (3) Файл JSON → Fluent Bit → OpenSearch |
| --- | --- | --- | --- |
| Зміни в коді | новий пакет, налаштування, правило TLS, перевірка, що він пише в `SelfLog` | жодних: вихід OTLP уже є | малі: зрендерений текст у JSON і назва служби в події (4.3) |
| OpenSearch недоступний | буфер у пам'яті процесу; переповнився — події втрачено; готовність кабінету degraded | черга збирача; але перший відрізок (процес → збирач) — лише пам'ять: збирач недоступний або процес упав — події втрачено, готовність degraded | нічого не втрачено: **файл і є буфер**, Fluent Bit пам'ятає позицію й дочитує; кабінет про збій не знає |
| Хто має пароль OpenSearch | кожен процес кабінету | збирач | лише Fluent Bit |
| Мережа від кабінету до OpenSearch | потрібна | до збирача | **не потрібна взагалі** |
| Журнали nginx, RabbitMQ, Valkey, clamd | ні | окремим приймачем | той самий агент |
| Пам'ять (**оцінка**) | 0 | OpenTelemetry Collector 150–250 МБ; Data Prepper (JVM) 0,7–1 ГБ | 30–60 МБ |
| Зрілість виходу в OpenSearch | пакети спільноти; підтримка .NET 11 **не перевірена** | експортер `opensearch` збирача молодий (**не перевірено**); Data Prepper рідний, але приймає журнали, сліди й метрики на різних входах, а кабінет шле все на одну адресу | вихід `opensearch` рідний і давній |
| Сліди й метрики заодно | ні | так | ні |

Шлях 2 привабливий тим, що не потребує коду, і якби кабінетові були потрібні в OpenSearch ще й сліди, обрали б його. Але
власник просив **журнали**, а для журналів важать три інші речі. По-перше, стійкість: на шляху 2 збій збирача губить
події й погіршує готовність самого кабінету — тобто необов'язкова інфраструктура спостереження починає впливати на
службу, яку спостерігає. По-друге, межа довіри: на шляху 3 процеси кабінету взагалі не мають мережевого шляху до
OpenSearch. По-третє, пам'ять: на машині з 7,7 ГБ Data Prepper не поміститься поруч з OpenSearch і clamd.

### 4.3. Рекомендована схема

```mermaid
flowchart LR
    W[odc-web] -->|/var/log/odc/web/*.log, JSON| V[(том журналів)]
    K[odc-worker] -->|/var/log/odc/worker/*.log| V
    R[odc-processing] -->|/var/log/odc/processing/*.log| V
    V -->|лише читання| F[Fluent Bit]
    N[nginx, RabbitMQ, Valkey, clamd] -->|драйвер журналів Docker → forward| F
    F -->|TLS, користувач odc_ingest| O[(OpenSearch)]
    O --- D[Dashboards, лише 127.0.0.1]
```

**Зміни в кабінеті** (усі в `W/Logging`):

1. JSON-файл має нести й зрендерений текст: `CompactJsonFormatter` пише лише шаблон (`@mt`) і властивості, тож
   повнотекстовий пошук бачив би `"{Method} {Path} responded {StatusCode}"`. Потрібен формат із шаблоном і текстом (`@m`)
   разом.
2. У кожну подію — властивість `Service` (роль процесу: `web`, `worker`), а шлях файлу — свій на роль
   (`Logs:FilePath`).
3. Для стека — `Logs:DatabaseTable=""` (4.5).

**Fluent Bit.** Вхід `tail` із базою позицій на власному томі, буфер на диску, необмежені повтори виходу. Том журналів
монтується лише для читання; тека має права 0700 облікового запису 1654 (`deploy/container/Dockerfile`), тож Fluent Bit
працює під тим самим ідентифікатором і не має жодного іншого тому кабінету. Перетворення CLEF: `@t` → `@timestamp`,
`@l` → `level` (**відсутній `@l` означає Information**), `@m` → `message`, `@mt` → `message_template`, `@x` → `exception`,
`@tr` → `trace_id`, `@sp` → `span_id`; поля рядка запиту (`RequestMethod`, `RequestPath`, `StatusCode`, `Elapsed`,
`Handler`, `ErrorCode`, `DbCommands`, `DbMilliseconds`, `Route`, `Organization`, `UserId`, `ClientIp`) — окремими полями;
решта властивостей — в одне поле `properties`.

**Індекси й зберігання.**

- `odc-logs-app-РРРР.ММ.ДД` — процеси кабінету; `odc-logs-infra-РРРР.ММ.ДД` — nginx, RabbitMQ, Valkey, clamd.
- Шаблон індексу: один шард, **нуль реплік** на одному вузлі (інакше кластер вічно «жовтий»); явні типи названих полів, а
  `properties` — тип `flat_object`, щоб довільні назви властивостей не роздували відображення (наявність типу у версії
  обраного образу — **перевірити**).
- Політика ISM `odc-logs`: видаляти індекси `app` через 31 день (як `Logs:RetainedDays`), `infra` — через 14.
- Модуль безпеки OpenSearch **увімкнений**: `odc_ingest` — лише створення й запис в `odc-logs-*`, без читання;
  `odc_reader` — лише читання, для Dashboards; пароль адміністратора — із секрету; TLS на REST із сертифікатами стека,
  а не з демонстраційними.

**Коли OpenSearch недоступний.** Кабінет цього не помічає: пише у файл, як завжди. Fluent Bit накопичує й дочитує. Втрата
можлива лише тоді, коли OpenSearch або Fluent Bit лежать довше, ніж живуть файли (31 день). Натомість **стежити треба за
самим Fluent Bit** (його кінцева точка здоров'я й метрики) — `LogSinkHealth` кабінету про цей шлях нічого не знає.

### 4.4. Чого в OpenSearch бути не повинно

| Що | Чому | Як не допустити |
| --- | --- | --- |
| Журнал аудиту | його цінність — ланцюжок, тригер «лише додавання» і якорі; копія поза цим нічого не доводить, зате розкриває, хто що робив | `audit_entries` не експортуються ніколи |
| Код друкованої копії (`/verify/…`) | це секрет паперу | у кабінеті — `SecretPaths`; **в nginx чинний зразок пише `$uri`**, тож для стека обов'язкове маскування `$odc_logged_uri` з `docs/DEPLOYMENT.md` («Коди перевірки паперових копій») |
| Журнал помилок nginx | містить цілі рядки запитів із параметрами | не відправляти |
| Журнали PostgreSQL | у тексті помилок бувають оператори з даними, зокрема `ALTER ROLE … PASSWORD` | не відправляти |
| Тіла запитів і відповідей, паролі, коди, ключі | — | кабінет їх не журналює (`RequestValues`); нові рядки журналу — через `[LoggerMessage]` без тексту від людини |
| Адреси електронної пошти | правило кабінету | крім правила для коду — фільтр у Fluent Bit, що маскує все схоже на адресу в `message` та `exception`, як другий рубіж |
| SQL із секретами, адреси вихідних запитів | — | вони є лише в слідах, а сліди в OpenSearch не йдуть |

`ClientIp`, `UserId` і `UserAgent` — персональні дані, і на рівні Information їх у OpenSearch буде багато більше, ніж
сьогодні в таблиці `logs` (там лише Warning і вище). Тому доступ на читання — лише для названих людей, Dashboards — лише
на `127.0.0.1`, строк зберігання — не довший, ніж у файлів.

### 4.5. Таблиця `logs`

У стеку з OpenSearch її варто вимкнути (`Logs:DatabaseTable=""`): це прибирає останню причину, з якої *кожен* процес
журналює як **власник** головної бази (порожній `ConnectionStrings:Logs`), і два з'єднання на процес. Для розгортання
одним процесом без OpenSearch вона лишається. Разом із цим у `docs/OBSERVABILITY.md` і `docs/DEPLOYMENT.md` пошук за
кодом запиту (`traceId`) описується двома способами: SQL або запит у Dashboards.

### 4.6. Рекомендація

**Файл JSON → Fluent Bit → OpenSearch; модуль безпеки ввімкнений, добові індекси з політикою ISM на 31 день, Dashboards
окремим профілем; журнал аудиту, журнали PostgreSQL і журнал помилок nginx в OpenSearch не потрапляють.** OTLP
лишається таким, як є, — для слідів і метрик, коли для них з'явиться збирач; це не частина першого випуску.

## 5. Розкладка репозиторію

Принцип: **`src/` і `tests/` не рухаємо.** На їхні шляхи спираються десятки місць: `ServerAssemblies.SourceProjects()`
(список зашитий у код), `ModuleArchitectureTests`, тести й шлюз CI міграцій (`src/ODC.Web/Migrations`, простір імен
`ODC.Web.Migrations`), `IitManifestTests`, `LicenseNoticesTests`, відносні імпорти кожного `.csproj`, чотири робочі процеси
GitHub, `CODEOWNERS`, Dockerfile і `.dockerignore`. Монорепозиторієм на кілька рішень сховище стає не через переїзд
наявного, а через **появу нового поруч**.

```
OrganizationalDocumentsCabinet.slnx    ядро, як є: хост, платформа, модулі, їхні тести
Directory.Build.props, Directory.Packages.props, global.json, nuget.config
                                       спільні для всього сховища — нове рішення їх успадковує
src/
  ODC.Web/                             один виконуваний файл із ролями: веб, робітник, команди оператора
  ODC.Platform/, ODC.SharedKernel/, Modules/      як є
  ODC.Processing.Core/                 НОВЕ: листова бібліотека — кодування зображень і запуск конвертера
tests/                                 як є; нові тести — в наявних проєктах
  fixtures/processing/                 НОВЕ: файли контракту, які читають тести і ядра, і служби
services/
  processing/                          НОВЕ: окреме рішення
    ODC.Processing.slnx
    src/ODC.Processing/                ASP.NET Core: зображення, .docx → PDF, /health
    tests/ODC.Processing.Tests/
    Dockerfile
deploy/
  container/                           як є: кабінет одним процесом (проба й робочий сервер)
  stack/                               НОВЕ: поділений стек
    compose.yaml                       профілі: основний, scan, logs, dashboards
    stack-setup.sh                     секрети, центр сертифікації, сертифікати служб
    rabbitmq/, valkey/, clamav/, opensearch/, fluent-bit/, nginx/
docs/adr/0009-core-worker-processing.md    НОВЕ: замінює «Чого не робимо» в частині брокера й зображень
```

(Назви проєктів і налаштувань у цьому документі — робочі.)

**Чому робітник — роль, а не проєкт `src/ODC.Worker`.**

- Усе, що потрібне хостові, живе в `ODC.Web` і здебільшого `internal`: журнали, телеметрія, `ServiceCredentials`,
  `DataFolders`, `RuntimeVersion`, `SettingsValidation`, перевірки здоров'я, `ApplicationModules`. Другий хост вимагав
  би спершу винести це в спільну бібліотеку.
- Міграції — у збірці `ODC.Web` (`ModelRules.MigrationsAssembly`), і за ними ж визначається `OrganizationSchema.Latest`:
  робітник однаково мусив би нести цю збірку.
- `CompiledSourceTests` і його двійник у CI відхиляють `Microsoft.NET.Sdk.Worker`; новий проєкт у `src/`, не доданий
  руками до `SourceProjects()`, **мовчки** випав би з-під більшості архітектурних тестів.
- Команди оператора вже доводять, що один виконуваний файл може працювати без Kestrel.
- Один образ, один архів випуску, один SBOM, одна версія — а версія й так мусить бути одна (1.3, `OrganizationSchema`).

Ціна — назва `ODC.Web` для процесу, що не є вебом. Перейменування зачепило б більше, ніж дало б.

**Чому з'являється `src/ODC.Processing.Core`.** Розгортання одним процесом кодує зображення на місці, стек — у службі.
Щоб правило (бюджети, межі пікселів, дозволені завантажувачі, запуск LibreOffice з очищеним оточенням) існувало **в одному
примірнику**, сам розбір виноситься в листову бібліотеку: вона не посилається ні на що з кабінету, на неї посилаються
платформа (`VipsImageProcessor` → сюди), модуль Documents (`LibreOfficeConverter` → сюди) і служба. Це єдиний переїзд
наявного коду в усьому плані.

**Що зміниться в перевірках.**

| Що | Зміна |
| --- | --- |
| `Directory.Build.props`, `Directory.Packages.props`, `global.json`, `nuget.config` | не змінюються. `services/` їх успадковує: той самий SDK, аналізатори, попередження як помилки, файли блокування. Нові пакети в центральному списку: клієнт RabbitMQ |
| `ServerAssemblies.SourceProjects()` і `All` | додати `src/ODC.Processing.Core` — інакше локалізація, розкладка тек і заборонені API його не бачать |
| `ModuleArchitectureTests.MayReference` | нове правило за назвою: листова бібліотека не посилається ні на що з кабінету; на неї — платформа й Documents (для невідомого проєкту тест кидає виняток) |
| `FolderLayoutTests` | самі підхоплять новий проєкт зі списку |
| `TestProjectTests`, `tests/UnitTests.slnf`, `src/TestAssemblies.props` | тести бібліотеки — в наявному `tests/ODC.Platform.UnitTests`, тож нічого. **Тести служби лежать у `services/processing/tests`, а не в `tests/`**: інакше вони стали б «друзями» всього сервера |
| `CompiledSourceTests` і `.github/migrations/compiled-sources.mjs` | `services/**/*.csproj` уже під перевіркою файлів збирання: лише `Microsoft.NET.Sdk` чи `.Web`, жодних нових `<Using>`. Змін не треба — треба дотриматися |
| `NuGetConfigTests` | додати `services` до тек, де шукають чужий `nuget.config` |
| Новий архітектурний тест | проєкти в `services/` посилаються з кабінету лише на листові бібліотеки |
| Новий архітектурний тест | жоден модуль не кличе `AddHostedService` напряму — лише реєстрацію з місцем роботи (крок 1) |
| `ContainerSamplesTests` | не чіпати: він вимагає **рівно двох** закріплених образів у `deploy/container/compose.yaml`. Тому брокер, Valkey й OpenSearch — в окремому `deploy/stack`, із власним `StackSamplesTests` (дайджести всіх образів, обмеження пам'яті, жодного опублікованого порту, крім проксі) |
| `.github/tests/workflow-rules.mjs` | нове завдання `processing` (збирання й тести рішення служби) додається вільно. **Без `--coverage`**: `workflows.test.mjs` дозволяє рівно два таких запуски. Збирання образу чи запуск compose у CI правила забороняють (`docker build / buildx / compose`) — це свідома зміна правил і рішення власника, яке вже чекає в `docs/OPEN-QUESTIONS.md` («Контейнер») |
| CodeQL | збирає лише `src/ODC.Web/ODC.Web.csproj`: код служби поза його графом **не аналізується**, доки не додати другий рядок збирання |
| `vulnerabilities.yml` | читає лише `.slnx` ядра: додати рішення служби |
| Dependabot | додати екосистеми `docker` і `docker-compose` (їх немає й сьогодні, хоча дайджести закріплені) і теку служби |
| `CODEOWNERS` | додати `services/` і `deploy/` — зараз власника не мають |
| `.dockerignore` | це список дозволеного: додати `services/` |
| `release.yml` | другий архів і SBOM для служби; назви файлів публікації закріплені як шлюзи. Випуску ще не було — зараз це дешево |
| Тести з брокером | справжній RabbitMQ службою CI з дайджестом, як PostgreSQL; на сервері збирання тест без брокера падає, а не пропускається (`Required.SkipWhen`) |

## 6. Топологія Docker

### 6.1. Що вже є

`deploy/container` дає **кабінет одним процесом**:

- `Dockerfile` на чотири стадії (клієнт → збирання → публікація, яку можна підмінити архівом випуску, → `aspnet:11.0.1`),
  лише linux/amd64 через модулі IIT; обліковий запис 1654; аргументи контейнера — команди оператора;
- `compose.yaml` для проби: одноразовий `setup` (секрети й центр сертифікації в `trial/`), `db` — PostgreSQL 19 **без
  мережі взагалі**, досяжний через сокет у спільному томі, — `odc` і `proxy` (nginx зі зразком із `deploy/nginx`);
  усім — `read_only`, `cap_drop: ALL`, `no-new-privileges`;
- `compose.production.yaml`: лише кабінет, PostgreSQL і nginx зовні, пам'ять 4 ГБ.

За `docs/CONTAINERS.md` («Що ще не перевірено») ці файли **жодного разу не збирали й не запускали**. Отже, нульовий крок
плану — зібрати й запустити саме їх. Чинне розгортання лишається підтримуваним: роль «усе в одному» нікуди не дівається.

### 6.2. Контейнери поділеного стека

| Контейнер | Образ | Мережі | Секрети | Обліковий запис бази |
| --- | --- | --- | --- | --- |
| `proxy` | nginx | `edge` (порт 443 назовні) | сертифікат TLS сайту | — |
| `web` | образ кабінету, роль веб | `edge`, `bus`, `live`, `proc`, `scan`, `egress-web`; сокет бази | рядки з'єднання (власник і адміністрування — **у першому випуску ще тут**), сертифікат Data Protection, **ключ підпису JWT**, паролі `odc_web` у RabbitMQ і Valkey, клієнтський сертифікат до `processing` | `<master>_app`, `<db>_app`; під час старту й запитів життя організацій — власники й адміністрування |
| `worker` | той самий образ, роль робітник | `bus`, `live`, `egress-worker`; сокет бази | рядки з'єднання, сертифікат Data Protection, `Email:Password`, токен Telegram, паролі `odc_worker`; **ключа JWT немає** | ті самі, плюс власники для копій і створення організацій |
| `migrate` | той самий образ, команда `migrate` | сокет бази | рядки з'єднання, сертифікат Data Protection | власник, адміністрування |
| `processing` | образ служби | лише `proc` | власний серверний сертифікат | — |
| `db` | PostgreSQL 19 | **жодної**; сокет у томі | паролі облікових записів | — |
| `rabbitmq` | RabbitMQ | `bus` | визначення з хешами паролів, сертифікат | — |
| `valkey` | Valkey | `live` | файл ACL, сертифікат | — |
| `clamd` | ClamAV | `scan` | — | — |
| `freshclam` | ClamAV, лише оновлення баз | `egress-av`; том баз спільний із `clamd` | — | — |
| `opensearch` | OpenSearch | `logs` | пароль адміністратора, сертифікати вузла | — |
| `fluent-bit` | Fluent Bit | `logs`; том журналів лише для читання | пароль `odc_ingest` | — |
| `dashboards` | OpenSearch Dashboards | `logs`; порт лише на `127.0.0.1` | пароль `odc_reader` | — |

Правила:

- **Усі мережі, крім `edge` та `egress-*`, внутрішні** (`internal: true`): без виходу назовні й без опублікованих портів.
  Консоль керування RabbitMQ, порти OpenSearch, clamd і Valkey назовні не публікуються взагалі.
- **PostgreSQL лишається без мережі**: сокет у томі монтують `web`, `worker` і `migrate`. Це зберігає властивість
  чинної проби, а правило «TLS до бази на іншій машині» (`DatabaseTransport`) сокета не стосується.
- **clamd не має виходу в інтернет**: бази оновлює окремий контейнер у спільний том (змінні образу, що вимикають одну з
  двох служб, — **перевірити** на обраній версії).
- **Вихід в інтернет поділено**: `egress-web` — до надавачів довірчих послуг, постачальників входу й перевірки паролів;
  `egress-worker` — до SMTP, push-служб, Telegram і одержувачів вебхуків. Docker не фільтрує адреси призначення, тож самі
  правила — у ланцюжку `DOCKER-USER` за підмережами, як уже радить `docs/CONTAINERS.md`.
- **TLS усередині стека — не надмірність**: `RealtimeSettings` поза Development відмовляє Redis на іншій машині без TLS, а
  ім'я контейнера — це «інша машина». Те саме правило треба додати для RabbitMQ.
- **`restart: on-failure` з обмеженням спроб** для `web` і `worker`: код виходу 2 (відмова налаштувань) systemd не
  повторює, а Docker повторював би безкінечно.
- Порядок старту: `setup` → `db` → `migrate` (мусить завершитися успішно) → `rabbitmq`, `valkey`, `processing`, `clamd`
  (здорові) → `web`, `worker` → `proxy`. `opensearch` і `fluent-bit` ні від кого не залежать, і від них — ніхто.

**Перевірки здоров'я.** `web` — наявний `healthcheck.sh` на `/health/live`; `worker` — те саме на внутрішньому порту, де
немає нічого, крім `/health`; `processing` — власний `/health/live`; `db` — `pg_isready`; `rabbitmq` —
`rabbitmq-diagnostics check_running` і `check_local_alarms`; `valkey` — `PING` із TLS і користувачем; `clamd` — `PING` /
`PONG`; `opensearch` — стан кластера з обліковими даними; `fluent-bit` — його кінцева точка здоров'я. До `/health/ready`
кабінету додаються перевірки брокера й служби обробки (degraded, як `BackplaneHealthCheck`), а робітник отримує ті
перевірки, що читають його пам'ять (`OutboxStatus`, `IntegrityAlerts`).

### 6.3. Пам'ять на машині з 7,7 ГБ

Обидва стовпці — **оцінки, не вимірювання**; перший запуск має їх перевірити.

| Контейнер | Межа, МБ | Очікувано, МБ | Як утримати |
| --- | --- | --- | --- |
| `db` | 512 | 250 | `shared_buffers` 128 МБ, `max_connections` 200 |
| `web` | 1024 | 600 | `cpus: 4` — смуги, що рахуються від процесорів, меншають (`PdfInspection`: два розбори по 128 МБ замість шести на 12 логічних процесорах); `Signing:ProxyConcurrentRequests=4` (кожен обмін — до 30 МБ); робочий збирач сміття замість серверного |
| `worker` | 640 | 350 | `cpus: 2`; менший пул з'єднань |
| `processing` | 512 | 150 | `cpus: 2`; одна конвертація за раз |
| `rabbitmq` | 384 | 200 | абсолютна межа пам'яті 256 МБ; журнал черг quorum обмежити (типові 512 МБ — забагато) |
| `valkey` | 64 | 15 | без збереження на диск |
| `proxy` | 32 | 10 | — |
| **Основний профіль** | **3168** | **≈ 1600** | |
| `clamd` | 2048 | 1400 | `ConcurrentDatabaseReload no` — без другої копії баз під час перезавантаження |
| `freshclam` | 256 | 30 | під час оновлення сам завантажує базу для перевірки — на хвилину ще близько гігабайта |
| **Профіль `scan`** | **+2304** | **≈ +1450** | |
| `opensearch` | 1280 | 1100 | купа JVM 512 МБ, один вузол, аналізатор продуктивності вимкнено |
| `fluent-bit` | 64 | 40 | — |
| **Профіль `logs`** | **+1344** | **≈ +1150** | |
| `dashboards` | 640 | 450 | окремий профіль |
| **Усе разом** | **7456** | **≈ 4600** | |

Чесний висновок: **усе одночасно на цій машині працюватиме, але впритул**.

- Docker Desktop на Windows живе у WSL2, якій типово дається половина пам'яті машини — менше, ніж потрібно. У
  `.wslconfig` слід дати близько 6 ГБ і файл підкачки на 4 ГБ; Windows лишиться півтора гігабайта, тож на час повного
  запуску треба закрити середовище розробки й браузер.
- OpenSearch потребує `vm.max_map_count` не менше 262144 у самій WSL.
- Якщо повний запуск виявиться нестабільним, тест на проникнення можна пройти **двома заходами**: основний профіль із
  `scan`, потім основний із `logs`. Dashboards потрібна лише для перевірки її самої.
- Чинна межа 4 ГБ у `compose.production.yaml` розрахована на вісім процесорів і все в одному процесі. Після поділу
  веб-процес менший, але сума не зменшується: поділ пам'ять **не заощаджує**, а розподіляє її й збої.

## 7. План переходу

Кожен крок лишає систему робочою, а тести — змістовними. **Перший випуск поділу — кроки 0–7.** Кроки 4, 5 і 6 не
залежать ані один від одного, ані від кроку 3, тож після кроку 2 їх можна робити в будь-якому порядку.

### Перший випуск

**Крок 0. Основа.** Зібрати й запустити чинні образ і пробу з `deploy/container` — їх ще ніхто не запускав. Написати
ADR 0009 і оновити розділ 9 `docs/ARCHITECTURE.md`. *Ризик:* усе, що знайдеться під час першого запуску образу, — краще
знайти до того, як служб стане дванадцять.

**Крок 1. Ролі в одному виконуваному файлі.**

- `Hosting:Role`: `All` (типово — сьогоднішня поведінка), `Web`, `Worker`.
- Реєстрація фонової роботи з місцем: замість `AddHostedService` — метод платформи, що називає, де служба працює (робітник,
  веб, кожен процес; таблиця 1.2). `AddHostedService` поза ним — заборонений API.
- `OrganizationCreationService` поділити на два обов'язки (1.2).
- Роль `Worker`: Kestrel слухає лише внутрішній порт із `/health`; **без** автентифікації JWT, хаба, SPA, API — отже й
  без ключа підпису токенів і `JwtKeyMonitor`.
- Нове налаштування для бюджету з'єднань (робоча назва `Organizations:Processes`: усі процеси, що відкривають бази);
  `Organizations:Servers` лишається «копії, що обслуговують запити» і далі ділить обмеження частоти. Формули
  `AppConnectionLimit`, `ApplicationConnectionLimit`, попередження про `max_connections`, про спільний `BackupRoot` і про
  шину живих повідомлень переходять на нове.
- *Файли:* `W/Program.cs`, `W/Hosting/*`, `PI/DependencyInjection.cs`, реєстрації модулів, `OrganizationOptions`,
  `DatabaseOptions`, `SettingsValidation`, `src/BannedSymbols.txt`.
- *Тести:* кожна з 30 служб має рівно одне місце; `All` реєструє всі (нічого не змінилося); `Web` + `Worker` разом
  реєструють усі й жодну «робітничу» двічі; роль `Worker` не має схеми автентифікації; формули з'єднань.
- *Ризики:* служба, що не працює ніде; затримки пробудження (до кроку 3 лист чекає до 15 с, реакція на залишки — до
  двох хвилин).

**Крок 2. Стек у Docker: веб, робітник, база, проксі, Valkey.**

- `deploy/stack/compose.yaml` з основним профілем, `stack-setup.sh`, конфігурація nginx і Valkey.
- Робітник реєструє SignalR із шиною без хаба, щоб `ILiveMessages` діставав до браузерів; шина обов'язкова, коли
  процесів більше за один (`SettingsValidation`).
- Події поки доставляє веб-процес на місці, як сьогодні; диспетчер у робітнику бере залишки.
- *Тести:* `StackSamplesTests`; наскрізні сценарії Playwright проти стека; **сповіщення, створене в робітнику, з'являється
  у відкритій сторінці** — це перевірка припущення з 2.9.
- *Ризики:* Valkey із пакетом SignalR; назви каналів; роздільний старт (кожен процес досі сам готує бази під
  `MasterLocks.Start` — це лишається, поки не зроблено крок 8).

**Крок 3. RabbitMQ.**

- Спершу сигнали (`odc.signals`): пробудження пошти, outbox, вебхуків, створення організацій, копій, індексації; скидання
  `OrganizationRegistry`, `AccessCache`, `SignInStandings`.
- Потім вказівники (`odc.outbox`) і `Outbox:Delivery=Broker` для ролі `Web`: `BrokerOutbox`, споживач у робітнику,
  перевірка здоров'я брокера, метрики публікації.
- *Файли:* `PI/Outbox` (нова реалізація `IIntegrationEventOutbox`, споживач), нова тека `PI/Broker` для з'єднання з
  брокером, `deploy/stack/rabbitmq/` (налаштування, визначення, користувачі).
- *Тести* (зі справжнім брокером): подія доставляється рівно тими самими обробниками; «перше» повідомлення пачки — раніше
  за решту; робітник, зупинений посеред доставки, не повторює обробника, що встиг; брокер вимкнено — запит успішний,
  подію доставляє обхід; підроблений вказівник на чужу чи неіснуючу базу нічого не робить; два робітники не доставляють
  одне повідомлення двічі.
- *Ризики:* реакції перестають бути «готовими до відповіді» — тести й сценарії, що читали сповіщення одразу після
  запиту, мусять чекати; збій брокера не має рахуватися спробою доставки.

**Крок 4. Служба `odc-processing`.**

- `src/ODC.Processing.Core`, `services/processing`, віддалені реалізації `IImageProcessor` та `IDocumentConverter`,
  вибір налаштуванням (на місці / у службі), взаємний TLS, перевірка відповіді в ядрі.
- *Тести:* спільні файли `tests/fixtures/processing` — ядро на місці й служба дають той самий результат; пошкоджені,
  завеликі й «бомбові» зображення; служба недоступна → 503 із `Retry-After`; відповідь, що не є AVIF або перевищує
  бюджет, відхиляється.
- *Ризики:* фото профілю обов'язкове — недоступна служба зупиняє активацію нових людей; час запиту зростає на передачу
  тіла.

**Крок 5. Журнали.** Зміни з 4.3, `deploy/stack` — `fluent-bit/`, `opensearch/` (шаблон індексу, політика ISM, ролі й
користувачі), профілі `logs` і `dashboards`, маскування коду в журналі nginx, оновлення `docs/OBSERVABILITY.md`.
*Тести:* форматер JSON (текст, шаблон, слід, назва служби); подія з кодом друкованої копії й з адресою пошти не доходить
до індексу в читаному вигляді; OpenSearch зупинено на годину — після запуску нічого не втрачено.

**Крок 6. Антивірус у стеку.** `clamd` і `freshclam` у профілі `scan`, `WhenUnavailable=Refuse`,
`MaxThreads` ≥ `MaxConcurrentScans`. *Тести:* EICAR відхиляється на кожному шляху завантаження; clamd зупинено —
завантаження й підписання відповідають 503, а не зберігають.

**Крок 7. Тест на проникнення нових меж** (таблиця нижче) і виправлення знайденого.

### Що має спробувати тест на проникнення

| Межа | Що спробувати |
| --- | --- |
| RabbitMQ | вхід `guest` і з чужої мережі; чи може `odc_web` читати чергу доставки або щось оголосити; чи може `odc_worker` писати в `odc.outbox`; підроблений вказівник на чужу організацію, неіснуючі й уже опрацьовані рядки; повторне вручення; повідомлення-«отрута» й заповнення черги; чи недоступна консоль керування; TLS і його пониження |
| Valkey | підписка на канали без облікових даних і з обліковими даними іншої служби; **читання текстів чатів із шини**; публікація підробленого живого повідомлення чужій людині; команди поза правами ACL (`CONFIG`, `KEYS`, `FLUSHALL`) |
| `odc-processing` | запит без клієнтського сертифіката, із сертифікатом іншого центру, з сертифікатом іншої служби; зображення й документи, що вичерпують пам'ять, процесор і диск; вихід у мережу зсередини служби; макроси й зовнішні посилання в .docx; відповідь-підробка (не AVIF, завеликі розміри) — чи відхилить її ядро |
| clamd | доступність порту з мереж, де його не має бути; службові команди протоколу (`SHUTDOWN`, `RELOAD`) від веб-процесу; EICAR у кожному шляху завантаження, зокрема в архіві ASiC; файл понад `StreamMaxLength`; поведінка при зупиненому clamd |
| OpenSearch і Dashboards | доступ без автентифікації; чи може `odc_ingest` читати, видаляти, створювати індекси поза `odc-logs-*`; чи доступна Dashboards не з `127.0.0.1`; ін'єкція в журнал (керівні символи, двонапрямний текст, HTML) і її показ у Dashboards; пошук у журналах адрес пошти, кодів друкованих копій, паролів і токенів |
| Fluent Bit | чи слухає його вхід `forward` лише внутрішню мережу; підроблений запис журналу з іншого контейнера; чи має він доступ до чогось, крім тому журналів |
| Ролі процесу | чи відповідає робітник на щось, крім `/health`; чи є в нього ключ підпису JWT; чи є у веб-процесі пароль SMTP і токен Telegram; запуск із невідомою роллю |
| Мережі | з кожного контейнера — до кожного іншого й назовні: `processing`, `clamd`, `db`, `valkey`, `rabbitmq`, `opensearch` не мають виходу в інтернет; `web` не дістає до SMTP, `worker` — до надавачів довірчих послуг |
| Секрети | немає в шарах образів, у змінних середовища, у `docker inspect`, у журналах старту; права на файли секретів |
| Проксі й кілька копій | `X-Forwarded-For` повз проксі; обмеження частоти з двома копіями `web`; завершення входу закриває живі з'єднання на іншій копії; липкі сесії для запасних транспортів SignalR |
| Те, що не мало змінитися | відкликаний вхід одразу нічого не змінює; чужа організація — 404; файл не зберігається без перевірки; подія не губиться й не доставляється двічі тому самому обробникові |

### Пізніше

**Крок 8. Веб-процес без підвищених прав** — найбільший приріст безпеки з усього плану. Роль обслуговування отримує
власника й адміністрування, а веб-процес їх втрачає. Передумови (усі — з коду):

1. пароль `<master>_app` видається, а не виводиться з пароля власника (`MasterDatabase.ApplicationPasswordOf`);
2. `OrganizationDatabases` бере хост і TLS не з рядка власника;
3. журнал не пише як власник (`ConnectionStrings:Logs` або вимкнена таблиця — після кроку 5 це вже так);
4. старт веб-процесу не мігрує й не лагодить ролі — це робить `migrate` і роль обслуговування;
5. паролі власників організацій недоступні ролі застосунку — окрема таблиця або окремий перстень ключів; вставку в
   `organizations` робить роль обслуговування.

Запити життя організацій (створити, призупинити, відновити, видалити, змінити паролі) стають наказами-рядками, які
виконує роль обслуговування, — так уже працює створення (`OrganizationCreationService`). Тоді ж `BackupRoot` із якорями
ланцюжка аудиту стає недосяжним для веб-процесу.

**Крок 9. Служба підпису:** перевірка підписів (спершу, можливо, лише виклики бібліотеки IIT — `INationalSignatures`) і
ретранслятор із коротким квитком. Після цього веб-процес не має виходу до надавачів довірчих послуг. Потребує перевірки
зі справжніми ключами разом із власником.

**Крок 10. Перстень ключів за зонами довіри** — щонайменше: вхід; обслуговування; вміст (файли й документи); пошта.
Спільними за природою лишаються призначення черги листів і ключ ланцюжка аудиту.

**Крок 11. Розбирачі тексту в `odc-processing`** — після того, як читач PDF стане бібліотекою.

**Крок 12. Повні події в `odc.events`** — лише коли з'явиться споживач без доступу до бази автора (3.5).

**Крок 13. Дрібне з додатка**, що його поділ робить помітнішим: `MemberRepairs` як таблиця, спільний лічильник
`SignInThrottle`.

## 8. Висновок

### Чому саме так

**Тому що код уже сказав, де проходять його шви, і вони не там, де їх зазвичай малюють.**

- Шов між **запитами й фоновою роботою** вже існує: кожна з тридцяти служб тримає роботу в таблиці й захищена орендою
  або замком, а пам'ять лише будить. Робітник — це перемикач реєстрації, а не перебудова.
- Шов між **кабінетом і розбором чужих байтів** теж існує: `IImageProcessor` та `IDocumentConverter` — чисті функції без
  бази. Саме тут межа процесу дає справжню безпеку: нативний розбирач більше не живе поруч із ключами.
- Шва між **модулями** як межі розгортання **немає**: модулі діляться таблицями платформи (`users` пишуть три з них),
  реагують на події, читаючи бази одне одного через факти, і всі разом залежать від одного набору міграцій. Сім служб
  замість семи модулів дали б розподілені транзакції там, де сьогодні одне збереження, і сім копій персня ключів.
- Шва навколо **входу** немає взагалі: він вплетений у кожен запит і в транзакції трьох модулів.

Обрана схема бере все, що поділ може дати зараз: запити не чекають на реакції; збій пошти, копій чи вебхуків не чіпає
веб-процес; вихід в інтернет розведено по ролях; у робітника немає ключа токенів, а у веб-процесу — пароля пошти;
розбір зображень і документів ізольовано. І не платить за те, чого поділ тут дати не може.

Вона також **чесна щодо своїх меж**: у першому випуску веб-процес і робітник тримають однакові паролі баз і той самий
перстень ключів. Таємності між ними немає — вона з'явиться на кроках 8 і 10, і план це називає, а не ховає.

### Що відхилено

| Що | Чому |
| --- | --- |
| Служба на кожен модуль | немає ані окремих даних, ані окремих команд; транзакції стали б розподіленими |
| Служба входу | або виклик на кожну зміну, або послаблений інваріант відкликання (2.1) |
| Служба пошти з власною базою | лист мусить писатися тим самим збереженням, що й зміна (2.3) |
| Асинхронна перевірка антивірусом через чергу | з'являється стан «збережено, але не перевірено» (2.2) |
| Окремий хаб SignalR | залежить від модуля чатів і від миттєвого закриття з'єднань (2.9) |
| Служба аудиту, файлова служба | ланцюжок пишеться в транзакції запису; ключі файлів переїхали б у ще одне місце (2.10) |
| Шлюз, що розшифровує кукі для служб | шлюз тримав би перстень ключів, а чинність входу все одно читалася б із бази |
| Kafka | немає повтору одного повідомлення; пам'ять; надмірність на три порядки (3.2) |
| Події з повним навантаженням у брокері вже зараз | жодного споживача без доступу до бази; тексти запитів лежали б у брокері відкрито (3.5) |
| Прямий вихід Serilog в OpenSearch, OTLP через збирач для журналів | пароль у кожному процесі; втрата подій і погіршена готовність, коли падає засіб спостереження (4.2) |
| Проєкт `ODC.Worker`, переїзд `src/` у `services/` | ламає перевірки й нічого не дає понад роль (розділ 5) |

### Що змінило б це судження

- **Масштаб.** Якщо веб-процесів стане багато, а реакцій — так багато, що один робітник не встигає, робітники множаться
  без змін (конкурентні споживачі й замки). Якщо вузьким місцем стане перевірка підписів ДСТУ (один виклик бібліотеки на
  процес), крок 9 переходить із «пізніше» в «зараз».
- **Команда.** Якщо модуль отримає окрему команду з власним ритмом випусків, йому знадобляться власна база й повні події
  (крок 12) — і тоді служба на модуль перестає бути вигаданою.
- **Замовники.** Замовник, якому потрібен кабінет на одній машині без Docker, лишається з роллю «усе в одному» — тому її
  не можна прибирати. Замовник із вимогою «розбір підписів — в ізольованому середовищі» чи «адміністратор бази не має
  ключів застосунку» пересуває кроки 9, 8 і 10 наперед.
- **Вимірювання.** Жодної цифри навантаження в цьому документі немає. Якщо перший запуск стека покаже, що RabbitMQ на
  малому сервері коштує більше, ніж дає, запасний варіант готовий: сигнали й вказівники через Valkey — схема 3.3 від
  транспорту не залежить.

### Рекомендація

**Перший випуск поділу: ядро `odc-web`, робітник `odc-worker` із тих самих збірок, окрема служба `odc-processing` для
зображень і .docx → PDF; RabbitMQ везе вказівники на outbox і сигнали, Valkey — живі повідомлення, clamd перевіряє
файли синхронно, журнали йдуть у OpenSearch через Fluent Bit. Вхід, запис пошти, аудит, сховище файлів і перевірка
підписів лишаються в ядрі.** Далі — за порядком цінності для безпеки: веб-процес без підвищених прав, служба підпису,
поділ персня ключів.

## 9. Питання до власника

1. **RabbitMQ чи легший шлях?** Рекомендація — RabbitMQ. Якщо пам'ять малого сервера важить більше за готові мертві
   листи й права на черги, альтернативи — NATS JetStream або Valkey без окремого брокера.
2. **Реакції після відповіді.** У режимі з брокером сповіщення з'являється за мить *після* відповіді запиту, а не разом
   із нею. Чи це прийнятно для всіх реакцій, зокрема `GuestsAdmitted` (допуск гостя з'являється в головній базі трохи
   пізніше за збереження маршруту)?
3. **Valkey замість Redis** — через ліцензію Redis 8. Згода?
4. **Таблиця `logs`**: вимкнути в стеку з OpenSearch (4.5)?
5. **Розгортання одним процесом** лишається підтримуваним назавжди чи лише до першого випуску?
6. **Збирання образів у CI** — правила зараз це забороняють; рішення вже чекає в `docs/OPEN-QUESTIONS.md`.
7. **Повний стек на машині розробника**: одночасно все (впритул, із закритим середовищем розробки) чи двома заходами?
8. **S3 у стеку** (MinIO чи інше сховище, якого ще не пробували) — у першому випуску чи тека на томі?

## Додаток: знахідки поза завданням

Знайдено під час читання, без перевірки запуском. Що з цього виправлено, каже останній стовпець (звірено з кодом).

| Що | Де | Чому важить | Стан на 2026-12-26 |
| --- | --- | --- | --- |
| Подія про видалений коментар новини, ймовірно, потрапляє не в той outbox | `M.Communication/News/Discussion/Commands/DeleteNewsComment/DeleteNewsCommentHandler.cs:63`: `ContentDeleted` через `DomainEvents`, зберігається лише головна база; `OutboxInterceptor` таку подію пропускає, і вона пишеться окремо в outbox організації того, хто видаляв | цитата в сповіщенні стирається не в тій організації, де сповіщення лежить; запис події не атомарний зі зміною | **виправлено**: подію піднімає сам коментар, тож вона пишеться в outbox майстер-бази в збереженні видалення |
| Шаблон .docx розбирається до перевірки антивірусом | `CreateDocumentTemplateHandler`, `UpdateDocumentTemplateHandler`: `InspectAsync` перед `UploadScan.RefuseAsync` | правило — перевірка до обробки | **виправлено**: обидва обробники спершу перевіряють файл антивірусом, потім розбирають |
| Оголошення відсутності без замка й версії рядка | `M.Documents/Substitution/Services/RouteUpkeep` (`MemberAbsence`) | два процеси одночасно можуть двічі породити `DocumentSigningProgressed` — стосується вже й кількох серверів | **виправлено**: рядок відсутності замикається й перечитується під замком, тож другий процес нікого не сповіщає вдруге |
| `MemberRepairs` лише в пам'яті | `PI/Tenancy/Members/MemberRepairs.cs` | втрачена копія профілю лагодиться аж наступним стартом | **виправлено**: черга — таблиця `member_repairs` майстер-бази, рядок пишеться разом зі зміною облікового запису, а воркер щохвилини бере те, що лишилося |
| Перевірка цілісності справ читає лише пам'ять | `IntegrityHealthCheck` → `IntegrityAlerts`, хоча `DocumentIntegrity.CountOpenAsync` уміє рахувати з бази | після перезапуску готовність «здорова», доки служба не перечитає | **виправлено**: готовність питає бази організацій, які процес ще не перевірив. Так само `EvidenceAlerts` (поновлення доказів): перевірка `documents-evidence` є в кожному процесі, тож про прострочене поновлення каже й веб, коли воркер зупинився |
| Подія, породжена після останнього збереження, може загубитися | `OutboxDelivery.WriteAsync`: окреме збереження; його збій лише журналюється | рідкісний шлях, але без повтору | **виправлено**: запис повторюється до 10 с, а втрату показують критичний рядок логу, метрика `odc.outbox.lost` і готовність |
| `SignInThrottle` і `RenewalLimiter` не діляться на кількість серверів | `M.Identity/Auth/Services/SignInThrottle.cs`, `RefreshTokenStore` | N серверів дають N разів більше безкоштовних невдач (жорстку межу тримає `sign_in_guards`) | **виправлено**: кожен сервер застосовує свою частку |
| Після відновлення роботи організації позначка «не вдалося» в інших процесах лишається | `OrganizationSchema` | решта процесів відповідає 503 до перезапуску | **виправлено**: кожен процес сам перевіряє таку організацію знову, з паузами від 1 до 15 хв |
| Для віддаленого збирача OTLP немає правила TLS; ресурсні атрибути не доходять до журналів | `SettingsValidation`; вихід OTLP із `ignoreEnvironment: true` | на відміну від PostgreSQL, SMTP і Redis | **виправлено**: колектор на іншій машині — лише `https`; логи, сліди й метрики мають один ресурс |
| Зразок nginx пише в журнал код друкованої копії | `deploy/nginx/odc.conf` (`$uri`); маскування описане, але не ввімкнене | стає важливим, щойно журнал nginx кудись відправляють | **виправлено**: `$odc_logged_uri` маскує код без огляду на регістр |
| Dependabot не стежить за образами; `deploy/` без власника | `.github/dependabot.yml`, `.github/CODEOWNERS` | дайджести оновлюються лише вручну | **виправлено**: стежить за образами `Dockerfile` і compose; `deploy/` і `services/processing/` мають власника |
| Контракт без зовнішнього споживача | `ListUnitOptionsQuery` (People) | можна зробити внутрішнім | **виправлено**: запит перенесено в сам модуль |
| Файли, осиротілі після збою між комітом і видаленням | `SignedFileRetentionService` | чи знайде їх наступний обхід — не з'ясовано | **виправлено** для всіх тек сховища (`StoredFileOrphanService`) і зображень (`MediaCleanupService`) |
