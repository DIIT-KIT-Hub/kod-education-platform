> Додаток до [основного звіту](../2026-12-22-security-audit.md). Де вони розходяться, чинний основний звіт: рівні й висновки там узгоджено, а повний доступ системного адміністратора визнано задуманою логікою.

# 06. База даних, дані у стані спокою, журнал аудиту

Перевірено читанням коду гілки `KOD/full-refactoring` (3f541fb4). Нічого не запускалося: ні застосунок, ні тести, ні з'єднання з базою. «CONFIRMED» означає, що кожен крок простежено в коді, а не відтворено на сервері.

**Висновок.** SQL-ін'єкції не знайдено. Криптографічний формат файлів і ланцюжок журналу побудовані правильно. Слабкі місця — навколо них: рядок реєстру організацій, якому сервер вірить беззастережно (DB-01), захист каналу до PostgreSQL (DB-02), рівень виправлень самого PostgreSQL (DB-03), відновлення з копії, яке стирає журнал (DB-04), і копія майстер-бази з РНОКПП без шифрування (DB-06).

Скорочення шляхів: `INF` = `src/ODC.Platform/Infrastructure`, `ADM` = `INF/Tenancy/Databases/OrganizationDatabaseAdmin.cs`, `BAK` = `INF/Tenancy/Databases/OrganizationBackups.cs`, `PROV` = `INF/Tenancy/Lifecycle/OrganizationProvisioning.cs`, `INIT` = `INF/Persistence/Seeding/DatabaseInitializer.cs`.

## Знахідки

### DB-01. Рядок `organizations` не захищений: SQL від ролі `<master>_app` видаляє бази організацій чужими руками, губить ключі файлів і переводить запити на власника майстер-бази

