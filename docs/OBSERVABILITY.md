# Логи, журнал аудиту й OpenTelemetry

Аудит логування й журналу аудиту КОД за практиками великих компаній і стандартами (2026-12-22) і що з нього зроблено.
Мета — щоб за повідомленням людини («у мене помилка») можна було за хвилину знайти її запит у кожному джерелі: у лозі,
у журналі аудиту, у трасуванні й метриках.

## Як знайти запит

У кожного запиту є ідентифікатор трасування W3C — 32 шістнадцяткові цифри (`4bf92f3577b34da6a3ce929d0e0e4736`). Він є:

- у кожному рядку логу: у текстовому файлі після назви джерела, у JSON-файлі (`Logs:FileFormat=Json`) як `@tr`, у таблиці
  `logs` у стовпці `trace_id` (з індексом; `span_id` поруч);
- у кожному записі журналу аудиту, який запит залишив (`audit_entries.trace_id`, разом з `user_agent`);
- у кожній відповіді API з помилкою як `traceId` (RFC 9457); клієнт після повідомлення про помилку сервера (5xx) показує
  його як «Код запиту для підтримки»;
- у трасуванні й логах колектора OpenTelemetry, якщо його налаштовано;
- у полі `trace_id` в OpenSearch, якщо журнали йдуть туди («Журнали в OpenSearch» нижче).

Коли кабінет працює кількома процесами, ідентифікатор той самий у всіх. Подія outbox зберігає трасування запиту
(`outbox_messages.trace_parent`), тож доставка у воркері його продовжує; службі обробки файлів веб називає його в заголовку
`ODC-Trace-Id`, і вона пише його в `@tr` свого рядка (лише рівно 32 шістнадцяткові цифри, інше відкидає).

Тож підтримка, отримавши код від людини, шукає в таблиці `logs` (один процес без стеку; у стеку таблицю вимкнено, і той
самий код шукають у Dashboards):

```sql
SELECT timestamp, level, message, exception FROM logs WHERE trace_id = '4bf92f3577b34da6a3ce929d0e0e4736' ORDER BY timestamp;
```

а на сторінці «Журнал аудиту» вставляє код у пошук: знайдуться всі події цього запиту (кнопка «Усі події запиту»
на сторінці події робить те саме). Рядок запиту в лозі — «канонічний» (як у Stripe): метод, адреса,
статус, час, команда чи запит конвеєра, що його обробили, код помилки, кількість команд до бази та їхній час, маршрут,
організація, людина, IP і user agent — одного рядка досить, щоб зрозуміти, що сталося.

## Що знайдено й що зроблено

