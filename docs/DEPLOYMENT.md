# Розгортання КОД у продакшн

Інструкція адміністратора сервера: перелік перед першим запуском, секрети, публікація, systemd, nginx, ключі. Бази
організацій — [ORGANIZATION-DATABASES.md](ORGANIZATION-DATABASES.md), налаштування — [CONFIGURATION.md](CONFIGURATION.md).

**Перелік перед першим запуском** (застосунок перевіряє більшість пунктів сам і не запуститься з налаштуваннями розробника):

- `ASPNETCORE_ENVIRONMENT=Production` (типове значення для `dotnet ODC.Web.dll`).
- **Середовище виконання .NET 11.0.1 або новіше** (пакет ASP.NET Core Runtime, `aspnetcore-runtime-11.0`; він містить і .NET Runtime): 11.0.0 вразливе (бюлетень безпеки, через який оновлено пакети кабінету), а застосунок, що залежить від спільного середовища, працює на тому, яке встановлено на сервері. Поза Development **запуск і кожна команда оператора відмовляють** (код 2, у лозі — критичний запис із версіями), якщо `Microsoft.NETCore.App` чи `Microsoft.AspNetCore.App` старіші за 11.0.1 (`dotnet --list-runtimes` показує встановлені). Налаштування `Runtime:MinimumVersion` може лише підняти мінімум (наприклад, після нового бюлетеня, ще до нового випуску кабінету), нижче значення ігнорується з попередженням, а не версія зупиняє старт. Оновлюйте середовище разом із виправленнями безпеки (`apt upgrade aspnetcore-runtime-11.0` чи пакети Microsoft) і перезапускайте службу.
- `ConnectionStrings:Database` — обліковий запис без суперкористувача; `CREATEDB` і `CREATEROLE` дайте окремому `ConnectionStrings:Administration`, а в облікового запису застосунку заберіть (інакше кожен запуск поза Development попереджає в лозі: викрадений пароль чи впроваджений запит міг би створювати й видаляти бази та ролі й переписати журнал платформи; сам журнал платформи тригер робить лише доповнюваним); `pg_hba.conf` — лише `scram-sha-256` і лише з сервера застосунку (див. [ORGANIZATION-DATABASES.md](ORGANIZATION-DATABASES.md)). Бажано `ConnectionStrings:Logs` — окрема база для логу.
- `DataProtection:CertificatePath` + `CertificatePassword` — PFX-сертифікат (без нього застосунок у Production не запуститься на жодній ОС). Сертифікат і майстер-база разом відкривають усе: зберігайте копію сертифіката окремо від копій бази.
- `Authentication:Jwt:SigningKeyPath` (+ `SigningKeyPassword`) — PEM-ключ ES256, спільний для всіх серверів.
- `Email:*` і `Email:SiteUrl` — публічна адреса https (не `localhost`); `Seed:AdminEmail` — справжня пошта першого адміністратора (не `.local`); `Seed:DemoData` вимкнено. `Signing:CheckRevocation` увімкнено, `Signing:AdditionalTrustAnchors` порожній (інакше старт зупиняється: лише ЦСК зі списку довіри, з перевіркою відкликання).
- `AllowedHosts` — ім'я кабінету; `ReverseProxy:KnownProxies` / `KnownNetworks` — адреси reverse proxy. **Проба балансувальника:** `/health/live` (процес живий) і `/health/ready` (`Healthy`; `Degraded` — активна організація недоступна, вихідна черга має мертві повідомлення (`outbox dead --all`, [ORGANIZATION-DATABASES.md](ORGANIZATION-DATABASES.md)), не працює бібліотека ІІТ, файли бібліотеки підпису для браузера не збігаються з перевіреним випуском або завантажений список довіри чекає підтвердження (`trust-list`, нижче); `Unhealthy` — немає майстер-бази) відповідають без входу й без подробиць, але **теж підпадають під `AllowedHosts`**: проба за IP-адресою (`http://10.0.0.5:5000/health/ready`) отримає 400, доки адреси немає в `AllowedHosts` (через `;`) або проба не шле заголовок `Host` з ім'ям кабінету (nginx: `proxy_set_header Host $host;` вже його передає). Проба не потребує TLS і не повинна бути доступна ззовні: закрийте `/health/` на проксі для публічних клієнтів, якщо не хочете показувати стан.
- Мінімальна версія PostgreSQL — **16** (роботу перевірено на 18): ролі баз організацій і `CREATEROLE` без суперкористувача (див. нижче) поводяться за правилами PostgreSQL 16+.
- `Organizations:Servers` — **кількість серверів застосунку**, що працюють з однією базою (типово 1): від неї залежить ліміт з'єднань ролі `<база>_app` (пули всіх серверів і ще два). Збільшіть її до розгортання додаткового сервера, інакше нові з'єднання будуть відхилятися; пул одного сервера — `Organizations:MaxPoolSize` (10). **Пул майстер-бази** — `Database:MaxPoolSize` (30 на сервер; застосовується до `ConnectionStrings:Database` незалежно від `Maximum Pool Size` у рядку підключення, бо типовий пул Npgsql — 100 з'єднань, і сплеск запитів, наприклад 80 входів одночасно, забрав би всі з'єднання PostgreSQL); лог у майстер-базі ділить цей пул, лог в окремій базі (`ConnectionStrings:Logs`) має пул `Database:LogsMaxPoolSize` (2). Разом сервери можуть тримати **`Servers × (Database:MaxPoolSize + Database:LogsMaxPoolSize, якщо лог в окремій базі, + організацій × Organizations:MaxPoolSize) + Organizations:MigrationParallelism + 1`** з'єднань (останні — міграції власників баз і обліковий запис адміністрування під час запуску); це число має бути меншим за `max_connections` без зарезервованих (`superuser_reserved_connections`, `reserved_connections`). Кожен запуск рахує його й попереджає в лозі, якщо PostgreSQL стільки не прийме. Кілька серверів потребують також спільного сховища файлів, спільних ключів (Data Protection, JWT) і SignalR backplane.
- `Organizations:BackupRoot` — тека резервних копій і архівів журналу аудиту (`audit/`). З кількома серверами це має бути **спільне сховище** (мережева тека, змонтований том), однакове на кожному сервері: архіви журналу організації, які оператор зробив на одному сервері, під час видалення організації перешифровуються ключем платформи лише там, де видалення виконується; архів на власному диску іншого сервера лишився б зашифрованим ключем, якого після видалення вже немає. Підтвердьте спільне сховище налаштуванням `Organizations:BackupRootShared=true`: поки `Organizations:Servers` більше 1, а його не встановлено, кожен запуск попереджає в лозі. Команда `audit-archive` і видалення організації беруть одне блокування журналу в майстер-базі, тож не перетинаються; архіви називають ідентифікатор організації, тож видалення знаходить їх і після перейменування коду.
- `ConnectionStrings:Administration` — **окремий обліковий запис адміністрування** (`CREATEDB` і `CREATEROLE`, без `SUPERUSER`): він створює й видаляє бази та ролі організацій. Обліковий запис застосунку (`ConnectionStrings:Database`) цих прав не має. Створіть роль адміністрування заздалегідь (`CREATE ROLE odc_admin LOGIN PASSWORD '…' CREATEDB CREATEROLE`). Якщо раніше ролі створював інший обліковий запис, з PostgreSQL 16 `CREATEROLE` охоплює лише ролі, створені самим обліковим записом: попередній обліковий запис (або суперкористувач) виконує `GRANT "<база>_owner" TO "odc_admin" WITH ADMIN OPTION` і те саме для `_app` кожної організації (запуск називає потрібну команду; [ORGANIZATION-DATABASES.md](ORGANIZATION-DATABASES.md)). CI проганяє всі тести й e2e під обліковим записом лише з `CREATEDB` і `CREATEROLE`.
- Команди оператора (`migrate`, `backup`, `restore`, `rotate-passwords`, `trust-list`, `audit-archive`, `outbox`, `email`) запускайте **від облікового запису служби** (`sudo -u odc dotnet /opt/odc/ODC.Web.dll backup --all`, з тим самим `EnvironmentFile`), не від root: файли й теки, які команда створює (копії, архіви журналу, відновлені файли), інакше належатимуть root і служба їх не прочитає. Від root команда відмовляє (код 2) з поясненням; контейнер, у якому служба сама працює від root, дозволяє це змінною `ODC_ALLOW_ROOT=true`. Так само (Linux, macOS) **і запуск служби, і кожна команда** відмовляють (код 2), якщо якась наявна тека даних — `App_Data` (ключі, список довіри, сховище ІІТ), `Storage:PrivateRoot`, `Organizations:BackupRoot`, тека логу — належить іншому обліковому запису, ніж той, від якого запущено процес (наприклад, команду запущено від власного облікового запису адміністратора або службу — без `User=`): повідомлення називає теки та їхніх власників. Передайте теки обліковому запису служби (`chown -R odc: /opt/odc/App_Data /var/lib/odc /var/backups/odc /var/log/odc`) і запускайте від нього. Розгортання, яке навмисно ділить теки між обліковими записами через групу, дозволяє це змінною `ODC_ALLOW_OTHER_ACCOUNT=true`. Тому перший `migrate` на новому сервері теж запускайте від облікового запису служби: інакше створені ним теки належатимуть вам, і служба відмовиться стартувати, доки їх не передано їй. Коди завершення команд: 0 — зроблено, 1 — збій (невідомий код організації, `restore` не призупиненої організації, збій `backup`, `rotate-passwords`, `audit-archive` чи `outbox` хоча б для однієї бази — решта при цьому виконується), 2 — неправильні аргументи, root, чужі теки даних або застаре середовище .NET. Збій самої команди (`migrate`, `restore`, `trust-list approve`) і скасування Ctrl+C теж завершуються кодом 1: один рядок `FAILED: …` чи `Cancelled: …` у потоці помилок, виняток повністю — у лозі (`The operator command … failed`). Аргументи й приклади команд — у [ORGANIZATION-DATABASES.md](ORGANIZATION-DATABASES.md).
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
4. **Зведення міграцій.** Міграції обох баз зведено в одну `InitialCreate` на базу (останнє — 2026-12-10, до першого випуску), і відтоді список міграцій зафіксовано (`tests/ODC.UnitTests/Architecture/MigrationList.txt`, `MigrationListTests`): нова міграція лише додається в кінець, а видалити, перейменувати чи переставити випущену не дає тест, а в CI — ще й перевірка, що список гілки, куди йде зміна, лишається початком нового (`.github/migrations/migration-list-gate.mjs`). Навмисне зведення проходить її лише із записом у [migration-squashes.md](migration-squashes.md) (хеш нового списку, попередній список, шлях оновлення); після першого випуску міграції не зводять. **Бази й резервні копії, зроблені до зведення, не мігруються й не відновлюються самі** (їхні ідентифікатори міграцій новій версії невідомі): запуск зупиняється з повідомленням `… or by one from before its migrations were squashed …`, і нічого не змінює.

   **Бази, створені до зведення.** Перенести установку можна лише тоді, коли кожна її база пройшла **точно попередній список** зведення (розділ зведення в [migration-squashes.md](migration-squashes.md)) і її схема збігається зі схемою, яку створює нова `InitialCreate`:
   1. Зупиніть службу й зробіть копії старою версією: `pg_dump` майстер-бази й `backup --all`.
   2. Перевірте історію кожної бази (`SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY 1`): майстер-база — точно рядки `Master|…` попереднього списку, кожна база організації — рядки `Organization|…`. Інша історія — шляху немає (нижче).
   3. Порівняйте схеми: на окремому сервері PostgreSQL розгорніть нову версію з порожньою майстер-базою (`migrate`, одна організація), зробіть `pg_dump --schema-only --no-owner --no-privileges` нової й старої майстер-бази та нової й однієї старої бази організації і порівняйте (`diff`), залишивши поза увагою вміст `__EFMigrationsHistory`. Різниця (стовпець, індекс, тригер) — шляху немає.
   4. Якщо схеми однакові, у кожній базі від її власника (`<база>_owner` для баз організацій) в одній транзакції замініть історію ідентифікатором нової `InitialCreate`, зберігши версію EF Core рядка: `BEGIN; DELETE FROM "__EFMigrationsHistory" WHERE "MigrationId" <> '<остання міграція попереднього списку>'; UPDATE "__EFMigrationsHistory" SET "MigrationId" = '<нова InitialCreate>'; COMMIT;` (для зведення 2026-12-10: майстер-база — `20261210133210_SendLongActivationCodes` → `20261210140149_InitialCreate`, бази організацій — `20261210132638_OrderOutboxBatches` → `20261210140211_InitialCreate`; для зведення 2026-12-09: `20261208161426_UniqueTaxNumbers` → `20261208230143_InitialCreate` і `20261208212023_DiiaSignatureLevels` → `20261208230203_InitialCreate`).
   5. Запустіть нову версію (`migrate`): вона застосує лише міграції, додані після зведення. Копії кроку 1 — лише для повернення старою версією: нова їх не відновить (у них стара історія).

   Якщо історія чи схема інші, перенесення не передбачено: видаліть майстер-базу, бази `<майстер>_org_*` і ролі `<майстер>_org_*_owner` / `_app` і дайте запуску створити їх знову (дані тоді не переносяться). Автоматичний шлях — запуск, що сам упізнає точно попередній список записаного зведення й після перевірки схеми переписує історію, — описано як подальшу роботу в [migration-squashes.md](migration-squashes.md); поки зведення були лише до першого випуску, його не будували.

