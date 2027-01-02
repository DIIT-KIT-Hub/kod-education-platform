# Розробка КОД

Локальний запуск, тести, переклади, довідка й конвенції коду. Налаштування — [CONFIGURATION.md](CONFIGURATION.md);
як пропонувати зміни — [CONTRIBUTING.md](../CONTRIBUTING.md); правила для розробки — [CLAUDE.md](../CLAUDE.md).

## Запуск

Потрібно: **.NET SDK 11.0.101+** (`global.json`, рантайм 11.0.1 або новіший), **PostgreSQL 19+** з останніми виправленнями (як у продакшні й у CI; на старішому кабінет не запуститься; розширення `citext` і `pg_trgm` створюють міграції), довірений dev-сертифікат (`dotnet dev-certs https --trust`), для клієнта — **Node.js 24+** і **pnpm** (`corepack enable` встановить версію з `package.json`).

На Linux бібліотека ІІТ (перевірка підписів ДСТУ) шукає свої модулі в теці з `LD_LIBRARY_PATH`, як у CI і в продакшні (`docs/DEPLOYMENT.md`): для запуску й тестів задайте `LD_LIBRARY_PATH=$PWD/src/ODC.Web/bin/<конфігурація>/net11.0/iit` (для тестів — тека `iit` у виводі тестового проєкту: `tests/Modules/ODC.Modules.Documents.UnitTests/bin/<конфігурація>/net11.0/iit`, `tests/ODC.IntegrationTests/…`). На Windows змінна не потрібна.

1. Створіть облікові записи PostgreSQL **так само, як на проді** — команди SQL і те, хто створює майстер-базу, у
   [DEPLOYMENT.md](DEPLOYMENT.md) («Облікові записи PostgreSQL»): локальний кабінет працює з тими самими ролями й
   правами, тож перевірене тут — це те, що працюватиме там. Роль запитів `odc_app` (її пароль виводиться з пароля
   власника) і бази організацій `odc_org_*` з ролями `_owner`/`_app` створює сам запуск, як і майстер-базу, якої ще
   немає. Обліковий запис `postgres` застосунок не використовує; тести (модульні,
   інтеграційні, e2e) беруть `ConnectionStrings:Administration`, як CI — свій обліковий запис із `CREATEDB` і
   `CREATEROLE`, і створюють лише власні бази (`odc_tests_*`, `odc_it_*`, `odc_t_*`, `odc_e2e*`), які самі й видаляють: модульні та інтеграційні — у кінці прогону (разом із залишками обірваних), наскрізні — коли зупинити їхній сервер (Ctrl+C). Запуск у будь-якому
   середовищі попереджає в лозі, якщо власник має повноваження або запити йдуть від власника.

2. Налаштуйте секрети (вони не потрапляють у репозиторій):

   ```bash
   cd src/ODC.Web
   dotnet user-secrets set "ConnectionStrings:Database" "Host=localhost;Port=5432;Database=odc;Username=odc;Password=..."
   dotnet user-secrets set "ConnectionStrings:Administration" "Host=localhost;Port=5432;Database=postgres;Username=odc_admin;Password=..."
   dotnet user-secrets set "Seed:AdminEmail" "<справжня пошта першого адміністратора>"
   dotnet user-secrets set "Email:Host" "smtp.example.com"   # та Email:UserName, Email:Password, Email:FromAddress
   dotnet user-secrets set "Seed:DemoPassword" "<пароль демо-акаунтів, лише для розробки>"
   ```

3. Запустіть застосунок. Міграції та сидінг виконуються автоматично:

   ```bash
   dotnet run --project src/ODC.Web --launch-profile https
   ```

   Або у Visual Studio: відкрийте `OrganizationalDocumentsCabinet.slnx`, зробіть `ODC.Web` стартовим проєктом і запустіть профіль **https** (F5). Секрети зручно задати через **Manage User Secrets** на проєкті `ODC.Web`.

   Збірка `ODC.Web` (кнопка запуску, `dotnet run` чи `dotnet build`) сама встановлює залежності й збирає React-клієнт у `src/ODC.Client/dist`, звідки його роздає сервер у Development, — але лише коли клієнта ще немає або його файли змінилися, тож повторний запуск не гає часу. Потрібні Node.js 24+ і pnpm; `-p:SkipClientBuild=true` пропускає цей крок. Під час роботи над клієнтом зручно тримати `pnpm dev` у `src/ODC.Client`: він перезбирає клієнт після кожного збереження (оновіть сторінку).

   Відкрийте <https://localhost:7180> і натисніть **«Активувати обліковий запис»**: вкажіть `Seed:AdminEmail` (типово `admin@odc.local`), введіть код із листа, задайте пароль, прив'яжіть автентифікатор і додайте фото. Без SMTP у розробці задайте `Email:PickupDirectory` (наприклад, `App_Data/mail`) — листи з кодами записуватимуться туди файлами `.eml`.

