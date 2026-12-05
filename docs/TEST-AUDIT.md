# Аудит тестів (етап A плану [TEST-PLAN.md](TEST-PLAN.md))

Стан на 2026-12-05, гілка `KOD/full-refactoring` після модульного моноліту. Документ робочий: етапи B і C
виконуються за ним, наприкінці він видаляється, а висновки переходять у `CLAUDE.md` тестових проєктів.

## 1. Підсумок

| Набір | Файлів | Тестів (з випадками) | Час | Покриття |
| --- | --- | --- | --- | --- |
| Сервер, юніт | 55 | 504 методи (706 запусків) | 2 хв 32 с | рядки 67,2 %, гілки 60,9 % |
| Сервер, інтеграційні | 15 | 63 | 5 хв 38 с (з покриттям) | рядки 65,9 %, гілки 50,7 % |
| **Сервер разом** | 70 | 769 | | **рядки 84,8 %, гілки 73,5 %** (домен модулів 86,0 % / 77,2 %) |
| Клієнт (Vitest) | 71 | 896 | ~1 хв | рядки 85,7 %, гілки 76,5 %, функції 78,2 % |
| E2E | — | — | — | — |

Загальне враження краще, ніж очікувалося: назви тестів майже всюди описують поведінку, перевірки змістовні (стан бази,
файли, події, аудит), архітектурні тести суворі, клієнт тестує через ролі й `user-event` і мокає мережу через MSW із
типами `schema.d.ts` (невідомий запит валить тест). Головні проблеми — **шар**, **прогалини** й **межові значення**, а
не якість наявних перевірок:

1. **InMemory замість PostgreSQL** (критерій 5). `TwoOrganizations()` без параметрів відкриває EF InMemory, і на ньому
   працюють 12 файлів слайсів (`Application/Admin/*`, `Auth/AccountSettingsTests`, `NewsDiscussionTests`,
   `NotificationTests`, `Profile/*`, `SigningAndMediaTests`, `Structure/*`, `TicketTests`, `CommonTests`) і 5
   інфраструктурних (`AuditLoggerTests`, `EmailTests`, `FileStorageTests`, `IdentityServiceTests`, `ResilienceTests`).
   Кожен слайс виконує запит, а InMemory не ловить нетрансльованих запитів (фільтри журналу аудиту за київськими
   днями, пошук і сортування ролей, пагінація обговорення, фільтри експорту, список звернень). → B: `TwoOrganizations`
   лише на PostgreSQL; кілька баз, щоб класи йшли паралельно, а не в одній колекції.
2. **Межові значення не захищені** (критерій 3). Ручна мутаційна перевірка (§6): із шести мутацій ключових правил дві
   вижили — межа глибини обговорення (`>=` → `>`) і передача власності групового чату (найдовший учасник → найновіший).
3. **Домен без власних юніт-тестів**: є лише `Domain/DocumentTests` і `Domain/AccessTests`. `Chat` (66 % рядків,
   47 % гілок), `ChatReaction` (0 %), `ChatMessage`, `Ticket`/`TicketMessage`, `NewsComment`, `Notification`,
   `Organization` (стани, ротація) перевіряються лише через слайси. Домен Communication — 78,9 % / 68,4 %.
4. **HTTP-рівень**: з 137 пар «адреса + метод» `/api/v1` інтеграційним тестом (не матрицею ізоляції) зачеплено 62,
   **75 — ні** (§5). Їхні обробники перевірено юніт-тестами, але не прив'язку параметрів, antiforgery, коди й problem
   details. Матриця ізоляції чіпає кожен маршрут із параметром, проте лише очікує 404/403.
5. **Прогалини сервера** (§4.1): підпис ІІТ (`IitSignatureVerifier`, `IitLibrary` — нативна бібліотека, на цій машині
   її немає), гілки `DocumentSignatureVerifier` (52,6 %), `SmtpEmailSender` (37,9 % гілок), `OperatorCommands` (8,9 %),
   `PublicAddresses` (0 %: приватні адреси проксі), `TrustListRefreshService` (18 %), `CompleteSignIn`, `SetLanguage`,
   `StartActivation`, `ReactToChatMessage`, `DeleteNewsArticle`, `UpdateNewsArticle`, `CommentOnTicket`, `ListUnits`.
6. **Прогалини клієнта** (§4.2): `DocumentEditorPage` (0 %), сторінки інструменту підпису (`features/signing` — 0 %),
   `RichTextEditor` (20 %), `PhotoPicker` (15 %), `DatePicker` (31 %), `shared/signing/client.ts` (4 %), маршрутизатор,
   сторінки помилок, `AuthLayout`, `LanguageSwitch`, вкладення чатів і звернень.
7. **Розкладка**: тести лежать за колишніми шарами (`Application`, `Domain`, `Infrastructure`, `Web`), а код — за
   модулями. → B: `tests/ODC.UnitTests/Modules/<Name>`, `Platform`, `Host`, `Architecture`; інтеграційні —
   `Modules/<Name>`, `Platform` (тенантність, безпека, запуск).

Очікування з умовою й тайм-аутом (`Mailbox`, `OdcApplication.MailSettledAsync`, `OutboxDeliveryTests`, `EmailTests`)
не є `Task.Delay`-очікуваннями «навмання» — це опитування з дедлайном, критерію 4 вони відповідають; у B зводжу їх до
одного помічника `Eventually`. `DateTimeOffset.UtcNow` у тестах — лише як дані (моменти подій, строк дії тестових
сертифікатів), не як годинник під перевіркою; правила часу тестуються через підставний `TimeProvider`.

## 2. Сервер: вердикт по кожному файлу

Вердикти: **лишити**, **виправити** (точкова зміна), **переписати**, **видалити**, **перенести** (шар або тека).
«Куди» — тека після B (`Modules/<Name>`, `Platform`, `Host`, `Architecture`).

### Юніт (`tests/ODC.UnitTests`)