**Severity: Medium** — наслідок незворотний для всіх організацій, але потрібне виконання SQL від ролі застосунку майстра (такої ін'єкції не знайдено). **CONFIRMED** (кроки 1–3), **PLAUSIBLE** (крок 4).

**Де.** `ADM:101,179` — `organizations` не входить до `MasterReadAndAddTables`, тож `_app` має на ній `UPDATE`/`DELETE`; `INF/Tenancy/Lifecycle/OrganizationCreationService.cs:117-150`; `PROV:436-440,900-913`; `ADM:491-505`; `INIT:898-901`; `INF/Tenancy/Databases/OrganizationDatabases.cs:88-103,138-147`; `INF/DependencyInjection.cs:65,77`.

**Сценарій.** Нападник виконує один оператор від `<master>_app`:

1. `UPDATE organizations SET state = 'Deleting'`. Фонова робота щонайбільше за 30 с читає всі рядки `Deleting` і для кожного виконує `DROP DATABASE`, `DROP ROLE` та видаляє теку файлів — обліковим записом адміністрування, якого `_app` не має. Перевірки «лише призупинена», «введіть код ще раз» і «не остання активна» живуть у запиті, не у фоновій роботі. Журнал організації перед цим експортується, документи — ні.
2. `UPDATE organizations SET file_key = NULL`. Файли організації більше не розшифровуються; наступний запуск мовчки створює новий ключ (`INIT:898`). Для ключа платформи саме цю загрозу закрито: `platform_secrets` — лише `SELECT`/`INSERT`, а втрата ключа зупиняє запуск. Ключі організацій такого захисту не мають.
3. `UPDATE organizations SET app_password = NULL, owner_password = NULL, database_name = 'odc' WHERE …`. `ConnectionStringOf` без `AppPassword` не відмовляє, а бере рядок підключення **власника майстер-бази** — навіть коли `Organizations:SeparateRoles=true`. Після оновлення реєстру (до хвилини) запити цієї організації йдуть у майстер-базу від її власника.
4. Якщо нападник має ще й SQL у контексті організації, він діє як власник: може зняти тригери журналу, читати `logs`, змінювати `data_protection_keys`. Другий примітив не показано, тому PLAUSIBLE.

`docs/threat-model.md:80,82` описує стримування скомпрометованої ролі застосунку, але цього шляху («confused deputy») серед залишкових ризиків немає.

**Стандарт.** ASVS 5.0 13.2.2 (мінімальні привілеї бекенд-компонентів), 13.3.2 (доступ до секретів за найменшими привілеями); OWASP Database Security CS (права на рівні таблиць і стовпців); OWASP Cryptographic Storage CS (зберігання ключів).

**Виправлення.**
- Перший крок, малий: коли `SeparateRoles` увімкнено, рядок без паролів — помилка, а не запасний шлях. Дозволяти його лише явним переліком у налаштуваннях.
```csharp
if (organization.AppPassword is null && options.SeparateRoles && !options.SharedOrganizations.Contains(organization.Code))
    throw new InvalidOperationException($"{organization.Code}: the registry row has no passwords.");
```
- Перед `DROP` перевіряти, що назва починається з `<master>_org_`, і вимагати доказ рішення: стовпець `deletion_ticket` — токен Data Protection з ідентифікатором, назвою бази, автором і часом, який пише лише `DeleteAsync`. Без чинного токена фонова робота не видаляє, а пише критичний запис.
- Секрети винести в `organization_secrets` (лише `SELECT`/`INSERT`, нова версія рядка на кожну ротацію), решту стовпців видати через `GRANT UPDATE (name, short_name, …)`.
- `FileKey IS NULL` за наявної теки файлів — відмова готувати організацію, як `PlatformKeyMissingException`.
- Відкладене видалення: перейменувати базу, прибрати через N днів.

**Тест.** `OrganizationLifecycleTests`: рядок, переведений у `Deleting` сирим SQL від `_app`, не видаляє бази; рядок із `app_password = NULL` дає відмову, а не з'єднання власника; `file_key = NULL` за наявних файлів робить організацію недоступною.

### DB-02. TLS до PostgreSQL не вимагається, не перевіряється і про це не попереджають

**Severity: Medium** — перехоплення всього вмісту баз потребує позиції в мережі між серверами; установки з базою на тому самому хості не зачеплено. **CONFIRMED** (відсутність перевірки), експлуатація залежить від мережі.

**Де.** `src/ODC.Web/Hosting/SettingsValidation.cs:36-39` — перевіряються пошта, seed, сесії, організації, але не рядки підключення; `INF/Tenancy/Databases/OrganizationDatabases.cs:88` успадковує режим рядка майстра; у `docs/DEPLOYMENT.md` і `docs/CONFIGURATION.md:10-11` режиму SSL немає. Єдиний натяк — приклад `hostssl` у `docs/DEPLOYMENT.md:213`.

**Сценарій.** База на іншому хості, рядок без `SSL Mode`. Типово Npgsql працює в режимі `Prefer`: шифрує, якщо сервер пропонує, і не перевіряє сертифікат. Нападник у мережі відповідає, що TLS не підтримує, або підставляє власний сертифікат. SCRAM не віддає пароля, але після входу дані (документи, РНОКПП, хеші паролів, зашифровані ключі) видно й можна змінювати. `hostssl` на сервері від підміненого сервера не захищає. `Require` теж не перевіряє сертифікат.

**Стандарт.** ASVS 5.0 12.3.1 (з'єднання з базами шифруються без відкату), 12.3.2 і 12.3.4 (перевірка сертифіката, довірені внутрішні ЦС); PostgreSQL, розділ «SSL Support», таблиця режимів `sslmode`; OWASP Database Security CS.

**Виправлення.** Поза Development для хоста, що не є loopback чи Unix-сокетом, відмовляти без `VerifyFull` для `Database`, `Administration` і `Logs`; виняток — явне налаштування з попередженням на кожному старті.
```csharp
var b = new NpgsqlConnectionStringBuilder(text);
if (!environment.IsDevelopment() && !IsLocal(b.Host) && b.SslMode != SslMode.VerifyFull && !allowUnverified)
    return Fail($"{name}: set SSL Mode=VerifyFull and Root Certificate (docs/DEPLOYMENT.md).");
```
У документацію додати `SSL Mode=VerifyFull;Root Certificate=/etc/odc/pg-ca.pem;Channel Binding=Require` і `hostssl` для всіх ролей. Виправляти разом із DB-07.

**Тест.** `SettingsValidationTests`: віддалений хост без режиму, з `Require`, з `VerifyFull`; `localhost` і сокет.

### DB-03. Мінімальна версія PostgreSQL — 16.0: сервер і клієнтські утиліти з відомими RCE приймаються мовчки

**Severity: Medium** — на невиправленому сервері звичайна роль може вийти за межі, на яких тримається ізоляція організацій; потрібен SQL від ролі застосунку. **CONFIRMED** (перевірки немає); придатність конкретних CVE до ролі `_app` не відтворювалася.

**Де.** `INIT:73` (`MinimumServerVersion = 160000`); `docs/DEPLOYMENT.md:24,223` — «16 або новіший», без мінорної версії. Для порівняння, .NET старший за 11.0.1 старт відхиляє: `src/ODC.Web/Hosting/RuntimeVersion.cs:26`.

**Сценарій.** Випуск 12.11.2026 (18.7, 17.12, 16.16, 15.20, 14.25) закрив 52 вразливості. Багато з них дають виконання коду з привілеями PostgreSQL звичайному користувачеві бази (CVSS 8.8, PR:L: наприклад CVE-2026-6460, CVE-2026-116317 у `ts_rank_cd()`, CVE-2026-120139). Код у процесі сервера PostgreSQL читає файли всіх баз, тож ролі, `CONNECT` і тригери нічого не варті. CVE-2026-116322 — відмова в обслуговуванні PostgreSQL 18 без автентифікації. Для утиліт, які викликають `backup` і `restore`: CVE-2026-116314 (`pg_restore`, виконання коду з архіву), CVE-2026-19385 і CVE-2026-116318 (`pg_dump`). Чужого архіву `restore` не прийме (дамп автентифіковано AES-GCM), тож тут важливіший сам сервер.

**Стандарт.** OWASP Database Security CS (встановлювати оновлення безпеки); PostgreSQL Security Information.

**Виправлення.** Таблиця мінімальних мінорних версій у коді (`16.16`, `17.12`, `18.7`) з налаштуванням, яке може її лише підняти, як `Runtime:MinimumVersion`. Поза Development — попередження на кожному старті й `Degraded` у `/health/ready`; відмову зробити опцією, бо сервер часто належить іншій команді. Перед `backup`/`restore` перевіряти `pg_dump --version`. У документації назвати версії й процедуру оновлення (у примітках до випуску є перебудова частини індексів GIN, а також GiST `pg_trgm`; кабінет використовує GIN `pg_trgm`).

**Тест.** Чиста функція «версія сервера → висновок» із випадками 16.0, 16.16, 18.6, 18.7, 19.0.

### DB-04. Відновлення організації стирає журнал аудиту, записаний після копії, і саме не залишає сліду

**Severity: Medium** — втрата доказів звичайною операцією; потрібен оператор сервера. **CONFIRMED**.

**Де.** `PROV:626-631`; `BAK:284-362`; `ADM:395-430` (стара база перейменовується й видаляється); `src/ODC.Web/Hosting/OperatorCommands.cs:352-370` — у гілці `restore` запису аудиту немає. Для порівняння, видалення спершу експортує журнал: `PROV:475`.

**Сценарій.** Оператор (або той, хто отримав його обліковий запис) призупиняє організацію, відновлює копію тижневої давнини й відновлює роботу. Записи за тиждень зникають разом зі старою базою. Жоден журнал не каже, що було відновлення, з якої копії і ким. Якорі поза базою виявляють розрив (`INF/Auditing/AuditChain.cs:410`), але він виглядає так само, як підробка: оператор мусить виконати `audit-verify accept`, тобто звикає приймати порушення. У `docs/ORGANIZATION-DATABASES.md` цього наслідку не описано.

**Стандарт.** NIST SP 800-53 Rev. 5 AU-9 (захист від видалення), AU-11 (зберігання записів); ASVS 5.0 16.4.2 і 16.3.3.

**Виправлення.** У `RestoreAsync` перед `ReplaceAsync`: якщо поточна база читається, експортувати її журнал ключем платформи (`KeepTrailAsync` уже вміє) під назвою `<код>-replaced-<момент>-<id>.jsonl.odc`. Записати в журнал платформи `organizations.restored`: час копії, SHA-256 дампа, назва архіву, останній номер ланки до і після. Після заміни автоматично створити точку `Accepted` із посиланням на цей запис, щоб очікуваний розрив не змішувався з атакою. Недоступну базу дозволяти лише з окремим прапорцем `--without-trail`, теж із записом.

**Тест.** `OrganizationLifecycleTests`: копія → нова подія → відновлення; подія є в архіві, у журналі платформи є `organizations.restored`, `audit-verify` повертає 0.

### DB-05. `CONNECT` на майстер-базу лишено `PUBLIC`: роль однієї організації може зупинити запуск і власне призупинення

**Severity: Medium** — порушення межі між організаціями, лише доступність, без читання даних. **CONFIRMED** у коді; досяжність **PLAUSIBLE**: залежить від `pg_hba.conf`, який у документації лише приклад.

**Де.** `ADM:753,758` — у майстрі від `PUBLIC` забирають тільки `CREATE`; для баз організацій — усе: `ADM:1271`. Блокування беруться в майстрі за передбачуваними назвами: `INF/Tenancy/Databases/MasterLocks.cs:60`. Коментар `ADM:27` і `docs/threat-model.md:80` стверджують, що `CONNECT` забрано; для майстра це не так.

**Сценарій.** PostgreSQL типово дає `PUBLIC` права `CONNECT` і `TEMPORARY` на базу. Нападник із паролем `<org>_app` входить у майстер-базу. Таблиць він не читає, але рекомендаційні блокування не потребують прав:
`SELECT pg_advisory_lock(hashtextextended('odc.start', 0))` — запуск будь-якого сервера чекає без кінця;
`…('odc.organization-lifecycle:<id>', 0)` — адміністратор отримує 409 `organization_busy` на спробу призупинити саме скомпрометовану організацію.

**Стандарт.** PostgreSQL «Privileges», таблиця типових прав `PUBLIC`; ASVS 5.0 13.2.2; OWASP Database Security CS (обмежувати доступ потрібними базами).

**Виправлення.** У `GrantMasterAsync` поруч із наявними відкликаннями: `REVOKE CONNECT, TEMPORARY ON DATABASE <master> FROM PUBLIC`, явні права власнику, `_app` і обліковому запису адміністрування (і ролі `ConnectionStrings:Logs`, якщо вона інша), потім перевірка читанням назад. Призупинення не повинне чекати чужого блокування безмежно: коли блокування тримає сеанс ролі `<org>_app`, обліковий запис адміністрування може його завершити. У документації — рядки `pg_hba.conf` для кожної ролі лише до її бази.

**Тест.** `MasterRoleTests`: `has_database_privilege('<org>_app', '<master>', 'CONNECT')` повертає `false`; вхід дає `42501`.

### DB-06. РНОКПП і телефони лежать відкрито в майстер-базі, а її копію радять робити звичайним `pg_dump`

**Severity: Medium** — викрадений дамп одразу дає персональні дані всіх людей усіх організацій. **CONFIRMED**.

**Де.** `src/ODC.Web/Migrations/Master/20261222092221_InitialCreate.cs:278,290`; `…:505-515` (`tax_number_confirmations.statement`, `signature` — теж містять номер); `INF/Persistence/Configurations/UserConfiguration.cs:39-46`; `docs/DEPLOYMENT.md:39,151` і `docs/ORGANIZATION-DATABASES.md:33` — `pg_dump` бази `odc` без вказівки шифрувати. Копії організацій кабінет шифрує сам (`BAK:188-194`).

**Що дає викрадений дамп майстра без сертифіката.** Відкрито: ПІБ, e-mail, телефони, РНОКПП, хто де працює, хеші паролів, звернення до підтримки, новини, журнал платформи. Закрито: паролі ролей, ключі файлів, секрети TOTP, листи в черзі, ключ ланцюжка — усе під Data Protection, а кільце ключів зашифроване сертифікатом. Дамп разом із сертифікатом відкриває все; документація про це попереджає. Суперкористувач PostgreSQL бачить те саме, що й дамп, постійно.

**Чи шифрувати РНОКПП.** Так, але це другий крок. Номер має десять цифр, перші п'ять — дата народження, остання контрольна, тож звичайний хеш без ключа перебирається миттєво. Потрібен HMAC із ключем поза базою.

**Стандарт.** ASVS 5.0 14.1.2 і 14.2.4 (вимоги до шифрування за рівнем даних), 11.3.3; OWASP Cryptographic Storage CS (шар шифрування за моделлю загроз; ключі окремо від даних); OWASP Database Security CS (шифровані копії); GDPR ст. 32(1)(a) — псевдонімізація і шифрування.

**Виправлення.**
1. Зараз: команда `backup platform`, яка пише `pg_dump` майстра в `EncryptedFile` так само потоково. Ключем має бути **не** ключ платформи (він у самому дампі), а відкритий ключ сертифіката відновлення: випадковий DEK, обгорнутий сертифікатом. До того — у документації `pg_dump … | age -r …`.
2. Далі: `tax_number_encrypted` (Data Protection, призначення на обліковий запис) і `tax_number_index` = HMAC-SHA256(ключ, номер). Унікальний частковий індекс і точний пошук переходять на `tax_number_index`; пошуку за частиною номера в коді немає. Ключ індексу — секрет платформи з власним призначенням. Підписану заяву зберігати шифрованою, `statement_hash` лишити.
3. Обмеження чесно назвати: сервер застосунку бачить номери, тож від його компрометації це не захищає.

**Тест.** Архітектурний: жоден стовпець моделі з `[AuditMask]` на ідентифікаторі особи не має типу відкритого тексту. Модульний: два підтверджені однакові номери відхиляє індекс.

### DB-07. `backup` і `restore` не передають утилітам кореневий сертифікат: `VerifyFull` із власним ЦС їх ламає

**Severity: Low** — збій, а не вразливість, але він штовхає послабити TLS. **CONFIRMED** у коді, на сервері не відтворено.

**Де.** `BAK:90` (успадковуються лише `PATH, SystemRoot, TEMP, TMP, LANG, LD_LIBRARY_PATH`), `BAK:481-503` — передається `PGSSLMODE`, але не `PGSSLROOTCERT`, `PGSSLCERT`, `PGSSLKEY`, `PGCHANNELBINDING`; `HOME` теж немає, тож libpq не знайде й `~/.postgresql/root.crt`.

**Сценарій.** Адміністратор виконує DB-02, ставить `VerifyFull` і `Root Certificate`. Застосунок працює, нічні копії падають. Найпростіший «ремонт» — повернути `Require`. Без явного режиму утиліти отримують `prefer`.

**Стандарт.** ASVS 5.0 12.3.2; PostgreSQL «Environment Variables» і «SSL Support».

**Виправлення.** Передавати `connection.RootCertificate ?? PGSSLROOTCERT`, клієнтський сертифікат і ключ, `PGCHANNELBINDING`. `PGPASSWORD` прийнятний, бо середовище очищене, але документація PostgreSQL радить файл паролів; тимчасовий `PGPASSFILE` з правами 0600 був би кращим.

**Тест.** Модульний на побудову середовища процесу з рядка підключення: кожне TLS-поле має відповідник.

### DB-08. Одна дозволена вставка назавжди зупиняє ланцюжок і кожну аудитовану дію, а команди відновлення немає

**Severity: Low** — роль, здатна на це, може зіпсувати й звичайні дані; особливість у тому, що штатного ремонту нема. **CONFIRMED** у коді, не відтворено.

**Де.** `INF/Auditing/AuditChain.cs:57-63` — голова ланцюжка береться як найбільший `sequence` без перевірки печатки; `:571-590` — `sequence++` без `checked`; `src/ODC.Web/Migrations/Master/20261222105534_AuditChain.cs:45-52` і `…/Organization/20261222105544_AuditChain.cs:45-52` — обмеження лише на довжину хешу.

**Сценарій.** `_app` має `INSERT` на `audit_links` і `audit_checkpoints`. Він вставляє ланку з `sequence = 9223372036854775807` (або незапечатану точку `Archive` з таким номером). Наступний запис переповнює лічильник і стає від'ємним; той, що після нього, бере ту саму голову й отримує порушення первинного ключа. Відтоді не зберігається жоден вхід, документ чи зміна з аудитом. Тригер не дає прибрати рядок навіть власникові, а `audit-verify accept` іде тим самим шляхом (`AdoptAsync` → `HeadAsync` → `LinkAsync`) і теж падає.

**Стандарт.** NIST SP 800-53 AU-9; ASVS 5.0 16.4.2.

**Виправлення.** `CHECK (sequence > 0 AND sequence < 4611686018427387904)`; тригер `BEFORE INSERT` на `audit_links`, що вимагає `NEW.sequence` рівно на одиницю більше за голову (блокування ланцюжка вже взято); голова з контрольної точки — лише після перевірки печатки; `checked(sequence + 1)`. Операторові — шлях `audit-verify accept`, який від імені власника переносить чужі ланки в таблицю карантину.

**Тест.** `AuditChainTests`: вставка від `_app` з розривом номера відхиляється; після підробленої точки `Archive` наступний запис проходить, а перевірка повідомляє про порушення.

### DB-09. Стан «ланцюжок порушено» береться з непідтверджених рядків із довільною датою

**Severity: Low** — глушить лише `/health/ready`; критичні рядки логу лишаються. **CONFIRMED**.

**Де.** `INF/Auditing/AuditTrails.cs:58-66` і `:405-416` — найновіший запис за `OccurredAt`.

**Сценарій.** `<master>_app` вставляє в `audit_entries` рядок `audit.chain-verified` із датою 2100 року для потрібного журналу. Далі журнал підробляють. Перевірка бачить порушення і пише критичний лог, але найновішим «за часом» лишається вставлений рядок: `/health/ready` здоровий завжди. Дрібний слід: `audit.chain-broken` додається щокруга, бо «останній» запис щоразу не той.

**Стандарт.** NIST SP 800-53 AU-9 (сповіщення про виявлене втручання); ASVS 5.0 16.4.2.

**Виправлення.** Тримати результат перевірки окремо: у пам'яті `AuditTrails` і в запечатаному рядку (HMAC тим самим ключем, що й контрольні точки). Мінімально — впорядковувати за номером ланки й ігнорувати записи поза ланцюжком та з майбутньою датою.

**Тест.** `AuditChainTests`: рядок із майбутньою датою не змінює `CountBrokenAsync`.

### DB-10. Частини резервної копії не пов'язані між собою, маніфест не автентифіковано

**Severity: Low** — потрібен запис у теку копій; підробити вміст без ключа не можна, лише змішати справжні частини. **CONFIRMED**.

**Де.** `BAK:48,104,194,317` — прив'язка дампа стала (`database.dump.odc`); `BAK:242-246` — маніфест відкритим JSON; `BAK:101-122` — `VerifyAsync` перевіряє дамп і читає записи zip, але не звіряє перелік файлів.

**Сценарій.** Нападник із доступом до сховища кладе старий дамп тієї самої організації в папку вчорашньої копії або прибирає із `files.zip` кілька документів. Відновлення проходить без зауважень: дата в маніфесті нова, дані старі. Відкат бази згодом помітять якорі, а зниклих файлів не помітить ніхто, доки їх не відкриють.

**Стандарт.** RFC 5869 §3.2 (`info` прив'язує ключ до контексту); ASVS 5.0 11.3.3.

**Виправлення.** Ідентифікатор копії в прив'язці (`database.dump.odc:<backupId>`); у маніфесті SHA-256 дампа та перелік файлів із розмірами; HMAC маніфесту ключем, виведеним із ключа організації; `restore` звіряє все до змін. Версія маніфесту 3, старі читати з попередженням.

**Тест.** Обмін дампів двох копій і видалений запис zip — відмова.

### DB-11. Роль застосунку може назавжди змінити власні налаштування, а старт повертає лише два з них

**Severity: Low** — стійка відмова в обслуговуванні після разового доступу. **CONFIRMED** за кодом і документацією.

**Де.** `ADM:54-58` і `ADM:1417-1420` — `ALTER ROLE … SET` двох параметрів без `RESET ALL`.

**Сценарій.** Звичайна роль у PostgreSQL може міняти власний пароль і власні типові параметри. `ALTER ROLE CURRENT_USER SET default_transaction_read_only = on` (або `search_path = ''`) переживає перезапуски й оновлення кабінету: кожен запис падає, а причини в коді немає. Змінений пароль старт відновить, ці параметри — ні.

**Стандарт.** PostgreSQL `ALTER ROLE`; ASVS 5.0 13.2.2.

**Виправлення.** В `EnsureRoleAsync`: `ALTER ROLE … RESET ALL`, `ALTER ROLE … IN DATABASE … RESET ALL`, потім потрібні параметри. Попереджати, якщо в `pg_db_role_setting` було щось зайве: це ознака втручання.

**Тест.** `AdministrationAccountTests`: зайвий параметр зникає після `RepairAsync`.

### DB-12. Ключі файлів не ротуються, а формат не називає ключа

**Severity: Low** — вади сьогодні немає, але після витоку ключа шляху назад теж. **CONFIRMED**.

**Де.** `INF/Files/FileKeys.cs:56,71,132` — ключ створюється один раз; `INF/Files/EncryptedFile.cs` (заголовок: версія та сіль, без ідентифікатора ключа); `docs/DEPLOYMENT.md:263` — заміна сертифіката не перешифровує старих секретів, тож старий сертифікат потрібен безстроково.

**Наслідок.** Викрадений ключ організації відкриває всі її минулі й майбутні файли. Викрадений старий сертифікат разом зі старим дампом відкриває чинні ключі й після «заміни». Команди перешифрування немає.

**Стандарт.** ASVS 5.0 11.1.1 (життєвий цикл ключів), 11.2.2 (перешифрування без великої переробки), 13.3.4; OWASP Key Management CS (перед знищенням KEK переобгорнути DEK); OWASP Cryptographic Storage CS (ідентифікатор ключа або перешифрування).

**Виправлення.** `ODC3` з 8-байтовим ідентифікатором ключа; у реєстрі набір ключів (поточний і попередні); команда `rotate-file-key КОД`, що перешифровує у фоні; команда `rewrap-secrets`, яка перечитує й заново захищає паролі ролей, ключі, TOTP поточним ключем Data Protection, після чого старий сертифікат можна знищити.

**Тест.** Файл під старим ключем читається після ротації; після `rewrap-secrets` усе читається без `PreviousCertificates`.

### DB-13. Обліковий запис і його персональні дані не можна видалити або знеособити

**Severity: Low** — питання зберігання даних, не злому. **CONFIRMED** (у `src/Modules/ODC.Modules.People/Users/Commands` є створення, зміна, блокування, скидання — видалення немає; у `docs` строку зберігання не описано).

**Наслідок.** РНОКПП, телефон і фото звільненої людини лишаються в майстер-базі та копіях профілю безстроково. Для підписаних документів ім'я потрібне, для решти — ні.

**Стандарт.** ASVS 5.0 14.2.7 (автоматичне видалення непотрібних даних), 14.1.2 (вимоги до строків).

**Виправлення.** Політика строків і команда «знеособити»: через N років після останньої посади стерти телефон, фото, e-mail, непідтверджений РНОКПП; ім'я в маршрутах підписання лишити. Запис аудиту — без старих значень.

**Тест.** Після знеособлення пошук за номером і адресою нічого не знаходить, а картка документа показує підписувача.

### DB-14. Дрібна гігієна

**Severity: Info**, **CONFIRMED**.

- **`ODC1` досі читається** (`INF/Files/EncryptedFile.cs:143`). Такий файл не прив'язаний до свого місця, тож два старі файли однієї організації можна поміняти місцями. Файли, записані тепер, захищені. Після зведення міграцій старих баз бути не має: прибрати читання або рахувати такі файли на старті.
- **Тригерні функції без `SET search_path`** (`INF/Tenancy/Databases/AuditArchives.cs:89,111,125`). Вони `SECURITY INVOKER`, а `CREATE` у схемах у `_app` немає, тож експлуатації не бачу. Кваліфікація `public.` і `SET search_path = pg_catalog, public, pg_temp` — дешевий запас.
- **Контрольні точки читаються всі** (`INF/Auditing/AuditChain.cs:345,390`). Одна на 15 хвилин — близько 35 тисяч на рік на журнал. Читати від останньої прийнятої.
- **`statement_timeout` ролі — захист від помилок, не від нападника**: будь-який сеанс знімає його через `SET`. Так і варто писати в документації.

## Перевірено і добре

| Вимога | Джерело і розділ | Що робить код | file:line | Висновок |
|---|---|---|---|---|
| Значення передаються параметрами | OWASP SQL Injection Prevention CS | `FromSql`/`ExecuteSqlAsync`/`SqlQuery` з інтерполяцією EF; `SqlQueryRaw` лише зі сталими | `INF/Email/SmtpEmailSender.cs:178`, `INF/Outbox/OutboxDispatcher.cs:313`, `src/Modules/ODC.Modules.Documents/Documents/Services/DocumentNumberGenerator.cs:19` | Ін'єкції не знайдено |
| Ідентифікатори й літерали DDL екрановано | те саме | `Quote` подвоює `"`, `Literal` подвоює `'`; назва бази складається зі slug `[a-z0-9_]` | `ADM:832,839`; `INF/Tenancy/Databases/OrganizationDatabases.cs:186` | Добре |
| Паролі не потрапляють у лог сервера | PostgreSQL, Password Authentication | Передається готовий SCRAM-верифікатор; пароль 256 біт, тож 4096 ітерацій досить | `INF/Tenancy/Databases/ScramVerifier.cs:17,37` | Добре |
| Окремі ролі: власник, застосунок, адміністрування | ASVS 13.2.2; OWASP Database Security CS | Роль застосунку без DDL, без членства в інших ролях, заборонені атрибути зупиняють старт | `ADM:1022,1142,1403-1409` | Добре (залишок — DB-01, DB-05) |
| `CREATE` на `public` забрано | PostgreSQL, Schemas, «Secure Schema Usage Patterns» | Відкликано й перевірено, також для баз після `pg_upgrade` | `ADM:753,1373` | Добре |
| База організації закрита для інших | PostgreSQL, Privileges | `REVOKE ALL … FROM PUBLIC` | `ADM:1271` | Добре |
| Пароль чужої організації не підходить | — | Призначення Data Protection містить ідентифікатор: підміна `database_name` на чужу базу не дає входу | `INF/Tenancy/Registry/OrganizationSecrets.cs` | Добре |
| AEAD, унікальність nonce | ASVS 11.3.2–11.3.4; NIST SP 800-38D | AES-256-GCM, ключ на файл через HKDF із 16-байтовою сіллю, nonce — лічильник | `INF/Files/EncryptedFile.cs:125-150` | Добре |
| Обрізання, перестановка, підміна файлів | RFC 5869 §3.2 | Прапорець останнього блоку в nonce, заголовок як AAD, ключ сховища в `info` | те саме | Добре (`ODC1` — DB-14) |
| Дамп організації не торкається диска відкритим | OWASP Database Security CS | stdout `pg_dump` іде одразу в шифрування; архів журналу перечитується перед видаленням | `BAK:188-194` | Добре |
| Кільце ключів зашифроване | Microsoft, Key encryption at rest | Сертифікат обов'язковий у Production на кожній ОС | `INF/DependencyInjection.cs:280-306` | Добре |
| Журнал лише доповнюється | NIST SP 800-53 AU-9 | Права `SELECT`/`INSERT` і тригери; видаляє лише власник разом із записом архіву | `ADM:101`; `INF/Tenancy/Databases/AuditArchives.cs:87-125` | Добре |
| Криптографічний захист журналу | AU-9(3); CloudTrail log file validation | HMAC-ланцюжок; поля з довжинами й позначкою null, тож двозначностей немає; ключ на журнал; порівняння за сталий час | `INF/Auditing/AuditChain.cs:96-130,154,544` | Добре |
| Ланцюжок не роздвоюється | RFC 9162 §2.1 (узгодженість) | Блокування журналу до коміту; записів на `RepeatableRead`, які прочитали б стару голову, у коді немає (цей рівень лише в читаннях) | `INF/Auditing/AuditChain.cs:51`; `INF/Persistence/Contexts/ModelRules.cs:128` | Добре |
| Підроблений запис аудиту видно | AU-9 | Рядок, вставлений SQL повз застосунок, не має ланки; добова повна перевірка його рахує | `INF/Auditing/AuditChain.cs:433-437` | Добре: застосунок-роль не підробить ланку, ключа в базі відкрито немає |
| Outbox в одній транзакції, повтори безпечні | microservices.io; Debezium Outbox Event Router | Повідомлення в тому самому збереженні, `inbox_messages` на обробник, ключ повідомлення в отримувачів, паузи й мертві повідомлення | `INF/Outbox/OutboxDelivery.cs`, `OutboxDispatcher.cs` | Добре |
| Бюджет з'єднань | ASVS 13.1.2, 13.2.6 | Пули обмежено, ліміти ролей обчислено, старт порівнює з `max_connections` | `INIT` (`ReportConnectionBudgetAsync`) | Добре |
| Стан сеансу не перетікає між запитами | Npgsql, Connection String Parameters | `No Reset On Close` не вмикається | `INF/Tenancy/Databases/OrganizationDatabases.cs:88-103` | Добре |

### Питання завдання: короткі відповіді

- **Чи стримано ін'єкцію в роль застосунку?** У базі організації — так, у межах її даних, з оговоркою DB-05. У майстер-базі — ні: DB-01.
- **Чи може роль підробити журнал?** Вставити рядок — так, ланку — ні. Рядок без ланки виявляє повна перевірка протягом доби. Зупинити журнал — так (DB-08), приглушити сигнал — так (DB-09).
- **Чи надійний ланцюжок?** Так. Вікно обрізання до 15 хвилин відоме й описане.
- **Відновлення зловмисної або старої копії.** Чужу чи змінену копію відхилить AES-GCM. Стару справжню приймуть: DB-04, DB-10.
- **Суперкористувач або викрадений дамп.** DB-06.

### Архітектура баз

База на організацію — виправданий вибір для високих вимог: найсильніша ізоляція, відновлення однієї організації окремо, власні ключі й ролі. Microsoft описує цю модель як придатну для великої кількості орендарів, але спирається на пули Azure SQL; для звичайного PostgreSQL Crunchy Data радить її для десятків орендарів і відмовляє від неї після приблизно 50. Обмежують міграції на кожному старті та з'єднання: `Organizations:MaxPoolSize` 10 × організації × сервери. PgBouncer не підтримується, бо диспетчер outbox тримає сеансове блокування. Для більш ніж 50 організацій варто заздалегідь перевести це блокування на `pg_try_advisory_xact_lock` або рядок із орендою, щоб пул транзакцій став можливим, і мігрувати окремим завданням, а не під час старту.

Відсутність транзакції між двома базами закрито чесно: порядок збереження, outbox, звірка членства на старті. Дублювання профілю в `members` — свідома денормалізація з ремонтом, порушень нормальних форм, що дали б неузгоджені права, не знайдено.

## Прийняті ризики, які варто переглянути

- **Якорі журналу на тому самому сервері.** Модель загроз визнає, що якорі надійні настільки, наскільки надійна їхня тека, і що власник майстра з ключами Data Protection перепише ланцюжок. Типово `BackupRoot` — `App_Data/backups` (`INF/Tenancy/Databases/OrganizationOptions.cs:74`), тобто диск того самого застосунку. ASVS 5.0 16.4.3 (рівень 2) і AU-9(2) вимагають окремої системи. Рекомендація: надсилати кожну контрольну точку назовні — у SIEM через наявний OTLP, у сховище з блокуванням об'єктів або як кваліфіковану позначку часу раз на добу. Код для RFC 3161 у проекті вже є.
- **`INSERT` ролі `_app` у `data_protection_keys`.** Прийнято, бо Data Protection додає ключі сама. Нападник зі SQL може вставити **незашифрований** ключ із новішою датою активації, і, якщо бібліотека його прийме, підробляти нові захищені значення (cookie, токени). Прийняття незашифрованого елемента кільцем із `ProtectKeysWithCertificate` я не перевіряв. Запобіжник: власний `IXmlRepository`, що відкидає ключі без `encryptedSecret` і без HMAC застосунку.

## Не перевірено

- Нічого не виконано на живому сервері: переповнення номера ланки (DB-08), вхід `<org>_app` у майстер (DB-05), відмова `pg_dump` без кореневого сертифіката (DB-07) виведено з коду й документації.
- Чи вдалося б через DB-01 видалити саму майстер-базу: `DROP DATABASE` вимагає власника або членства в його ролі, і це залежить від того, хто створив базу.
- Фактична конфігурація серверів: `pg_hba.conf`, версія PostgreSQL, шифрування дисків, права на `BackupRoot`.
- Чи придатні CVE листопада 2026 року до ролі без DDL — лише за векторами CVSS.
- Повнота індексів під реальним навантаженням: планів запитів не знімав.
- Точний текст CIS PostgreSQL Benchmark: доступний лише опис, тому номерів контролів не наводжу. NIST SP 800-57 і SP 800-92 не відкривалися.

## Джерела

1. PostgreSQL: Security Information — https://www.postgresql.org/support/security/ — прочитано — перелік CVE 2025–2026 і версії з виправленнями.
2. PostgreSQL 18.7, 17.12, 16.16, 15.20, 14.25 — https://www.postgresql.org/about/news/postgresql-1871712161615201425-19-rc-2-3442/ — прочитано — 52 вразливості, вектори CVSS, перебудова індексів.
3. PostgreSQL: SSL Support — https://www.postgresql.org/docs/current/libpq-ssl.html — прочитано — від чого захищає кожен `sslmode`, типове місце кореневого сертифіката.
4. PostgreSQL: Environment Variables — https://www.postgresql.org/docs/current/libpq-envars.html — прочитано — `PGSSLROOTCERT` та інші, застереження щодо `PGPASSWORD`.
5. PostgreSQL: ALTER ROLE — https://www.postgresql.org/docs/current/sql-alterrole.html — прочитано — що звичайна роль змінює сама собі.
6. PostgreSQL: Privileges — https://www.postgresql.org/docs/current/ddl-priv.html — прочитано — `CONNECT` і `TEMPORARY` типово в `PUBLIC`.
7. PostgreSQL: Explicit Locking — https://www.postgresql.org/docs/current/explicit-locking.html — прочитано — сеансові рекомендаційні блокування.
8. PostgreSQL: System Administration Functions — https://www.postgresql.org/docs/current/functions-admin.html — прочитано — функції блокувань не мають згаданих обмежень прав.
9. PostgreSQL: Schemas — https://www.postgresql.org/docs/current/ddl-schemas.html — прочитано — безпечні схеми, бази після оновлення з 14.
10. PostgreSQL: pg_dump — https://www.postgresql.org/docs/current/app-pgdump.html — прочитано — відновлення виконує код суперкористувачів джерела.
11. PostgreSQL: Password Authentication — https://www.postgresql.org/docs/current/auth-password.html — прочитано — SCRAM проти MD5.
12. PostgreSQL: CREATE FUNCTION — https://www.postgresql.org/docs/current/sql-createfunction.html — прочитано — `search_path` для `SECURITY DEFINER`.
13. Npgsql: Security and Encryption — https://www.npgsql.org/doc/security.html — прочитано — типовий `Prefer`, без перевірки сертифіката.
14. Npgsql: Connection String Parameters — https://www.npgsql.org/doc/connection-string-parameters.html — прочитано — `Channel Binding`, `Root Certificate`, `No Reset On Close`.
15. OWASP ASVS 5.0 V11 Cryptography — https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x20-V11-Cryptography.md — прочитано — 11.1.1, 11.2.2, 11.3.x.
16. OWASP ASVS 5.0 V12 Secure Communication — https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x21-V12-Secure-Communication.md — прочитано — 12.3.1–12.3.5.
17. OWASP ASVS 5.0 V13 Configuration — https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x22-V13-Configuration.md — прочитано — 13.1–13.3.
18. OWASP ASVS 5.0 V14 Data Protection — https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x23-V14-Data-Protection.md — прочитано — 14.1, 14.2.
19. OWASP ASVS 5.0 V16 Security Logging — https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x25-V16-Security-Logging-and-Error-Handling.md — прочитано — 16.3, 16.4.
20. OWASP Database Security CS — https://cheatsheetseries.owasp.org/cheatsheets/Database_Security_Cheat_Sheet.html — прочитано — TLS, привілеї, копії.
21. OWASP Cryptographic Storage CS — https://cheatsheetseries.owasp.org/cheatsheets/Cryptographic_Storage_Cheat_Sheet.html — прочитано — шари шифрування, ротація, DEK/KEK.
22. OWASP Key Management CS — https://cheatsheetseries.owasp.org/cheatsheets/Key_Management_Cheat_Sheet.html — прочитано — один ключ на призначення, переобгортання.
23. OWASP SQL Injection Prevention CS — https://cheatsheetseries.owasp.org/cheatsheets/SQL_Injection_Prevention_Cheat_Sheet.html — прочитано — параметри, ідентифікатори.
24. OWASP Secrets Management CS — https://cheatsheetseries.owasp.org/cheatsheets/Secrets_Management_Cheat_Sheet.html — прочитано — ротація, змінні середовища.
25. NIST SP 800-53 Rev. 5 AU-9 (виклад CSF Tools) — https://csf.tools/reference/nist-sp-800-53/r5/au/au-9/ — прочитано — окрема система, криптографічний захист.
26. NIST SP 800-53 Rev. 5 AU-11 (виклад CSF Tools) — https://csf.tools/reference/nist-sp-800-53/r5/au/au-11/ — прочитано — зберігання записів.
27. NIST SP 800-38D (сторінка публікації) — https://csrc.nist.gov/pubs/sp/800/38/d/final — прочитано лише сторінку, не PDF — статус, рішення про перегляд.
28. RFC 5869 HKDF — https://www.rfc-editor.org/rfc/rfc5869 — прочитано — роль `salt` і `info`.
29. RFC 9162 Certificate Transparency 2.0 — https://www.rfc-editor.org/rfc/rfc9162 — прочитано частково — докази узгодженості, різні погляди на журнал.
30. AWS CloudTrail: log file integrity validation — https://docs.aws.amazon.com/awscloudtrail/latest/userguide/cloudtrail-log-file-validation-intro.html — прочитано — щогодинні підписані дайджести, зв'язок із попереднім.
31. Microsoft: Key storage providers — https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/implementation/key-storage-providers — прочитано — явне сховище вимикає типове шифрування ключів.
32. Microsoft: Key encryption at rest — https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/implementation/key-encryption-at-rest — прочитано — захист сертифікатом.
33. Microsoft: Multitenant SaaS Patterns — https://learn.microsoft.com/en-us/azure/azure-sql/database/saas-tenancy-app-design-patterns — прочитано — порівняння моделей.
34. Crunchy Data: Designing Your Postgres Database for Multi-tenancy — https://www.crunchydata.com/blog/designing-your-postgres-database-for-multi-tenancy — прочитано — межа «десятки орендарів».
35. Crunchy Data: Using the CIS PostgreSQL Benchmark — https://www.crunchydata.com/blog/using-the-cis-postgresql-benchmark-to-enhance-your-security — прочитано — розділи бенчмарка, зайві права DML.
36. microservices.io: Transactional outbox — https://microservices.io/patterns/data/transactional-outbox.html — прочитано — повтори й ідемпотентність.
37. Debezium: Outbox Event Router — https://debezium.io/documentation/reference/stable/transformations/outbox-event-router.html — прочитано — усунення повторів за ідентифікатором.
38. GDPR, ст. 32 — https://gdpr-info.eu/art-32-gdpr/ — прочитано — псевдонімізація і шифрування.
39. ankane/blind_index — https://github.com/ankane/blind_index — прочитано — витоки сліпого індексу, окремі ключі.
40. CIS PostgreSQL Benchmarks — https://www.cisecurity.org/benchmark/postgresql — лише в пошуку — наявні версії бенчмарка.
41. HeroDevs: PostgreSQL November 2026 CVEs — https://www.herodevs.com/blog-posts/postgresql-cve-2026-6460-type-confusion-rce-52-cves — лише в пошуку — огляд CVE-2026-6460.
42. Phoronix: PostgreSQL, 52 vulnerabilities — https://phoronix.com/news/PostgreSQL-52-CVEs — лише в пошуку — огляд випуску.
