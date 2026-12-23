> Додаток до [основного звіту](../2026-12-22-security-audit.md). Де вони розходяться, чинний основний звіт: рівні й висновки там узгоджено, а повний доступ системного адміністратора визнано задуманою логікою.

# 09. Архітектура, ланцюг постачання, конфігурація, розгортання, експлуатація

Аудит лише читанням коду, документації й налаштувань CI на гілці `KOD/full-refactoring`. Нічого не запускалося: ні збірка,
ні тести, ні сервер, ні база. Шляхи — від кореня репозиторію.

**Підсумок.** Критичних і високих знахідок у цій області немає. Обійти конвеєр команд, межу модулів чи захищену групу
API в коді не вдалося. Слабкі місця — не в застосунку, а навколо нього: як збирається й потрапляє на сервер випуск
(OPS-01), чи зашифровано й перевірено з'єднання з PostgreSQL (OPS-02), наскільки повні зразки systemd і nginx
(OPS-04, OPS-05), хто й що робить за тривогою (OPS-08).

## Знахідки

### OPS-01. Випуск збирають руками, без SBOM, підпису й походження

- **Рівень:** Medium. Хто: той, хто захопив машину збірки, обліковий запис адміністратора чи пакет, що виконує код під
  час збірки. Умова: доступ до місця, де роблять `dotnet publish`. Наслідок: підмінений сервер (він тримає всі ключі)
  або клієнт (він читає ключ КЕП), і помітити це нічим.
- **Статус:** CONFIRMED.
- **Де:** `docs/DEPLOYMENT.md:63` (`dotnet publish src/ODC.Web -c Release -r linux-x64 -o /opt/odc` — одразу в робочу
  теку); `.github/workflows/ci.yml` не має ні випуску, ні `attest`, ні SBOM (пошук по файлу — жодного збігу);
  `CONTRIBUTING.md:115` визначає випуск лише як тег `v*`.
- **Сценарій:**
  1. Адміністратор бере вихідний код і збирає на своїй машині або просто на сервері. Там виконуються цілі MSBuild
     пакетів, аналізатори й плагіни Vite.
  2. Скомпрометований пакет або зловмисник на цій машині змінює `ODC.Web.dll` чи файл у `ClientApp/assets`.
  3. CI перевіряв інші байти: те, що стоїть на сервері, з ним ніхто не порівнює. Маніфест ІІТ захищає лише файли ІІТ, а
     клієнт із зміненим вбудованим хешем обходить і його (це визнано в `docs/threat-model.md`, "Residual risks").
- **Стандарт:** OWASP Top 10 2025 A03 (SBOM, походження й підпис артефактів) і A08 (перевірка цілісності від збірки до
  розгортання); SLSA v1.1 — зараз Build L0; ASVS 5.0 15.1.2 (перелік компонентів, SBOM; L2); CICD-SEC-9; OpenSSF
  Scorecard: Signed-Releases, SBOM.
- **Виправлення:** окремий робочий процес `release.yml` на тег `v*`:

  ```yaml
  on: { push: { tags: ['v*'] } }
  permissions: { contents: read }
  jobs:
    build:
      runs-on: ubuntu-latest
      permissions: { contents: write, id-token: write, attestations: write }
      environment: release          # підтвердження власника
      steps:
        # checkout, setup-dotnet, setup-node — за SHA, без кешу
        - run: dotnet publish src/ODC.Web -c Release -r linux-x64 -o out
        - run: tar --sort=name --mtime=@0 -czf odc-${GITHUB_REF_NAME}.tar.gz -C out .
        # SBOM (CycloneDX або SPDX) для NuGet, npm і файлів ІІТ
        # actions/attest-build-provenance і атестація SBOM — за SHA
  ```

  На сервері — лише `gh attestation verify odc-v1.0.0.tar.gz --repo …`, розпакування в `/opt/odc/releases/v1.0.0`
  (власник root) і перемикання посилання. Атестації GitHub дають SLSA Build L2; для L3 потрібен спільний reusable
  workflow. Чи доступні атестації для приватного репозиторію на вашому тарифі, перевірте окремо. Якщо ні — підпис
  архіву ключем, що не лежить на машині збірки.
- **Тест, який це втримає:** у `release.yml` крок, що завантажує щойно опублікований архів і проганяє
  `gh attestation verify`; самоперевірка в `.github/**/*.test.mjs`, що `docs/DEPLOYMENT.md` не містить `dotnet publish … -o /opt/odc`.

### OPS-02. TLS до PostgreSQL не перевіряється й не описаний; `pg_dump` губить кореневий сертифікат

- **Рівень:** Medium, якщо база на іншому вузлі (кілька серверів застосунку документація підтримує:
  `Organizations:Servers`); Info, якщо PostgreSQL на тій самій машині. Хто: зловмисник у внутрішній мережі. Наслідок:
  читання й підміна запитів і відповідей бази.
- **Статус:** CONFIRMED (код і типові значення); сама атака не відтворювалась.
- **Де:**
  - `src/ODC.Web/Hosting/SettingsValidation.cs` — жодної перевірки `SslMode`; у `src` і `docs` немає жодної згадки
    `Root Certificate`, в документації немає й `SSL Mode`.
  - `src/ODC.Platform/Infrastructure/Tenancy/Databases/OrganizationBackups.cs:90` і `:466-503` — середовище `pg_dump` /
    `pg_restore` очищене, передається лише `PGSSLMODE`; `PGSSLROOTCERT` не передається й не успадковується.
  - `src/ODC.Platform/Infrastructure/Email/SmtpEmailSender.cs:665-667` — `Email:Security=None` дозволений і в
    Production, без попередження, хоча листи несуть коди активації.
  - `docs/DEPLOYMENT.md:59` — приклад колектора `http://otel-collector:4317`: логи й трасування відкритим текстом.
- **Сценарій:**
  1. Адміністратор пише рядок з'єднання з прикладів: `Host=db;Username=odc;…`. Npgsql бере `Prefer`: TLS за
     можливості, сертифікат не перевіряється.
  2. Зловмисник між вузлами відповідає сам або відмовляє в TLS. З'єднання встановлюється, застосунок і `/health/ready`
     мовчать. SCRAM не віддасть пароль прямо, але дані сеансу він читає й змінює.
  3. Уважний адміністратор ставить `SSL Mode=VerifyFull;Root Certificate=/etc/odc/db-ca.crt`. Застосунок працює, а
     `backup` падає: libpq шукає `~/.postgresql/root.crt`. Найпростіший «ремонт» — послабити режим для всього.