| Файл | Що перевіряє | Вердикт | Причина | Куди |
| --- | --- | --- | --- | --- |
| `Application/Admin/OrganizationBoundaryTests` | спільні облікові записи змінює лише платформний адміністратор, імпорт не переписує їх, межі аудиту, платформні дозволи, останній адміністратор, код організації | перенести | InMemory → PostgreSQL | Modules/People |
| `Application/Admin/RoleAndAuditTests` | ролі (коди, унікальність, системні, у вжитку), список ролей, журнал аудиту (категорія, київські дні, текст, сторінки), права | перенести | фільтри й сортування на InMemory | Modules/People |
| `Application/Admin/UserSecurityTests` | скидання автентифікатора, завершення входів, запрошення, експорт/шаблон імпорту, межі організації | перенести | InMemory; експорт фільтрує запитом | Modules/People |
| `Application/Auth/AccountSettingsTests` | зміна пароля й мови профілю | перенести | InMemory | Modules/Identity |
| `Application/Auth/SignInThrottleTests` | затримки джерела, IPv6 /64, блокування облікового запису | лишити | чистий юніт із власним годинником (`MovingClock`) | Modules/Identity |
| `Application/ChatTests` | прямі й групові чати, нумерація, непрочитані, санітизація, вихід, файли, пересилання, пагінація, видалення й приховування | виправити | додати передачу власності (мутант M4 вижив) | Modules/Communication |
| `Application/CommonTests` | транслітерація, ієрархія підрозділів, сторінки, Markdown | переписати | зібрання різних тем: розділити за предметами | Platform |
| `Application/Documents/DocumentAccessTests` | хто бачить документ, розділи реєстру, фільтри, файли, підписанти, головна | лишити | PostgreSQL, змістовні перевірки | Modules/Documents |
| `Application/Documents/DocumentLifecycleTests` | реєстрація, файли, маршрут, зміни, відправлення, архів, видалення | лишити | PostgreSQL, стан файлів і подій | Modules/Documents |
| `Application/Documents/DocumentSigningTests` | черга, послідовний маршрут, накопичувальні підписи, формати, відмова, анулювання, сповіщення | лишити | PostgreSQL, ключові правила | Modules/Documents |
| `Application/KyivTimeTests` | початок київського дня | лишити | межі переходу на літній/зимовий час уже перевірено | Platform |
| `Application/NewsDiscussionTests` | реакції, дерево, порядок, плейсхолдери, сторінки, права, вимкнене обговорення, зображення | перенести + виправити | InMemory (пагінація гілок); межа глибини (мутант M2 вижив) | Modules/Communication |
| `Application/NotificationTests` | відповідь автору коментаря, згортання чату, читання й видалення лише отримувачем | перенести | InMemory | Modules/Notifications |
| `Application/Profile/ProfileTests` | профіль, зміна імен/e-mail/телефону, коди відновлення, вихід з інших пристроїв, фото | перенести | InMemory | Modules/Identity |
| `Application/ScopedAdministrationTests` | межі адміністрування за посадами й організаціями, імпорт, структура, новини | лишити | PostgreSQL | Modules/People |
| `Application/SigningAndMediaTests` | журнал підписаних файлів, завантаження зображень новин | перенести | InMemory; дві теми → два файли | Modules/Documents, Modules/Communication |
| `Application/Structure/UnitTreeTests` | дерево, неактивні гілки, порядок, персонал (пошук, сторінки) | перенести | InMemory (пошук і сторінки) | Modules/People |
| `Application/Structure/UnitTypeTests` | каталог типів: CRUD, порядок і лічильники, унікальність, права | перенести | InMemory | Modules/People |
| `Application/TicketTests` | видимість, сповіщення й листи, автоматичні зміни стану, призначення, файли, класифікація | перенести | InMemory (списки) | Modules/Communication |
| `Architecture/DataPlacementTests` | кожна сутність в одній базі, моделі, спільні таблиці | лишити | — | Architecture |
| `Architecture/EndpointSecurityTests` | анонімні лише вхід і активація, antiforgery на змінах, публічні файли | лишити | у C2 додається «кожна кінцева точка має HTTP-тест» | Architecture |
| `Architecture/LayerArchitectureTests` | залежності всередині платформи, винятки ще існують | лишити | — | Architecture |
| `Architecture/ModuleArchitectureTests` | посилання проєктів і збірок, межі модулів, internal/sealed, дозволи запитів, обробники, домен | лишити | — | Architecture |
| `Architecture/TenancyArchitectureTests` | хто будує з'єднання й обирає організацію, секрети, сховище | лишити | — | Architecture |
| `Domain/AccessTests` | ролі, дозволи, типи підрозділів, посади, порядок імен | лишити | чистий домен | Platform |
| `Domain/DocumentTests` | маршрути, відмова, повторне відправлення, формати, черга, ланцюг | лишити | чистий домен, 95,7 % | Modules/Documents |
| `Infrastructure/AccountActivationTests` | активація: коди, строки, ліміти, браузер, паралельні запити, квитки | лишити | PostgreSQL, `FakeTimeProvider` | Modules/Identity |
| `Infrastructure/AuditLoggerTests` | записи аудиту зберігаються своєю базою | перенести | InMemory → PostgreSQL (перехоплювачі збереження) | Platform |
| `Infrastructure/ConcurrencyTests` | одночасні прямі чати, номери повідомлень, повтори | лишити | справжні гонки на PostgreSQL | Modules/Communication |
| `Infrastructure/DocumentSignatureVerifierTests` | перевірка CMS/PAdES/ASiC, ланцюг, сертифікат, час, контейнери | виправити | гілки 52,6 %: додати відкликання, позначку часу, XAdES, ДСТУ без бібліотеки | Modules/Documents |
| `Infrastructure/EmailTests` | черга листів, шифрування, тека pickup | виправити | InMemory не виконує `FOR UPDATE SKIP LOCKED`: черга з орендою — на PostgreSQL; `SmtpEmailSender` 38 % гілок | Platform |
| `Infrastructure/FileStorageTests` | зашифровані файли, ключі організацій, діапазони, ліміти, ODC1/ODC2 | лишити | база тут — лише реєстр; поведінка файлів | Platform |
| `Infrastructure/IdentitySecurityTests` | TOTP RFC 6238, Base32, шифрування токенів | лишити | — | Platform |
| `Infrastructure/IdentityServiceTests` | облікові записи, паролі, витоки, скидання, коди, коди відновлення, principal | перенести | InMemory → PostgreSQL (унікальність адреси — індекс) | Platform |
| `Infrastructure/ImageProcessorTests` | AVIF у межах бюджету, обрізання аватара, формати | виправити | додати межі пікселів і дедлайн (`image_too_complex`, `image_busy`) | Platform |
| `Infrastructure/JwtTokenTests` | ES256, типи, підробка, строки, годинник, ключ | лишити | — | Platform |
| `Infrastructure/OrganizationDatabaseTests` | стани організації, ротація, оператори ролей, перевірка бекапу | лишити | — | Platform |
| `Infrastructure/OutboxTests` | запис із зміною, доставка, повтори, мертві, inbox, чистка, інший сервер, назви подій | виправити | додати раунд з організацією, що падає | Platform |
| `Infrastructure/RefreshTokenRotationTests` | ротація, вікно повтору, гонка, відкликання родини, строки | лишити | мутант M3 спіймано | Platform |
| `Infrastructure/ResilienceTests` | повтори листів, копії учасників, реєстр, робота з організаціями, членства | перенести | InMemory → PostgreSQL | Platform |
| `Infrastructure/RichTextSanitizerTests` | дозволена розмітка, решта видаляється, порожній текст, зображення | лишити | назви «Keeps…/Removes…» прийнятні, але розширити до повідомлень чату | Platform |
| `Infrastructure/UploadSafetyTests` | сигнатури файлів, `WorkbookGuard`, великі зображення, Markdown, U+0000, тимчасові файли | лишити | `File.SetLastWriteTimeUtc` — дані, не годинник | Platform |
| `Infrastructure/UserSpreadsheetTests` | XLSX/CSV експорт і імпорт, нейтралізація формул, межі | лишити | — | Modules/People |
| `Messaging/DomainEventTests` | доставка подій після успіху, падіння реакцій, вкладені запити, скасування | лишити | — | Platform |
| `Web/ApiContractTests` | атрибути валідації на параметрах конструктора | лишити | — | Architecture |
| `Web/ApiReferenceTests` | таблиця REST API у README збігається з кінцевими точками | лишити | — | Architecture |
| `Web/EndpointHelpersTests` | Result → HTTP, antiforgery-фільтр, файли форм, схеми enum | лишити | — | Platform |
| `Web/LocalizationTests` | англійський переклад кожного тексту, культура | виправити | `Language_codes_are_normalized` дублює ширший тест мови зі `SharedRulesTests`: видалити | Architecture |
| `Web/OpenApiSnapshotTests` | (тимчасовий запис OpenAPI для порівняння до/після переїзду) | видалити | без перевірок; не в git | — |
| `Web/RealtimeTests` | SignalR: джерело з'єднання, сигнал набору, повідомлення чатів і сповіщень | лишити | — | Host |
| `Web/Security/SecurityTests` | CSP і заголовки, `no-store`, фото обов'язкове, problem details, політики дозволів | лишити | — | Platform |
| `Web/SettingsValidationTests` | налаштування Production, сесії, ліміти, верифікатор SCRAM | виправити | `Wrong_settings_stop_the_start_before_anything_runs` перевіряє лише `NotNull`: перевірити тип винятку й названі налаштування | Host |
| `Web/SharedRulesTests` | типи файлів, нормалізація e-mail, винятки → помилки, листи облікових записів, мова | переписати | кілька тем в одному файлі: розділити за предметами | Platform |
| `Web/TrustListTests` | вбудований список довірених, підміна, хости | лишити | — | Modules/Documents |

