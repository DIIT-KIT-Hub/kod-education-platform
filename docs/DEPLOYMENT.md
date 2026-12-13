# Розгортання КОД у продакшн

Інструкція адміністратора сервера: перелік перед першим запуском, секрети, публікація, systemd, nginx, ключі. Бази
організацій — [ORGANIZATION-DATABASES.md](ORGANIZATION-DATABASES.md), налаштування — [CONFIGURATION.md](CONFIGURATION.md).

**Перелік перед першим запуском** (застосунок перевіряє більшість пунктів сам і не запуститься з налаштуваннями розробника):

- `ASPNETCORE_ENVIRONMENT=Production` (типове значення для `dotnet ODC.Web.dll`).
- **Середовище виконання .NET 11.0.1 або новіше** (пакет ASP.NET Core Runtime, `aspnetcore-runtime-11.0`; він містить і .NET Runtime): 11.0.0 вразливе (бюлетень безпеки, через який оновлено пакети кабінету), а застосунок, що залежить від спільного середовища, працює на тому, яке встановлено на сервері. Поза Development **запуск і кожна команда оператора відмовляють** (код 2, у лозі — критичний запис із версіями), якщо `Microsoft.NETCore.App` чи `Microsoft.AspNetCore.App` старіші за 11.0.1 (`dotnet --list-runtimes` показує встановлені). Налаштування `Runtime:MinimumVersion` може лише підняти мінімум (наприклад, після нового бюлетеня, ще до нового випуску кабінету), нижче значення ігнорується з попередженням, а не версія зупиняє старт. Оновлюйте середовище разом із виправленнями безпеки (`apt upgrade aspnetcore-runtime-11.0` чи пакети Microsoft) і перезапускайте службу.
- `ConnectionStrings:Database` — **власник майстер-бази**, обліковий запис без суперкористувача; `CREATEDB` і `CREATEROLE` дайте окремому `ConnectionStrings:Administration`, а у власника заберіть (інакше кожен запуск у будь-якому середовищі попереджає в лозі: викрадений пароль міг би створювати й видаляти бази та ролі). Власник мігрує майстер-базу, видає права й архівує журнал платформи (`audit-archive platform`), а **запити обслуговує окрема роль `<майстер>_app`** (наприклад, `odc_app`; review R5-Q05): кожен запуск сам створює її обліковим записом адміністрування (`LOGIN`, ліміт з'єднань `Database:MaxPoolSize × Organizations:Servers + 2`, без жодних повноважень) і дає лише дані — без DDL, без запису історії міграцій, а журнал платформи вона може тільки читати й доповнювати, тож навіть впроваджений запит чи викрадене з'єднання застосунку не змінить і не видалить журнал (видаляти записи тригер дозволяє лише власникові таблиці, і лише архівом оператора). Пароль ролі не зберігається ніде: кожен сервер виводить його з пароля власника (HMAC-SHA256), тож **після зміни пароля власника перезапустіть кожен сервер** — перший запуск задає ролі новий пароль, а сервер зі старим паролем власника вже не під'єднається. Наявну роль із повноваженнями (`SUPERUSER`, `CREATEDB`, `CREATEROLE`, `REPLICATION`, `BYPASSRLS`) або члена ролі власника запуск не змінює, а відмовляє. Без пароля в рядку підключення (інтегрована автентифікація, сертифікат, `.pgpass`) або з `Database:SeparateRole=false` запити йдуть від власника (запуск у будь-якому середовищі попереджає). `pg_hba.conf` — лише `scram-sha-256` і лише з сервера застосунку, і для власника, і для `<майстер>_app`, наприклад `hostssl odc odc,odc_app 10.0.0.5/32 scram-sha-256` (див. [ORGANIZATION-DATABASES.md](ORGANIZATION-DATABASES.md)). Бажано `ConnectionStrings:Logs` — окрема база для логу.
- `DataProtection:CertificatePath` + `CertificatePassword` — PFX-сертифікат (без нього застосунок у Production не запуститься на жодній ОС). Сертифікат і майстер-база разом відкривають усе: зберігайте копію сертифіката окремо від копій бази.
- `Authentication:Jwt:SigningKeyPath` (+ `SigningKeyPassword`) — PEM-ключ ES256, спільний для всіх серверів.
- `Email:*` і `Email:SiteUrl` — публічна адреса https (не `localhost`); `Seed:AdminEmail` — справжня пошта першого адміністратора (не `.local`); `Seed:DemoData` вимкнено. `Signing:CheckRevocation` увімкнено, `Signing:AdditionalTrustAnchors` порожній (інакше старт зупиняється: лише ЦСК зі списку довіри, з перевіркою відкликання).
- `AllowedHosts` — ім'я кабінету; `ReverseProxy:KnownProxies` / `KnownNetworks` — адреси reverse proxy. **Проба балансувальника:** `/health/live` (процес живий) і `/health/ready` (`Healthy`; `Degraded` — активна організація недоступна, вихідна черга має мертві повідомлення (`outbox dead --all`, [ORGANIZATION-DATABASES.md](ORGANIZATION-DATABASES.md)), не працює бібліотека ІІТ, файли бібліотеки підпису для браузера не збігаються з перевіреним випуском або завантажений список довіри чекає підтвердження (`trust-list`, нижче); `Unhealthy` — немає майстер-бази) відповідають без входу й без подробиць, але **теж підпадають під `AllowedHosts`**: проба за IP-адресою (`http://10.0.0.5:5000/health/ready`) отримає 400, доки адреси немає в `AllowedHosts` (через `;`) або проба не шле заголовок `Host` з ім'ям кабінету (nginx: `proxy_set_header Host $host;` вже його передає). Проба не потребує TLS і не повинна бути доступна ззовні: закрийте `/health/` на проксі для публічних клієнтів, якщо не хочете показувати стан.
- Мінімальна версія PostgreSQL — **16** (роботу перевірено на 18): ролі баз організацій і `CREATEROLE` без суперкористувача (див. нижче) поводяться за правилами PostgreSQL 16+.
- `Organizations:Servers` — **кількість серверів застосунку**, що працюють з однією базою (типово 1): від неї залежить ліміт з'єднань ролі `<база>_app` (пули всіх серверів і ще два). Збільшіть її до розгортання додаткового сервера, інакше нові з'єднання будуть відхилятися; пул одного сервера — `Organizations:MaxPoolSize` (10). **Пул майстер-бази** — `Database:MaxPoolSize` (30 на сервер; застосовується до з'єднань ролі `<майстер>_app` незалежно від `Maximum Pool Size` у рядку підключення, бо типовий пул Npgsql — 100 з'єднань, і сплеск запитів, наприклад 80 входів одночасно, забрав би всі з'єднання PostgreSQL); лог завжди має власний пул `Database:LogsMaxPoolSize` (2): у майстер-базі — від імені її власника, в окремій базі (`ConnectionStrings:Logs`) — від свого облікового запису. Разом сервери можуть тримати **`Servers × (Database:MaxPoolSize + Database:LogsMaxPoolSize, якщо лог на тому самому сервері PostgreSQL, + організацій × Organizations:MaxPoolSize) + Organizations:MigrationParallelism + 1`** з'єднань (останні — міграції власників баз і обліковий запис адміністрування під час запуску); це число має бути меншим за `max_connections` без зарезервованих (`superuser_reserved_connections`, `reserved_connections`). Кожен запуск рахує його й попереджає в лозі, якщо PostgreSQL стільки не прийме. Кілька серверів потребують також спільного сховища файлів, спільних ключів (Data Protection, JWT) і SignalR backplane.
- `Organizations:BackupRoot` — тека резервних копій і архівів журналу аудиту (`audit/`). З кількома серверами це має бути **спільне сховище** (мережева тека, змонтований том), однакове на кожному сервері: архіви журналу організації, які оператор зробив на одному сервері, під час видалення організації перешифровуються ключем платформи лише там, де видалення виконується; архів на власному диску іншого сервера лишився б зашифрованим ключем, якого після видалення вже немає. Підтвердьте спільне сховище налаштуванням `Organizations:BackupRootShared=true`: поки `Organizations:Servers` більше 1, а його не встановлено, кожен запуск попереджає в лозі. Команда `audit-archive` і видалення організації беруть одне блокування журналу в майстер-базі, тож не перетинаються; архіви називають ідентифікатор організації, тож видалення знаходить їх і після перейменування коду.
- `ConnectionStrings:Administration` — **окремий обліковий запис адміністрування** (`CREATEDB` і `CREATEROLE`, без `SUPERUSER`): він створює й видаляє бази та ролі організацій. Обліковий запис майстер-бази (`ConnectionStrings:Database`) цих прав не має; роль `<майстер>_app` створює теж він. Створіть роль адміністрування заздалегідь (`CREATE ROLE odc_admin LOGIN PASSWORD '…' CREATEDB CREATEROLE`). Якщо раніше ролі створював інший обліковий запис, з PostgreSQL 16 `CREATEROLE` охоплює лише ролі, створені самим обліковим записом: попередній обліковий запис (або суперкористувач) виконує `GRANT "<база>_owner" TO "odc_admin" WITH ADMIN OPTION` і те саме для `_app` кожної організації (запуск називає потрібну команду; [ORGANIZATION-DATABASES.md](ORGANIZATION-DATABASES.md)). CI проганяє всі тести й e2e під обліковим записом лише з `CREATEDB` і `CREATEROLE`.
- Команди оператора (`migrate`, `backup`, `restore`, `rotate-passwords`, `trust-list`, `audit-archive`, `outbox`, `email`) запускайте **від облікового запису служби** (`sudo -u odc dotnet /opt/odc/ODC.Web.dll backup --all`, з тим самим `EnvironmentFile`), не від root: файли й теки, які команда створює (копії, архіви журналу, відновлені файли), інакше належатимуть root і служба їх не прочитає. Від root команда відмовляє (код 2) з поясненням; контейнер, у якому служба сама працює від root, дозволяє це змінною `ODC_ALLOW_ROOT=true`. Так само (Linux, macOS) **і запуск служби, і кожна команда** відмовляють (код 2), якщо якась наявна тека даних — `App_Data` (ключі, список довіри, сховище ІІТ), `Storage:PrivateRoot`, `Organizations:BackupRoot`, тека логу — належить іншому обліковому запису, ніж той, від якого запущено процес (наприклад, команду запущено від власного облікового запису адміністратора або службу — без `User=`): повідомлення називає теки та їхніх власників. Передайте теки обліковому запису служби (`chown -R odc: /opt/odc/App_Data /var/lib/odc /var/backups/odc /var/log/odc`) і запускайте від нього. Розгортання, яке навмисно ділить теки між обліковими записами через групу, дозволяє це змінною `ODC_ALLOW_OTHER_ACCOUNT=true`. Кожна команда спершу відновлює роль `<майстер>_app` і її права (як запуск), тож потребує обліковий запис адміністрування. Тому перший `migrate` на новому сервері теж запускайте від облікового запису служби: інакше створені ним теки належатимуть вам, і служба відмовиться стартувати, доки їх не передано їй. Коди завершення команд: 0 — зроблено, 1 — збій (невідомий код організації, `restore` не призупиненої організації, збій `backup`, `rotate-passwords`, `audit-archive` чи `outbox` хоча б для однієї бази — решта при цьому виконується), 2 — неправильні аргументи, root, чужі теки даних або застаре середовище .NET. Збій самої команди (`migrate`, `restore`, `trust-list approve`) і скасування Ctrl+C теж завершуються кодом 1: один рядок `FAILED: …` чи `Cancelled: …` у потоці помилок, виняток повністю — у лозі (`The operator command … failed`). Аргументи й приклади команд — у [ORGANIZATION-DATABASES.md](ORGANIZATION-DATABASES.md).
- `Signing:Iit:*` — бібліотека ІІТ для перевірки національних алгоритмів. Без неї підписи ДСТУ відхиляються, а
  `/health/ready` показує `Degraded`. Публікація кладе її модулі в `/opt/odc/iit`; на Linux змінна
  `LD_LIBRARY_PATH` служби має називати цю теку (`Environment=LD_LIBRARY_PATH=/opt/odc/iit` у юніті нижче): завантажувач
  бібліотеки (`libosi.so`) шукає там свої модулі. CI запускає тести й сервер e2e так само, тож перевіряє те, що працює в
  продакшні. Інша тека (`Signing:Iit:LibraryPath`) — інше значення змінної. Налаштування бібліотеки сервер пише сам у
  власний файл під `Signing:Iit:StorePath` (`App_Data/iit`, має бути доступним для запису); файлу налаштувань серед
  модулів немає (лише порожній `ospus.ini`), тож тека модулів може бути лише для читання.
- Резервні копії за розкладом (`backup --all` + `pg_dump` майстер-бази), шифрування дисків ОС.

**Секрети** — лише в змінних середовища (`ConnectionStrings__Database`, `Email__Password`, `DataProtection__CertificatePassword`, …) або у файлі `appsettings.Production.json` поза репозиторієм (він у `.gitignore`, як і `*.pfx`, `*.pem`, `*.key`, `*.eml`). Приклад `appsettings.Production.json` без секретів:

```json
{
  "AllowedHosts": "odc.example.gov.ua",
  "Seed": { "AdminEmail": "admin@example.gov.ua" },
  "Email": { "Host": "smtp.example.gov.ua", "FromAddress": "odc@example.gov.ua", "SiteUrl": "https://odc.example.gov.ua" },
  "DataProtection": { "CertificatePath": "/etc/odc/dataprotection.pfx" },
  "Authentication": { "Jwt": { "SigningKeyPath": "/etc/odc/jwt-signing-key.pem" } },
  "ReverseProxy": { "KnownProxies": [ "127.0.0.1" ] },
  "Storage": { "PrivateRoot": "/var/lib/odc/storage" },
  "Organizations": { "BackupRoot": "/var/backups/odc", "BackupRootShared": false },
  "Logs": { "FilePath": "/var/log/odc/odc-.log" }
}
```

**Публікація**: `dotnet publish src/ODC.Web -c Release -r linux-x64 -o /opt/odc` (збирає й клієнт у `ClientApp`, копіює модулі ІІТ платформи в `iit/`).

**systemd** (`/etc/systemd/system/odc.service`):

```ini
[Unit]
Description=ODC
After=network.target postgresql.service

[Service]
WorkingDirectory=/opt/odc
ExecStart=/usr/bin/dotnet /opt/odc/ODC.Web.dll --urls http://127.0.0.1:5000
User=odc
Restart=always
Environment=ASPNETCORE_ENVIRONMENT=Production
# The IIT library's modules load each other from this folder (as in CI).
Environment=LD_LIBRARY_PATH=/opt/odc/iit
EnvironmentFile=/etc/odc/secrets.env
NoNewPrivileges=true
ProtectSystem=strict
ReadWritePaths=/var/lib/odc /var/log/odc /var/backups/odc /opt/odc/App_Data

[Install]
WantedBy=multi-user.target
```

**nginx** (TLS на проксі; SignalR потребує WebSocket):

```nginx
server {
    listen 443 ssl;
    http2 on;
    server_name odc.example.gov.ua;
    ssl_certificate     /etc/ssl/odc/fullchain.pem;
    ssl_certificate_key /etc/ssl/odc/privkey.pem;
    # The largest request of the API but one: a chat message or a request with its files (50 MB + 1 MB of form).
    client_max_body_size 51m;

    location / {
        proxy_pass http://127.0.0.1:5000;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $remote_addr;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection $connection_upgrade;
        proxy_read_timeout 120s;
    }

    # A copy of a signature kept with the file signing tool: 2 × Signing:SignedFiles:MaxFilesMegabytes + 5 MB
    # (the files, a signature up to 4 MB larger, 1 MB of form) — 125m for the default 60.
    location ~ ^(/o/[^/]+)?/api/v1/signing/files$ {
        client_max_body_size 125m;
        proxy_pass http://127.0.0.1:5000;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $remote_addr;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_read_timeout 120s;
    }
}

map $http_upgrade $connection_upgrade { default upgrade; '' close; }
server { listen 80; server_name odc.example.gov.ua; return 301 https://$host$request_uri; }
```

`X-Forwarded-For` перезаписується адресою клієнта (`$remote_addr`), а не доповнюється: застосунок довіряє лише одному проксі.

`client_max_body_size` повторює ліміти застосунку: кожна кінцева точка з файлами задає свій найбільший запит, а найбільший — у збереження копії підпису інструмента файлів, `2 × Signing:SignedFiles:MaxFilesMegabytes + 5` МБ (125 МБ типово; `docs/SIGNING.md`). Змінивши `MaxFilesMegabytes`, змініть і значення в `location` для `/api/v1/signing/files`: менше значення nginx відхилить збереження з 413 раніше за застосунок.

**Оновлення й повернення до попередньої версії.** Міграції йдуть лише вперед: кожен запуск доводить майстер-базу й бази організацій до міграцій своєї версії, а відкочувати схему застосунок не вміє.

1. Перед оновленням зробіть копії: майстер-бази (`pg_dump` бази `odc`) і всіх організацій (`dotnet ODC.Web.dll backup --all`), а також збережіть попередню теку публікації (`/opt/odc`). Копію організації робіть **за зупиненої служби або після призупинення цієї організації** в адмініструванні: `pg_dump` бачить узгоджений знімок бази, а файли копіюються окремо й пізніше, тож документ, доданий між цими двома кроками, потрапив би до бази без свого файла (чи навпаки). Призупинена організація не змінюється, і копія цілісна; копію без призупинення вважайте наближеною.
2. Зупиніть службу на всіх серверах, розгорніть нову версію й виконайте `dotnet ODC.Web.dll migrate` (усі бази оновлюються під час запуску й без нього). Перевірте лог і `/health/ready` (`Healthy`), лише потім запускайте службу на всіх серверах. Поступове оновлення (старі й нові сервери водночас) не підтримується свідомо: міграції не зобов'язані бути сумісними зі старим кодом, тому сервер попередньої версії вважає оновлену організацію непридатною (503 `organization_unavailable`), а не працює зі схемою, якої не знає. Перерва в роботі — це час міграцій.
3. Якщо нова версія не працює і треба повернутися до попередньої, саму лише стару теку запускати не можна: бази вже мають міграції, яких стара версія не знає. Запуск це виявляє й зупиняється з повідомленням `was migrated by a newer version of the cabinet` (для майстер-бази — увесь застосунок, для бази організації — лише ця організація відповідає 503). Тоді або розгорніть нову версію знову (з виправленням), або поверніть стару версію разом з базами: відновіть майстер-базу з копії кроку 1 (`pg_restore` у порожню базу), а кожну організацію — `restore КОД ТЕКА` (спершу призупиніть її), і лише потім запускайте стару версію. Дані, змінені після оновлення, при цьому втрачаються: повернення до попередньої версії — крайній захід.
4. **Зведення міграцій.** Міграції обох баз зведено в одну `InitialCreate` на базу (останнє — 2026-12-13, до першого випуску), і відтоді список міграцій зафіксовано (`tests/ODC.UnitTests/Architecture/MigrationList.txt`, `MigrationListTests`): нова міграція лише додається в кінець, а видалити, перейменувати чи переставити випущену не дає тест, а в CI — ще й перевірка, що список гілки, куди йде зміна, лишається початком нового (`.github/migrations/migration-list-gate.mjs`). Навмисне зведення проходить її лише із записом у [migration-squashes.md](migration-squashes.md) (перехід — хеші попереднього й нового списку, попередній список, шлях оновлення), а **після першого випуску міграції не зводять зовсім**: випуск — git-тег `v*` (`CONTRIBUTING.md`, «Releases»), і щойно такий тег є серед предків гілки, гейт відхиляє будь-яке зведення чи зміну випущеної міграції, хоч би що записано (рецензія R7-X02). Тека міграцій має містити точно файли міграцій списку й два знімки моделі (рецензія R5-X01). **Бази й резервні копії, зроблені до зведення, не мігруються й не відновлюються самі** (їхні ідентифікатори міграцій новій версії невідомі): запуск зупиняється з повідомленням `… or by one from before its migrations were squashed …`, і нічого не змінює.

   **Бази, створені до зведення** (рецензія R5-V03). Базу переносять через **кожне** зведення, що відбулося після її створення, по черзі, від найстарішого. Для кожного зведення потрібні дві проміжні збірки (коміти гілки `KOD/full-refactoring`; випусками вони не були, тож їх збирають із git: `git checkout <коміт> && dotnet publish src/ODC.Web -c Release -r linux-x64 -o /opt/odc-<коміт>`, SDK — з `global.json` того коміту): **остання збірка з попереднім списком**, що доводить базу точно до нього, і **збірка самого зведення**, з якою порівнюють схему. Історія кожної бази — її останній рядок `__EFMigrationsHistory` попереднього списку замінюють новою `InitialCreate` своєї бази:

   | Зведення | Остання збірка з попереднім списком | Збірка зведення | Майстер-база: остання міграція → нова `InitialCreate` | Бази організацій: остання міграція → нова `InitialCreate` |
   | --- | --- | --- | --- | --- |
   | 2026-12-09 | `6fd33269` (`7f7aaa80~1`) | `7f7aaa80` | `20261208161426_UniqueTaxNumbers` → `20261208230143_InitialCreate` | `20261208212023_DiiaSignatureLevels` → `20261208230203_InitialCreate` |
   | 2026-12-10 | `0f1b090e` (`6553d3f3~1`) | `6553d3f3` | `20261210133210_SendLongActivationCodes` → `20261210140149_InitialCreate` | `20261210132638_OrderOutboxBatches` → `20261210140211_InitialCreate` |
   | 2026-12-13 | `40e25f85` (`5e00e33c~1`) | `5e00e33c` | `20261211205806_ActivationSourcesAndLockoutNotices` → `20261212224334_InitialCreate` | `20261211123854_AuditTrailOwnerOnlyArchive` → `20261212224338_InitialCreate` |

   Отже, база з історією до 2026-12-09 проходить ланцюг `6fd33269` → (заміна історії) → `0f1b090e` → (заміна) → `40e25f85` → (заміна) → поточна версія; база між 2026-12-09 і 2026-12-10 починає з `0f1b090e`, між 2026-12-10 і 2026-12-13 — з `40e25f85`. Бази, старші за попередній список зведення 2026-12-09 (раніші зведення `2e71d84a`, `2c7ad338`, `41b1b3a5`, без запису), шляху не мають. Збірка `40e25f85` вже обслуговує майстер-базу роллю `<майстер>_app` (нижче, «Оновлення наявної установки до ролі `<майстер>_app`»), тож обліковий запис адміністрування й `pg_hba.conf` мають бути готові вже для неї. Для кожного зведення:
   1. Зупиніть службу й зробіть копії: `pg_dump` майстер-бази й `backup --all` (збіркою, що працювала до того).
   2. Розгорніть останню збірку з попереднім списком і виконайте `migrate` з тими самими налаштуваннями (від облікового запису служби): усі бази отримають точно попередній список. Перевірте історію кожної бази (`SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY 1`): майстер-база — точно рядки `Master|…` попереднього списку ([migration-squashes.md](migration-squashes.md)), кожна база організації — рядки `Organization|…`. Інша історія — шляху немає (нижче).
   3. Порівняйте схеми **за змістом, а не текстом**: `pg_dump --schema-only` і `diff` тут не годяться — стовпці, додані пізнішими міграціями (`AddColumn`), у старій базі стоять наприкінці таблиці й мають `DEFAULT`, якого нова `InitialCreate` не ставить, тож текст різниться завжди. На окремому сервері PostgreSQL (або на тому самому під іншою назвою майстер-бази) розгорніть **збірку зведення** з порожньою майстер-базою й виконайте `migrate` (запуск створює й першу організацію). Збережіть запити нижче як `schema.sql` і виконайте їх у кожній старій базі й у новій базі того самого виду (майстер-базу з майстер-базою, кожну базу організації з новою базою організації), порівнявши виводи (`diff old.txt new.txt`):

      ```sql
      -- The schema of one database by name, sorted: columns without their order, defaults apart.
      SELECT 'extension', extname FROM pg_extension ORDER BY 2;
      SELECT 'column', table_name, column_name, data_type, udt_name, character_maximum_length, numeric_precision,
             numeric_scale, datetime_precision, is_nullable, is_identity, identity_generation, is_generated,
             generation_expression, collation_name
        FROM information_schema.columns WHERE table_schema = 'public' ORDER BY 2, 3;
      SELECT 'default', table_name, column_name, column_default
        FROM information_schema.columns WHERE table_schema = 'public' AND column_default IS NOT NULL ORDER BY 2, 3;
      SELECT 'index', tablename, indexname, indexdef FROM pg_indexes WHERE schemaname = 'public' ORDER BY 2, 3;
      SELECT 'constraint', conrelid::regclass::text, conname, contype, pg_get_constraintdef(oid)
        FROM pg_constraint WHERE connamespace = 'public'::regnamespace ORDER BY 2, 3;
      SELECT 'trigger', tgrelid::regclass::text, tgname, pg_get_triggerdef(oid) FROM pg_trigger WHERE NOT tgisinternal ORDER BY 2, 3;
      SELECT 'function', p.proname, regexp_replace(pg_get_functiondef(p.oid), '\s+', ' ', 'g')
        FROM pg_proc p WHERE p.pronamespace = 'public'::regnamespace AND p.prokind = 'f'
         AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.classid = 'pg_proc'::regclass AND d.objid = p.oid AND d.deptype = 'e')
       ORDER BY 2, 3;
      SELECT 'type', typname, typtype FROM pg_type WHERE typnamespace = 'public'::regnamespace AND typtype IN ('e', 'd') ORDER BY 2;
      ```

      Пароля власника бази організації (`<база>_owner`) оператор не знає: він зашифрований у реєстрі. Тому до бази організації під'єднуйтеся обліковим записом адміністрування (`ConnectionStrings:Administration`; запуск зробив його членом обох ролей організації) і переходьте в роль власника — `information_schema` показує лише таблиці, до яких роль має доступ: `psql -X -q -A -t -F '|' -v ON_ERROR_STOP=1 -c 'SET ROLE "odc_org_fund_owner"' -f schema.sql "host=… dbname=odc_org_fund user=odc_admin" > old-fund.txt`. До майстер-бази — її власником (обліковий запис `ConnectionStrings:Database`): `psql -X -q -A -t -F '|' -v ON_ERROR_STOP=1 -f schema.sql "host=… dbname=odc user=odc" > old-master.txt`. За `Organizations:SeparateRoles=false` бази організацій належать власникові майстер-бази — під'єднуйтеся ним. Схеми однакові, якщо виводи збігаються в усіх рядках, крім рядків `default` стовпців, яких у новій базі немає зовсім (стала, що її `AddColumn` поставила для наявних рядків, — EF Core завжди пише значення сам). Будь-яка інша різниця (стовпець, тип, допустимість `NULL`, індекс, обмеження, тригер, тіло функції `audit_entries_append_only`) — шляху немає.
   4. Якщо схеми однакові, у кожній базі однією транзакцією приберіть зайві `DEFAULT` (лише ті, що показав крок 3) і замініть історію новою `InitialCreate` її бази, зберігши версію EF Core рядка: `BEGIN; ALTER TABLE "<таблиця>" ALTER COLUMN "<стовпець>" DROP DEFAULT; …; DELETE FROM "__EFMigrationsHistory" WHERE "MigrationId" <> '<остання міграція попереднього списку>'; UPDATE "__EFMigrationsHistory" SET "MigrationId" = '<нова InitialCreate>' WHERE "MigrationId" = '<остання міграція попереднього списку>'; COMMIT;` (ідентифікатори — у таблиці вище). Базу організації змінюйте так само обліковим записом адміністрування після `SET ROLE "<база>_owner";` (таблиці й історія належать власникові, роль `_app` історії не пише), майстер-базу — її власником. Після цього крок 3 для бази має показати повний збіг.
   5. Переходьте до наступного зведення ланцюга (його крок 2 доведе базу до наступного попереднього списку), а після останнього запустіть поточну версію (`migrate`): вона застосує лише міграції, додані після зведення. Копії кроку 1 — лише для повернення збіркою, що їх зробила: новіша їх не відновить (у них стара історія).

   Якщо історія чи схема інші, перенесення не передбачено: видаліть майстер-базу, бази `<майстер>_org_*` і ролі `<майстер>_app`, `<майстер>_org_*_owner` / `_app` і дайте запуску створити їх знову (дані тоді не переносяться). Автоматичний шлях — запуск, що сам упізнає точно попередній список записаного зведення й після перевірки схеми переписує історію, — описано як подальшу роботу в [migration-squashes.md](migration-squashes.md); зведення були лише до першого випуску, і після нього гейт їх не допускає, тож його не будували.

**Заміна сертифіката Data Protection**: додайте старий сертифікат у `DataProtection:PreviousCertificates`, новий — у `CertificatePath`, перезапустіть. Нові ключі шифруються новим сертифікатом, старі читаються попереднім. Через 90 днів (строк життя ключа) старі ключі вже не використовуються для нових даних, але ними зашифровано збережені секрети (паролі ролей баз, ключі файлів, автентифікатори): тримайте попередній сертифікат у списку, доки потрібні старі ключі — а вони потрібні, доки існують дані, зашифровані ними (паролі ролей, ключі файлів, ключі автентифікаторів, резервні копії), тобто практично **назавжди**: сертифікат, що вийшов зі списку, відкриває ці дані вже ніколи. Заміна сертифіката не перешифровує старі ключі; не видаляйте жоден із сертифікатів `PreviousCertificates` (і їхні паролі) і зберігайте їх разом із копіями майстер-бази.

**Новий CA-сертифікат або сервер надавача у списку довіри.** Сервер оновлює список надавачів і CA-сертифікатів сам, але список, що приносить CA-сертифікат або сервер надавача (адресу OCSP, TSP чи CMP), яким ще ніхто не довіряв, лише утримує: у лозі з'являється попередження з суб'єктом і SHA-256 кожного нового сертифіката та з кожним новим сервером, а `/health/ready` показує `Degraded`. Виконайте `dotnet ODC.Web.dll trust-list`, звірте відбитки й адреси з опублікованими Центральним засвідчувальним органом і надавачами і, якщо вони збігаються, `dotnet ODC.Web.dll trust-list approve ТЕГ` (тег показує попередня команда). Підтвердження зберігається в головній базі, тож інші сервери беруть цей список самі — під час наступної перевірки готовності чи оновлення списку (перезапуск не обов'язковий). До підтвердження підписи ключами нового надавача відхиляються.