- **Стандарт:** ASVS 5.0 12.3.1 (усі з'єднання, зокрема з базами й моніторингом, шифровані без відкату; L2), 12.3.2
  (клієнт перевіряє сертифікат; L2); OWASP Top 10 2025 A02, A04. Документація PostgreSQL прямо каже, що `prefer` не
  радять для захищених розгортань.
- **Виправлення:**

  ```csharp
  // SettingsValidation: поза Development, для Database, Administration і Logs
  if (!IsLocal(builder.Host) && builder.SslMode != SslMode.VerifyFull)
      failures.Add($"ConnectionStrings:{name}: сервер бази на іншому вузлі потребує SSL Mode=VerifyFull.");
  // IsLocal: порожній, localhost, 127.0.0.0/8, ::1, шлях сокета Unix

  // OrganizationBackups.Start
  if (!string.IsNullOrEmpty(connection.RootCertificate))
      start.Environment["PGSSLROOTCERT"] = connection.RootCertificate;
  ```

  Якщо замість параметра використовують змінну `PGSSLROOTCERT`, додайте її в `InheritedVariables`. Так само відмовити в
  `Email:Security=None` для нелокального вузла. Для колектора поза машиною радити `https://`. У `docs/DEPLOYMENT.md` —
  розділ «TLS до PostgreSQL»: `ssl = on`, `hostssl … scram-sha-256` у `pg_hba.conf`, приклад рядка з'єднання.
- **Тест:** `SettingsValidationTests` — віддалений вузол без `VerifyFull` не запускається, локальний запускається;
  модульний тест на середовище процесу `pg_dump` з `Root Certificate`.

### OPS-03. Анонім може підробити рядки текстового логу

- **Рівень:** Low. Хто: будь-хто з мережі, один запит. Наслідок: фальшиві рядки у файлі логу й журналі systemd, що
  збивають розслідування. Журнал аудиту й таблиця `logs` не страждають: там окремі стовпці.
- **Статус:** CONFIRMED за кодом застосунку й бібліотек; живого запиту не робив.
- **Де:** `src/ODC.Web/Logging/LoggingExtensions.cs:34` (шаблон `{Message:lj}`) і `:209` (`{RequestPath}`);
  `src/ODC.Web/Hosting/ApiExceptionHandler.cs:101` (`Unhandled exception for {Path}`). Типовий формат — `Text`
  (`docs/DEPLOYMENT.md:58`).
- **Сценарій:**
  1. `GET /x%0A2026-12-22%2010:00:00%20[INF]%20Audit%20chain%20verified` (в останньому сегменті немає крапки, тож рядок
     пишеться на рівні Information: `LevelOf`, `LoggingExtensions.cs:324-353`).
  2. nginx зі зразка (`proxy_pass` без URI) передає адресу як є. Kestrel декодує `%0A`: `UrlDecoder` пропускає лише
     `%2F` і відхиляє лише нуль.
  3. Serilog.AspNetCore бере `Path` без очищення, а формат `l` пише рядок без лапок і екранування.
  4. У файлі з'являється окремий рядок, схожий на справжній.
- **Стандарт:** ASVS 5.0 16.4.1 (кодувати дані логу; L2); OWASP Top 10 2025 A09 (CWE-117); OWASP Logging Cheat Sheet.
- **Виправлення:** найпростіше — `Logs:FileFormat=Json` типово поза Development і для консолі теж (JSON екранує сам).
  Щоб лишити текст — очищувати в одному місці для всіх властивостей:

  ```csharp
  internal sealed class ControlCharacters : ILogEventEnricher
  {
      public void Enrich(LogEvent e, ILogEventPropertyFactory f)
      {
          foreach (var (name, value) in e.Properties.ToArray())
              if (value is ScalarValue { Value: string s } && s.Any(char.IsControl))
                  e.AddOrUpdateProperty(new LogEventProperty(name, new ScalarValue(Escape(s)))); // \n → \\n
      }
  }
  ```
- **Тест:** у `RequestLoggingTests` — запит на `/x%0Aforged` дає рівно один рядок у текстовому приймачі.

### OPS-04. Зразок systemd слабкий, прав на файли й секрети не описано

- **Рівень:** Low (захист у глибину). Хто: той, хто вже виконує код у процесі (найімовірніший шлях — нативний розбір
  підпису чи зображення), або локальний користувач сервера. Наслідок: ширший доступ після зламу; читання логів.
- **Статус:** CONFIRMED.
- **Де:** `docs/DEPLOYMENT.md:67-87`: лише `NoNewPrivileges`, `ProtectSystem=strict`, `ReadWritePaths`. Немає `UMask`,
  `PrivateTmp`, `ProtectHome`, `CapabilityBoundingSet`, `RestrictAddressFamilies`, `SystemCallFilter`, меж пам'яті. Немає
  слова про власника `/opt/odc` і права на `/etc/odc/secrets.env`, `*.pfx`, `jwt-signing-key.pem`. Секрети — через
  `EnvironmentFile`.
- **Сценарій:** типова маска системних юнітів — 0022, тож логи (IP, ідентифікатори людей) доступні для читання всім
  локальним користувачам. Якщо `/opt/odc` належить `odc`, то після перезапису файлів застосунку зловмисник переживе
  перезапуск, коли юніт запустять без `ProtectSystem` або з-під іншої команди.
- **Стандарт:** OWASP Top 10 2025 A02 (повторюване зміцнення кожного шару); ASVS 5.0 13.2.2 і 13.3.2 (найменші права),
  16.4.2 (доступ до логів), 15.2.5 (L3); systemd.exec: змінні середовища не призначені для секретів.
- **Виправлення:**

  ```ini
  UMask=0077
  PrivateTmp=true
  PrivateDevices=true
  ProtectHome=true
  ProtectKernelTunables=true
  ProtectKernelModules=true
  ProtectKernelLogs=true
  ProtectControlGroups=true
  ProtectClock=true
  ProtectHostname=true
  RestrictAddressFamilies=AF_INET AF_INET6 AF_UNIX
  RestrictNamespaces=true
  RestrictSUIDSGID=true
  LockPersonality=true
  CapabilityBoundingSet=
  SystemCallArchitectures=native
  SystemCallFilter=@system-service
  SystemCallErrorNumber=EPERM
  MemoryMax=…            # за розміром сервера
  # MemoryDenyWriteExecute НЕ вмикати: несумісний з JIT .NET
  ```

  Бібліотеку ІІТ, libvips і `pg_dump` з цим фільтром треба перевірити на справжньому сервері. Права: `/opt/odc` —
  `root:root` 0755; `/etc/odc` — `root:odc` 0750, файли 0640; теки даних — `odc:odc` 0700. Секрети краще через
  `LoadCredentialEncrypted=` і `AddKeyPerFile(Environment.GetEnvironmentVariable("CREDENTIALS_DIRECTORY"))`.
- **Тест:** зразки юніта й nginx винести в файли (`deploy/odc.service`), у CI — `systemd-analyze security --offline=true
  --threshold=…`; `Hosting/DataFolders` може попереджати про теку, доступну іншим (`UnixFileMode.OtherRead`).

### OPS-05. Зразок nginx не задає політику TLS і не обмежує анонімів

- **Рівень:** Low. Хто: анонім. Наслідок: версії TLS і шифри залежать від пакета ОС; потік запитів до сторінок і
  `/health/ready` доходить до застосунку (глобальний обмежувач діє лише на `/api`).
- **Статус:** CONFIRMED.
- **Де:** `docs/DEPLOYMENT.md:96-131` (немає `ssl_protocols`, `ssl_ecdh_curve`, `ssl_session_*`, `limit_req`,
  `limit_conn`, `location /health/`, сервера за замовчуванням); `src/ODC.Web/Hosting/WebServiceCollectionExtensions.cs:51`
  і `:216` (`GetNoLimiter` для всього поза `/api`).
- **Стандарт:** ASVS 5.0 12.1.1 (L1), 12.1.2 (L2), 13.4.5 (кінцеві точки моніторингу не назовні, якщо це не навмисно; L2);
  Mozilla SSL guidelines 6.0, профіль intermediate; OWASP Top 10 2025 A10 (ніщо не має бути безлімітним).
- **Виправлення:**

  ```nginx
  limit_req_zone  $binary_remote_addr zone=odc_req:10m rate=30r/s;
  limit_conn_zone $binary_remote_addr zone=odc_conn:10m;
  server { listen 443 ssl default_server; ssl_reject_handshake on; }
  server {
      ssl_protocols TLSv1.2 TLSv1.3;          # для закритого кабінету досить TLSv1.3
      ssl_ecdh_curve X25519MLKEM768:X25519:prime256v1:secp384r1;  # X25519MLKEM768 — з OpenSSL 3.5
      ssl_prefer_server_ciphers off;
      ssl_session_cache shared:odc:10m; ssl_session_tickets off; server_tokens off;
      # список шифрів TLS 1.2 — з генератора Mozilla (intermediate)
      limit_req zone=odc_req burst=100 nodelay; limit_conn odc_conn 50;
      location /health/ { allow 127.0.0.1; allow <моніторинг>; deny all; proxy_pass http://127.0.0.1:5000; proxy_set_header Host $host; }
  }
  server { listen 80; server_name odc.example.gov.ua; return 301 https://odc.example.gov.ua$request_uri; }
  ```

  Ліміти підібрати: організація за одним NAT має одну адресу.
- **Тест:** `nginx -t` на файлі зразка в CI; після розгортання — сканер TLS.

### OPS-06. Немає `nuget.config`: джерела пакетів залежать від машини

- **Рівень:** Low. Хто: зловмисник, що керує додатковим джерелом у налаштуваннях розробника або машини збірки. Умова:
  таке джерело є. Наслідок обмежений: `packages.lock.json` із хешами й `RestoreLockedMode` у CI не дадуть підмінити
  вже зафіксовану версію, тож ризик лишається під час оновлення пакетів і для інструментів.
- **Статус:** CONFIRMED (файлу в репозиторії немає; `dotnet-tools.json` фіксує версію, але не хеш).
- **Стандарт:** ASVS 5.0 15.2.4 (очікуване джерело, dependency confusion; L3); настанова Microsoft «Best practices for a
  secure software supply chain»: `nuget.config` у корені з `<clear />`.
- **Виправлення:** у корінь репозиторію:

  ```xml
  <configuration>
    <packageSources>
      <clear />
      <add key="nuget.org" value="https://api.nuget.org/v3/index.json" minPublishAgeHours="72" />
    </packageSources>
    <packageSourceMapping>
      <clear />
      <packageSource key="nuget.org"><package pattern="*" /></packageSource>
    </packageSourceMapping>
    <minPublishAgeExceptions />
  </configuration>
  ```

  `minPublishAgeHours` (NuGet 8.0, SDK 11.0.100) повторює вашу триденну затримку для `dotnet package add/update`;
  звичайний `restore` її не перевіряє. `signatureValidationMode=require` — необов'язково: сторінка Microsoft описує його
  для Windows, тож на Linux у CI спершу перевірте, що він діє.
- **Тест:** архітектурний тест: файл є, містить `<clear />` і одне джерело.

### OPS-07. Між комітами вразливості ніхто не шукає; для PostgreSQL немає нижньої межі виправлень

- **Рівень:** Low. Хто: зловмисник із відкритою вразливістю встановленої версії. Наслідок залежить від вразливості.
- **Статус:** CONFIRMED.
- **Де:**
  - `.github/workflows/ci.yml` не має `schedule:`; перевірки пакетів — рядки 220-223 і 311 — біжать лише на зміни.
    `CONTRIBUTING.md:107-108` просить увімкнути Dependabot alerts, це частково закриває прогалину, але перевірити
    налаштування репозиторію я не міг. За документацією GitHub, alerts не охоплюють дій, закріплених за SHA.
  - `.github/dependabot.yml` не має екосистеми `dotnet-sdk` (`global.json`); образ PostgreSQL у CI закріплений за
    дайджестом без оновлення.
  - `docs/DEPLOYMENT.md:24` вимагає PostgreSQL 16+, але не мінорної версії. 2026-11-12 вийшли 18.7, 17.12 і 16.16 з 52
    виправленими вразливостями, серед них CVE-2026-116314 (`pg_restore` виконує код з підготовленого архіву, 8.8).
  - Строків виправлення залежностей (скільки днів на критичну) в документації немає.
- **Спростування:** атака через `pg_restore` тут важка: копія зашифрована AES-GCM ключем організації й перевіряється
  повністю до відновлення. Інші вразливості сервера PostgreSQL це не закриває.
- **Стандарт:** ASVS 5.0 15.1.1 і 15.2.1 (строки оновлення; L1); OWASP Top 10 2025 A03 (регулярне сканування, підписка на
  бюлетені).
- **Виправлення:** щоденний робочий процес із `dotnet list … --vulnerable --include-transitive`, `pnpm audit` і
  CodeQL, що відкриває issue; `dotnet-sdk` і `docker` у Dependabot; у документації — «не старіше 16.16 / 17.12 / 18.7»
  і попередження запуску за номером сервера, як `Hosting/RuntimeVersion` робить для .NET; таблиця строків у
  `SECURITY.md`, напр. критичні 3 дні, високі 14, решта з наступним випуском.
- **Тест:** модульний тест на правило мінорних версій; самоперевірка наявності `schedule` у робочому процесі.

### OPS-08. Події безпеки записуються, але тривог і плану реагування немає

- **Рівень:** Low (операційна прогалина; за ваших вимог її слід закрити до першого випуску). Наслідок: злам
  помітять пізно й діятимуть навмання.
- **Статус:** CONFIRMED.
- **Де:** `docs/OBSERVABILITY.md:92-96` залишає панелі й тривоги операторові без переліку правил; пошук
  «інцидент / incident / alert» у `docs`, `README.md`, `SECURITY.md` не дає плану. `SECURITY.md:25-26` описує лише
  прийом повідомлень про вразливості.
- **Стандарт:** OWASP Top 10 2025 A09 (сценарії тривог, playbooks, план реагування); ASVS 5.0 16.4.3 (логи в окрему
  систему для виявлення й тривог; L2). Порядок державної авторизації також спитає про це.
- **Виправлення:** `docs/INCIDENT-RESPONSE.md` і готові правила. Мінімум тривог: `audit.chain-broken`; серія
  `auth.locked-out`; `signing.tax-number-taken`; повторне використання токена оновлення; дія адміністратора платформи в
  чужій організації; `storage.platform-key-*`; `/health/ready` не `Healthy` понад 5 хв; `odc.log.failures` > 0; сплеск
  403 і 429; зникнення логів. Мінімум сценаріїв: викрадено ключ JWT; викрадено PFX або майстер-базу; зламано
  адміністратора; підмінено клієнт; скомпрометовано залежність; повне відновлення з копій. Для кожного — як зупинити,
  що ротувати, що зберегти як доказ, кого повідомити.
- **Тест:** навчання раз на пів року; тест, що кожна назва події з правил існує в `AuditActions`.

### OPS-09. Перевірка налаштувань пропускає небезпечні, хоч і очевидні значення

- **Рівень:** Info. Потрібна помилка адміністратора; наслідок здебільшого — збої, не злам.
- **Статус:** CONFIRMED.
- **Де:** `src/ODC.Web/Hosting/SettingsValidation.cs` не дивиться на `AllowedHosts=*` і на поєднання
  `Organizations:Servers > 1` без `Authentication:Jwt:SigningKeyPath`. У другому випадку
  `src/ODC.Platform/Infrastructure/Identity/Tokens/JwtSigningKey.cs:112-145` мовчки створює на кожному сервері свій
  ключ: токен одного сервера інший відхиляє, і сеанс постійно ротується. Вимога є лише в `docs/DEPLOYMENT.md:21`.
- **Стандарт:** OWASP Top 10 2025 A02 (автоматична перевірка конфігурації).
- **Виправлення:** відмовляти в обох випадках поза Development.
- **Тест:** два випадки в `SettingsValidationTests`.

### OPS-10. Запит без атрибута дозволу конвеєр пропускає

- **Рівень:** Info. Сьогодні таких запитів немає: це тримає тест.
- **Статус:** CONFIRMED (поведінка); вразливого запиту не знайдено.
- **Де:** `src/ODC.Platform/Messaging/AuthorizationDecorator.cs:24-37`: немає `[RequirePermission]` — цикл порожній,
  обробник викликається. Відсутність і `[NoPermission]` під час роботи ніхто не помічає; страхує лише
  `ModuleArchitectureTests.Every_request_names_its_permission_or_says_why_it_needs_none`. Поруч
  `MessagingServiceCollectionExtensions.cs:49` реєструє й сам клас обробника, тож його можна впровадити в обхід
  декораторів. Пошук таких місць не знайшов.
- **Стандарт:** ASVS 5.0 16.5.3 (не відкриватися за збою); OWASP Top 10 2025 A10, A01 (deny by default).
- **Виправлення:** під час реєстрації кидати виняток, якщо запит не має жодного з двох атрибутів. Клас обробника
  реєструвати як keyed-сервіс із внутрішнім ключем конвеєра.
- **Тест:** тест реєстрації на запит без атрибутів; архітектурний — жоден конструктор не приймає клас `*Handler`.

### OPS-11. Дрібне зміцнення CI й клієнтських залежностей

- **Рівень:** Info.
- **Статус:** CONFIRMED.
- **Де й що:**
  - `ci.yml:29`, `:97-133` — середовище з `SIGNING_SAMPLES_KEY` дано всьому завданню, яке перед тим виконує
    сторонній код (`dotnet tool restore`, збірка з аналізаторами). У випадку tj-actions (CVE-2025-30066) секрети
    читали саме з пам'яті Runner Worker. Винесіть перевірку справжніх зразків в окреме завдання.
  - CodeQL аналізує лише C# і JavaScript/TypeScript. Додайте мову `actions` і набір `security-extended`.
    (`/.github/` у CODEOWNERS уже є.)
  - `src/ODC.Client/pnpm-workspace.yaml` — близько 70 винятків `minimumReleaseAgeExclude` за рішенням від 2026-12-20
    «прибрати з наступним оновленням». Триденний строк минає 2026-12-23: приберіть. Додайте
    `trustPolicy: no-downgrade` (типово вимкнено); `blockExoticSubdeps` і `strictDepBuilds` уже типово ввімкнені.
  - Закріпіть pnpm із хешем: `pnpm@12.30.1+sha512.…`.
- **Стандарт:** CICD-SEC-3, -4, -6; настанови GitHub «Secure use»; Scorecard: SAST, Pinned-Dependencies.
- **Тест:** самоперевірка в `.github/**/*.test.mjs`: завдання із секретом не має кроків збірки; список винятків порожній.

## Перевірено і добре

| Вимога | Джерело й розділ | Що робить код | Де | Висновок |
| --- | --- | --- | --- | --- |
| Відмова за замовчуванням на рівні HTTP | OWASP A01:2025 | fallback-політика вимагає автентифікації; анонімні адреси — точний перелік у тесті | `WebServiceCollectionExtensions.cs`; `tests/ODC.ArchitectureTests/Api/EndpointSecurityTests.cs` | добре |
| Жодна адреса не минає захищену групу | те саме | контролери лише через `MapApiControllers`; решта — хаб, health, статика, SPA | `WebApplicationExtensions.cs:73-90`; `ApiControllers.cs:82-87` | добре |
| Документація API не назовні | ASVS 13.4.5 | OpenAPI і Scalar лише в Development | `WebApplicationExtensions.cs:86-90` | добре |
| Загальні повідомлення про помилки | ASVS 16.5.1, 16.5.4 | problem details із кодом і `traceId`, без стеку; останній обробник винятків | `ApiExceptionHandler.cs` | добре |
| Порядок декораторів | — | Logging → Authorization → AuditScope → DomainEvents → обробник: відмова журналюється, події йдуть лише після успіху | `MessagingServiceCollectionExtensions.cs` | добре |
| Відмова без організації | ASVS 16.5.3 | контекст бази без організації кидає виняток (409) | `OrganizationContext.Require()` | добре |
| Хаб | — | `[Authorize]`, перевірка Origin, розрив після завершення строку токена, зміни лише через REST | `Realtime/LiveHub.cs`; `WebApplicationExtensions.cs:78` | добре |
| Атомарність між базами | Grzybek, outbox | outbox у тій самій транзакції; inbox; повторна доставка врахована | `Infrastructure/Outbox` | добре |
| Фонові служби переживають збій | OWASP A10:2025 | цикли ловлять винятки, пишуть у лог і йдуть далі | 12 із 13 служб мають `catch`; `SigningLibraryCheckService` — одноразова | добре |
| Небезпечні налаштування не запускаються | ASVS 13.4.2 | https, без демоданих, сертифікат Data Protection обов'язковий у Production | `SettingsValidation.cs`; `Infrastructure/DependencyInjection.cs` | добре, прогалини в OPS-02, OPS-09 |
| Версія середовища | бюлетень .NET від 2026-12-08 | поза Development відмова на .NET, старішому за 11.0.1; саме 11.0.1 закриває грудневі CVE | `Hosting/RuntimeVersion.cs`; `global.json` | добре |
| Дії закріплені за SHA | GitHub, Secure use | повні SHA в усіх `uses`; звірив із тегами офіційних репозиторіїв | `.github/workflows/*.yml` | добре |
| Права токена CI | GitHub; Scorecard Token-Permissions | `contents: read`; немає `pull_request_target`; `persist-credentials: false` | `ci.yml:9-10` | добре |
| Ін'єкції в скрипти CI | Scorecard Dangerous-Workflow | значення подій ідуть через `env` | `ci.yml` | добре |
| Зафіксовані залежності | ASVS 15.2.4; Scorecard | `packages.lock.json` із locked mode, `pnpm-lock.yaml` із `--frozen-lockfile`, без git- і tarball-залежностей | `Directory.Build.props`; `ci.yml:298` | добре |
| Скрипти встановлення npm | pnpm; досвід Shai-Hulud | жодному пакету не дозволено скрипт збірки; затримка 3 дні | `pnpm-workspace.yaml` | добре |
| Файли постачальника без вихідного коду | Scorecard Binary-Artifacts | маніфест SHA-256, походження, перевірка перед завантаженням | `src/ODC.Web/Native/iit/*`; `iit-provenance.yml` | добре для ситуації |
| Обмеження завантажувачів зображень | ASVS 15.2.2 | `BlockUntrusted`, перелік форматів, строк, черга на людину | `VipsImageProcessor.cs:109` | добре |
| Секрети не в командному рядку | ASVS 13.3.2 | `pg_dump` отримує пароль через чисте середовище | `OrganizationBackups.cs:466-503` | добре |
| Шифрування Data Protection | Microsoft, Data Protection | сертифікат, спільна база ключів, ім'я застосунку | `Infrastructure/DependencyInjection.cs` | добре |
| Кореляція й цілісність журналу | ASVS 16.2.1, 16.2.4, 16.4.2 | W3C trace усюди; журнал лише на додавання з HMAC-ланцюгом | `docs/OBSERVABILITY.md`; `Infrastructure/Auditing` | добре, вище типового |
| Заголовки проксі | ASVS 15.3.4 | один довірений проксі, `X-Forwarded-For` перезаписується | `docs/DEPLOYMENT.md:110`, `:136` | добре |

### Залежності: відомі вразливості

Для 49 головних пакетів (54 зафіксовані версії; прямі й важливі транзитивні) я взяв усі записи OSV за назвою й порівняв версії локально.
**Жодна використана версія не потрапляє в уражений діапазон.** Найсвіжіше, що варто знати:

| Компонент | Версія | Остання важлива вразливість | Стан |
| --- | --- | --- | --- |
| .NET / ASP.NET Core | 11.0.1 | випуск 2026-12-08: понад 20 CVE, зокрема RCE й DoS | виправлено |
| react-router | 8.5.5 | низка GHSA, виправлено в 8.5.1 | не вражає |
| pdfjs-dist | 6.5.438 | CVE-2026-16633, виконання JavaScript з PDF, виправлено в 6.2.108 | не вражає |
| libvips (NetVips.Native) | 8.18.8 | CVE-2026-70654 та інші, виправлено в 8.18.3 | не вражає; записів OSV для пакета NuGet немає, стежити вручну |
| MailKit / MimeKit | 5.1.1 | CVE-2026-41319 (STARTTLS), виправлено в 4.16.0 | не вражає |
| pnpm | 12.30.1 | GHSA-jg5c-8mvg-5wph (оприлюднено 2026-12-22), виправлено в 12.10.0 | не вражає |
| PostgreSQL | 16+ за документацією | 18.7 / 17.12 / 16.16 | залежить від сервера: OPS-07 |

### Судження про архітектуру

**Що добре.** Вибір модульного моноліту правильний. Фаулер радить починати з моноліту, бо межі рідко вгадують одразу;
Basecamp і Shopify тримають так великі продукти, GitHub розгортає моноліт до 20 разів на день. Тут межі перевіряє збірка:
окремі складання, контракти, архітектурні тести — це те, до чого Shopify ішов роками через Packwerk. Інтеграція —
за Гжибеком: прямий виклик контракту для відповіді зараз, події з outbox для наслідків. Окрема база на організацію сильніша
за типовий `tenant_id`: забутий фільтр не відкриває чужих даних. Порівняння з eShop недоречне: це демонстрація на сервісах,
не взірець для такого продукту.

**Що надскладно.** Близько 107 тис. рядків C# у `src`, а робоча настанова `CLAUDE.md` — 192 КБ. Кандидати на спрощення:
- порядок подій у пакетах outbox (`goes_first`, відкладання): потрібен одній події `GuestsAdmitted`;
- класифікація відмов SMTP з десятками гілок: локальний Postfix як ретранслятор узяв би повтори й паузи на себе;
- дві незалежні реалізації розбору PDF (сервер і браузер), що мусять збігатися;
- власні перевірки міграцій, директив C# і IL складань — дорожчі за ризик, поки немає підписаного випуску (OPS-01);
- відновлення після обриву в кожному кроці життя організації: виправдане, але тримається на блокуваннях, які легко зламати.

**Який ризик несе сама складність.** Перший — людина: одна особа пише, перевіряє й випускає (A03:2025 називає брак
розподілу обов'язків ознакою вразливості). DHH міряє моноліт тим, чи вміщується він у голові однієї людини; цей уже на
межі. Другий — правила живуть у тексті: те, що не тримає тест, наступний розробник порушить. Третій — чим більше
самописного розбору (PDF, XAdES, cross-reference), тим більше поверхні. Порада: спершу закрити OPS-01, OPS-02, OPS-08,
а нових захисних механізмів не додавати без сценарію атаки.

### Кілька серверів: що ламається

| Стан у пам'яті одного сервера | Наслідок на кількох серверах | Чи визнано |
| --- | --- | --- |
| Паузи входу за джерелом, ліміти запитів | ліміт множиться на кількість серверів; межі за адресою й обліковим записом лишаються спільними в базі | так, `threat-model.md` |
| SignalR без backplane | живі події губляться; потрібні Redis і прив'язка сеансу | так |
| `AccessCache`, `OrganizationRegistry` (1 хв) | забраний дозвіл або призупинення діють на іншому сервері із затримкою до хвилини, і для змін теж | **ні: додати до залишкових ризиків** |
| `OrganizationSchema` (помилка, відкладено) | сервери по-різному бачать готовність організації | частково |
| Черги зображень, PDF, XAdES, ретранслятор | межі на сервер, не на систему | так, за задумом |
| Згенерований ключ JWT | токени не взаємні | лише в документації: OPS-09 |
| Файли `Storage:PrivateRoot` | потрібне спільне сховище | для копій описано й перевіряється (`BackupRootShared`), для самих файлів вимоги в `docs` не знайдено |

Єдині точки відмови: сервер PostgreSQL (усі бази разом), файлове сховище, PFX-сертифікат, одна людина. Поступове оновлення
свідомо не підтримується, тож кожне виправлення безпеки — це простій.

### Якщо кабінетом користуватиметься державний орган (огляд)

- Діє модель «авторизації з безпеки» замість КСЗІ: закон № 4336-IX від 27.03.2025 і постанова КМУ № 712 від 18.06.2025
  (порядок авторизації та порядок розроблення профілів безпеки). Уряд прямо пише, що КСЗІ втратила актуальність; за перше
  півріччя 2026 року авторизовано 485 систем.
- Рішення про авторизацію ухвалює **власник системи** (установа), не розробник. Він надсилає авторизаційний лист до
  Адміністрації Держспецзв'язку; рішення про внесення до переліку — до 10 днів.
- Основа — цільовий профіль безпеки, складений з базового з урахуванням ризиків. Підхід спирається на стандарти NIST.
- Що підготувати вам як постачальникові: опис системи й меж; модель загроз (уже є); таблиця «захід профілю → де виконано»;
  SBOM і підписаний випуск (OPS-01); план реагування (OPS-08); порядок оновлень (OPS-07); настанова зі зміцнення (OPS-02,
  OPS-04, OPS-05); докази тестування; умови використання бібліотеки ІІТ.
- Юридичних висновків цей розділ не дає: точний перелік заходів і вимоги до хмари й криптозасобів треба взяти з чинних
  текстів і узгодити з Держспецзв'язку.

## Прийняті ризики, які варто переглянути

1. **`/health/ready` публічний і без ліміту (R5-N06).** Рішення ухвалювали, коли проба лише перевіряла базу. Тепер кожен
   анонімний запит ще читає стан журналів (групування по `audit_entries`) і рахує мертві листи
   (`DatabaseHealthCheck.cs:35-63`, `AuditTrails.cs:58-66`). Microsoft попереджає, що перевірки біжать на кожен запит, і
   радить лише дешевий запит; ASVS 13.4.5 просить не відкривати моніторинг без потреби. Пул майстер-бази — 30 з'єднань, тож
   потік проб змагається зі входом. Дешеве виправлення: тримати результат 5–10 с, як `SigningHealthCheck` тримає хвилину, і
   закрити `/health/` в nginx (OPS-05).
2. **Нативний розбір чужих даних у головному процесі** (`docs/ARCHITECTURE.md`, розділ 9). Бібліотека ІІТ і libvips
   читають файли користувачів у процесі, що тримає ключі всіх організацій. libvips лише за 2026 рік мав кілька
   переповнень купи. Майстер-ключ у пам'яті перетворює одну таку помилку на повний злам. ASVS 15.2.5 (L3) просить ізоляції.
   Пропозиція: окремий процес `odc-worker` через сокет Unix, під іншим користувачем, без мережі, секретів і бази.
3. **Облікові дані власника й адміністрування баз у вебпроцесі.** Ролі `<master>_app` захищають від SQL-ін'єкції, але не від
   виконання коду: поруч у пам'яті рядки власника й облікового запису з `CREATEDB` і `CREATEROLE`. ASVS 13.2.2 (L2).
   Пропозиція: створення організацій, міграції й видалення — в окремій службі, яку вебпроцес просить через таблицю завдань.
4. **Жодного обов'язкового погодження, поки власник один (R7-W05).** Для коду, що читає ключі КЕП, цього замало:
   A03:2025 і Scorecard Code-Review. Мінімум до першого випуску — друга людина хоча б для шляхів із CODEOWNERS.
5. **Ліміти в пам'яті сервера.** Для одного сервера прийнятно. Перед другим — спільне сховище або `ip_hash`.

## Не перевірено

- Налаштування репозиторію GitHub (захист гілок, Dependabot alerts, secret scanning, середовище): бачив лише вимоги в
  `CONTRIBUTING.md`.
- Живий сервер: TLS, права файлів, межі systemd. Чи працюють ІІТ і libvips із запропонованим `SystemCallFilter`.
- OPS-03 живим запитом: спроба перевірити форматер окремо зависла, її зупинено. Висновок — із коду бібліотек.
- Яка саме мінорна версія PostgreSQL в образі CI за дайджестом.
- Решта транзитивних пакетів поза 49 перевіреними; їх охоплює `dotnet list --vulnerable` і `pnpm audit` у CI, яких я не
  запускав.
- `signatureValidationMode=require` у `dotnet` на Linux; доступність атестацій для вашого тарифу GitHub.
- Повні тексти постанови № 712, профілів і НД ТЗІ: прочитано сторінки уряду, не додатки.
- NIST SP 800-218: відкрилася лише анотація, PDF не розібрався, тому номерів практик як доказу не наводжу. NIST SP 800-190 і
  800-204 не читав: контейнерів і мікросервісів тут немає. CIS Benchmarks не читав.

## Джерела

1. .NET and .NET Framework December 2026 servicing — https://devblogs.microsoft.com/dotnet/dotnet-and-dotnet-framework-december-2026-servicing-updates/ — прочитано — перелік CVE, 11.0.1.
2. PostgreSQL 18.7, 17.12, 16.16 … — https://www.postgresql.org/about/news/postgresql-1871712161615201425-19-rc-2-3442/ — прочитано — CVE і кроки після оновлення.
3. CVE-2026-116314 — https://www.postgresql.org/support/security/CVE-2026-116314/ — прочитано — умови атаки через `pg_restore`.
4. .NET 11 security changes — https://helpnetsecurity.com/2026/11/12/net-11-security-changes — прочитано — вік пакетів NuGet.
5. OWASP Top 10 2025 — https://top10.owasp.org/2025 — прочитано — назви категорій.
6. A02:2025 — https://top10.owasp.org/2025/A02_2025-Security_Misconfiguration — прочитано — зміцнення й перевірка конфігурації.
7. A03:2025 — https://top10.owasp.org/2025/A03_2025-Software_Supply_Chain_Failures — прочитано — SBOM, підпис, розподіл обов'язків.
8. A08:2025 — https://top10.owasp.org/2025/A08_2025-Software_or_Data_Integrity_Failures — прочитано — цілісність артефактів.
9. A09:2025 — https://top10.owasp.org/2025/A09_2025-Security_Logging_and_Alerting_Failures — прочитано — тривоги, ін'єкція в лог.
10. A10:2025 — https://top10.owasp.org/2025/A10_2025-Mishandling_of_Exceptional_Conditions — прочитано — відмова закрито, ліміти.
11. ASVS 5.0 V12 — https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x21-V12-Secure-Communication.md — прочитано — TLS.
12. ASVS 5.0 V13 — https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x22-V13-Configuration.md — прочитано — конфігурація.
13. ASVS 5.0 V15 — https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x24-V15-Secure-Coding-and-Architecture.md — прочитано — компоненти, ізоляція.
14. ASVS 5.0 V16 — https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x25-V16-Security-Logging-and-Error-Handling.md — прочитано — логування.
15. OWASP Logging Cheat Sheet — https://cheatsheetseries.owasp.org/cheatsheets/Logging_Cheat_Sheet.html — прочитано — CR/LF, структурований формат.
16. OWASP Top 10 CI/CD Security Risks — https://owasp.org/www-project-top-10-ci-cd-security-risks/ — прочитано — перелік ризиків.
17. GitHub Actions, Secure use — https://docs.github.com/en/actions/reference/security/secure-use — прочитано — SHA, права, обмеження alerts.
18. GitHub, Artifact attestations — https://docs.github.com/en/actions/concepts/security/artifact-attestations — прочитано — рівень SLSA, перевірка.
19. Dependabot, supported ecosystems — https://docs.github.com/en/code-security/dependabot/ecosystems-supported-by-dependabot/supported-ecosystems-and-repositories — прочитано частково — `dotnet-sdk`, `docker`.
20. CodeQL for GitHub Actions — https://codeql.github.com/docs/codeql-language-guides/codeql-for-actions/ — прочитано — мова підтримується.
21. SLSA v1.1, Build levels — https://slsa.dev/spec/v1.1/levels — прочитано — вимоги L0–L3.
22. OpenSSF Scorecard checks — https://github.com/ossf/scorecard/blob/main/docs/checks.md — прочитано — перелік перевірок.
23. NIST SP 800-218 — https://csrc.nist.gov/pubs/sp/800/218/final — прочитано лише анотацію — призначення SSDF.
24. tj-actions/changed-files, CVE-2025-30066 — https://github.com/advisories/GHSA-mrrh-fwg8-r2c3 — прочитано — секрети з пам'яті Runner.
25. CISA, npm / Shai-Hulud — https://www.cisa.gov/news-events/alerts/2025/09/23/widespread-supply-chain-compromise-impacting-npm-ecosystem — прочитано — дії проти хробаків npm.
26. pnpm, Supply chain security — https://pnpm.io/supply-chain-security — прочитано — рекомендовані налаштування.
27. pnpm, Dependency resolution settings — https://pnpm.io/settings/dependency-resolution — прочитано — типові значення.
28. pnpm GHSA-jg5c-8mvg-5wph — https://github.com/pnpm/pnpm/security/advisories/GHSA-jg5c-8mvg-5wph — прочитано — уражені версії.
29. NuGet, Security best practices — https://learn.microsoft.com/en-us/nuget/concepts/security-best-practices — прочитано — `nuget.config` із `<clear />`.
30. NuGet, Auditing packages — https://learn.microsoft.com/en-us/nuget/concepts/auditing-packages — прочитано — NuGetAudit, окремий конвеєр.
31. NuGet, Minimum package publish age — https://learn.microsoft.com/en-us/nuget/consume-packages/minimum-package-publish-age — прочитано — `minPublishAgeHours`.
32. NuGet, Package trust boundaries — https://learn.microsoft.com/en-us/nuget/consume-packages/installing-signed-packages — прочитано — режим `require`.
33. OSV API — https://api.osv.dev/v1/query — прочитано — записи про 49 пакетів.
34. Npgsql, Security — https://www.npgsql.org/doc/security.html — прочитано — типовий режим `Prefer`.
35. PostgreSQL 18, libpq SSL — https://www.postgresql.org/docs/18/libpq-ssl.html — прочитано — `PGSSLROOTCERT`, слабкість `prefer`.
36. Mozilla SSL guidelines (JSON) — https://ssl-config.mozilla.org/guidelines/latest.json — прочитано — версії й криві.
37. systemd.exec — https://www.freedesktop.org/software/systemd/man/latest/systemd.exec.html — прочитано частково — маска, фільтри, секрети.
38. nginx, ngx_http_proxy_module — https://nginx.org/en/docs/http/ngx_http_proxy_module.html — прочитано — форма URI без шляху в `proxy_pass`.
39. ASP.NET Core, Health checks — https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/health-checks — прочитано — вартість проб.
40. ASP.NET Core, SignalR scale — https://learn.microsoft.com/en-us/aspnet/core/signalr/scale — прочитано — backplane, прив'язка сеансу.
41. ASP.NET Core, Data Protection — https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/overview — прочитано — спільні ключі, наслідок RCE.
42. Serilog.AspNetCore, RequestLoggingMiddleware — https://raw.githubusercontent.com/serilog/serilog-aspnetcore/dev/src/Serilog.AspNetCore/AspNetCore/RequestLoggingMiddleware.cs — прочитано — шлях без очищення.
43. Serilog, MessageTemplateRenderer (v4.4.0) — https://raw.githubusercontent.com/serilog/serilog/v4.4.0/src/Serilog/Rendering/MessageTemplateRenderer.cs — прочитано — формат `l` пише рядок як є.
44. ASP.NET Core, UrlDecoder (v11.0.1) — https://raw.githubusercontent.com/dotnet/aspnetcore/v11.0.1/src/Shared/UrlDecoder/UrlDecoder.cs — прочитано — що не декодується.
45. .NET Worker services — https://learn.microsoft.com/en-us/dotnet/core/extensions/workers — прочитано — життєвий цикл фонових служб.
46. Fowler, MonolithFirst — https://martinfowler.com/bliki/MonolithFirst.html — прочитано — починати з моноліту.
47. Shopify, monolith — https://shopify.engineering/shopify-monolith — прочитано — межі й Packwerk.
48. Basecamp, The Majestic Monolith — https://signalvnoise.com/svn3/the-majestic-monolith/ — прочитано — малі команди.
49. GitHub, Ruby and Rails — https://blog.github.com/engineering/architecture-optimization/building-github-with-ruby-and-rails/ — прочитано — розгортання й щотижневі оновлення.
50. Grzybek, Integration styles — https://www.kamilgrzybek.com/blog/posts/modular-monolith-integration-styles — прочитано — виклик чи події.
51. Jovanović, What is a modular monolith — https://www.milanjovanovic.tech/blog/what-is-a-modular-monolith — прочитано — межі й дані.
52. dotnet/eShop — https://github.com/dotnet/eShop — прочитано — демонстрація, не для продакшну.
53. Постанова КМУ № 712 — https://www.kmu.gov.ua/npas/deiaki-pytannia-zakhystu-informatsiinykh-elektronnykh-komunikatsiinykh-informatsiino-s712180625 — прочитано без додатків — нові порядки.
54. Методичні рекомендації щодо цільового профілю — https://www.kmu.gov.ua/news/derzhspetszviazku-skhvalyla-metodychni-rekomendatsii-z-formuvannia-tsilovoho-profiliu-bezpeky-informatsii-nastupnyi-krok-do-novoi-modeli-deklaruvannia-vidpovidnosti-system-zakhystu — прочитано — роль власника.
55. 485 систем авторизовано — https://www.kmu.gov.ua/news/485-informatsiinykh-system-v-ukraini-avtoryzovani-u-pershomu-pivrichchi-2026-roku — прочитано — заміна КСЗІ, 10 днів.
56. React Router, вразливості — https://netlify.com/changelog/2026-11-18-react-router-security-vulnerabilities — лише в пошуку — 8.5.1.
57. CVE-2026-16633 — https://advisories.gitlab.com/npm/pdfjs-dist/CVE-2026-16633/ — лише в пошуку — 6.2.108.
58. CVE-2026-70654, libvips — https://nvd.nist.gov/vuln/detail/CVE-2026-70654 — лише в пошуку — 8.18.3.
59. CVE-2026-41319, MailKit — https://nvd.nist.gov/vuln/detail/CVE-2026-41319 — лише в пошуку — 4.16.0.
60. Порядок розроблення профілів і авторизації — https://www.kmu.gov.ua/news/uriad-zatverdyv-poriadok-rozrobky-ta-zatverdzhennia-profiliv-bezpeky-informatsiinykh-ta-inshykh-system-a-takozh-poriadok-avtoryzatsii-z-bezpeky — лише в пошуку — ієрархія профілів.