### Інтеграційні (`tests/ODC.IntegrationTests`)

| Файл | Що перевіряє | Вердикт | Причина | Куди |
| --- | --- | --- | --- | --- |
| `Admin/UserAdministrationTests` | запрошення → активація → робота; межі кадровика | лишити | наскрізний сценарій | Modules/People |
| `Auth/ActivationTests` | активація першого адміністратора, неправильний код, немає облікового запису | лишити | — | Modules/Identity |
| `Auth/RateLimitTests` | ліміт входу, обхід пошуку людей | лишити | — | Platform |
| `Auth/SessionTests` | оновлення токена, простій, вихід, вихід з інших пристроїв, antiforgery | лишити | — | Modules/Identity |
| `Auth/SignInTests` | автентифікатор, одноразові коди, однакові відповіді, U+0000, переспрямування, затримки, фото | лишити | переспрямування й U+0000 — тема хоста | Modules/Identity |
| `Chats/ChatTests` | чат двох організацій, повторне відправлення | лишити + розширити | 12 кінцевих точок чатів без HTTP-тесту | Modules/Communication |
| `Documents/DocumentTests` | очікування підписанта, відмова, гість-підписант, типи й вміст файлів | лишити + розширити | 8 кінцевих точок документів без HTTP-тесту | Modules/Documents |
| `Documents/SignatureVerificationTests` | підроблений, чужий і кваліфікований підпис через HTTP | лишити | один тест на три випадки — свідомо (дороге налаштування) | Modules/Documents |
| `Production/ProductionTests` | запуск у Production: заголовки, HSTS, налаштування | лишити | — | Platform |
| `Signing/SigningProxyTests` | проксі OCSP/CMP, заборонені хости, помилки провайдера, анонім | лишити + розширити | `PublicAddresses` 0 %: приватні адреси після DNS | Modules/Documents |
| `Tenancy/CrossOrganizationTests` | контекст, гості, пошук людей інших організацій, новини кабінету, подвійний аудит | лишити | — | Platform |
| `Tenancy/IsolationMatrixTests` | кожен маршрут із параметром для об'єкта іншої організації → 404/403, пули, SignalR | лишити | зразок для C2 | Platform |
| `Tenancy/OrganizationIsolationTests` | окремі бази, невідома організація, гість без дозволів адміністрування | лишити | не дублює матрицю: перевіряє дозволи гостя | Platform |
| `Tenancy/OrganizationLifecycleTests` | ролі БД, створення/призупинення/видалення, деталі, шифрування файлів, бекап і відновлення | лишити | — | Modules/Organizations |
| `Tenancy/OutboxDeliveryTests` | диспетчер доставляє залишене в outbox двох організацій | лишити | опитування з дедлайном → `Eventually` | Platform |
| `Tickets/TicketTests` | відповідь підтримки, видимість | лишити + розширити | 6 кінцевих точок звернень без HTTP-тесту | Modules/Communication |

## 3. Клієнт: вердикт по кожному файлу

Інфраструктура тестів клієнта здорова: `src/test/server.ts` (MSW, типізовані шляхи з `schema.d.ts`, запис запитів,
`onUnhandledRequest: "error"`), `render.tsx`, `factories.ts`, заглушка підпису `signing.ts`. Колонки: тести, `expect`,
`user-event`, запити `ByRole`, фейковий час і що помітив скрипт.