4. У Development (`Seed:DemoData=true`) створюється демонстраційна структура: організація з дирекцією, канцелярією, відділом кадрів, фінансовим та ІТ-департаментами (з відділами й сектором), юридичним відділом, відділом комунікацій і Львівською філією, а також друга організація — благодійний фонд із правлінням і відділом проєктів. Ще створюються 14 демо-акаунтів у різних ролях (`director@odc.local`, `deputy@odc.local`, `head.it@odc.local`, `head.dev@odc.local`, `engineer@odc.local`, `clerk@odc.local`, `hr@odc.local`, `press@odc.local`, `lviv@odc.local`, `external@odc.local`, `fund@odc.local`, `hr.fund@odc.local`, `projects.fund@odc.local` тощо) і новини кабінету. Фахівці з персоналу `hr@odc.local` (перша організація) і `hr.fund@odc.local` (фонд) бачать і змінюють лише облікові записи своєї організації.

5. **Наповнений кабінет.** Профіль запуску **https** задає `Seed:DemoVolume=Full`: до базових демо-даних додаються третя
   організація (ТОВ «Північний вітер», код `NORD`), ще 21 підрозділ (філії в Києві й Одесі, служби безпеки, закупівель,
   архів тощо) і понад сто людей усіх стандартних ролей — серед них демо-адміністратор системи `sysadmin@odc.local`, кілька
   облікових записів, які ще очікують активації, один заблокований, люди з двома посадами й люди, що працюють у двох
   організаціях. Усі мають пароль `Seed:DemoPassword`. Тести й сервер e2e називають свої налаштування самі й працюють із
   базовим обсягом (`Basic`).

   Документи, маршрути, реєстрацію, резолюції, ознайомлення, договори, звернення громадян, справи, чати, запити й новини
   створює `tools/DemoData` — через API кабінету, від імені демо-людей, тож кожна зміна проходить справжні правила й лишає
   записи аудиту, історію та сповіщення:

   ```bash
   ODC_DEMO_PASSWORD="<Seed:DemoPassword>" node --use-system-ca tools/DemoData/seed.mjs \
     --url https://localhost:7180 --state src/ODC.Web/App_Data/demo-data.json
   ```

   На час наповнення задайте `Email:PickupDirectory`: демо-адреси нікуди не ведуть, а кабінет пише багато листів
   (про перші входи, про кожен новий запит — усім, хто має `tickets.manage`), і справжній поштовий сервер повертав би їх
   відправникові.

   Перший вхід кожного демо-запису підключає автентифікатор; його ключ інструмент зберігає у файлі стану (поза
   репозиторієм, не діліться ним). Щоб увійти як демо-людина, візьміть поточний код:
   `node tools/DemoData/code.mjs --state src/ODC.Web/App_Data/demo-data.json clerk@odc.local`. Що саме створюється, чого інструмент
   не може (кваліфікованих підписів: потрібен справжній ключ) і як запустити лише частину — у
   [tools/DemoData/README.md](../tools/DemoData/README.md).

**Один процес, як і раніше.** Для щоденної роботи без Docker ні брокер, ні Valkey, ні служба обробки, ні окремий сервер
автентифікації не потрібні: без їхніх налаштувань застосунок робить усе сам (`Hosting:Role=All`), разом із входом і видачею
токенів, без жодного нового ключа чи сертифіката. Увесь набір — сервер автентифікації, веб і воркер окремо, RabbitMQ, служба обробки, антивірус,
OpenSearch — запускають у Docker: [STACK.md](STACK.md).

Інші команди клієнта: `pnpm typecheck`, `pnpm lint`, `pnpm test`, `pnpm format`, `pnpm i18n:extract` (оновити каталоги перекладів), `pnpm api:types` (перегенерувати типи API із запущеного сервера).

