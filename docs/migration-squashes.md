# Зведення міграцій

Міграції обох баз (майстер-бази й баз організацій) зафіксовано у `tests/ODC.ArchitectureTests/MigrationHistory/MigrationList.txt`:
нова міграція лише додається в кінець, а випущену не можна видалити, перейменувати чи переставити — бази й резервні
копії вже містять її ідентифікатор (`MigrationListTests`). Зведення (заміна кількох міграцій однією `InitialCreate`)
робить усі бази й копії, створені до нього, непридатними для міграції й відновлення (`docs/DEPLOYMENT.md`, «Оновлення
й повернення до попередньої версії»). Тому зведення — рішення, яке записують тут.

## Як CI це перевіряє

Тест бачить лише сам список, а змінну `ODC_UPDATE_MIGRATION_LIST=rewrite` будь-хто може задати локально, і вміст
міграції тест не бачить зовсім. Тому CI (`.github/workflows/ci.yml`, завдання «Released migrations», на кожен pull
request і кожен push у захищені гілки) судить **перехід** від ревізії, куди йде зміна (для pull request — його базова
гілка, для push — попередній стан гілки), до самої зміни:
`node .github/migrations/migration-list-gate.mjs <база> [<зміна>]` (рецензія R5-V01).

1. Для кожної бази міграції бази мають бути першими міграціями зміни в тому самому порядку: зміна лише додає.
2. Кожна міграція, яку називають обидва списки, лишається байт у байт (`src/ODC.Web/Migrations/**/<id>.cs` і
   `<id>.Designer.cs`, порівнюються git-блоби; знімок моделі не порівнюється): випущену міграцію, яку змінили, бази,
   де вона вже виконалася, і бази, де вона виконається, розуміли б по-різному. Виправлення — нова міграція. Тека
   міграцій зміни містить **точно** те, що називає її список (рецензії R5-W01, R5-X01): `<id>.cs` і `<id>.Designer.cs`
   кожної міграції в теці її бази (`Master|…` — `Migrations/Master`, `Organization|…` — `Migrations/Organization`) і
   по одному знімку моделі на базу під його єдиною назвою (`MasterDbContextModelSnapshot.cs`,
   `OrganizationDbContextModelSnapshot.cs`), і нічого більше й нічого не бракує. Третя частина partial-класу,
   помічник, ресурс, ще один «знімок» (`HelperModelSnapshot.cs`) чи міграція, якої немає в списку, змінили б випущену
   міграцію чи модель непомітно, тож їх не дозволяє жоден запис (`MigrationSourceTests` перевіряє те саме).
   Гейт читає текст, тож третю частину partial-класу, сховану у файлі знімка моделі чи поза текою міграцій під
   простором імен, якого пошук тексту не впізнає (`namespace @ODC.Web.Migrations…`), бачить лише скомпільована збірка
   (рецензія R7-Y02): `MigrationAssemblyTests` (unit-тести, які CI запускає в завданні «Server») читає portable PDB
   ODC.Web і вимагає, щоб кожен метод кожної міграції (з вкладеними й згенерованими компілятором типами та
   аксесорами властивостей) походив лише з її двох файлів, а кожен метод знімка — лише з його файлу, і щоб жоден інший
   тип не походив від `Migration`/`ModelSnapshot` і не мав атрибутів `[Migration]`/`[DbContext]` понад
   міграції списку й два знімки.
   PDB називає файл, який назвав текст: директива `#line 1 "<id>.cs"` у файлі знімка видала б його метод за метод
   міграції (рецензія R7-Z01). Тому гейт (`.github/migrations/compiled-sources.mjs`) і `CompiledSourceTests` читають
   **усі** файли C# під `src/` і файли збірки репозиторію (крім `tools/`) і пропускають лише нешкідливі
   директиви (`#if`/`#elif`/`#else`/`#endif`, `#define`/`#undef`, `#region`/`#endregion`, `#nullable`, `#error`,
   `#warning`, `#pragma warning`): `#line`, `#pragma checksum` і будь-яка інша, файл не в UTF-8, символьне посилання,
   `.cshtml`/`.razor`, `PathMap`, файл відповідей компілятора, доданий `<Compile>` чи генератор — відмова, якої не
   знімає жоден запис. `MigrationAssemblyTests` додатково звіряє SHA-256 кожного файлу, який називає PDB, з файлом на
   диску. Чого це не бачить: генератор усередині пакета NuGet (пакети закріплює `packages.lock.json`).
   Файл, з якого взято метод, ще не каже, що цей метод викликає (рецензія R7-A01): перехоплювач C#
   (`[InterceptsLocation]`) у будь-якому іншому файлі ODC.Web змушує компілятор замінити виклик `migrationBuilder.Sql(…)`
   випущеної міграції на власний метод, а файли міграції, PDB і файли збірки лишаються такими самими (простір імен
   перехоплювачів уже вмикає пакет OpenAPI). Тому гейт і `CompiledSourceTests` відмовляють також файлу C#, який
   називає `InterceptsLocation` (хоч з екрануваннями `\u0049`, хоч через псевдонім), і файлу збірки, що вмикає
   перехоплювачі (`InterceptorsNamespaces`, `<Features>`) чи підключає файл, якого перевірка не читає; а
   `MigrationAssemblyTests` читає IL скомпільованих міграцій і знімків: усе, що вони викликають, належить .NET, EF Core,
   Npgsql або самій міграції — хоч би звідки взявся перехоплювач, і з пакета теж.
   Константа не лишає в IL нічого, крім значення (рецензія R7-B01): `global using ReferentialAction = ODC.Web.Hidden;` у
   будь-якому файлі ODC.Web або тип із такою назвою в просторі імен навколо міграцій змінили б дію випущеної міграції,
   а її файли, PDB і виклики лишилися б тими самими. Тому:
   - гейт і `CompiledSourceTests` відмовляють кожному `global using`, псевдоніму (`using A = …`), якого немає в їхньому
     короткому переліку, елементу `<Using>` файлу збірки з простором імен поза переліком чи з псевдонімом і зміні
     `ImplicitUsings`. Новий псевдонім або простір імен додають в обидва переліки свідомо;
   - `MigrationAssemblyTests` не дає жодному типу сервера в `ODC`, `ODC.Web`, `ODC.Web.Migrations`, теках обох баз чи
     глобальному просторі імен мати назву типу .NET, EF Core або Npgsql;
   - `MigrationOperations.txt` поруч зі списком закріплює сам результат: SHA-256 операцій, які кожна міграція будує вгору
     й униз (`MigrationOperationsTests`). Файл містить рівно один відбиток на кожну міграцію списку. Відбиток випущеної
     міграції гейт захищає так само, як її файли, а зникнути файл уже не може. Відбитки рахує тест зі скомпільованих
     міграцій, гейт порівнює лише їхній запис, тож потрібні обидва. Чого відбиток не містить: модель, яку описує
     `<id>.Designer.cs`; її закріплено лише текстом файлу.