| Файл | Тести | expect | user-event | ByRole | Фейковий час | Помічено скриптом |
| --- | --- | --- | --- | --- | --- | --- |
| `app/guards.test.ts` | 14 | 20 | 0 | 0 |  | — |
| `app/layout/OrganizationSwitcher.test.tsx` | 3 | 8 | 0 | 5 |  | — |
| `app/layout/shell.test.tsx` | 14 | 21 | 7 | 18 |  | — |
| `features/admin/pages/AdminPage.test.tsx` | 3 | 7 | 0 | 5 |  | testid/querySelector ×1 |
| `features/admin/pages/OrganizationPage.test.tsx` | 5 | 23 | 3 | 8 |  | — |
| `features/admin/pages/OrganizationsPage.test.tsx` | 6 | 24 | 8 | 14 |  | — |
| `features/admin/pages/RolesAndAudit.test.tsx` | 17 | 40 | 14 | 27 |  | — |
| `features/admin/pages/Units.test.tsx` | 11 | 29 | 12 | 27 |  | — |
| `features/admin/pages/UnitTypes.test.tsx` | 10 | 24 | 11 | 21 |  | — |
| `features/admin/pages/UserEditorPage.test.tsx` | 17 | 39 | 25 | 44 |  | — |
| `features/admin/pages/UsersImportPage.test.tsx` | 11 | 30 | 10 | 21 |  | fireEvent ×1; testid/querySelector ×1 |
| `features/admin/pages/UsersPage.test.tsx` | 28 | 104 | 12 | 59 |  | — |
| `features/auth/api.test.ts` | 9 | 24 | 0 | 0 |  | — |
| `features/auth/components/AuthenticatorEnrollment.test.tsx` | 20 | 51 | 18 | 16 |  | testid/querySelector ×1 |
| `features/auth/components/AuthHeader.test.tsx` | 5 | 11 | 0 | 1 |  | testid/querySelector ×6 |
| `features/auth/flow.test.ts` | 7 | 9 | 0 | 0 |  | — |
| `features/auth/pages/AccountSteps.test.tsx` | 4 | 12 | 1 | 7 |  | — |
| `features/auth/pages/ActivationPage.test.tsx` | 13 | 36 | 24 | 31 |  | — |
| `features/auth/pages/LockoutPage.test.tsx` | 2 | 5 | 1 | 2 |  | — |
| `features/auth/pages/LoginPage.test.tsx` | 9 | 15 | 23 | 10 |  | testid/querySelector ×1 |
| `features/auth/pages/SignInSteps.test.tsx` | 12 | 28 | 15 | 14 |  | — |
| `features/chats/api.test.ts` | 46 | 92 | 0 | 0 |  | — |
| `features/chats/components/Composer.test.tsx` | 7 | 20 | 10 | 7 |  | fireEvent ×6; testid/querySelector ×1 |
| `features/chats/components/dialogs.test.tsx` | 18 | 44 | 31 | 44 |  | — |
| `features/chats/components/MessageItem.test.tsx` | 15 | 31 | 14 | 30 |  | fireEvent ×2 |
| `features/chats/display.test.ts` | 18 | 21 | 0 | 0 |  | — |
| `features/chats/pages/ChatsPage.test.tsx` | 9 | 28 | 3 | 13 |  | — |
| `features/chats/send.test.ts` | 11 | 23 | 0 | 0 |  | — |
| `features/chats/typing.test.tsx` | 6 | 10 | 0 | 0 | 1 | testid/querySelector ×9 |
| `features/documents/pages/DocumentPage.test.tsx` | 32 | 115 | 31 | 64 | 1 | fireEvent ×2; testid/querySelector ×3 |
| `features/documents/pages/DocumentsPage.test.tsx` | 27 | 60 | 18 | 51 |  | — |
| `features/help/contents.test.ts` | 6 | 21 | 0 | 0 |  | — |
| `features/help/help.test.tsx` | 14 | 37 | 11 | 39 |  | fireEvent ×1 |
| `features/help/search.test.ts` | 9 | 20 | 0 | 0 |  | — |
| `features/home/HomePage.test.tsx` | 6 | 17 | 0 | 12 | 1 | — |
| `features/news/components/ArticleBody.test.tsx` | 11 | 29 | 18 | 17 |  | fireEvent ×10; testid/querySelector ×1 |
| `features/news/components/ReactionBar.test.tsx` | 8 | 23 | 10 | 26 |  | fireEvent ×2 |
| `features/news/pages/ArticlePage.test.tsx` | 15 | 41 | 18 | 37 |  | — |
| `features/news/pages/NewsManagement.test.tsx` | 11 | 39 | 15 | 31 |  | — |
| `features/news/pages/NewsPage.test.tsx` | 12 | 47 | 6 | 22 |  | testid/querySelector ×2 |
| `features/notifications/notifications.test.tsx` | 18 | 39 | 11 | 14 |  | — |
| `features/profile/pages/ProfilePage.test.tsx` | 11 | 37 | 17 | 27 |  | — |
| `features/profile/pages/SecurityPage.test.tsx` | 7 | 17 | 9 | 13 |  | — |
| `features/structure/structure.test.tsx` | 16 | 40 | 3 | 28 |  | — |
| `features/tickets/pages/NewTicketPage.test.tsx` | 8 | 24 | 17 | 19 |  | fireEvent ×1; testid/querySelector ×1 |
| `features/tickets/pages/TicketPage.test.tsx` | 13 | 34 | 12 | 25 |  | — |
| `features/tickets/pages/TicketsPage.test.tsx` | 8 | 19 | 3 | 9 |  | — |
| `shared/api/formData.test.ts` | 2 | 6 | 0 | 0 |  | — |
| `shared/api/loadErrors.test.ts` | 13 | 19 | 0 | 0 |  | — |
| `shared/api/organization.test.ts` | 3 | 16 | 0 | 0 |  | — |
| `shared/i18n/format.test.ts` | 3 | 4 | 0 | 0 |  | — |
| `shared/lib/attachments.test.ts` | 9 | 14 | 0 | 0 |  | — |
| `shared/lib/download.test.ts` | 9 | 19 | 0 | 0 |  | testid/querySelector ×1 |
| `shared/lib/image.test.ts` | 11 | 20 | 0 | 0 |  | — |
| `shared/lib/media.test.ts` | 2 | 3 | 0 | 0 |  | — |
| `shared/lib/moduleIcons.test.ts` | 1 | 1 | 0 | 0 |  | — |
| `shared/lib/navigation.test.ts` | 5 | 7 | 0 | 0 |  | — |
| `shared/lib/preferences.test.tsx` | 7 | 17 | 0 | 0 |  | — |
| `shared/lib/unitTypeIcons.test.ts` | 5 | 6 | 0 | 0 |  | — |
| `shared/lib/viewParams.test.tsx` | 17 | 29 | 0 | 0 |  | testid/querySelector ×1 |
| `shared/realtime/live.test.ts` | 5 | 17 | 0 | 0 | 2 | — |
| `shared/session/session.test.ts` | 1 | 2 | 0 | 0 |  | — |
| `shared/signing/formats.test.ts` | 5 | 7 | 0 | 0 |  | — |
| `shared/signing/previousVersion.test.ts` | 13 | 20 | 0 | 0 |  | — |
| `shared/signing/SigningWizard.test.tsx` | 13 | 53 | 24 | 23 |  | setTimeout ×1; fireEvent ×1; testid/querySelector ×1 |
| `shared/ui/controls.test.tsx` | 16 | 39 | 11 | 26 | 2 | fireEvent ×14 |
| `shared/ui/DatePicker.test.ts` | 4 | 11 | 0 | 0 |  | — |
| `shared/ui/Dialog.test.tsx` | 1 | 3 | 0 | 1 |  | fireEvent ×4 |
| `shared/ui/OtpInput.test.tsx` | 2 | 6 | 0 | 1 |  | fireEvent ×2; testid/querySelector ×1 |
| `shared/ui/services.test.tsx` | 12 | 34 | 14 | 18 | 2 | fireEvent ×3; testid/querySelector ×2 |
| `test/architecture.test.ts` | 2 | 2 | 0 | 0 |  | — |

Окремі вердикти (усі інші файли — **лишити**: тестують видиме користувачеві, через ролі й `user-event`):