Міграції (інструмент встановлено локально в репозиторії; окремий набір для майстер-бази і для баз організацій, базу оновлює сам застосунок — `dotnet ef database update` не потрібен). Історію зведено в одну `InitialCreate` для кожного набору (23 грудня 2026; нові міграції додаються після неї): базу, створену раніше, не мігрувати — видаліть майстер-базу, бази `<майстер>_org_*` і їхні ролі, і запуск створить нові. Нову міграцію допишіть у `tests/ODC.ArchitectureTests/MigrationHistory/MigrationList.txt` (`ODC_UPDATE_MIGRATION_LIST=1`, `MigrationListTests`); випущену не видаляйте й не перейменовуйте — CI перевіряє, що список базової гілки лишається початком нового, а навмисне зведення пропускає лише із записом у [migration-squashes.md](migration-squashes.md). Вбудовані види документів (`HasData` таблиці `document_types`) записано один раз: далі їх змінює сама організація, тож жодна нова міграція не має їх перезаписувати.

```bash
dotnet tool restore
dotnet ef migrations add <Name> --project src/ODC.Web --context MasterDbContext --output-dir Migrations/Master
dotnet ef migrations add <Name> --project src/ODC.Web --context OrganizationDbContext --output-dir Migrations/Organization
```

Тести:

```bash
dotnet build tests/ODC.IntegrationTests/ODC.IntegrationTests.csproj -c Release -p:SkipClientBuild=true
dotnet build tests/UnitTests.slnf -c Release -p:SkipClientBuild=true
dotnet test --solution tests/UnitTests.slnf -c Release --no-build --max-parallel-test-modules 1   # усі, крім інтеграційних; кілька хвилин
dotnet test tests/Modules/ODC.Modules.People.UnitTests -c Release --no-build                        # один проєкт
dotnet test tests/ODC.IntegrationTests -c Release --no-build   # кілька хвилин
dotnet build services/processing/ODC.Processing.slnx -c Lead   # служба обробки файлів: окреме рішення
dotnet test services/processing/tests/ODC.Processing.Tests -c Lead --no-build
dotnet build services/gateway/ODC.Gateway.slnx -c Lead         # шлюз сповіщень: теж окреме рішення
dotnet test services/gateway/tests/ODC.Gateway.Tests -c Lead --no-build
mvn -B -s services/validation/settings.xml -f services/validation/pom.xml verify   # перевірка за списками ЄС: JDK 21, Maven 3.9+
cd src/ODC.Client && pnpm typecheck && pnpm lint && pnpm test
cd src/ODC.Client && pnpm build && pnpm e2e:server   # окремий термінал: ізольований сервер на https://localhost:7181
cd src/ODC.Client && pnpm e2e                        # Playwright: сценарії у браузері, ~15 хв
```

- **Тестові проєкти** повторюють проєкти сервера: `ODC.Platform.UnitTests`, `ODC.Web.UnitTests` і по одному на модуль (`tests/Modules/ODC.Modules.<Модуль>.UnitTests`); `ODC.ArchitectureTests` — правила всього сервера (межі модулів, теки, міграції, переклади, таблиця API), `ODC.IntegrationTests` — увесь застосунок через HTTP, `ODC.Testing` — спільні помічники без тестів. Перелік для запуску й CI — `tests/UnitTests.slnf`, опис — `tests/CLAUDE.md`.
- **Конфігурація `Lead`** у командах цих документів (`-c Lead`) — власна конфігурація розробки, окрема від `Debug`: запущений із Visual Studio чи `dotnet run` застосунок блокує `bin/Debug`, а `Lead` збирається поруч, у `bin/Lead`. Її названо лише в `OrganizationalDocumentsCabinet.slnx`, щоб збирати нею рішення й `tests/UnitTests.slnf`; у проєктах її не оголошено, тож вона збирається з типовими параметрами (без оптимізацій). CI збирає й тестує `Release`.
- Усі тести, що працюють з базою, юніт і інтеграційні, працюють на справжньому **PostgreSQL**. Сервер береться з `ODC_TEST_DATABASE` (рядок підключення) або з user-secrets `ODC.Web` (`ConnectionStrings:Administration`, інакше `ConnectionStrings:Database`); тести працюють лише у власних базах, тож дані розробника не зачіпаються: інтеграційні створюють `odc_it_*`, юніт-тести — пул баз `odc_tests_<n>` (`_org`), і ті, й ті видаляються в кінці прогону (лише на сервері збірки пул лишається для наступного тестового проєкту й перебудовується після зміни моделей). Обліковому запису потрібні `CREATEDB` і `CREATEROLE` (інтеграційні тести створюють бази й ролі організацій), тесту резервної копії — `pg_dump` / `pg_restore` (`ODC_TEST_PG_TOOLS` або найновіша встановлена версія PostgreSQL).
- Без сервера ці тести локально пропускаються, а на сервері збірки (`CI=true`) — падають.
- **Служба обробки** (`services/processing`) має власне рішення, якого збірка кабінету не містить: після зміни
  `src/ODC.Processing.Core` зберіть і перевірте обидва. Її тести запускають справжню службу на вільному порту із
  сертифікатами, створеними в пам'яті; бази вони не потребують. Один тест розпізнавання тексту потребує справжніх Tesseract і
  Poppler і без них пропускається. Правила — `services/processing/CLAUDE.md`.