3. Порушити 1 чи 2 може лише навмисне зведення, і лише коли цей файл у самій зміні записує **саме цей перехід**:
   SHA-256 списку бази й SHA-256 списку зміни у вигляді `` `<хеш бази>` → `<хеш зміни>` `` (записи по одному на
   рядок, кожен із `\n` наприкінці, без коментарів; гейт друкує обидва хеші й готовий рядок). Запис називає перехід, а
   не стан: повернутися до раніше записаного списку (видаливши пізнішу міграцію) — це новий, не записаний перехід, і
   гейт падає. Запис із двома однаковими хешами не дозволяє нічого: змінити вміст випущеної міграції без зміни списку
   не можна взагалі.
4. **Після першого випуску зведення немає взагалі** (рецензія R7-X02). Випуск — git-тег `v*` (наприклад, `v1.0.0`;
   `CONTRIBUTING.md`, «Releases»). Якщо серед предків бази є такий тег (`git tag --merged <база> --list "v*"`), гейт
   відхиляє будь-який перехід, що порушує 1 чи 2, навіть записаний тут: бази й копії випуску вже несуть його
   міграції. Тоді зміна схеми — лише нова міграція в кінці списку. Завдання CI отримує всю історію й усі теги
   (`fetch-depth: 0`, `fetch-tags: true`); базу, чиїх тегів git не може перелічити, гейт вважає помилкою.

База, яку не вдається прочитати (push, чию попередню вершину не отримано), — помилка, а не пропуск. База без списку
(гілка до появи списку, як `develop` до злиття з `KOD/full-refactoring`) проходить із поміткою. Push-запуски CI
ніколи не скасовуються новішими (лише pull request-и), тож кожен перехід захищеної гілки перевірено. Гейт має
самоперевірку: `node --test .github/migrations/migration-list-gate.test.mjs` (правила й сама команда на деревах
тимчасового git-репозиторію), CI запускає її перед гейтом.

Нова міграція додає по рядку в обидва файли: `ODC_UPDATE_MIGRATION_LIST=1` для `MigrationListTests` і
`MigrationOperationsTests`. Уже записаний відбиток, що змінився, цей режим не переписує — тест падає.