| Файл | Вердикт | Причина |
| --- | --- | --- |
| `features/auth/components/AuthHeader.test.tsx` | виправити | перевіряє структуру DOM (`querySelector("svg")`, кількість дітей `header`): перевіряти доступну назву й видимий текст |
| `features/chats/typing.test.tsx` | лишити | `getByTestId` у зонді хука — доречно (хук без власної розмітки) |
| `shared/ui/controls.test.tsx`, `Dialog.test.tsx`, `OtpInput.test.tsx`, `services.test.tsx` | виправити | `fireEvent` там, де `user-event` вміє те саме (клавіші, вставка); лишити лише для подій, яких `user-event` не відтворює |
| `features/news/components/ArticleBody.test.tsx` | виправити | 10 × `fireEvent` (клавіші галереї) → `user-event` |
| `features/chats/components/Composer.test.tsx` | лишити + розширити | `fireEvent` для вставки/перетягування файлів — виправдано; покриття `Composer` 59 % |
| `shared/session/session.test.ts` | розширити | один тест; гілки сесії 64 % |
| `shared/signing/SigningWizard.test.tsx` | виправити | `afterEach` чекає 50 мс `setTimeout`, щоб відповісти на keepalive-DELETE: чекати сам запит (`waitFor` на записаних викликах) |
| `test/architecture.test.ts` | лишити | правила імпортів клієнта |

## 4. Карта покриття

### 4.1. Сервер (Cobertura юніт + інтеграційні, злиті по рядках; гілка рахується за кращим із двох наборів)

Разом (сервер, юніт + інтеграційні): рядки 84.8 % (15025/17710), гілки 73.5 % (4905/6675).
Домен модулів (`Domain/`): рядки 86.0 %, гілки 77.2 %.

| Збірка | Рядки | Гілки | Непокритих рядків |
| --- | --- | --- | --- |
| ODC.Modules.Communication | 85.9 % | 70.5 % | 409 |
| ODC.Modules.Communication · Domain | 78.9 % | 68.4 % | 104 |
| ODC.Modules.Communication.Contracts | 100.0 % | 50.0 % | 0 |
| ODC.Modules.Documents | 71.8 % | 58.3 % | 737 |
| ODC.Modules.Documents · Domain | 95.7 % | 90.0 % | 14 |
| ODC.Modules.Documents.Contracts | 100.0 % | — | 0 |
| ODC.Modules.Identity | 78.1 % | 68.3 % | 233 |
| ODC.Modules.Notifications | 90.2 % | 84.9 % | 41 |
| ODC.Modules.Notifications · Domain | 95.1 % | 66.7 % | 2 |
| ODC.Modules.Notifications.Contracts | 100.0 % | — | 0 |
| ODC.Modules.Organizations | 94.3 % | 86.4 % | 18 |
| ODC.Modules.Organizations.Contracts | 100.0 % | — | 0 |
| ODC.Modules.People | 89.4 % | 80.9 % | 206 |
| ODC.Modules.People.Contracts | 100.0 % | — | 0 |
| ODC.Platform | 88.1 % | 78.7 % | 808 |
| ODC.SharedKernel | 93.2 % | 85.6 % | 15 |
| ODC.Web | 82.3 % | 79.0 % | 98 |

Файли з найбільшою кількістю непокритих рядків:

| Файл | Рядки | Гілки | Непокрито |
| --- | --- | --- | --- |
| `src/Modules/ODC.Modules.Documents/Signing/IitSignatureVerifier.cs` | 3.3 % | 0.0 % | 237 |
| `src/Modules/ODC.Modules.Documents/Signing/DocumentSignatureVerifier.cs` | 70.0 % | 52.6 % | 142 |
| `src/Modules/ODC.Modules.Documents/Signing/IitLibrary.cs` | 0.0 % | 0.0 % | 116 |
| `src/ODC.Platform/Infrastructure/Email/SmtpEmailSender.cs` | 61.4 % | 37.9 % | 81 |
| `src/ODC.Web/Hosting/OperatorCommands.cs` | 8.9 % | 7.1 % | 72 |
| `src/ODC.Platform/Infrastructure/Persistence/Seeding/DatabaseInitializer.cs` | 82.0 % | 77.4 % | 68 |
| `src/Modules/ODC.Modules.People/Users/ImportUsers.cs` | 70.5 % | 69.5 % | 62 |
| `src/ODC.Platform/Infrastructure/Tenancy/OrganizationBackups.cs` | 71.2 % | 49.2 % | 60 |
| `src/ODC.Platform/Infrastructure/Tenancy/OrganizationProvisioning.cs` | 70.9 % | 45.8 % | 57 |
| `src/Modules/ODC.Modules.Documents/Signing/TrustListRefreshService.cs` | 18.2 % | 6.3 % | 54 |
| `src/Modules/ODC.Modules.Documents/Signing/PublicAddresses.cs` | 0.0 % | 0.0 % | 45 |
| `src/Modules/ODC.Modules.Identity/Auth/Activation/AccountActivationService.cs` | 81.4 % | 73.3 % | 40 |
| `src/Modules/ODC.Modules.Communication/News/UpdateNewsArticle.cs` | 59.5 % | 55.0 % | 34 |
| `src/ODC.Platform/Infrastructure/Tenancy/OrganizationDatabaseAdmin.cs` | 87.1 % | 84.6 % | 32 |
| `src/Modules/ODC.Modules.Identity/Auth/CompleteSignIn.cs` | 41.2 % | 50.0 % | 30 |
| `src/Modules/ODC.Modules.Communication/Tickets/TicketDesk.cs` | 78.5 % | 57.9 % | 28 |
| `src/ODC.Platform/Infrastructure/Outbox/OutboxDelivery.cs` | 79.4 % | 70.0 % | 26 |
| `src/Modules/ODC.Modules.People/Structure/Units/ListUnits.cs` | 59.7 % | 42.3 % | 25 |
| `src/Modules/ODC.Modules.Communication/Chats/Domain/Chat.cs` | 66.2 % | 46.7 % | 25 |
| `src/Modules/ODC.Modules.Communication/Chats/PostChatMessage.cs` | 68.4 % | 50.0 % | 25 |
| `src/ODC.Platform/Infrastructure/Media/MediaCleanupService.cs` | 69.2 % | 57.1 % | 24 |
| `src/ODC.Platform/Infrastructure/Media/VipsImageProcessor.cs` | 82.1 % | 72.2 % | 24 |
| `src/Modules/ODC.Modules.Identity/Auth/SignIn.cs` | 63.1 % | 71.9 % | 24 |
| `src/Modules/ODC.Modules.Communication/News/GeneralNews.cs` | 71.1 % | 65.8 % | 24 |
| `src/Modules/ODC.Modules.Communication/Tickets/CommentOnTicket.cs` | 52.0 % | 45.0 % | 24 |
| `src/Modules/ODC.Modules.Communication/Chats/ReactToChatMessage.cs` | 38.5 % | 41.7 % | 24 |
| `src/ODC.Platform/Infrastructure/Persistence/MemberSync.cs` | 83.3 % | 90.5 % | 23 |
| `src/ODC.Platform/Infrastructure/Identity/Authentication/JwtAuthenticationHandler.cs` | 83.6 % | 67.1 % | 22 |
| `src/ODC.Platform/Infrastructure/Identity/Tokens/RefreshTokenStore.cs` | 86.6 % | 78.9 % | 21 |
| `src/ODC.Platform/Infrastructure/Files/EncryptedFile.cs` | 89.9 % | 83.9 % | 21 |
| `src/Modules/ODC.Modules.Communication/Chats/ChatRoom.cs` | 91.3 % | 71.6 % | 21 |
| `src/Modules/ODC.Modules.Documents/Signing/TrustListStore.cs` | 56.3 % | 71.4 % | 21 |
| `src/ODC.Platform/Infrastructure/Tenancy/Memberships.cs` | 79.8 % | 76.3 % | 20 |
| `src/Modules/ODC.Modules.Identity/Auth/SetLanguage.cs` | 41.2 % | 33.3 % | 20 |
| `src/Modules/ODC.Modules.Communication/Chats/ForwardChatMessages.cs` | 80.6 % | 75.0 % | 20 |
| `src/ODC.Platform/Shared/Files/AttachmentStore.cs` | 71.2 % | 80.0 % | 19 |
| `src/Modules/ODC.Modules.People/Users/UserDirectory.cs` | 91.1 % | 77.9 % | 18 |
| `src/Modules/ODC.Modules.People/Roles/UpdateRole.cs` | 60.9 % | 75.0 % | 18 |
| `src/Modules/ODC.Modules.Identity/Auth/Activation/StartActivation.cs` | 50.0 % | 70.0 % | 18 |
| `src/Modules/ODC.Modules.Communication/News/NewsDesk.cs` | 79.5 % | 70.0 % | 18 |
| `src/Modules/ODC.Modules.Documents/AddSignature.cs` | 85.2 % | 81.3 % | 18 |
| `src/Modules/ODC.Modules.Identity/Auth/EnrollAuthenticator.cs` | 68.5 % | 100.0 % | 17 |
| `src/Modules/ODC.Modules.Identity/Auth/SignInFlow.cs` | 71.4 % | 68.2 % | 16 |
| `src/ODC.Platform/Infrastructure/Tenancy/MemberCopies.cs` | 79.2 % | 65.4 % | 15 |
| `src/Modules/ODC.Modules.People/Structure/Units/UpdateUnit.cs` | 75.8 % | 76.5 % | 15 |
| `src/Modules/ODC.Modules.Notifications/Notifier.cs` | 88.7 % | 85.7 % | 15 |
| `src/ODC.Platform/Infrastructure/Tenancy/ExternalParticipants.cs` | 88.5 % | 76.3 % | 14 |
| `src/Modules/ODC.Modules.Communication/Chats/Domain/ChatReaction.cs` | 0.0 % | — | 14 |
| `src/Modules/ODC.Modules.Documents/SigningTurn.cs` | 80.6 % | 82.6 % | 14 |
| `src/ODC.Platform/Shared/Media/MediaLibrary.cs` | 76.8 % | 71.4 % | 13 |
| `src/ODC.Platform/Shared/Domain/Tenancy/Organization.cs` | 84.0 % | 79.2 % | 13 |
| `src/ODC.Platform/Infrastructure/DependencyInjection.cs` | 92.2 % | 76.3 % | 13 |
| `src/Modules/ODC.Modules.Communication/Chats/Domain/ChatMessage.cs` | 82.4 % | 66.7 % | 13 |
| `src/Modules/ODC.Modules.Communication/News/DeleteNewsArticle.cs` | 45.8 % | 50.0 % | 13 |
| `src/Modules/ODC.Modules.Communication/News/NewsList.cs` | 84.3 % | 65.6 % | 13 |
| `src/ODC.Platform/Shared/Media/ImageProcessingException.cs` | 0.0 % | 0.0 % | 12 |
| `src/Modules/ODC.Modules.Documents/Signing/TrustList.cs` | 88.0 % | 79.0 % | 12 |
| `src/Modules/ODC.Modules.Documents/Signing/TrustListEndpoints.cs` | 45.5 % | 100.0 % | 12 |
| `src/ODC.Platform/Infrastructure/Tenancy/OrganizationMiddleware.cs` | 87.5 % | 79.5 % | 11 |
| `src/Modules/ODC.Modules.Communication/Tickets/Domain/TicketMessage.cs` | 71.1 % | 64.3 % | 11 |

### 4.2. Клієнт (v8)

Клієнт (v8): рядки 85.74 %, гілки 76.5 %, функції 78.16 %, інструкції 80.46 %.

| Тека | Рядки | Гілки | Непокритих рядків |
| --- | --- | --- | --- |
| `shared/ui` | 74.6 % | 77.5 % | 245 |
| `features/news` | 76.9 % | 85.6 % | 134 |
| `features/chats` | 80.8 % | 77.3 % | 132 |
| `features/documents` | 65.4 % | 66.0 % | 107 |
| `features/signing` | 0.0 % | 0.0 % | 89 |
| `shared/signing` | 76.0 % | 74.9 % | 80 |
| `features/auth` | 86.7 % | 83.9 % | 68 |
| `app/router.tsx` | 0.0 % | 0.0 % | 55 |
| `features/admin` | 95.7 % | 90.1 % | 47 |
| `features/help` | 97.8 % | 59.7 % | 34 |
| `app/pages` | 0.0 % | 0.0 % | 32 |
| `features/tickets` | 93.9 % | 85.9 % | 24 |
| `features/notifications` | 92.4 % | 72.1 % | 12 |
| `app/layout` | 97.2 % | 87.9 % | 5 |
| `shared/i18n` | 93.5 % | 66.7 % | 4 |
| `shared/realtime` | 95.5 % | 73.7 % | 4 |
| `app/RootLayout.tsx` | 0.0 % | 0.0 % | 3 |
| `features/profile` | 98.4 % | 90.4 % | 2 |
| `features/structure` | 98.5 % | 83.0 % | 2 |
| `app/queryClient.ts` | 50.0 % | 0.0 % | 1 |
| `shared/api` | 98.4 % | 95.8 % | 1 |
| `shared/lib` | 99.1 % | 97.2 % | 1 |
| `app/guards.ts` | 100.0 % | 100.0 % | 0 |
| `features/home` | 100.0 % | 90.0 % | 0 |
| `shared/session` | 100.0 % | 64.3 % | 0 |

Файли з найбільшою кількістю непокритих рядків:

| Файл | Рядки | Гілки | Непокрито |
| --- | --- | --- | --- |
| `shared/ui/DatePicker.tsx` | 30.72 % | 30 % | 133 |
| `features/documents/pages/DocumentEditorPage.tsx` | 0 % | 0 % | 94 |
| `features/news/components/RichTextEditor.tsx` | 20.17 % | 19.04 % | 91 |
| `shared/ui/PhotoPicker.tsx` | 15 % | 15.38 % | 85 |
| `app/router.tsx` | 0 % | 0 % | 55 |
| `shared/signing/client.ts` | 3.84 % | 0 % | 50 |
| `features/chats/components/Composer.tsx` | 59.22 % | 55.43 % | 42 |
| `features/signing/pages/SigningPages.tsx` | 0 % | 0 % | 32 |
| `features/signing/components/SigningInfo.tsx` | 0 % | 0 % | 29 |
| `features/auth/components/AuthLayout.tsx` | 0 % | 0 % | 28 |
| `features/news/components/Discussion.tsx` | 83.03 % | 87.25 % | 28 |
| `features/signing/components/VerifyPanel.tsx` | 0 % | 0 % | 28 |
| `features/chats/components/MessageList.tsx` | 66.25 % | 65.21 % | 27 |
| `app/pages/RouteError.tsx` | 0 % | 0 % | 22 |
| `features/chats/components/ChatSync.tsx` | 52.27 % | 47.05 % | 21 |
| `shared/signing/SigningWizard.tsx` | 89.61 % | 80.24 % | 19 |
| `shared/ui/Select.tsx` | 87.16 % | 86.55 % | 19 |
| `features/auth/components/PhotoForm.tsx` | 27.27 % | 0 % | 16 |
| `features/chats/components/MessageItem.tsx` | 71.42 % | 85.13 % | 14 |
| `features/help/components/RoleReference.tsx` | 60 % | 21.15 % | 14 |
| `features/auth/components/LanguageSwitch.tsx` | 0 % | 100 % | 13 |
| `features/documents/api.ts` | 50 % | 0 % | 13 |
| `features/chats/components/MembersDialog.tsx` | 84.21 % | 81.39 % | 12 |
| `features/tickets/components/TicketAttachments.tsx` | 0 % | 0 % | 12 |
| `features/admin/pages/UserEditorPage.tsx` | 92.3 % | 83.57 % | 11 |
| `features/chats/components/Attachments.tsx` | 31.25 % | 21.42 % | 11 |
| `features/help/components/Manual.tsx` | 79.62 % | 48.68 % | 11 |
| `shared/signing/KeyPanel.tsx` | 80.7 % | 66.66 % | 11 |
| `app/pages/NotFoundPage.tsx` | 0 % | 0 % | 10 |
| `features/admin/pages/UnitTypeEditorPage.tsx` | 80.76 % | 66.66 % | 10 |
| `features/news/pages/NewsEditorPage.tsx` | 83.87 % | 76.92 % | 10 |
| `features/admin/pages/OrganizationPage.tsx` | 92.98 % | 87.05 % | 8 |
| `features/notifications/components/NotificationPanel.tsx` | 82.97 % | 87.5 % | 8 |
| `features/tickets/components/FilePicker.tsx` | 70.37 % | 68.75 % | 8 |
| `features/admin/pages/UnitEditorPage.tsx` | 94.26 % | 89.87 % | 7 |
| `features/admin/components/OrganizationActions.tsx` | 91.07 % | 85.71 % | 5 |
| `features/auth/pages/ActivationPage.tsx` | 96 % | 94.28 % | 5 |
| `features/auth/pages/SetupAuthenticatorPage.tsx` | 80 % | 44.73 % | 5 |
| `features/help/components/HelpSearch.tsx` | 95.28 % | 93.97 % | 5 |
| `features/chats/components/Conversation.tsx` | 87.09 % | 76.66 % | 4 |

Сторінки маршрутів без тесту, що їх імпортує:

- `features/auth/components/AuthLayout.tsx` (64 рядків)
- `features/documents/pages/DocumentEditorPage.tsx` (527 рядків)
- `features/signing/pages/SigningPages.tsx` (75 рядків)

Файли коду, які жоден тест не імпортує напряму (≥ 40 рядків; більшість рендериться через сторінки — справжню картину дає покриття вище; `eusign.worker.js` поза звітом v8, бо це JS воркера):

- `app/layout`: NavGroups.tsx (110), NavLinks.tsx (66)
- `app/pages`: RouteError.tsx (50)
- `app/router.tsx`: router.tsx (403)
- `features/admin`: api.ts (333), components/DownloadButton.tsx (68), components/OrganizationActions.tsx (272), components/PermissionModules.tsx (45), components/UserExportButtons.tsx (47)
- `features/auth`: components/AuthLayout.tsx (64), components/LanguageSwitch.tsx (55), components/PhotoForm.tsx (79)
- `features/chats`: components/Attachments.tsx (122), components/ChatAvatar.tsx (45), components/ChatList.tsx (131), components/ChatSync.tsx (83), components/Conversation.tsx (136), components/MessageList.tsx (236), components/PeoplePicker.tsx (105)
- `features/documents`: api.ts (169), pages/DocumentEditorPage.tsx (527)
- `features/help`: components/HelpNav.tsx (79), components/HelpSearch.tsx (267), components/Manual.tsx (268), components/RoleReference.tsx (101), content/pages.ts (80)
- `features/news`: api.ts (166), components/Discussion.tsx (553), components/RichTextEditor.tsx (498)
- `features/notifications`: components/NotificationItem.tsx (144), components/NotificationPanel.tsx (147)
- `features/signing`: components/SigningInfo.tsx (60), components/VerifyPanel.tsx (113), pages/SigningPages.tsx (75)
- `features/structure`: api.ts (63)
- `features/tickets`: api.ts (177), components/FilePicker.tsx (117), components/TicketAttachments.tsx (97), components/TicketThread.tsx (162), components/useTicketFilters.ts (46)
- `shared/i18n`: display.ts (250)
- `shared/signing`: KeyPanel.tsx (229), eusign.worker.js (748)
- `shared/ui`: Alert.tsx (47), Badge.tsx (40), Brand.tsx (41), Button.tsx (143), Card.tsx (54), Field.tsx (69), List.tsx (74), PageHeader.tsx (68), PhotoPicker.tsx (297), Segmented.tsx (60), Skeleton.tsx (375), StatCard.tsx (63), StepProgress.tsx (49), Tabs.tsx (58), Timeline.tsx (52)

## 5. Кінцеві точки без HTTP-тесту

Статичний пошук: рядки з `/api/v1` в інтеграційних тестах і виклик навколо них (метод), без `IsolationMatrixTests`.
У C2 це замінить точний облік: проміжний шар тестового хоста записує шаблон маршруту кожного запиту, а архітектурний
тест звіряє записане з `EndpointDataSource` і падає на новій непокритій кінцевій точці.

Кінцевих точок (адреса + метод): 137; з HTTP-тестом (статично): 62; без: 75.

- **Вхід і сесія**:
  - `PUT /auth/language` (без входу)
  - `GET /auth/login/pending` (без входу)
  - `POST /auth/login/recovery` (без входу)
  - `POST /auth/password`
- **Активація облікового запису**:
  - `GET /auth/activation` (без входу)
  - `DELETE /auth/activation` (без входу)