- **Тести брокера** (`RealBrokerTests` у `ODC.Platform.UnitTests`) потребують справжнього RabbitMQ (і PostgreSQL). Його адресу дає
  `ODC_TEST_BROKER`, наприклад `amqp://user:password@localhost:5672/odc-tests`. Віртуальний хост має бути окремий, лише для
  тестів: вони створюють і видаляють у ньому свої черги, а порожню назву й `odc` відхиляють. Без змінної ці тести локально
  пропускаються, а на сервері збірки падають; решта тестів outbox і вказівників брокера не потребує.
- **Лог тестів**: змінна `ODC_TEST_LOG` зі шляхом файлу записує попередження й помилки коду, який перевіряють тести модулів (`FileLogProvider` в `ODC.Testing`).
- Наскрізні тести (`src/ODC.Client/e2e`) працюють із власною базою `<master>_e2e`, ключами, поштою й файлами в `e2e/.state`; `--fresh` починає з нуля, зупинка сервера видаляє бази й `e2e/.state`, `--keep` лишає їх (опис — `src/ODC.Client/CLAUDE.md`).
- Справжні кваліфіковані підписи (`SignatureSampleTests`, `DstuSampleTests`) лежать у репозиторії лише зашифрованими (`Fixtures/signing-samples.enc`); з ключем їх розпаковує `SIGNING_SAMPLES_KEY=… node tools/SigningSamples/archive.mjs unpack` (`docs/signing-samples.md`), без ключа ці тести пропускаються.
- **CI** (`.github/workflows/ci.yml`; push у `develop` і `KOD/full-refactoring`, pull request-и, вручну): збірка Release із заблокованими залежностями, перевірка, що моделі відповідають міграціям, і що список випущених міграцій лише доповнюється, тека міграцій містить точно його файли, випущені міграції роблять те саме (відбитки `MigrationOperations.txt`), у файлах C# сервера немає директив на зразок `#line`, `global using` і нових псевдонімів, а після першого випуску (тег `v*`) зведення немає (`.github/migrations/migration-list-gate.mjs`, [migration-squashes.md](migration-squashes.md)), модульні й інтеграційні тести на PostgreSQL 19 і RabbitMQ з мінімальним покриттям, збірка й тести служби обробки файлів, справжні зразки підписів — окремим завданням, що нічого не збирає (вони розпаковуються лише в запусках захищених гілок секретом `SIGNING_SAMPLES_KEY` середовища `signing-samples` і там мусять пройти), зразки nginx і systemd (`deploy/`), вразливі пакети NuGet, перевірки й збірка клієнта з `pnpm audit` і мінімальним покриттям, наскрізні тести Playwright на зібраному клієнті й сервері, CodeQL. Щодня `vulnerabilities.yml` звіряє зафіксовані пакети з бюлетенями вразливостей — відколи цей workflow є в основній гілці `develop`: розклад GitHub запускає лише з неї, тож до злиття цієї гілки звірку роблять тільки запуск вручну й CI кожної зміни (рецензія R7-D04); тег `v*` збирає випуск (`release.yml`). Як робити зміни — `CONTRIBUTING.md`, безпека — `SECURITY.md` і `docs/threat-model.md`.

## Мови інтерфейсу