**Заміна сертифіката Data Protection**: додайте старий сертифікат у `DataProtection:PreviousCertificates`, новий — у `CertificatePath`, перезапустіть. Нові ключі шифруються новим сертифікатом, старі читаються попереднім. Через 90 днів (строк життя ключа) старі ключі вже не використовуються для нових даних, але ними зашифровано збережені секрети (паролі ролей баз, ключі файлів, автентифікатори): тримайте попередній сертифікат у списку, доки потрібні старі ключі — а вони потрібні, доки існують дані, зашифровані ними (паролі ролей, ключі файлів, ключі автентифікаторів, резервні копії), тобто практично **назавжди**: сертифікат, що вийшов зі списку, відкриває ці дані вже ніколи. Заміна сертифіката не перешифровує старі ключі; не видаляйте жоден із сертифікатів `PreviousCertificates` (і їхні паролі) і зберігайте їх разом із копіями майстер-бази.

**Новий CA-сертифікат або сервер надавача у списку довіри.** Сервер оновлює список надавачів і CA-сертифікатів сам, але список, що приносить CA-сертифікат або сервер надавача (адресу OCSP, TSP чи CMP), яким ще ніхто не довіряв, лише утримує: у лозі з'являється попередження з суб'єктом і SHA-256 кожного нового сертифіката та з кожним новим сервером, а `/health/ready` показує `Degraded`. Виконайте `dotnet ODC.Web.dll trust-list`, звірте відбитки й адреси з опублікованими Центральним засвідчувальним органом і надавачами і, якщо вони збігаються, `dotnet ODC.Web.dll trust-list approve ТЕГ` (тег показує попередня команда). Підтвердження зберігається в головній базі, тож інші сервери беруть цей список самі — під час наступної перевірки готовності чи оновлення списку (перезапуск не обов'язковий). До підтвердження підписи ключами нового надавача відхиляються.