- **Документи**:
  - `GET /documents/{id}/annulled-signatures/{signatureId}/document`
  - `GET /documents/{id}/annulled-signatures/{signatureId}/file`
  - `GET /documents/{id}/edit`
  - `GET /documents/{id}/signatures`
  - `GET /documents/{id}/signatures/{signatureId}/file`
  - `POST /documents/{id}/signing-session`
  - `DELETE /documents/{id}/signing-session`
  - `PUT /documents/{id}/status`
- **Підпис**:
  - `GET /eusign/certificates`
  - `GET /eusign/providers`
  - `POST /signing/journal`
- **Новини**:
  - `GET /news/organizations`
  - `PUT /news/{id}`
  - `DELETE /news/{id}`
  - `PUT /news/{id}/cover`
- **Обговорення новин**:
  - `POST /news/{articleId}/comments`
  - `PUT /news/{articleId}/comments/{commentId}`
  - `DELETE /news/{articleId}/comments/{commentId}`
  - `POST /news/{articleId}/comments/{commentId}/reactions/{kind}`
  - `GET /news/{articleId}/discussion`
  - `POST /news/{articleId}/reactions/{kind}`
- **Чати**:
  - `GET /chats/{id}/attachments/{attachmentId}`
  - `GET /chats/{id}/attachments/{attachmentId}/thumb`
  - `POST /chats/{id}/clear`
  - `POST /chats/{id}/forward`
  - `POST /chats/{id}/members`
  - `DELETE /chats/{id}/members/{userId}`
  - `PUT /chats/{id}/messages/{messageId}`
  - `DELETE /chats/{id}/messages/{messageId}`
  - `POST /chats/{id}/messages/{messageId}/hide`
  - `POST /chats/{id}/messages/{messageId}/reactions/{kind}`
  - `PUT /chats/{id}/read`
  - `PUT /chats/{id}/title`
- **Звернення**:
  - `GET /tickets/handlers`
  - `PUT /tickets/{id}/assignee`
  - `GET /tickets/{id}/attachments/{attachmentId}`
  - `GET /tickets/{id}/attachments/{attachmentId}/thumb`
  - `PUT /tickets/{id}/classification`
  - `PUT /tickets/{id}/status`
- **Сповіщення**:
  - `DELETE /notifications/read`
  - `DELETE /notifications/{id}`
- **Структура**:
  - `GET /organization-units/list`
  - `GET /organization-units/options`
  - `GET /organization-units/{id}`
  - `PUT /organization-units/{id}`
  - `GET /organization-units/{id}/staff`
- **Типи підрозділів**:
  - `POST /unit-types`
  - `GET /unit-types/{id}`
  - `PUT /unit-types/{id}`
  - `DELETE /unit-types/{id}`
- **Користувачі**:
  - `DELETE /users/{id}/authenticator`
  - `POST /users/{id}/invitations`
  - `POST /users/{id}/password-resets`
  - `DELETE /users/{id}/sessions`
  - `PUT /users/{id}/status`
- **Імпорт користувачів**:
  - `POST /user-imports`
  - `GET /user-imports/roles`
  - `GET /user-imports/template`
- **Експорт користувачів**:
  - `GET /user-exports`
- **Ролі**:
  - `GET /roles`
  - `POST /roles`
  - `GET /roles/{id}`
  - `PUT /roles/{id}`
  - `DELETE /roles/{id}`
- **Дозволи**:
  - `GET /permissions`
  - `GET /permissions/system-roles`
- **Профіль**:
  - `GET /profile`
  - `PATCH /profile`
  - `POST /profile/recovery-codes`

## 6. Мутаційна перевірка (критерій 3)

Шість ручних мутацій ключових правил разом, повний юніт-набір (2026-12-05):

| Мутація | Результат |
| --- | --- |
| M1 `Ticket.Comment`: відповідь автора більше не відкриває вирішене звернення | спіймано: `TicketTests.An_answer_of_the_author_opens_a_resolved_request_again_for_its_handler` |
| M2 `NewsComment`: межа глибини `>=` → `>` (на рівень глибше дозволено) | **вижила** → вбита в B4 (`NewsCommentDomainTests`) |
| M3 `RefreshTokenStore`: повтором вважаються лише покоління, старші за попереднє | спіймано: `RefreshTokenRotationTests.A_rotated_token_coming_back_later_revokes_the_whole_family` |
| M4 `Chat.RemoveMember`: власником стає найновіший учасник, а не найдовший | **вижила** → вбита в B4 (`ChatDomainTests`) |
| M5 `AccountActivationService`: на один код за годину більше за ліміт | спіймано: `AccountActivationTests.An_address_can_request_only_a_few_codes_per_hour` |
| M6 `Chat.RemoveMember`: будь-який учасник вилучає інших | спіймано: `ChatTests.Anyone_leaves_a_group_but_only_its_owner_removes_others` |

Stryker.NET ще не пробував: у C1 перевірю, чи він працює з .NET 11 і xUnit v3 на Microsoft Testing Platform; якщо ні —
ручні мутації на кожному правилі домену, яке додає C1.

## 7. Що свідомо не покривається

- Створення справжнього КЕП у браузері (потрібен кваліфікований ключ) — підписи повністю перевіряють юніт- та
  інтеграційні тести з `TestAuthority`; у браузері — до виклику бібліотеки ІІТ (E2E).
- `IitSignatureVerifier`/`IitLibrary` — обгортка нативної бібліотеки ІІТ, якої немає на цій машині й у CI; відмову
  без бібліотеки (`signature_unverifiable`) перевіряю, саму обгортку — ні.
- Згенеровані міграції й `schema.d.ts`, `Program`, `main.tsx`, вміст посібника (`features/help/content/*` — тексти;
  його цілісність перевіряють `contents.test.ts` і `help.test.tsx`).
- Точки входу операторських команд (`OperatorCommands`) — роботу під ними (бекап, відновлення, міграції, ротація)
  покривають `OrganizationLifecycleTests` і `OrganizationDatabaseTests`; у C2 додаю розбір аргументів і коди виходу.

## 8. План етапу B за аудитом

1. Розкладка: юніт → `Modules/<Name>`, `Platform`, `Host`, `Architecture`; інтеграційні → `Modules/<Name>`,
   `Platform`; простори імен за теками. Розділити `CommonTests`, `SharedRulesTests`, `SigningAndMediaTests`.
2. `TwoOrganizations` і інфраструктурні тести з InMemory → PostgreSQL (фікстура з кількома базами для паралельних
   класів); InMemory лишається хіба що там, де бази немає взагалі.
3. Помічник `Eventually` (умова з тайм-аутом) для `Mailbox`, `OdcApplication`, `OutboxDeliveryTests`, `EmailTests`.
4. Точкові виправлення: `SettingsValidationTests`, `AuthHeader.test.tsx`, `fireEvent` → `user-event`,
   `SigningWizard.test.tsx` (`setTimeout`).
5. Тести на вцілілі мутації (M2, M4).
