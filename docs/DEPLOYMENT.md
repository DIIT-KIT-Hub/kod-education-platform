# Розгортання КОД у продакшн

Інструкція адміністратора сервера: перелік перед першим запуском, секрети, публікація, systemd, nginx, ключі. Бази
організацій — [ORGANIZATION-DATABASES.md](ORGANIZATION-DATABASES.md), налаштування — [CONFIGURATION.md](CONFIGURATION.md).

**Перелік перед першим запуском** (застосунок перевіряє більшість пунктів сам і не запуститься з налаштуваннями розробника):

- `ASPNETCORE_ENVIRONMENT=Production` (типове значення для `dotnet ODC.Web.dll`).
- `ConnectionStrings:Database` — обліковий запис без суперкористувача; `CREATEDB` і `CREATEROLE` дайте окремому `ConnectionStrings:Administration`, а в облікового запису застосунку заберіть (інакше кожен запуск поза Development попереджає в лозі: викрадений пароль чи впроваджений запит міг би створювати й видаляти бази та ролі й переписати журнал платформи; сам журнал платформи тригер робить лише доповнюваним); `pg_hba.conf` — лише `scram-sha-256` і лише з сервера застосунку (див. [ORGANIZATION-DATABASES.md](ORGANIZATION-DATABASES.md)). Бажано `ConnectionStrings:Logs` — окрема база для логу.
- `DataProtection:CertificatePath` + `CertificatePassword` — PFX-сертифікат (без нього застосунок у Production не запуститься на жодній ОС). Сертифікат і майстер-база разом відкривають усе: зберігайте копію сертифіката окремо від копій бази.
- `Authentication:Jwt:SigningKeyPath` (+ `SigningKeyPassword`) — PEM-ключ ES256, спільний для всіх серверів.
- `Email:*` і `Email:SiteUrl` — публічна адреса https (не `localhost`); `Seed:AdminEmail` — справжня пошта першого адміністратора (не `.local`); `Seed:DemoData` вимкнено. `Signing:CheckRevocation` увімкнено, `Signing:AdditionalTrustAnchors` порожній (інакше старт зупиняється: лише ЦСК зі списку довіри, з перевіркою відкликання).
- `AllowedHosts` — ім'я кабінету; `ReverseProxy:KnownProxies` / `KnownNetworks` — адреси reverse proxy.
- `Signing:Iit:*` — бібліотека ІІТ для перевірки національних алгоритмів. Без неї підписи ДСТУ відхиляються, а
  `/health/ready` показує `Degraded`.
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
  "Organizations": { "BackupRoot": "/var/backups/odc" },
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

1. Перед оновленням зробіть копії: майстер-бази (`pg_dump` бази `odc`) і всіх організацій (`dotnet ODC.Web.dll backup --all`), а також збережіть попередню теку публікації (`/opt/odc`).
2. Зупиніть службу на всіх серверах, розгорніть нову версію й виконайте `dotnet ODC.Web.dll migrate` (усі бази оновлюються під час запуску й без нього). Перевірте лог і `/health/ready` (`Healthy`), лише потім запускайте службу на всіх серверах. Поступове оновлення (старі й нові сервери водночас) не підтримується свідомо: міграції не зобов'язані бути сумісними зі старим кодом, тому сервер попередньої версії вважає оновлену організацію непридатною (503 `organization_unavailable`), а не працює зі схемою, якої не знає. Перерва в роботі — це час міграцій.
3. Якщо нова версія не працює і треба повернутися до попередньої, саму лише стару теку запускати не можна: бази вже мають міграції, яких стара версія не знає. Запуск це виявляє й зупиняється з повідомленням `was migrated by a newer version of the cabinet` (для майстер-бази — увесь застосунок, для бази організації — лише ця організація відповідає 503). Тоді або розгорніть нову версію знову (з виправленням), або поверніть стару версію разом з базами: відновіть майстер-базу з копії кроку 1 (`pg_restore` у порожню базу), а кожну організацію — `restore КОД ТЕКА` (спершу призупиніть її), і лише потім запускайте стару версію. Дані, змінені після оновлення, при цьому втрачаються: повернення до попередньої версії — крайній захід.
4. Бази, створені до 2026-12-07, мають міграції, які пізніше було зведено в одну `InitialCreate`: запуск зупиняється з тим самим повідомленням (`… or by one from before its migrations were combined …`). Перенести такі дані неможливо: видаліть майстер-базу, бази `<майстер>_org_*` і ролі `<майстер>_org_*_owner` / `_app` і дайте запуску створити їх знову (так само не відновлюються й старі резервні копії).

**Заміна сертифіката Data Protection**: додайте старий сертифікат у `DataProtection:PreviousCertificates`, новий — у `CertificatePath`, перезапустіть. Нові ключі шифруються новим сертифікатом, старі читаються попереднім. Через 90 днів (строк життя ключа) старі ключі вже не використовуються для нових даних, але ними зашифровано збережені секрети (паролі ролей баз, ключі файлів, автентифікатори): тримайте попередній сертифікат у списку, доки потрібні старі ключі.

**Новий CA-сертифікат у списку довіри.** Сервер оновлює список надавачів і CA-сертифікатів сам, але список, що приносить CA-сертифікат, якому ще ніхто не довіряв, лише утримує: у лозі з'являється попередження з суб'єктом і SHA-256 кожного нового сертифіката, а `/health/ready` показує `Degraded`. Виконайте `dotnet ODC.Web.dll trust-list`, звірте відбитки з опублікованими Центральним засвідчувальним органом і, якщо вони збігаються, `dotnet ODC.Web.dll trust-list approve ТЕГ` (тег показує попередня команда). Тоді перезапустіть службу на кожному сервері (або дочекайтеся наступного оновлення списку). До підтвердження підписи ключами нового надавача відхиляються.