- Ключ перекладу — **сам український текст**: `Texts.T("…")` на сервері. Формат зі значеннями — `T("Знайдено {0} документів", count)` (без інтерполяції всередині `T`). Слово з різним значенням у різних місцях — `Texts.In("контекст", "…")` (ключ `контекст|…`): «Довідка» в меню — Help, як вид документа — Certificate.
- Серверні переклади всіх проєктів — JSON-файли `src/ODC.Platform/Shared/Localization/en/*.json` (`{ "Український текст": "English text" }`), вбудовані в збірку й підхоплені автоматично. Відсутній переклад показує українську.
- Повідомлення валідації (`ErrorMessage`) лишаються українськими константами й перекладаються, коли API повертає помилку.
- Мова визначається з профілю (claim `odc:lang`), інакше з cookie `__Host-Http-odc.lang` (остання мова, обрана в цьому браузері), інакше українська. Змінюють її у профілі (`PUT /api/v1/auth/language`), а до входу — перемикачем на сторінках входу й публічних сторінках (`POST /api/v1/auth/language`, лише cookie).
- Дані з БД (назви, записи аудиту) не перекладаються; виняток — типові ролі й типи підрозділів у списках.
- **React-клієнт** використовує Lingui з тим самим принципом — ключ є український текст: ``t`Зберегти` `` або `<Trans>…</Trans>`; слово з різним значенням отримує контекст (`msg({ message: "Довідка", context: "document-kind" })`). Каталоги — `src/ODC.Client/src/locales/{uk,en}/messages.po`: після зміни текстів `pnpm i18n:extract`, потім заповніть англійські `msgstr`. Без перекладу production-збірка клієнта не пройде. Мова змінюється одразу, без перезавантаження сторінки.
- Тест `LocalizationTests` падає, якщо якийсь текст у `T(…)`, `In(…)`, `ErrorMessage`, `[Display]` контрактів чи назвах полів `Guard` не має англійського перекладу.

## Довідка: як доповнювати

- Довідка — окремий сайт усередині кабінету (`/help`, `/help/<тема>`) лише для тих, хто увійшов. Структура (розділи, теми, іконки, дозволи, потрібні для кожної функції, і `summary` — одне речення про те, що на сторінці) — у `src/ODC.Client/src/features/help/lib/contents.ts`; назви й речення перекладаються в каталогах Lingui (контекст `help`).
- Кожна тема — окрема сторінка `features/help/content/uk/<тема>.tsx` і її англійський двійник `content/en/<тема>.tsx` (обидві експортують `Content`); читач завантажує лише свою мову. Підзаголовки — лише `h2` (з них будується «На цій сторінці»). Кнопки й поля інтерфейсу позначайте `<Ui>…</Ui>` дослівно, як на екрані, покрокові дії — `<Steps>`, посилання на іншу тему — `<Ref to="…">`, пов'язані теми наприкінці — `<Related topics={…}>`, знімки екрана — `<Figure name="…">` (ім'я файлу в `images/<мова>/`; знімки й їхні розміри в `images/sizes.json` пише скрипт `scripts/help-screenshots.mjs`).
- **Дозволи.** Тема без власних дозволів потребує дозволів свого розділу; розділ модуля має ті самі дозволи, що й сторінки модуля в кабінеті (це перевіряє `app/router/router.test.tsx`). Сторінки, на які в читача немає дозволу, лишаються доступними для читання: зміст позначає їх замком, а сторінка — назвою потрібного дозволу.
- Змінюючи можливість кабінету, оновіть обидві мови; `contents.test.ts` перевіряє теми, посилання й структуру сторінок, `help.test.tsx` — зміст, позначки доступу й пошук.

## Конвенції коду

- Порядок членів класів, оформлення та документацію контролює **StyleCop**, а помилки й слабкі місця шукають **Meziantou.Analyzer**, **SonarAnalyzer.CSharp** і **Roslynator**; усі правила — у `.editorconfig` (кожне вимкнене має пояснення). Збірка падає на будь-яке попередження.
- XML-документація англійською для **всіх** типів і членів, включно з приватними. TypeScript і JS документуються через JSDoc; клієнт перевіряють `pnpm typecheck`, `pnpm lint` (зокрема межі між `shared`, `features` і `app`) і Prettier.
- Сучасний C#: file-scoped namespaces, primary constructors, `field`, extension blocks, collection expressions, `_camelCase` для приватних полів, без `this.`.
- Імена (перевіряють `NamingConventionTests`, а для адрес — `EndpointConventionsTests` і `FolderLayoutTests`): `…Command` / `…Query` / `…Handler` / `…Endpoint` у теці свого сценарію, `…Endpoints` (група адрес) у теці `Endpoints` функції, `…Dto` для кожного типу, який читає чи пише API, `Async` у кінці кожного асинхронного методу, методи сервісів — дієсловом (Get, List, Create, Add, Update, Save, Delete…).
- Тексти інтерфейсу пишуться українською в `T(…)` з англійським перекладом у `Localization/en`; код і документація англійською.
- Робочі нотатки для розробників і AI-асистентів: кореневий `CLAUDE.md` (загальна картина, команди, безпека) і `CLAUDE.md` у кожному проєкті (`src/ODC.*`, `tests/…`; спільне для тестів — `tests/CLAUDE.md`) з його структурою, правилами та підводними каменями.