| # | Знахідка | Чому важливо | Зроблено |
| --- | --- | --- | --- |
| 1 | Лог, журнал аудиту й відповідь з помилкою не мали спільного ідентифікатора запиту | Підтримка не могла зв'язати скаргу людини з рядками логу й записами аудиту (OWASP Logging, NIST AU-3 «correlation») | Ідентифікатор трасування W3C у кожній події логу, кожному записі аудиту й кожній відповіді з помилкою; пошук журналу аудиту за ним |
| 2 | Рядок запиту не називав обробника, коду помилки, роботи з базою | Найшвидший шлях до причини — один «широкий» рядок на запит (Stripe, Honeycomb, Amazon Builders' Library) | Канонічний рядок: `Handler`, `ErrorCode`, `DbCommands`, `DbMilliseconds`, `Route`, `Organization`, `UserAgent` (`RequestStatistics`, `DatabaseCommandCounter`) |
| 3 | Не було розподіленого трасування й метрик | Без них не видно, де саме запит провів час, і немає сигналів для тривог (Google SRE «four golden signals») | OpenTelemetry: трасування (API, команди й запити конвеєра, доставки outbox, PostgreSQL, HttpClient), метрики ASP.NET Core / Kestrel / .NET / Npgsql / EF Core / Identity і власні `odc.*`, логи в OTLP через Serilog |
| 4 | Доставка подій outbox губила зв'язок із запитом, що їх породив | Помилку обробника неможливо було пов'язати з дією людини | `outbox_messages.trace_parent`: доставка продовжує трасування зміни (span `process <подія>` типу consumer, атрибути `messaging.*`); збережений контекст — віддалений батько, тож і за `TraceSamplingRatio` < 1 пізня доставка зміни, чиє трасування не потрапило у вибірку, має той самий ідентифікатор у логах і записах аудиту, хоча її span не записується (рев'ю R4-C06) |
| 5 | Файл логу — лише текст без властивостей | Збирачі логів (Loki, Elastic) мають розбирати текст; властивості з контексту губляться | `Logs:FileFormat=Json` (CLEF з усіма властивостями); у текстовому шаблоні — ідентифікатор трасування |
| 6 | Збій запису логу (база логу недоступна, колектор) був тихим | Лог зникає саме тоді, коли він потрібен (NIST AU-5 «response to audit logging process failures») | `SelfLog` → потік помилок, метрика `odc.log.failures`, `/health/ready` = Degraded на 15 хв (`LogSinkReports`, `LogSinkHealth`); збоєм не вважається лише звіт sink-а PostgreSQL про очищення за терміном зберігання («Deleted N log entries older than …», рівно в тій формі, у якій його пише пакет 4.4.0: інакше він після кожної пачки тримав Degraded без кінця), будь-який інший рядок — збій |
| 7 | Перегляд журналу аудиту не фіксувався | PCI DSS 10.2.1.3: доступ до журналів аудиту сам має бути в журналі | Подія `audit.viewed` (журнал, категорія, період, сторінка; ніколи — текст пошуку) у журналі платформи, а читання журналу однієї організації — ще й у журналі цієї організації, тож її аудитори бачать, хто його читав; у загальному списку прихована, видна в категорії «audit» |
| 8 | Запис аудиту не мав user agent | OWASP Logging Vocabulary / NIST AU-3: «звідки» — це не лише IP | `audit_entries.user_agent` (до 512 знаків) |
| 9 | Вхідний `traceparent` міг би задати будь-хто | Браузер чи зловмисник вибирав би ідентифікатори записів аудиту й примушував би вибірку (OTel security) | Вхідний контекст ігнорується (`Telemetry:TrustIncomingTraceContext=false`), назовні не передається нічого (`ClosedPropagator`), baggage не читається ніколи |
| 10 | Npgsql записує текст кожної команди в span | `CREATE/ALTER ROLE … PASSWORD` розкрили б паролі ролей у колекторі (OTel «handling sensitive data») | `SecretStatementRedactor` прибирає текст таких команд до експорту. Спан вихідного HTTP-запиту містить лише схему, хост і порт (`OutgoingAddressRedactor`): шлях перевірки пароля на витік містив би частину його гешу |
| 11 | Фонові служби опитують базу кожні кілька секунд | Тисячі кореневих span'ів без користі ховають запити й коштують грошей у бекенді | `ScopedSampler`: клієнтський span без батька не записується; фонова робота, варта уваги, відкриває свій span (доставка outbox) |
| 12 | Людина бачила лише «Сталася помилка на сервері» | Нічого не можна передати підтримці (RFC 9457, практика Stripe/GitHub з request id) | «Код запиту для підтримки» в повідомленні про помилку 5xx |
| 13 | Метрики могли б нести людину чи організацію | Висока кардинальність ламає сховища метрик (OTel naming, Grafana Loki labels) | Теги `odc.*` метрик — лише обмежені значення (тип запиту, результат, код помилки, тип події) |

Що вже було добре й лишилося як є: журнал аудиту лише доповнюється (тригер `audit_entries_append_only`, окремі ролі
застосунку без права змінювати й видаляти), кожна команда залишає запис зі змінами й маскуванням секретів, подвійний аудит
дій адміністратора платформи, `[LoggerMessage]` для логів, жодного тексту запиту (паролі, коди, персональні дані) в лозі —
лише безпечні значення (`RequestValues`), жодної адреси e-mail у лозі, коди помилок у кожній відповіді.

Код перевірки паперової копії стоїть у самій адресі (`/verify/…`, `/api/v1/verification/…`), тому рядок запиту, рядок помилки й
атрибути спанів (`url.path`, `http.target`, `http.url`) показують замість нього `***` (`SecretPaths`, `IncomingAddressRedactor`).
Зразок `deploy/nginx/odc.conf` маскує код у журналі доступу так само, без огляду на регістр, і не пише параметрів запиту; журнал
помилок nginx формату не має й пише весь рядок запиту ([DEPLOYMENT.md](DEPLOYMENT.md)). Коди, які нікуди не ведуть, лог лише рахує — рядок на
хвилину.

## Журнали в OpenSearch

Так працює стек у Docker ([STACK.md](STACK.md)). Один процес без стеку (systemd, `deploy/container`) лишається з файлом і таблицею
`logs`.

```
веб, воркер, обробка ─ файли CLEF, том на процес ─▶ Fluent Bit ─ TLS, odc_ingest ─▶ OpenSearch ◀─ odc_reader ─ Dashboards
проксі, RabbitMQ, Valkey, clamd ─ консоль через Docker ─▶ Fluent Bit                               (лише 127.0.0.1)
```

- **Файл — це буфер.** `Logs:FileFormat=Json` пише CLEF із шаблоном (`@mt`) і готовим текстом (`@m`). Fluent Bit лише читає файли.
  Кабінет не має до OpenSearch ні мережі, ні пароля й не помічає, що той не працює: після повернення Fluent Bit дочитує.
  Подія пропадає, лише якщо перерва довша за життя файлів, а для консолей інших контейнерів — якщо їхня черга перевищила
  256 МБ.
- **Індекси**: `odc-logs-app-РРРР.ММ.ДД` — веб, воркер, обробка, 31 день; `odc-logs-infra-РРРР.ММ.ДД` — проксі (журнал доступу),
  RabbitMQ, Valkey, clamd, 14 днів. Старі видаляє політика ISM; змінена політика діє на нові індекси.
- **Поля**: `@timestamp`, `service`, `level`, `message`, `message_template`, `exception`, `trace_id`, `span_id`, поля рядка запиту
  (`RequestMethod`, `RequestPath`, `StatusCode`, `Elapsed`, `Handler`, `ErrorCode`, `DbCommands`, `DbMilliseconds`, `Route`,
  `Organization`, `UserId`, `ClientIp`), решта — у `properties` (`properties.SourceContext`). `service` — звідки прийшов
  рядок, а не те, що каже сама подія, тож процес не може назватися іншим.
- **Облікові записи**: `odc_ingest` (Fluent Bit) лише додає, `odc_reader` (людина) лише читає; входу без пароля немає. Десять
  хибних паролів за п'ять хвилин закривають обліковий запис на п'ять хвилин, `odc_ingest` теж: файли тим часом чекають.
- **Пошук.** Dashboards слухає лише `127.0.0.1:5601` сервера, тож заходять через тунель SSH як `odc_reader`. Один раз створіть
  шаблон індексів `odc-logs-*` з полем часу `@timestamp`, далі в Discover:
  `trace_id : "4bf92f3577b34da6a3ce929d0e0e4736"`. Інші запити: `level : "Error" and service : "worker"`,
  `StatusCode >= 500`, `ErrorCode : "database_busy"`. Типово показано останні 15 хвилин — розширте період.

**Чого там немає.** Журналу аудиту: його цінність — у ланцюжку й тригері, а копія нічого не доводить. Логів PostgreSQL: у них
команди з даними. Журналу помилок nginx. Коди паперових копій і адреси e-mail маскуються ще до запису, а Fluent Bit
(`odc.lua`) маскує їх удруге в кожному текстовому полі. Це друга лінія, а не дозвіл писати в лог введене людиною.
`ClientIp`, `UserId` і user agent там **є**, і це персональні дані: пароль `odc_reader` дають лише названим людям.

**За чим стежити.** Готовність кабінету про цей шлях не знає (`LogSinkHealth` стежить за файлом). Перевіряйте в Discover, що
найновіший `@timestamp` кожного `service` — не старший за кілька хвилин. Fluent Bit відповідає в мережі `logs` на порту 2020:
`fluentbit_output_dropped_records_total` більше нуля — OpenSearch відмовив події назавжди; ріст
`fluentbit_output_retries_total` — він не приймає. Його `/api/v1/health` недоступного OpenSearch не показує.

Перевірено наживо 2026-12-26: події всіх трьох процесів приходять у `odc-logs-app-*`, проксі, RabbitMQ і Valkey — у
`odc-logs-infra-*`; пробні коди копій (і в іншому регістрі) та адресу пошти в шляху знайдено нуль разів; `odc_reader` не може
писати й видаляти, `odc_ingest` — читати й видаляти, без пароля не пускає. Dashboards (лише на 127.0.0.1:5601, кореневий розділ лише
для читання, не від root, близько 360 МБ) впускає `odc_reader` з його паролем і показує йому журнали; з хибним паролем — 401.
Перевіряли через його API, а згодом і в справжньому браузері (Edge під керуванням Playwright): вхід і події кабінету в Discover.

## Захист журналу аудиту від підробки

Права й тригер зупиняють застосунок, але не власника бази чи суперкористувача PostgreSQL. Тому кожен журнал (майстер-бази
й кожної організації) — **ланцюжок ключованих хешів** (NIST SP 800-53 AU-9(3), AU-10; як перевірка цілісності журналів
AWS CloudTrail чи ledger SQL Server):

- кожен запис у тій самій транзакції отримує ланку `audit_links` — номер і HMAC-SHA256 від свого рядка й попередньої
  ланки; ключ — секрет платформи `audit-chain` (Data Protection), окремий для кожного журналу, тож сама база ланки не
  підробить; записувачі одного журналу беруть номери по черзі (advisory lock до коміту), розгалужень немає;
- підписані контрольні точки `audit_checkpoints` (початок, періодичні, межа архіву, прийняття оператором) копіюються поза
  базу — `Organizations:BackupRoot/audit/chain`;
- фонова перевірка (кожні `Audit:CheckpointInterval`, 15 хв, від останньої точки; повністю — раз на
  `Audit:VerificationInterval`, добу) і команда `audit-verify` знаходять змінений, видалений, переставлений чи вставлений
  поза ланцюжком запис, підроблену ланку чи точку, переписаний або обрізаний ланцюжок; порушення — критичний рядок логу,
  подія `audit.chain-broken` і `/health/ready` = `Degraded`, доки ланцюжок знову не цілий або оператор не прийме журнал
  (`audit-verify accept`, подія `audit.chain-accepted`); стан береться з подій, чиї ланки в журналі платформи справжні, у
  порядку їхніх номерів, а не дат, тож вставлений рядок «журнал цілий» нічого не змінює (аудит DB-09);
- строк повної перевірки в кожного журналу свій: та, що не дійшла кінця (збій, ліміт часу), повторюється за годину, а
  журнал, якого не перевірено повністю два інтервали поспіль, дає `/health/ready` = `Degraded` у процесу, що виконує
  фонову роботу (відлік починається з його запуску). Ланцюжок нової організації починається під час її створення
  (рецензія R5-C07);
- недописаний кінець файлу копій (`BackupRoot/audit/chain`) чи запису знеособлень (`erasures.jsonl`) відрізається перед
  новим рядком із попередженням у лозі (`that are no whole line`). Якщо сервер тоді не падав, перевірте, хто може писати в
  теку (рецензія R5-D04);
- нова ланка має рівно наступний номер, а межу архіву чи прийняття записує лише власник бази (тригери
  `audit_links_next_number`, `audit_checkpoints_boundary`), тож вставлена ланка з величезним номером не зупинить журналу;
  таку, що з'явилася в обхід тригерів, `audit-verify accept` відкладає в `audit_links_quarantine` (аудит DB-08);
- `audit-archive` архівує лише цілий ланцюжок, зберігає в архіві ланки записів і лишає в базі підписану межу, з якої
  починається перевірка; якщо старші записи лишаються, бо перед ними в ланцюжку стоїть запис із пізнішою датою, команда
  називає його.

Що лишається: записи, відрізані з кінця після останньої контрольної точки (до 15 хв), і переписування тим, хто має
майстер-базу й ключі Data Protection, — його показують лише копії точок поза базою.

## Налаштування

- `Audit:CheckpointInterval` (15 хв, від 1 хв до доби) і `Audit:VerificationInterval` (доба, від години до тижня) —
  перевірка ланцюжків журналу аудиту.
- `Logs:DatabaseTable` (`logs`; порожнє — без таблиці й з'єднань до її бази), `Logs:FileFormat` — `Text` або `Json`; `Logs:CollectorMinimumLevel` — нижній рівень логів для колектора (Information).
- `Telemetry:ServiceName` (`odc`), `Telemetry:TraceSamplingRatio` (0–1, типово 1), `Telemetry:TrustIncomingTraceContext`
  (`false`; вмикайте лише за шлюзом, який сам ставить `traceparent`).
- Куди надсилати — стандартні змінні OpenTelemetry: `OTEL_EXPORTER_OTLP_ENDPOINT` (без неї нічого не надсилається, але
  ідентифікатори трасування є все одно), `OTEL_EXPORTER_OTLP_PROTOCOL` (`grpc` типово, `http/protobuf`),
  `OTEL_EXPORTER_OTLP_HEADERS` (секрет: лише в середовищі), `OTEL_SERVICE_NAME`, `OTEL_RESOURCE_ATTRIBUTES`. Адреса окремого
  сигналу — `OTEL_EXPORTER_OTLP_TRACES_ENDPOINT`, `…_METRICS_ENDPOINT`, `…_LOGS_ENDPOINT` — важить більше за спільну. Поза
  Development колектор на іншій машині приймається лише за `https`, інакше старт завершується з кодом 2.
  Подробиці розгортання — `docs/DEPLOYMENT.md`, «Спостережуваність».

Власні метрики (meter `ODC`, `OdcMetrics`): `odc.request.duration` (с; команди й запити конвеєра за типом, видом,
результатом і кодом помилки), `odc.outbox.deliveries` (доставки за подією й результатом: processed, retried, dead),
`odc.outbox.lost` (події збереженої зміни, які не вдалося записати, за назвою події),
`odc.email.sent`, `odc.email.dead`, `odc.webhook.deliveries` (спроби доставити вебхук за результатом: delivered, retried,
dead), `odc.audit.entries` (за журналом: organization, platform), `odc.files.scanned` (перевірені на шкідливий код файли за
результатом: clean, infected, too-complex — clamd кинув на своїй межі, unavailable), `odc.capture.readings` (файли, прочитані для картки документа, за джерелом тексту й станом читання), `odc.files.recognized` (скани за результатом: recognized, empty, refused, busy,
unavailable), `odc.files.orphans` (прибрані файли, яких не називає жоден рядок, за `odc.file.kind`: тека сховища або `media`), `odc.reports.written` (файли, які сформував кабінет, за
`odc.report.format`: xlsx, csv, pdf, і результатом: written, busy, too_large), `odc.jobs.finished` (фонові завдання за `odc.job.direction`: export, import, і
результатом: succeeded, failed, retried, checked, cancelled, released, lost), `odc.log.failures`,
`odc.maintenance.phase` (стан обслуговування: 0 — немає, 1 — оголошено, 2 — лише читання, 3 — закрито) і `odc.maintenance.refusals`
(запити, відхилені через нього, за `odc.maintenance.mode`: read_only, full). З брокером ще `odc.broker.published` (вказівники й сигнали за
`odc.broker.message` і результатом: published, dropped, failed), `odc.broker.consumed` (вказівники, взяті воркером: delivered,
nothing, unavailable, put_off, failed, unreadable) і `odc.broker.signals` (отримані сигнали за назвою). Рядки логу про вебхук називають лише
хост його адреси, а про відхилені ключі API — їхню кількість раз на хвилину, без самих ключів. Запис аудиту дії, яку
виконав ключ API, має на початку `user_agent` `odc-api-key/<ідентифікатор> "<назва>"`; клієнта, який сам так назвався,
журнал позначає `(unverified)`.
Метрики пулів Npgsql (`db.client.connection.*`) розрізняє мітка `db.client.connection.pool.name`: `odc` — майстер-база,
`odc-org` — бази організацій (одна назва на всі: метрика не називає організації), `odc-log` — лог. Запит, на який база не
відповіла вчасно, отримує 503 `database_busy` з `Retry-After` і лишається в лозі помилкою (її пише обробник винятків).
Сам рядок запиту з відповіддю 503 — не помилка, якщо до логу не дійшов виняток: це відмова, яку сервер обрав сам
(`server_busy`, `image_busy`, `session_renewal_skipped`, `signing_unavailable`, `relay_busy` тощо). Раз на хвилину для
кожного коду відповіді такий рядок має рівень Warning і властивість `Refusals` — скільки таких відповідей було від
попереднього попередження; решта — звичайні рядки рівня Information, тож код запиту для підтримки знаходить їх у файлі, а
таблиця `logs` отримує один рядок на хвилину, а не по одному на кожну відмову (рев'ю R4-C06).

Кожен рядок логу має властивість `Service`: `all`, `web`, `auth` або `worker` за `Hosting:Role`, у службі обробки — `processing`, у шлюзі
сповіщень — `gateway`.

Перевірки `/health/ready`, пов'язані зі службами довкола кабінету (кожна — `Degraded`, тобто кабінет працює далі):

| Перевірка | Коли є | Про що каже |
| --- | --- | --- |
| `broker` | задано `Broker:Host` | процес не з'єднаний із RabbitMQ або за останню хвилину не зміг передати вказівник; події доставляє обхід воркера |
| `live-backplane` | задано `Realtime:Redis:ConnectionString` | немає з'єднання: живі повідомлення не доходять, а нове живе з'єднання отримує 503 `realtime_unavailable` |
| `processing` | задано `Processing:Url` | служба не відповідає: зображення й PDF із .docx отримують 503, скани чекають розпізнавання |
| `gateway` | задано `Gateway:Url` | шлюз сповіщень не відповідає: повідомлення в Telegram чекають, у кабінеті вони є. Сам Telegram готовності не змінює |
| `telegram-token` | роль із фоновою роботою, задано бота | Telegram відповів 401: токен бота відкликано чи замінено. Повідомлення чекають і не губляться; після нового токена (у шлюзі чи в кабінеті) стан минає з першою вдалою відповіддю, без неї — за 15 хв |
| `sign-in-certificates` | кожен процес | останній закріплений сертифікат SAML-провайдера, через який входять, закінчується менш ніж за 30 днів або вже закінчився: з того дня вхід через нього не працює. Провайдера названо в описі стану й раз на добу в лозі |
| `antivirus` | роль із запитами | налаштований clamd не відповідає: завантаження відхиляються (`WhenUnavailable=Refuse`); або його сигнатури старші за `MaxSignatureAgeDays` чи їхній вік невідомий: завантаження тривають |
| `signing`, `jwt-key` | роль із запитами | підпис і ключ токенів |
| `jobs` | роль із фоновою роботою | вивантаження чи імпорт чекає на свою чергу понад 15 хв: фоновий процес зайнятий довгими завданнями або стоїть |
| `documents-integrity` | роль із фоновою роботою | пошкоджені файли документів (стан береться й із бази, тож переживає перезапуск) |
| `documents-destruction` | кожен процес | акт про знищення виконується понад добу: його щось зупинило (заборона на знищення, файл, який сховище не видаляє) або воркер не працює. Номер акта й причина — у рядках Error фонової роботи |
| `documents-evidence` | кожен процес | прострочене поновлення доказів: процес, який справ не позначає, раз на хвилину питає бази організацій |
| `documents-long-term-copies` | кожен процес | пошкоджена довгострокова копія або її поновлення запізнилося більш як на `OverdueAfterDays` днів |

Готовність у кожного процесу своя: опитуйте і веб, і воркера. Веб не знає, що воркер зупинився. Втрачені події
(`odc.outbox.lost`) добу тримають Degraded лише того процесу, який їх утратив.

**Помилки бази** пише сам кабінет, а не Entity Framework: команда чи збереження, що не вдалися, — рядок Error (`CommandFailureLog`,
`SaveFailureLog`). Гонку, яку вирішив унікальний індекс (дві однакові назви водночас), видно рядком Information з назвою індексу; якщо код її не
очікував, відповідь — 409 `duplicate`, і цей код є в рядку запиту.

**Відомий шум, який не є збоєм**: один рядок «Failed to determine
the https port for redirect»; `Degraded`, поки завантажений список довіри чекає схвалення (так задумано: `trust-list approve`);
попередження про повільні команди на слабкій машині.

Тривоги варто будувати на `odc.outbox.deliveries{odc.outcome="dead"}`, `odc.outbox.lost`, `odc.email.dead`, `odc.log.failures`, частці
відповідей 5xx (`http.server.request.duration`; поки `odc.maintenance.phase` дорівнює 2 чи 3, відповіді 503 очікувані) і p95 `odc.request.duration`. Готовий перелік сигналів безпеки з порогами
й діями — [INCIDENT-RESPONSE.md](INCIDENT-RESPONSE.md).

## Що лишилося на потім

- Хвостова вибірка (tail sampling) у колекторі — зберігати всі трасування з помилками й повільні, коли
  `TraceSamplingRatio` < 1.
- Панелі й тривоги в бекенді спостережуваності (Grafana, Prometheus, Tempo/Jaeger, Loki) — це робота оператора.

## Джерела

Логування й аудит:

1. OWASP Logging Cheat Sheet — https://cheatsheetseries.owasp.org/cheatsheets/Logging_Cheat_Sheet.html
2. OWASP Logging Vocabulary Cheat Sheet — https://cheatsheetseries.owasp.org/cheatsheets/Logging_Vocabulary_Cheat_Sheet.html
3. OWASP Error Handling Cheat Sheet — https://cheatsheetseries.owasp.org/cheatsheets/Error_Handling_Cheat_Sheet.html
4. NIST SP 800-92, Guide to Computer Security Log Management — https://csrc.nist.gov/pubs/sp/800/92/final
5. NIST SP 800-53 Rev. 5, сімейство AU (AU-3, AU-5, AU-8, AU-9) — https://csrc.nist.gov/pubs/sp/800/53/r5/upd1/final
6. PCI DSS v4.0, вимога 10 — https://www.pcisecuritystandards.org/document_library/
7. Stripe, Canonical log lines — https://stripe.com/blog/canonical-log-lines
8. Brandur Leach, Canonical log lines — https://brandur.org/canonical-log-lines
9. Jeremy Morrell, A practitioner's guide to wide events — https://jeremymorrell.dev/blog/a-practitioners-guide-to-wide-events/
10. Amazon Builders' Library, Instrumenting distributed systems for operational visibility — https://aws.amazon.com/builders-library/instrumenting-distributed-systems-for-operational-visibility/
11. Google SRE Book, Monitoring Distributed Systems — https://sre.google/sre-book/monitoring-distributed-systems/
12. Netflix Tech Blog, Edgar: Solving Mysteries Faster with Observability — https://netflixtechblog.com/edgar-solving-mysteries-faster-with-observability-e1a76302c71f
13. Honeycomb, Observability engineering and structured events — https://www.honeycomb.io/what-is-observability
14. Elastic Common Schema — https://www.elastic.co/guide/en/ecs/current/index.html
15. Grafana Loki, Label best practices — https://grafana.com/docs/loki/latest/get-started/labels/bp-labels/
16. Datadog, Correlating .NET logs and traces — https://docs.datadoghq.com/tracing/other_telemetry/connect_logs_and_traces/dotnet/
17. Nicholas Blumhardt, Structured logging concepts in .NET — https://nblumhardt.com/2016/06/structured-logging-concepts-in-net-series-1/
18. Serilog wiki, Writing log events — https://github.com/serilog/serilog/wiki/Writing-Log-Events
19. Microsoft, Logging in .NET — https://learn.microsoft.com/dotnet/core/extensions/logging
20. Microsoft, Compile-time logging source generation — https://learn.microsoft.com/dotnet/core/extensions/logger-message-generator
21. Microsoft, HTTP logging in ASP.NET Core — https://learn.microsoft.com/aspnet/core/fundamentals/http-logging/
22. Microsoft, Handle errors in ASP.NET Core APIs — https://learn.microsoft.com/aspnet/core/web-api/handle-errors
23. RFC 9457, Problem Details for HTTP APIs — https://www.rfc-editor.org/rfc/rfc9457
24. AWS CloudTrail, Validating log file integrity — https://docs.aws.amazon.com/awscloudtrail/latest/userguide/cloudtrail-log-file-validation-intro.html
25. Microsoft, SQL Server ledger — https://learn.microsoft.com/sql/relational-databases/security/ledger/ledger-overview
26. Transparency.dev, verifiable logs — https://transparency.dev/

OpenTelemetry і трасування:

27. W3C Trace Context — https://www.w3.org/TR/trace-context/
28. OpenTelemetry, Logs data model — https://opentelemetry.io/docs/specs/otel/logs/data-model/
29. OpenTelemetry, Exceptions in logs — https://opentelemetry.io/docs/specs/semconv/exceptions/exceptions-logs/
30. OpenTelemetry, Naming of attributes and metrics — https://opentelemetry.io/docs/specs/semconv/general/naming/
31. OpenTelemetry, HTTP spans — https://opentelemetry.io/docs/specs/semconv/http/http-spans/
32. OpenTelemetry, Database spans — https://opentelemetry.io/docs/specs/semconv/database/database-spans/
33. OpenTelemetry, Messaging spans — https://opentelemetry.io/docs/specs/semconv/messaging/messaging-spans/
34. OpenTelemetry, Sampling — https://opentelemetry.io/docs/concepts/sampling/
35. OpenTelemetry, SDK environment variables — https://opentelemetry.io/docs/specs/otel/configuration/sdk-environment-variables/
36. OpenTelemetry, Handling sensitive data — https://opentelemetry.io/docs/security/handling-sensitive-data/
37. OpenTelemetry .NET, traces best practices — https://github.com/open-telemetry/opentelemetry-dotnet/tree/main/docs/trace
38. OpenTelemetry .NET, metrics best practices — https://github.com/open-telemetry/opentelemetry-dotnet/tree/main/docs/metrics
39. OpenTelemetry .NET, logs best practices — https://github.com/open-telemetry/opentelemetry-dotnet/tree/main/docs/logs
40. Microsoft, Distributed tracing in .NET — https://learn.microsoft.com/dotnet/core/diagnostics/distributed-tracing
41. Microsoft, Creating metrics in .NET — https://learn.microsoft.com/dotnet/core/diagnostics/metrics-instrumentation
42. Microsoft, ASP.NET Core built-in metrics — https://learn.microsoft.com/aspnet/core/log-mon/metrics/built-in
43. Npgsql, Tracing with OpenTelemetry — https://www.npgsql.org/doc/diagnostics/tracing.html
44. Serilog.Sinks.OpenTelemetry — https://github.com/serilog/serilog-sinks-opentelemetry
