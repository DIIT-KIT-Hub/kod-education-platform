# Налаштування й логи КОД

Що задається в `appsettings.json`, змінних середовища та user-secrets, і куди пишуться логи. Продакшн —
[DEPLOYMENT.md](DEPLOYMENT.md).

## Налаштування (`appsettings.json`)

| Ключ | Призначення |
| --- | --- |
| `ConnectionStrings:Database` | Підключення до PostgreSQL |
| `ConnectionStrings:Administration` | Окремий обліковий запис PostgreSQL із `CREATEDB` і `CREATEROLE`, яким застосунок створює, відновлює й видаляє бази та ролі організацій; порожньо — обліковий запис `ConnectionStrings:Database` (тоді права потрібні йому) |
| `Spa:Root` | Каталог зібраного React-клієнта (`ClientApp`; у Development — `../ODC.Client/dist`), який роздається з кореня сайту |
| `Seed:*` | Назва, скорочена назва й код першої організації (`OrganizationName`, `OrganizationShortName`, `OrganizationCode`), перший адміністратор, демо-дані |
| `Storage:PrivateRoot` | Каталог приватних файлів (не всередині `wwwroot`): `orgs/{id}` — файли кожної організації, `platform` — звернення й зображення; усі зашифровані |
| `Organizations:*` | Бази організацій: `SeparateRoles` (`true`: власні ролі PostgreSQL для кожної бази), `MigrationParallelism` (4 бази одночасно під час запуску), `MaxPoolSize` (10: найбільший пул з'єднань однієї бази на кожному сервері застосунку), `Servers` (1: скільки серверів застосунку працюють з тими самими базами; роль `_app` отримує ліміт `MaxPoolSize × Servers + 2` з'єднань, застосовується під час кожного запуску; сума за всіма базами має лишатися нижчою за `max_connections` PostgreSQL), `MigrationTimeoutSeconds` (600: найдовша команда міграції, а також створення, видалення й перейменування бази), `PostgresTools` (каталог `pg_dump`/`pg_restore`, порожньо — системний `PATH`), `BackupRoot` (`App_Data/backups`) |
| `Email:*` | Пошта (SMTP, MailKit): `Host`, `Port` (587), `Security` (`StartTls` / `SslOnConnect` / `None`), `UserName`, `Password` (лише в user-secrets або змінних середовища), `FromAddress`, `FromName` («КОД»), `SiteUrl` — адреса кабінету для посилань у листах, `PickupDirectory` — каталог для листів-файлів `.eml` замість SMTP (розробка й тести). Без `Host` і `FromAddress` (або `PickupDirectory`) листи не надсилаються, а активація недоступна. Черга листів — таблиця `email_outbox` майстер-бази (лист зашифровано Data Protection): перезапуск чи недоступний поштовий сервер нічого не губить, невдалу спробу повторено через дедалі довшу паузу до 10 разів, лист, який сервер остаточно відхилив, відкинуто, а той, що вичерпав спроби, лишається тиждень для перевірки (`failed_at`, `last_error` без адрес). Лист записується в таблицю ще до відповіді запиту (запрошення й код активації — в тому самому збереженні, що й зміна), тож відповідь «надіслано» означає, що лист уже в черзі |
| `Notifications:Retention:*` | Скільки зберігаються сповіщення: `ReadDays` (180 — днів після прочитання), `UnreadDays` (365 — днів після останньої події непрочитаного; не менше за `ReadDays`); 0 — зберігати завжди. Старші видаляє фонова служба кожні 6 годин у кожній готовій організації; сповіщення лише вказує на подію (документ, чат, звернення мають власну історію), тож з ним нічого не губиться |
| `Signing:TrustList:*` | Джерело переліку надавачів і CA-сертифікатів, період оновлення (`RefreshInterval`, 0 — вимкнути), кеш (`App_Data/eusign`) |
| `Signing:AllowedHosts`, `Signing:AllowedPorts` | Додаткові хости й порти проксі (OCSP/TSP з розширень сертифікатів) понад сервери з переліку |
| `Signing:Iit:*` | Серверна перевірка національних алгоритмів: `Enabled`, `LibraryPath` (тека бібліотеки ІІТ), `StorePath` (`App_Data/iit`). Підпис, який сервер не може перевірити, відхиляється завжди, у будь-якому середовищі |
| `Signing:SignedFiles:*` | Місце для файлів, підписаних інструментом «Підписання файлів»: `PersonQuotaMegabytes` (500, на людину в організації), `OrganizationQuotaMegabytes` (20480), `MaxFilesMegabytes` (60, файли одного підпису разом; не більше 200) |
| `Signing:CheckRevocation`, `Signing:AdditionalTrustAnchors` | Перевірка відкликання сертифікатів підписувачів (OCSP/CRL, типово увімкнено) і додаткові довірені CA (PEM/DER-файли, напр. тестовий ЦСК); поза Development вимкнена перевірка або додаткові CA зупиняють старт |
| `Authentication:Session:*` | `IdleTimeout` (1 год без активності) і `AbsoluteLifetime` (12 год від входу) — строк родини refresh-токенів |
| `Authentication:Jwt:*` | `SigningKeyPath` / `SigningKeyPassword` (PEM-ключ ES256), `AccessTokenLifetime` (5 хв), `RefreshTokenReuseInterval` (30 с), `TwoFactorTokenLifetime` (10 хв), `ClockSkew` (30 с), `Issuer`, `Audience` |
| `Authentication:Activation:*` | `CodeLifetime` (10 хв), `PasswordStepLifetime` (15 хв), `MaxFailedAttempts` (5), `ResendInterval` (60 с), `MaxCodesPerHour` (5), `MinimumRequestDuration` (0,5 с) |
| `Authentication:Passwords:*` | Максимальна довжина пароля, перевірка за базою витоків |
| `DataProtection:CertificatePath`, `DataProtection:CertificatePassword` | PFX-сертифікат для шифрування ключів Data Protection (обов'язковий у Production на будь-якій ОС; в інших середовищах на Windows без нього — DPAPI) |
| `DataProtection:PreviousCertificates` | Попередні сертифікати (`[{ "Path": …, "Password": … }]`): ключі, зашифровані ними, лишаються читабельними під час заміни сертифіката |
| `RateLimits:*` | Ліміти запитів: `Account` (POST до `/api/v1/auth` і `/api/v1/profile` з однієї адреси за хвилину, 20), `Api` (запити до API однієї людини за хвилину, 300), `Activation` (запити активації з адреси за 10 хв, 30), `PeopleSearch` (пошук людей інших організацій за хвилину, 60), `EuSignProxy` (запити до проксі КЕП за хвилину, 240) |
| `Security:Hsts:IncludeSubDomains`, `Security:Hsts:Preload` | HSTS для піддоменів і список preload (лише коли весь домен ваш; типово вимкнено) |
| `AllowedHosts` | Імена хоста, на які відповідає сервер (типово `localhost`; у Production — ім'я кабінету, напр. `odc.example.gov.ua`) |
| `ReverseProxy:KnownProxies`, `ReverseProxy:KnownNetworks` | Довірені reverse proxy (IP / CIDR) для `X-Forwarded-*` |
| `Serilog:MinimumLevel` | Рівні логування (загальний і `Override` для просторів імен) |
| `Logs:FilePath`, `Logs:RetainedFiles` | Файл логу (`App_Data/logs/odc-.log`, новий щодня — `odc-20261026.log`) і скільки файлів зберігати (31) |
| `Logs:DatabaseTable`, `Logs:DatabaseMinimumLevel`, `Logs:DatabaseRetentionDays` | Таблиця логів у БД (`logs`, створюється автоматично; порожньо — без логу в БД), найнижчий рівень, що туди пишеться (`Warning`), і скільки днів зберігати записи (90) |
| `ConnectionStrings:Logs` | Окрема база для таблиці логів (рекомендовано в Production: лог не потрапляє в копії майстер-бази); порожньо — майстер-база |

## Логи

Serilog пише події в три місця: **консоль**, **файл** `App_Data/logs/odc-YYYYMMDD.log` (ротація раз на добу, зберігається 31 файл) і **таблицю `logs`** (лише попередження й помилки, `Logs:DatabaseMinimumLevel`; в окремій базі `ConnectionStrings:Logs`, інакше в майстер-базі; час, рівень, повідомлення, шаблон, виняток, властивості в `jsonb`; записи старші за 90 днів видаляються). Адрес електронної пошти в логах немає: невідома адреса при вході записується в аудит лише як короткий хеш. На кожен HTTP-запит — один рядок із методом, шляхом, статусом, тривалістю, IP та користувачем: API — Information, статичні файли, зображення й з’єднання SignalR — Debug, запити довші за 3 с — Warning, помилки — Error. Помилки запуску потрапляють у консоль ще до побудови хоста. Кожна команда й запит застосунку пишуть ще й свій рядок (категорія `ODC.Platform.Messaging`): усе, що записано під час запиту, несе його назву, вид (команда чи запит), користувача й організацію; на рівні Debug — безпечні значення запиту (ідентифікатори, числа, прапорці, розміри списків, але не текст — у ньому може бути пароль чи особисті дані); далі наслідок: команда — Information, запит — Debug, невдача — з кодом помилки (відмова, ліміт чи недоступна служба — Warning), довше за секунду — Warning.