Навмисне зведення (лише до першого випуску): перепишіть обидва файли (`ODC_UPDATE_MIGRATION_LIST=rewrite`), додайте рядок у таблицю нижче (дата, коміт або pull request, перехід,
причина) і розділ із попереднім списком, комітом останньої збірки з ним і шляхом оновлення наявних установок
(`docs/DEPLOYMENT.md`, «Бази, створені до зведення»); змінити список після запису вже не вийде без нового запису.
Запис рецензують разом зі зміною (`.github/CODEOWNERS`), коли рецензентів двоє; доки код пише й рецензує одна людина
(`CONTRIBUTING.md`, «Repository settings»: 0 обов'язкових схвалень), запис бачить лише наступний зовнішній раунд
рецензії (`docs/reviews/`), а умову «лише до першого випуску» перевіряє сам гейт (правило 4). Щоб гейт був
обов'язковим, його завдання має бути обов'язковою перевіркою захищених гілок, а теги `v*` — захищені від переміщення й
видалення (налаштування власника репозиторію: `CONTRIBUTING.md`, «Repository settings», пункти 1 і 5).

## Записані зведення

| Дата | Зміна | Перехід: SHA-256 попереднього списку → нового | Чому |
| --- | --- | --- | --- |
| 2027-01-02 | зведення разом із кімнатами угод і читанням сканів частинами (`KOD/full-refactoring`) | `1fcff7c98818bf07c0b38779b95eeb9133e3ab5c1c6808e709f62ead91638065` → `44891fc48310de1d5f04415738ac22335b918667387bdba3e457aed4d2006ef6` | До першого випуску, на прохання власника: одна `InitialCreate` на базу замість `InitialCreate` і дванадцяти міграцій, доданих за тиждень |
| 2027-01-02 | прибрано дві міграції функцій для ЄС, доданих того самого дня (`KOD/full-refactoring`) | `7664c7e730be1199a9984f539bb0c603617bbdb3cf0c034a3fc424703fa0c8f5` → `1fcff7c98818bf07c0b38779b95eeb9133e3ab5c1c6808e709f62ead91638065` | До першого випуску, на прохання власника: усе, що стосується ЄС, вирізано, тож дві міграції, які прожили кілька годин, не лишаються в історії |
| 2026-12-26 | зведення після дванадцяти знахідок і перед наповненням демо-кабінету (`KOD/full-refactoring`) | `cefed0d464e6e72b2037442f543d44c82ef334544e472de0ba246e6dd541862a` → `be7853954fabe9920d1fc1ecf00f535ca43ba338c3555c8c0a453937ba786254` | До першого випуску, на прохання власника: одна `InitialCreate` на базу замість `InitialCreate` і шістнадцяти міграцій, доданих за три дні |
| 2026-12-24 | зведення разом із прив'язкою входів до пристрою й ключем підпису в HSM (`KOD/full-refactoring`) | `ba7b1618dc152f61db08c4926ee84a7c4a0635642380d0b2dd7ad17d5a43f5dc` → `69c80a872548b7c728e4d334b89ce3c944f8a4725b628f52938fd84a0045581e` | До першого випуску, на прохання власника: одна `InitialCreate` на базу замість `InitialCreate` і міграції зі стовпцями прив'язки |
| 2026-12-23 | зведення разом із переходом на PostgreSQL 19 (`KOD/full-refactoring`) | `594b7103ca976a3e59c6b0d494754f9bfa0cc926816578bcc523589c4320ef45` → `ba7b1618dc152f61db08c4926ee84a7c4a0635642380d0b2dd7ad17d5a43f5dc` | До першого випуску, на прохання власника: одна `InitialCreate` на базу замість 8 міграцій (дві `InitialCreate`, `AuditChain`, `SecurityAudit` і `PostgresPractices` у кожній базі) |
| 2026-12-22 | зведення разом з аудитом логування й OpenTelemetry (`KOD/full-refactoring`) | `2fa8eac380559b355fbb9039a84f84bf5f6cb14f176cf221e9a89aa936c7bd60` → `30df9fce33d6f60b82282fd592a823022e518c81774d8ef1b2eae02d73ec7e09` | До першого випуску, на прохання власника: одна `InitialCreate` на базу замість 4 міграцій (дві `InitialCreate` 2026-12-21 і `TraceContext` обох баз); баз розробки ODC на сервері не було |
| 2026-12-21 | зведення разом з оглядом схеми бази даних (`KOD/full-refactoring`) | `a0fcced4154b847ca9f371a2808bfa49b0084e668e307c8f45e7d40e4fc32b66` → `ad52d67a5cd3b137a0d258d66f47a4d88b38ee0c6b4f56b880e751c73cf4529f` | До першого випуску, на прохання власника: одна `InitialCreate` на базу, як і раніше (2026-12-21); категорії новин стали таблицею `news_categories`, переліки отримали обмеження `CHECK`, з'явилися складені ключі вкладень, індекси триграм (`pg_trgm`) і параметри зберігання; баз розробки на сервері не було |
| 2026-12-21 | зведення разом із новинами всього кабінету й базовими маршрутами (`KOD/full-refactoring`) | `fbbe6387375fd7f30fca2a5a11cdebfed9c73ae7e3131912c43bdb4368d6c064` → `a0fcced4154b847ca9f371a2808bfa49b0084e668e307c8f45e7d40e4fc32b66` | До першого випуску, на прохання власника: одна `InitialCreate` на базу замість 3 міграцій (дві `InitialCreate` 2026-12-20 і `AddSavedRoutes`); таблиці новин перейшли з баз організацій до майстер-бази; бази розробки видалено |
| 2026-12-20 | зведення разом із кольорами інтерфейсу (`KOD/full-refactoring`) | `aa7f46228a089fd31bb344d22464c993e86b425f298fda5e44e1e0d565fd6085` → `3fab4afcc5069906bf35906086c41a79cf964f846a7cf00ace47dc831fa70240` | До першого випуску, на прохання власника: одна `InitialCreate` на базу замість 5 міграцій (дві `InitialCreate` 2026-12-19, `Passkeys`, `DocumentArchive` і `UserPalettes`); бази розробки видалено |
| 2026-12-19 | зведення після десятого раунду рецензії (`KOD/full-refactoring`) | `dee8c870a2ce06e963410e84d3e94185ccc64a8702762983a29ff3c962532a35` → `51510bd6e7473f145bdf320a487be9cd1bea828eebec1c78562a42ba545a0e22` | До першого випуску, на прохання власника: одна `InitialCreate` на базу замість 6 міграцій (дві `InitialCreate` 2026-12-13, `KeepTaxNumberConfirmations`, `ProveTaxNumberConfirmations`, `KeepDeletionFailures` і `CoverSignedFileSizes`) |
| 2026-12-13 | зведення після шостого раунду рецензії й окремої ролі застосунку майстер-бази (`KOD/full-refactoring`) | `5fb2126ca60333c7bb39919a2a0d2c9d4fd7cb793c09b4492b1e2497b6ff1cdb` → `7c1a0bf56718921781885a00c383d977e1272f63662fc6305b388e87c339ba38` | До першого випуску, на прохання власника: одна `InitialCreate` на базу замість 5 міграцій (дві `InitialCreate` 2026-12-10, `AuditTrailOwnerOnlyArchive` обох баз і `ActivationSourcesAndLockoutNotices`); тригер журналу — у нинішньому вигляді (видаляє лише член ролі власника таблиці); бази розробки видалено й створено знову з обліковими записами, як на проді |
| 2026-12-10 | зведення після четвертого раунду рецензії (`KOD/full-refactoring`) | `5072725dfabb235f294f5d63c4c16a0b45de9ac8a8691b74c8f899a00c51ed07` → `1fe1d75c47753f912b61219b7beef5a010a62fba231cfc3bc12408b83c215343` | До першого випуску, на прохання власника: одна `InitialCreate` на базу замість 7 міграцій (дві `InitialCreate` і п'ять міграцій четвертого раунду); бази розробки видалено й створено знову |
| 2026-12-09 | `7f7aaa80` | `5ef8fc5cf54d52f22f6bd2c7caa402c6ede3666e6e8848c1afd4f1a88c26fbfe` → `76e86a400810dff68ae7bb7fdaf13d6544f8de585f0d4965f8fc4593ea57d0c0` | До першого випуску: одна `InitialCreate` на базу замість 14 міграцій розробки |

Записи 2026-12-09 і 2026-12-10 спершу називали лише хеш нового списку; хеші попередніх списків дописано 2026-12-11, коли гейт став
судити переходи. Того ж дня гейт ще не порівнював вміст: `1e182bb8` (R4-Q07) переписав обидві `InitialCreate`
(SQL тригера записано в самій міграції замість читання коду застосунку, текст той самий), і це пройшло; відтоді така
зміна можлива лише як записаний перехід.

Раніші зведення (2026-10-27 `2e71d84a`, 2026-12-06 `2c7ad338`, 2026-12-07 `41b1b3a5`) були до появи цієї перевірки,
теж до першого випуску; бази розробки тоді видаляли й створювали знову.

### 2027-01-02 (зведення)

Попередній список (останній стан до зведення):

```
# The migrations of both databases in the order they run, one "<context>|<migration id>" per line (MigrationListTests).
# A migration that was released is never removed, renamed or reordered: databases and backups already carry its id.
# A new migration is appended: ODC_UPDATE_MIGRATION_LIST=1 dotnet test tests/ODC.ArchitectureTests -c <configuration> --no-build -- --filter-class ODC.ArchitectureTests.MigrationHistory.MigrationListTests
# After the migrations were squashed on purpose (databases and backups made before cannot be migrated or restored,
# docs/DEPLOYMENT.md): ODC_UPDATE_MIGRATION_LIST=rewrite with the same command writes this file again from the assembly.
Master|20261226184455_InitialCreate
Master|20261227172202_MaintenanceWindows
Master|20261229125918_DeviceOfSignIn
Master|20261229193707_BackgroundJobs
Master|20261230060815_UnitTypeVersion
Master|20270101234430_SamlSignInProviders
Organization|20261226184746_InitialCreate
Organization|20261226230828_AppealTermsTypeSignsLongTermCopies
Organization|20261229193701_BackgroundJobs
Organization|20261230060808_AbsenceNotifications
Organization|20261230100853_ExportLanes
Organization|20261231101902_JobRequestSeal
Organization|20270102020039_LongTermCopiesOfXadesAndAsic
Organization|20270102104638_DropInternationalSignatureProfile
```

Новий список: `Master|20270102152057_InitialCreate`, `Organization|20270102152257_InitialCreate`. Попередній список
існував лише на гілці розробки й не був випущений. Остання збірка з ним — `0663e16e`, збірка зведення — наступний
коміт. Обидві `InitialCreate` згенеровано заново (`dotnet ef migrations add`), а написаний руками SQL тригерів
журналу й ланцюга перенесено з попередніх `InitialCreate` без змін (пізніші міграції його не змінювали). SQL міграції
`ExportLanes` не перенесено: він лише розкладав наявні завдання за чергами.

Це зведення змінює й саму схему, тож автоматичного чи ручного переходу заміною історії немає: разом із ним до баз
організацій додано таблиці кімнат угод (`deal_rooms`, `deal_room_counterparties`, `deal_room_members`,
`deal_room_documents`, `deal_room_offers`, `deal_room_events`), стовпці `chats.deal_room_id` і `chats.is_closed`,
стовпець `document_texts.recognized_pages`, нове зведення схожих літер в обчислюваному стовпці
`document_texts.content` і нові значення в обмеженнях переліків (види й категорії сповіщень). Бази розробки й
перевірок видаляють і створюють заново; випущених установок немає.

### 2027-01-02

Попередній список (останній стан до зміни):

```
# The migrations of both databases in the order they run, one "<context>|<migration id>" per line (MigrationListTests).
# A migration that was released is never removed, renamed or reordered: databases and backups already carry its id.
# A new migration is appended: ODC_UPDATE_MIGRATION_LIST=1 dotnet test tests/ODC.ArchitectureTests -c <configuration> --no-build -- --filter-class ODC.ArchitectureTests.MigrationHistory.MigrationListTests
# After the migrations were squashed on purpose (databases and backups made before cannot be migrated or restored,
# docs/DEPLOYMENT.md): ODC_UPDATE_MIGRATION_LIST=rewrite with the same command writes this file again from the assembly.
Master|20261226184455_InitialCreate
Master|20261227172202_MaintenanceWindows
Master|20261229125918_DeviceOfSignIn
Master|20261229193707_BackgroundJobs
Master|20261230060815_UnitTypeVersion
Master|20270101234430_SamlSignInProviders
Organization|20261226184746_InitialCreate
Organization|20261226230828_AppealTermsTypeSignsLongTermCopies
Organization|20261229193701_BackgroundJobs
Organization|20261230060808_AbsenceNotifications
Organization|20261230100853_ExportLanes
Organization|20261231101902_JobRequestSeal
Organization|20270102020039_LongTermCopiesOfXadesAndAsic
Organization|20270102034416_EuropeanChecksOfImportedDocuments
Organization|20270102091945_EuropeanInvitedSigners
```

Новий список — той самий без двох останніх записів (`Organization|20270102034416_EuropeanChecksOfImportedDocuments`,
`Organization|20270102091945_EuropeanInvitedSigners`) і з новим записом наприкінці:
`Organization|20270102104638_DropInternationalSignatureProfile`. Це не зведення в одну `InitialCreate`, а зняття двох
міграцій: власник вирішив прибрати з кабінету все, що стосується ЄС (перевірку імпортованих документів за довірчими
списками ЄС, підписанта із сертифікатом, виданим у ЄС, і профіль підпису «Для ЄС»). Обидві міграції з'явилися
02.01.2027 і прожили на гілці розробки кілька годин; остання збірка з ними — `96b7b5db`. Нова міграція прибирає три
стовпці `signature_international` (`documents`, `document_sent_versions`, `saved_routes`), які були в `InitialCreate`,
тож бази з попередніми міграціями до `LongTermCopiesOfXadesAndAsic` включно оновлюються самі.

База, яка встигла застосувати одну зі знятих міграцій (лише бази розробки й перевірок того дня), новою версією не
оновлюється: її видаляють і створюють заново. Щоб перенести таку базу вручну, треба виконати те, що роблять `Down` обох
міграцій у коміті `96b7b5db` (таблиця `document_import_reports`, стовпці `european_*` імпортованих підписів, стовпець
`european_identifier` запрошених підписантів і попередні обмеження значень), і видалити два їхні рядки з
`__EFMigrationsHistory`.

### 2026-12-26

Попередній список (останній стан до зведення):

```
Master|20261224090204_InitialCreate
Master|20261224125759_AuditCheckpointsByKind
Master|20261224193654_NotificationDeliveryAndApiKeys
Master|20261225000843_SignInProvidersChannelsAndBackups
Master|20261225162839_NewPermissionsOfPredefinedRoles
Master|20261225224135_DirectoryProvidersAndProvisioning
Master|20261226090035_MemberRepairQueueAndSettingsRevision
Master|20261226150815_StorageSweeps
Organization|20261224090239_InitialCreate
Organization|20261224125832_SentVersionsAndCheckpointsByKind
Organization|20261224193714_RouteStagesDocumentCardAndWebhooks
Organization|20261224221756_DocumentTypesDeadlinesAndVerification
Organization|20261225000849_CounterpartiesAnnexesAndChannels
Organization|20261225071246_SubstitutionSearchTemplatesAndInternationalProfile
Organization|20261225124627_RecordsSealsContractsAndAppeals
Organization|20261225223023_EvidenceLetterheadsResolutionsAndDisagreements
Organization|20261226090352_DocumentRevisionsAndRecognizedTexts
Organization|20261226150823_StorageSweepsAndExternalDeadlineNotices
```

Новий список: `Master|20261226184455_InitialCreate`, `Organization|20261226184746_InitialCreate`. Попередній список
існував лише на гілці розробки три дні й не був випущений. Остання збірка з ним — `f016fd72`, збірка зведення —
наступний коміт. Обидві `InitialCreate` згенеровано заново (`dotnet ef migrations add`), а написаний руками SQL
тригерів журналу й ланцюга перенесено з попередніх `InitialCreate` без змін (пізніші міграції його не змінювали).
SQL проміжних міграцій не перенесено, бо він лише переносив дані наявної бази: етапи замість `signing_mode`, вид
документа замість `kind`, а `NewPermissionsOfPredefinedRoles` давала типовим ролям наявного кабінету дозволи, які
новий кабінет має від `SystemRoles`. Початкові дані (`HasData`: категорії новин, дванадцять вбудованих видів
документів, вбудовані журнали) нова `InitialCreate` записує ті самі.

Схему перевірено: базу, створену попереднім списком, і базу, створену новим, порівняно через `pg_dump --schema-only`
без порядку стовпців (майстер-база й база організації). Таблиці, стовпці, типи, індекси, обмеження, тригери й функції
однакові; різняться лише значення `DEFAULT`, які проміжні міграції лишили, заповнюючи наявні рядки, і яких модель не
має: `notification_settings.revision` (майстер-база), `conditional_stages` у `documents`,
`document_sent_versions` і `saved_routes`, `document_types.is_contract`, `requires_signature`,
`documents.revision` і `resolutions.wording` (бази організацій). Схема не змінилася, тож базу з попереднім списком
переносять заміною історії після збірки `f016fd72` (`docs/DEPLOYMENT.md`, «Бази, створені до зведення»); бази
розробки видаляють і створюють заново.

### 2026-12-24

Попередній список (останній стан до зведення):

```
Master|20261223092806_InitialCreate
Organization|20261223092840_InitialCreate
```

Новий список: `Master|20261224090204_InitialCreate`, `Organization|20261224090239_InitialCreate`. Попередній список
існував лише на гілці розробки одну добу й не був випущений. Остання збірка, у якої модель відповідає попередньому
списку, — `908d32d9`; наступний коміт (`2e05d85e`, прив'язка входів до ключа пристрою) додав до моделі майстер-бази
чотири стовпці таблиці `refresh_token_families` (`bound_key`, `bound_algorithm`, `bound_at`,
`binding_confirmed_at`) і два її обмеження (`ck_refresh_token_families_binding`,
`ck_refresh_token_families_bound_algorithm`) без міграції, а збірка зведення — коміт, що додав цей розділ. Обидві
`InitialCreate` згенеровано заново (`dotnet ef migrations add`), а написаний руками SQL (розширення, тригери журналу
й ланцюга, індекси пошуку) перенесено з попередніх без змін: файли міграції баз організацій відрізняються від
попередніх лише ідентифікатором, файли майстер-бази — ідентифікатором і названими стовпцями й обмеженнями.
Це зведення змінило схему, тож заміною історії базу з попереднім списком не перенести: шляху немає, базу створюють
заново (`docs/DEPLOYMENT.md`, «Бази, створені до зведення»).

### 2026-12-23

Попередній список (останній стан до зведення):

```
Master|20261222092221_InitialCreate
Master|20261222105534_AuditChain
Master|20261223070031_SecurityAudit
Master|20261223091014_PostgresPractices
Organization|20261222092250_InitialCreate
Organization|20261222105544_AuditChain
Organization|20261223070038_SecurityAudit
Organization|20261223091021_PostgresPractices
```

Новий список: `Master|20261223092806_InitialCreate`, `Organization|20261223092840_InitialCreate`. Попередній список
існував лише на гілці розробки менше доби й не був випущений. Остання збірка з ним — `76e97786`, збірка зведення —
наступний за нею коміт, що додав цей розділ. SQL тригерів журналу й ланцюга перенесено без змін із `SecurityAudit` (там він
уже був повним). Два `UPDATE` наявних рядків звідти (`refresh_token_families.last_activity_at`,
`document_signatures.signed_file_sha256`) до нової `InitialCreate` не ввійшли: у порожній базі їм нема що змінювати, а
перенесена база виконала їх у попередньому списку. Схеми обох списків порівняно на PostgreSQL 19 (стовпці, індекси, обмеження, тригери, функції, коментарі, розширення): бази організацій однакові, у майстер-базі різниться лише зайвий `DEFAULT` стовпця `email_outbox.priority`, якого нова не має. Кабінет відтоді працює лише на PostgreSQL 19.
Шлях для бази, яка вже має попередній список, — заміна історії (`docs/DEPLOYMENT.md`, «Бази, створені до зведення»).

### 2026-12-22

Попередній список (останній стан до зведення):

```
Master|20261221215021_InitialCreate
Organization|20261221215026_InitialCreate
Master|20261222085017_TraceContext
Organization|20261222085047_TraceContext
```

Новий список: `Master|20261222092221_InitialCreate`, `Organization|20261222092250_InitialCreate`. Попередній список
існував лише на гілці розробки кілька годин і не був випущений. Остання збірка з ним — `f52711ce`, збірка зведення —
наступний за нею коміт, що додав цей розділ. Нові `InitialCreate` — це попередні з обома частинами `TraceContext`
(`audit_entries.trace_id` з частковим індексом, `audit_entries.user_agent`, `outbox_messages.trace_parent`) у
`CreateTable`/`CreateIndex`; написаний руками SQL тригера журналу й класи перенесено без змін (порівняно рядок за рядком).
Шлях для бази, яка вже має попередній список, — заміна історії (`docs/DEPLOYMENT.md`, «Бази, створені до зведення»).

### 2026-12-21 (огляд схеми)

Попередній список (останній стан до зведення):

```
Master|20261221203855_InitialCreate
Organization|20261221203858_InitialCreate
```

Новий список: `Master|20261221215021_InitialCreate`, `Organization|20261221215026_InitialCreate`. Попередній список
існував лише на гілці розробки кілька годин і не був випущений. Остання збірка з ним — `267da23a`, збірка зведення —
наступний за нею коміт, що додав цей розділ. **Перенести дані через це зведення не можна**: воно змінює схему. Стовпець
`news_articles.category` (назва переліку) замінено на `category_id` — посилання на нову таблицю `news_categories`;
переліки чатів і підписів (`chats.kind`, `chat_members.role`, `chat_messages.kind`/`event`, `chat_attachments.kind`,
`signed_files.check`, `document_signatures.check`, `annulled_signatures.check`/`reason`) зберігаються назвами, а не
числами; кожен перелік і кожен `citext` з обмеженою довжиною має `CHECK`; заголовки документів і текст журналу аудиту —
`varchar` з індексами триграм замість `citext`. Такі бази видаляють, і запуск створює нові (`docs/DEPLOYMENT.md`, «Бази,
створені до зведення»).

### 2026-12-21

Попередній список (останній стан до зведення):

```
Master|20261220194932_InitialCreate
Organization|20261220195008_InitialCreate
Organization|20261221165643_AddSavedRoutes
```

Новий список: `Master|20261221203855_InitialCreate`, `Organization|20261221203858_InitialCreate`. Попередній список
існував лише на гілці розробки й не був випущений. Остання збірка з ним — `454d7bc5`, збірка зведення — наступний за
нею коміт, що додав цей розділ. **Перенести дані через це зведення не можна**: воно не лише об'єднує міграції, а й
змінює схему. Таблиці `news_articles`, `news_comments`, `news_reactions` і `news_views` тепер у майстер-базі (автори й
читачі — облікові записи, а не копії людей в організації), таблиці `general_articles` і стовпців `organization_id`
новин та `media_files` немає. Такі бази видаляють, і запуск створює нові (`docs/DEPLOYMENT.md`, «Бази, створені до
зведення»).

### 2026-12-20

Попередній список (останній стан до зведення):

```
Master|20261219095735_InitialCreate
Master|20261220115306_Passkeys
Master|20261220193130_UserPalettes
Organization|20261219095919_InitialCreate
Organization|20261220113912_DocumentArchive
```

Новий список: `Master|20261220194932_InitialCreate`, `Organization|20261220195008_InitialCreate`. Попередній список
існував лише на гілці розробки й не був випущений. Остання збірка з ним — `d02b60da`, збірка зведення — наступний за
нею коміт, що додав цей розділ; ручний шлях — `docs/DEPLOYMENT.md` («Бази, створені до зведення»). Схеми, які дають
обидва списки, порівняно на порожніх базах PostgreSQL 18 (стовпці, індекси, обмеження, тригери, функції): різниці немає.
`UPDATE` наявних рядків із `DocumentArchive` (стан документів, архівованих раніше) до нової `InitialCreate` не ввійшов: у
порожній базі йому нема що змінювати, а перенесена база виконала його в попередньому списку.

### 2026-12-19

Попередній список (останній стан до зведення):

```
Master|20261212224334_InitialCreate
Master|20261213184848_KeepTaxNumberConfirmations
Master|20261214151442_ProveTaxNumberConfirmations
Master|20261215103530_KeepDeletionFailures
Organization|20261212224338_InitialCreate
Organization|20261214151454_CoverSignedFileSizes
```

Новий список: `Master|20261219095735_InitialCreate`, `Organization|20261219095919_InitialCreate`. Попередній список
існував лише на гілках розробки й не був випущений. Остання збірка з ним — `f901b591`, збірка зведення — наступний за
нею коміт, що додав цей розділ; ручний шлях — `docs/DEPLOYMENT.md` («Бази, створені до зведення»). Схеми, які дають
обидва списки, порівняно запитами звідти на порожніх базах PostgreSQL 18: різниці немає в жодному рядку, зокрема
`default`. Два `UPDATE` наявних рядків із `ProveTaxNumberConfirmations` (хеші збережених заяв і зняття підтверджень без
заяви) до нової `InitialCreate` не ввійшли: у порожній базі їм нема що змінювати, а перенесена база виконала їх у
попередньому списку.

### 2026-12-13

Попередній список (останній стан до зведення):

```
Master|20261210140149_InitialCreate
Organization|20261210140211_InitialCreate
Master|20261211123809_AuditTrailOwnerOnlyArchive
Organization|20261211123854_AuditTrailOwnerOnlyArchive
Master|20261211205806_ActivationSourcesAndLockoutNotices
```

Новий список: `Master|20261212224334_InitialCreate`, `Organization|20261212224338_InitialCreate`. Попередній список
існував лише на гілці розробки й не був випущений. Остання збірка з ним — `40e25f85` (`5e00e33c~1`), збірка зведення —
`5e00e33c`; ручний шлях — `docs/DEPLOYMENT.md` («Бази, створені до зведення»).

### 2026-12-10

Попередній список (останній стан до зведення):

```
Master|20261208230143_InitialCreate
Organization|20261208230203_InitialCreate
Master|20261210130550_ConfirmTaxNumbersBySignature
Master|20261210132023_ApproveTrustListsInTheDatabase
Master|20261210132630_OrderOutboxBatches
Organization|20261210132638_OrderOutboxBatches
Master|20261210133210_SendLongActivationCodes
```

Новий список: `Master|20261210140149_InitialCreate`, `Organization|20261210140211_InitialCreate`. Попередній список
існував лише на гілці розробки кілька годин (міграції четвертого раунду рецензії) і не був випущений. Остання збірка з
ним — `0f1b090e` (`6553d3f3~1`), збірка зведення — `6553d3f3`; ручний шлях — `docs/DEPLOYMENT.md` («Бази, створені до
зведення»).

### 2026-12-09

Попередній список (останній стан до зведення):

```
Master|20261207154052_InitialCreate
Master|20261207230353_OutboxDeadIndex
Master|20261207231153_UniqueRoleNames
Master|20261207234322_OrganizationCreationProgress
Master|20261207234759_AuditTrailArchive
Master|20261208100437_SignInGuardsAndActivationCeiling
Master|20261208161426_UniqueTaxNumbers
Organization|20261207154057_InitialCreate
Organization|20261207180806_RouteSignatureProfile
Organization|20261207224151_SignedFileReservations
Organization|20261207230438_NotificationOriginUnique
Organization|20261207231159_FormerMembers
Organization|20261207234834_AuditTrailArchive
Organization|20261208212023_DiiaSignatureLevels
```

Новий список: `Master|20261208230143_InitialCreate`, `Organization|20261208230203_InitialCreate`. Випущених установок
тоді не було, тож автоматичного переходу немає. Остання збірка з попереднім списком — `6fd33269` (`7f7aaa80~1`),
збірка зведення — `7f7aaa80`; ручний шлях описано в `docs/DEPLOYMENT.md` («Бази, створені до зведення»).

## Подальша робота: автоматичний перехід

Після першого випуску гейт зведень не пропускає (правило 4), тож автоматичний перехід потрібен лише тоді, коли власник
свідомо змінить це правило. Тоді перехід варто зробити автоматичним, а не ручним: запуск (перед
`KnownMigrations.EnsureAsync`) упізнає базу, чия історія — точно попередній список записаного тут зведення, порівнює
її схему з моделлю нової `InitialCreate` за змістом (`information_schema` і каталоги, як запити ручного кроку 3 у
`docs/DEPLOYMENT.md`: стовпці без їхнього порядку, типи, індекси, обмеження, тригер `audit_entries_append_only`) і лише
за повного збігу в одній транзакції замінює історію (`DELETE` усіх рядків, крім останнього, і `UPDATE` його
ідентифікатора, як у ручному кроці 4), записуючи це в журнал аудиту платформи. Будь-яка розбіжність лишає базу як є й
зупиняє запуск із поясненням, як нині. Для цього кожен запис тут має містити попередній список і коміт останньої
збірки з ним (як розділи вище) — гейт CI вимагає лише хеш, тож їх додає автор зведення.
