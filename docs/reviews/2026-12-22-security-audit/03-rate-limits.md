> Додаток до [основного звіту](../2026-12-22-security-audit.md). Де вони розходяться, чинний основний звіт: рівні й висновки там узгоджено, а повний доступ системного адміністратора визнано задуманою логікою.

# 03. Ліміти запитів і споживання ресурсів

Гілка `KOD/full-refactoring`, HEAD `3f541fb4`. Лише читання: нічого не збиралося, не запускалося й не навантажувалося. Усі числа пропускної здатності — розрахунок із констант коду, а не вимір.

**Коротко.** Точкові ліміти зроблено дуже добре: вхід, активація, проксі КЕП, інструмент підпису файлів, обробка зображень, розбір PDF/XML. Слабке місце — загальний шар. Він рахує *кількість* запитів (300 на хвилину), але не їхню *вартість*, не одночасність і не байти, стоїть після автентифікації й не діє поза `/api`. Найсерйозніше: один учасник чату може заповнити спільний диск усіх організацій малими запитами (RATE-01).

Відповіді на прямі питання завдання:

| Питання | Відповідь |
| --- | --- |
| Лімітер до чи після автентифікації? | Після (`WebApplicationExtensions.cs:58` → `:66`). ES256 і пошук refresh-родини в БД виконуються без ліміту (RATE-03). |
| Чи може анонім палити CPU без ліміту? | Хеш пароля — ні, 20/хв з адреси, але без серверної смуги й лише по /64 (RATE-09). Перевірка JWT і запит до БД за refresh-cookie — так (RATE-03). Перевірка підписів і зображень потребує входу. |
| 429 з `Retry-After`? | Ні (RATE-11). |
| Чи пасують параметри token bucket? | Частково: поповнення раз на хвилину всіма 300 токенами робить його майже фіксованим вікном (RATE-04). |
| Чи може один учасник заповнити диск або БД? | Диск — так (RATE-01). БД — повільніше, коментарями й зверненнями (RATE-05, RATE-10). |
| Необмежений список або N+1? | Гілки обговорення новин із квадратичним підрахунком і стрічка звернення (RATE-05). Решта списків обмежена. |
| Кілька серверів? | Ліміти множаться на кількість серверів. Рекомендований дизайн — у кінці. |

## Знахідки

### RATE-01. Пересилання повідомлень множить файли: один учасник заповнює спільний диск

**Серйозність: High.** Будь-хто з `chats.use`, зокрема гість; без підвищених прав; наслідок — відмова для всіх організацій, бо диск спільний. **CONFIRMED** за кодом (не відтворювалося).

**Де:** `src/Modules/ODC.Modules.Communication/Chats/Services/ChatService.cs:77` (`MaxForwarded = 100`), `:489-492` (`CopyFileAsync` читає і зберігає файл заново); `Chats/Commands/ForwardChatMessages/ForwardChatMessagesHandler.cs:39` (перевіряється лише кількість), `:81-90` (копія кожного вкладення); `src/ODC.Platform/Shared/Files/FileRules.cs:43` (50 МБ на повідомлення); `Chats/Controllers/ChatsController.cs:309` (власного ліміту немає).

**Сценарій:**
1. Учасник надсилає одне повідомлення з вкладеннями на 50 МБ.
2. Пересилає його в чат, де він є: стало 2 повідомлення. Далі пересилає 2, 4, 8… Після семи запитів має 100 повідомлень.
3. Кожен наступний запит — близько 4 КБ JSON (100 ідентифікаторів) — змушує сервер розшифрувати, зашифрувати й записати до **5 ГБ**. 20 запитів — до 100 ГБ. Ліміт 300/хв цього не зупиняє, межею стає швидкість диска.
4. Без пересилання той самий ліміт дозволяє заливати до 50 МБ × 300 = 15 ГБ/хв; тут межа — канал.
5. На заповненому диску не зберігаються документи й підписи **всіх** організацій (`Storage:PrivateRoot` спільний). Якщо журнали, копії чи PostgreSQL на тому самому томі, зупиняються і вони.

**Що спростовувалося:** квоту має лише інструмент підпису (`SignedFileQuota.cs:26`); для чатів, звернень, документів і медіа пошук квоти нічого не дав. Перевірки сумарного розміру при пересиланні немає.

**Порушено:** OWASP API4:2023; ASVS 5.0 5.2.4 (L3, квота файлів на користувача), 2.4.1 (L2), 15.2.2 (L2); CWE-770.

**Виправлення:**
1. Одразу: обмежити пересилання тими самими 50 МБ сумарно, до першої копії.
   ```csharp
   var bytes = originals.SelectMany(static m => m.Attachments).Sum(static a => a.Size);
   if (bytes > FileRules.MaxChatMessageSize)
       return Error.Validation(Texts.T("Разом файли пересланих повідомлень перевищують {0} МБ.", 50));
   ```
2. Квота сховища на особу й організацію для чатів, звернень і документів за зразком `SignedFileQuota` (резервування під advisory lock).
3. Краще за копіювання — спільний блоб із лічильником посилань. Тоді пересилання не коштує диска, але видалення має рахувати посилання.
4. Поріг вільного місця: нижче нього нові вкладення отримують 507/503, а `/health/ready` стає `degraded`. Документи й підписи зберігають резерв.

**Тест:** інтеграційний — переслати повідомлення сумарно понад 50 МБ → 400, кількість файлів у сховищі не змінилася; паралельні завантаження не перевищують квоту.

### RATE-02. Додавання підпису читає великі файли в пам'ять до будь-якої черги, а черги блокують потоки

**Серйозність: Medium.** Підписант із підтвердженим РНОКПП, якого документ чекає (може бути автором власного маршруту); наслідок — нестача пам'яті або потоків на всьому сервері. Структура — **CONFIRMED**; саме падіння процесу — **PLAUSIBLE** (не навантажувалося).

**Де:** `src/Modules/ODC.Modules.Documents/Documents/Commands/AddSignature/AddSignatureHandler.cs:108` (попередня версія, до 40 МБ), `:111-112` (підпис, до 40 МБ), `:123-126` (документ, до 25 МБ), `:185-188` (`MemoryStream` + `ToArray`, тобто подвійна копія); `Signing/Services/PdfInspection.cs:37` і `XadesInspection.cs:55` — синхронний `gate.Wait(QueueWait)` до 10 с; `Signing/Services/IitGate.cs:70` — `Monitor.Wait`; `DocumentsController.cs:273-275` — лише ліміт розміру.

**Сценарій:** підписант PAdES-документа на 25 МБ надсилає сотні паралельних `POST …/signatures`. Кожен бере десятки МБ, після чого стоїть у черзі до 10 с, тримаючи і масиви, і потік пулу. 200 запитів × ~75 МБ ≈ 15 ГБ. Паралельно решта запитів чекає потоків. Володіння чергою підписання (`signing-session`) до читання файлів не перевіряється.

**Контраст:** `POST /signing/files` захищено правильно — 2 одночасно на особу, квота до читання, асинхронна смуга (`SignedFileChecks.cs:47`).

**Порушено:** ASVS 15.2.2 (L2), 15.4.4 (L3); API4:2023 (пам'ять); настанови Microsoft не блокувати потоки й не тримати великі тіла в пам'яті; CWE-400.

**Виправлення:** політика `PersonRateLimits.AtOnce(context, "document-signatures", 1)` на дії; серверна смуга з `WaitAsync` **до** `ReadAsync`; `PdfInspection`/`XadesInspection` перевести на `await gate.WaitAsync(...)`; перевіряти чергу підписанта до читання; буфер одразу потрібної довжини замість `MemoryStream` + `ToArray`.

**Тест:** два одночасні запити однієї особи → другий отримує 429, сховище не читалося (лічильник у підміні `IFileStorage`); модульний — очікування в `PdfInspection` не займає потік.

### RATE-03. Автентифікація працює до лімітера, а шляхи поза `/api` не лімітовані зовсім

**Серйозність: Medium.** Анонім без передумов; потрібен постійний потік запитів; наслідок — навантаження на майстер-базу, спільну для входу всіх організацій. Шлях — **CONFIRMED**; вичерпання пулу — **PLAUSIBLE**.

**Де:** `src/ODC.Web/Hosting/WebApplicationExtensions.cs:58` (`UseAuthentication`) раніше за `:66` (`UseRateLimiter`); `WebServiceCollectionExtensions.cs:216` (`GetNoLimiter("none")` для всього поза `/api`); `Infrastructure/Identity/Authentication/JwtAuthenticationHandler.cs:135-144`, `:270-272`; `Infrastructure/Identity/Tokens/RefreshTokenStore.cs:102-109`; `AppUserClaimsPrincipalFactory.cs:49` → `Tenancy/Authorization/AccountPermissions.cs:74`.

**Сценарій А (анонім):** `GET /будь-що` з `__Host-odc.rt` правильного формату й випадковим ідентифікатором родини. `TryParse` перевіряє лише формат, далі йде запит `RefreshTokenFamilies`. Відповідь — `index.html`, ліміту немає. На `/api` 429 настає вже *після* цього запиту.

**Сценарій Б (учасник):** чинний refresh-cookie без access-cookie. Кожен запит у межах 30 с повторного використання перечитує особу й права **в кожній її організації** (без кешу) і підписує новий JWT.

**Сценарій В:** `/health/ready` анонімний, не кешується і щоразу робить кілька запитів до майстра (`DatabaseHealthCheck.cs:39`, `:55`, `:61`).

**Порушено:** API4:2023; ASVS 2.4.1, 15.2.2 (L2). OWASP DoS Cheat Sheet радить дешеві перевірки перед дорогими.

**Виправлення:**
1. Легкий лімітер за адресою **перед** `UseAuthentication`, окремий від наявного (йому потрібна особа). Високий поріг, щоб не карати NAT, наприклад 50 запитів/с із запасом 500:
   ```csharp
   app.UseSpaFiles();
   app.UseMiddleware<ConnectionRateLimitMiddleware>(); // PartitionedRateLimiter за ClientAddress.Key
   app.UseRouting();
   app.UseAuthentication();
   ```
2. Те саме в nginx (`limit_req`, RATE-13): найдешевша відмова.
3. `/media/*` додати до бюджету особи (окремий, більший); результат `/health/ready` кешувати 5–10 с і закрити ззовні в nginx.
4. Не оновлювати токен на шляхах, яким особа не потрібна (SPA fallback, `/health`).

**Тест:** N+1 запитів на `/x` з випадковим refresh-токеном → 429, лічильник `SqlRecorder` не зріс після межі.

### RATE-04. Немає ліміту одночасних запитів на особу; бакет віддає весь запас одразу

**Серйозність: Medium.** Будь-яка особа з входом; наслідок — черга за з'єднаннями БД для її організації, а на майстрі — для всіх. Конфігурація — **CONFIRMED**; вичерпання пулу — **PLAUSIBLE**.

**Де:** `WebServiceCollectionExtensions.cs:208-213` — `TokenLimit = TokensPerPeriod = 300`, період 1 хв; пул майстра 30 (`DatabaseOptions.cs:38`), пул організації 10 на сервер.

**Сценарій:** 300 одночасних важких читань (`GET /user-exports`, `/audit-entries` з пошуком, `/chats`, `/dashboard`) від однієї особи. Десять тримають пул організації, решта чекає в Npgsql. На межі хвилини можливі до 600 запитів поспіль. `statement_timeout` 2 хв обмежує один запит, але не їхню кількість.

**Порушено:** API4:2023; ASVS 15.2.2. Практика: Stripe має окремий лімітер одночасних запитів, GitHub — межу 100 одночасних і «бали» за вартість.

**Виправлення:** `PartitionedRateLimiter.CreateChained`: одночасність 20 на особу (черга 20) + бакет 300 із поповненням 25 кожні 5 с. SignalR і завантаження файлів з одночасності виключити: вони довгі за природою. Для дорогих читань — окрема політика `expensive-reads` (наприклад, 30/хв, 2 одночасно): експорт, журнал, пошук осіб, зведення прав.

Лімітер одночасності не дає метаданих `RetryAfter`, тож значення треба задати самому. Порядок у ланцюжку: одночасність першою, бо часові лімітери не повертають узятий дозвіл.

**Тест:** 50 паралельних повільних запитів однієї особи → частина 429, запит іншої особи проходить.

### RATE-05. Обговорення новин: гілки без межі й квадратичний підрахунок; стрічка звернення без сторінок

**Серйозність: Medium.** Будь-яка особа з входом, без дозволу; отруює сторінку для всіх організацій, бо новини живуть у майстрі. **CONFIRMED** (час відповіді не вимірювався).

**Де:** `src/Modules/ODC.Modules.Communication/News/Discussion/Queries/GetNewsDiscussion/GetNewsDiscussionHandler.cs:59-63` (усі відповіді сторінки без `Take`), `:66-70` і `:78-80` (`counts.Where(...)` для кожного коментаря — O(коментарі × реакції)); `Commands/CommentOnNews/CommentOnNewsHandler.cs` (межі на особу немає); `Tickets/Services/TicketService.cs:215-232` (усі повідомлення звернення).

**Сценарій:** 300 відповідей/хв в одну гілку → 10 000 за ~33 хв, до 2000 символів кожна (до 20 млн символів). Далі кожне відкриття статті тягне всю гілку. Якщо на кожному з 10 000 коментарів є реакція, це ще ~10⁸ порівнянь на запит. Повторні читання тримають CPU і пул майстра.

**Порушено:** API4:2023 (кількість записів у відповіді); ASVS 2.4.1; CWE-770, CWE-407 для підрахунку.

**Виправлення:** `counts.ToLookup(c => c.CommentId)` замість `Where` у циклі — один рядок. Межа відповідей на сторінку (наприклад, 500) з `HasMore` і дозавантаженням гілки. Політика `comments`: 10/хв і 200/добу на особу, реакції — 60/хв. Для звернень — останні 100 повідомлень і курсор.

**Тест:** гілка з 1000 відповідей → у відповіді не більше межі; 11-й коментар за хвилину → 429.

### RATE-06. Файловий журнал мовчки зупиняється після 1 ГБ на добу

**Серйозність: Medium.** Анонім; потрібно кілька мільйонів запитів; наслідок — до кінця доби немає файлового сліду. **CONFIRMED**: конфігурація, документована поведінка й код пакета.

**Де:** `src/ODC.Web/Logging/LoggingExtensions.cs:77`, `:81-84` — `WriteTo.File` без `fileSizeLimitBytes` і `rollOnFileSizeLimit`; `:342` — кожен запит поза `/media`, `/health` і шляхами з розширенням пишеться рівнем Information; `JwtAuthenticationHandler.cs:135`, `:254-255` — відхилений токен пишеться з повним винятком.

**Сценарій:** анонім шле `GET /x` зі сміттєвим `__Host-odc.at`. Ліміту немає (RATE-03), кожен запит дає рядок запиту й виняток. Після 1 ГБ sink припиняє писати до півночі. У `RollingFileSink` при вимкненому перекочуванні `EmitOrOverflow == false` не вважається збоєм, тож `LogSinkHealth` нічого не бачить і `/health/ready` лишається зеленим. Справжню атаку зручно проводити після цього.

**Що лишається:** консоль/journald, таблиця `logs` (Warning+), журнал аудиту, OTLP за наявності. Тому Medium, не High.

**Порушено:** ASVS 16.3.3 (L2, фіксація подій безпеки); CWE-778 як наслідок.

**Виправлення:** `fileSizeLimitBytes: 256 МБ, rollOnFileSizeLimit: true`, `retainedFileCountLimit` перерахувати (він рахує файли, а не дні), додати `retainedFileTimeLimit`. Відхилений токен логувати типом помилки без стека й не частіше разу на хвилину з лічильником, як `RelayLane.CountRefusal`.

**Тест:** модульний — журнал із малою межею створює другий файл і останній запис у ньому є.

### RATE-07. SignalR: кількість з'єднань особи не обмежена, `Typing` стримується на з'єднання

**Серйозність: Medium.** Особа з входом; наслідок — пам'ять, слоти nginx, розмноження подій. Відсутність меж — **CONFIRMED**; вичерпання — **PLAUSIBLE**.

**Де:** `src/ODC.Web/Realtime/LiveHub.cs:47-56` (лише перевірка Origin), `:73-78` (стан у `Context.Items`, тобто на з'єднання), `:79-86` (запит до БД і розсилка); `WebServiceCollectionExtensions.cs:78` (типові налаштування).

**Сценарій:** з'єднання рахується лише як запит `api` під час відкриття. 300/хв × 5 хв життя токена ≈ 1500 живих з'єднань. Кожна подія чату йде в усі. `Typing` раз на 2 с з кожного — близько 750 запитів/с до БД і розсилка до 250 учасників. У nginx типові `worker_connections` — 512, і з'єднання до застосунку теж рахується, тож WebSocket займає два.

**Порушено:** API4:2023; ASVS 15.2.2; CWE-770.

**Виправлення:** лічильник на особу в `OnConnectedAsync`/`OnDisconnectedAsync` (10; зайві — `Context.Abort()`); `Typing` стримувати за парою особа+чат у singleton із короткою пам'яттю; `Limits.MaxConcurrentUpgradedConnections` за розміром сервера; `limit_conn` у nginx. Microsoft застерігає не ставити межі з'єднань навмання, тож число — з метрик.

**Тест:** 11-те з'єднання особи закривається; два з'єднання з `Typing` одночасно дають одну подію.

### RATE-08. Ліміт `account` лише за адресою: один комп'ютер блокує вхід і вихід усього офісу

**Серйозність: Medium.** Будь-хто за тією самою NAT-адресою, без входу; наслідок — відмова у вході для офісу. **CONFIRMED.**

**Де:** `WebServiceCollectionExtensions.cs:194-202` (ключ `account:{client}` також для осіб із входом); `RateLimitOptions` `Account = 20`; `AuthController.cs:211` (`logout` — теж POST під `/auth`); `:142-150` (довірені проксі).

**Сценарій:** 20 порожніх `POST /api/v1/auth/login` на хвилину з одного комп'ютера → решта офісу отримує 429 на вхід, код, passkey і **вихід**. На спільному комп'ютері невдалий вихід лишає сесію живою. Навіть без зловмисника вхід — це 2 POST, тож межа ≈ 10 входів/хв на офіс, а це ранок державної установи.

**Супутнє:** якщо nginx на іншому хості, а `ReverseProxy:KnownProxies` не задано, **усі** клієнти мають один ключ. Старт про це не попереджає (у `SettingsValidation` перевірки `ReverseProxy` немає).

**Документовано:** коментар `RateLimitOptions` згадує, що великому офісу потрібне більше число. Але підняття числа для всіх послаблює захист від перебору.

**Порушено:** ASVS 6.1.1 (L1: захист від перебору не має давати зловмисного блокування).

**Виправлення:** із входом — ключ за особою; `logout` вилучити з `account`; для аноніма — високий мережевий поріг (100–200/хв), бо точний захист уже дають `SignInThrottle` і `sign_in_guards`; окремі бакети для входу, другого фактора й passkey. Попереджати один раз, коли `X-Forwarded-For` прийшов від недовіреного джерела.

**Тест:** після вичерпання `account` анонімом вихід особи з тієї самої адреси дає 2xx.

### RATE-09. IPv6 рахується лише по /64; хешування паролів не має серверної смуги

**Серйозність: Medium.** Анонім із делегованим префіксом IPv6 (сервер має бути доступний по IPv6); наслідок — CPU і серіалізований запис журналу. Структура — **CONFIRMED**; пропускна здатність — **PLAUSIBLE**.

**Де:** `src/ODC.Platform/Security/ClientAddress.cs:37`; `Auth/Commands/SignIn/SignInHandler.cs:79-125` (хеш на кожну допущену спробу), `:210` (запис журналу для невідомої адреси); `Infrastructure/Auditing/AuditChain.cs:51` (один `pg_advisory_xact_lock` на журнал).

**Сценарій:** RIPE-690 радить кінцевим абонентам /56 або /48. /56 = 256 мереж /64, /48 = 65 536. Помножене на 20/хв, це 5120 або 1,3 млн спроб/хв. Кожна — PBKDF2 і запис у платформний журнал під спільним замком. Блокування за адресою пошти не допомагає, якщо щоразу брати нову адресу. Так само множаться бюджети активації на мережу (пор. прийнятий ризик R1-N01: «чотири мережі» — це один абонент із /56).

**Порушено:** ASVS 6.3.1 (L1), 2.4.1 (L2), 15.2.2 (L2); API4:2023.

**Виправлення:** ієрархія ключів: /64 — 20, /56 — 60, /48 — 200 за хвилину (`CreateChained`), те саме в `SignInThrottle` та джерелах активації. Смуга хешування `SemaphoreSlim(ProcessorCount)` з `WaitAsync` 2 с, далі 503 + `Retry-After`, однаково для наявної й невідомої адреси, щоб не з'явився оракул. Невдачі невідомих адрес зводити в один запис на хвилину з лічильником.

**Тест:** 21-ша спроба з /64 → 429; 61-ша з різних /64 одного /56 → 429; із сусіднього /56 проходить.

### RATE-10. Одне звернення породжує лист кожному оператору; черга листів спільна

**Серйозність: Low.** Особа з входом; наслідок — затримка кодів активації та повідомлень безпеки, ризик для репутації відправника. **CONFIRMED.**

**Де:** `Tickets/EventHandlers/TicketMail.cs:55`, `:79`, `:100` (лист кожному `tickets.manage`); `TicketsController.cs:80` (власного ліміту немає); `Infrastructure/Email/SmtpEmailSender.cs:178` (`ORDER BY created_at`, пакет 50); `SendUserInvitationHandler` (паузи на адресата немає, потрібні права адміністратора).

**Сценарій:** 300 звернень/хв × 10 операторів = 3000 листів/хв. Код активації з 10-хвилинним строком стає в кінець і може прострочитися.

**Порушено:** API4:2023 (вартість сторонніх сервісів), API6:2023; ASVS 2.4.1.

**Виправлення:** політика `tickets`: 5 нових звернень на 10 хв, 30 на добу; колонка `priority` в `email_outbox` (коди й безпека першими), `ORDER BY priority, created_at`; зведений лист, якщо за 10 хв більше трьох звернень; повторне запрошення тій самій особі не частіше разу на 5 хв.

**Тест:** код, поставлений після 200 листів про звернення, іде в першому пакеті.

### RATE-11. 429 і 503 без `Retry-After`; клієнт не розрізняє 429

**Серйозність: Low.** Не атака, а якість захисту. **CONFIRMED.**

**Де:** `WebServiceCollectionExtensions.cs:185-188` (метадані `Lease` не читаються); `SignInHandler.cs:67` (`wait` відомий, але в заголовок не йде); пошук `Retry-After` у `src` порожній.

**Норма:** RFC 6585 §4 і RFC 9110 §10.2.3 дозволяють, а не вимагають цей заголовок, тож це не порушення RFC. Приклад Microsoft його виставляє.

**Виправлення:**
```csharp
if (rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var after))
    rejected.HttpContext.Response.Headers.RetryAfter =
        ((long)Math.Ceiling(after.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
```
Те саме для `sign_in_delayed`, `too_many_codes`, `relay_busy`, `signature_busy`, `image_busy`. Заголовки `RateLimit`/`RateLimit-Policy` поки не додавати: це чернетка (draft-12, листопад 2026).

**Тест:** доповнити `RateLimitTests` перевіркою заголовка.

### RATE-12. JSON-тіла до ~30 МБ, зокрема на анонімному вході

**Серйозність: Low.** Анонім, але в межах 20/хв з адреси. **CONFIRMED.**

**Де:** `WebServiceCollectionExtensions.cs:96` (єдине налаштування Kestrel — `AddServerHeader`); `Auth/Commands/SignIn/LoginRequestDto.cs:9` (`Email`, `Password` без `[MaxLength]`). Токен antiforgery й контракти перевіряються фільтром після прив'язки, тобто після читання тіла.

**Порушено:** API4:2023 (максимальні розміри параметрів). ASVS 6.2.9 вимагає дозволяти щонайменше 64 символи, тож межа 128–256 безпечна.

**Виправлення:** `options.Limits.MaxRequestBodySize = 1 МБ` глобально; дії з файлами вже мають `[RequestSizeLimit]` (перевірити `/eusign/proxy`, що читає тіло сам); `[MaxLength(254)]` і `[MaxLength(256)]` на вході.

**Тест:** архітектурний — кожен рядок у контрактах анонімних дій має `[MaxLength]`; вхід із тілом 2 МБ → 413.

### RATE-13. Приклад nginx і systemd без меж ресурсів і без мінімальної версії nginx

**Серйозність: Low** як прогалина документації. Якщо на сервері nginx старіший за виправлений, серйозність значно вища: це треба перевірити на місці. Прогалина — **CONFIRMED**; вразливість сервера — **PLAUSIBLE** (версія невідома).

**Де:** `docs/DEPLOYMENT.md:89-131` (nginx), `:62-86` (systemd).

**Що не так:**
- Немає `limit_req`, `limit_conn`, поради щодо `worker_connections` і тайм-аутів тіла.
- Із типовою буферизацією тіла анонімних запитів до 51 і 125 МБ осідають на диску nginx раніше, ніж застосунок відмовить.
- Приклад має `http2 on` + `proxy_pass`. Саме для такої конфігурації 18.11.2026 опубліковано CVE-2026-123007 (пошкодження пам'яті в HTTP/2) і CVE-2026-123633 (use-after-free, коли бракує `worker_connections`), виправлені в 1.30.7 / 1.31.9. Пізніші бюлетені на сторінці nginx закрито в 1.30.9 / 1.31.11. Версію .NET проєкт перевіряє на старті, а версії nginx документ не називає.
- systemd без `MemoryMax`, `TasksMax`, `LimitNOFILE`.

**Виправлення (ескіз, числа підібрати за метриками):**
```nginx
# nginx не старіший за 1.30.9 (stable) / 1.31.11 (mainline)
worker_rlimit_nofile 16384;
events { worker_connections 8192; }

limit_req_zone  $binary_remote_addr zone=odc_all:10m  rate=50r/s;
limit_req_zone  $binary_remote_addr zone=odc_auth:10m rate=5r/s;
limit_conn_zone $binary_remote_addr zone=odc_conn:10m;
limit_req_status 429;  limit_conn_status 429;

client_header_timeout 15s;  client_body_timeout 20s;  send_timeout 30s;
client_max_body_size 1m;                       # типово; більше лише там, де файли

location / { limit_req zone=odc_all burst=200 nodelay; limit_conn odc_conn 200; … }
location ~ ^(/o/[^/]+)?/api/v1/auth/ { limit_req zone=odc_auth burst=40 nodelay; … }
location = /health/ready { allow 10.0.0.0/8; deny all; … }
```
Для HTTP/2 кожен одночасний запит у `limit_conn` рахується окремим з'єднанням. `$binary_remote_addr` для IPv6 — повна адреса, тож для /64 потрібен `map`. `keepalive_requests` (1000) і `http2_max_concurrent_streams` (128) лишити типовими: це і є захист від Rapid Reset.

systemd: `MemoryMax=`, `TasksMax=4096`, `LimitNOFILE=65536`; `client_body_temp_path` на окремому томі.

**Тест:** `nginx -t` на прикладі в CI; операторський чекліст із `nginx -v`.

## Таблиця дій контролерів

Позначення: **G** — глобальний `api`, token bucket 300/хв на особу (анонім — на адресу); **A** — `account`, 20/хв **на адресу** замість G; **+** — додаткова політика. Усі шляхи під `/api/v1`, якщо не вказано інше. Одночасність не обмежено ніде, крім зазначеного (RATE-04).

### Чати, новини, звернення, медіа

| Дія | Ліміт | Вартість | Досить? |
| --- | --- | --- | --- |
| `GET chats` | G | до 500 чатів × кожна організація, підзапити на чат | Ні: дороге читання (04) |
| `GET chats/people` | G + `people-search` 60/хв особа | пошук, 20 рядків | Так |
| `POST chats/direct`, `POST chats` | G | 1–250 учасників, допуск гостей | Прийнятно |
| `GET chats/{id}`, `PUT title`, `POST clear`, `PUT read` | G | мала | Так |
| `DELETE chats/{id}` | G | видаляє файли чату | Так |
| `POST members`, `DELETE members/{userId}` | G | до 250 осіб | Так |
| `GET chats/{id}/messages` | G | до 100 рядків | Так |
| `POST chats/{id}/messages` | G, 51 МБ | диск до 50 МБ, AVIF | Ні: немає квоти (01) |
| `PUT`/`DELETE messages/{mid}`, `POST hide`, `POST reactions/{kind}` | G | мала + розсилка | Так |
| `POST chats/{id}/forward` | G | **до 5 ГБ диска** | **Ні (01)** |
| `GET attachments/{aid}`, `…/thumb` | G | розшифрування до 25 МБ потоком | Прийнятно |
| `POST media` | G, 15 МБ + черга зображень | CPU | Так; квоти немає (01) |
| `GET /media/{id}`, `/media/{id}/thumb` | **немає** | БД + файл | Ні (03) |
| `GET news-categories`, `GET news`, `GET news/{slug}`, `GET news/{id}` | G | мала, сторінки | Так |
| `POST news`, `PUT news/{id}`, `DELETE news/{id}` | G, `news.manage` | санітизація HTML | Так |
| `PUT news/{id}/cover` | G, 15 МБ + черга | CPU | Так |
| `POST news/{id}/views` | G | один `INSERT … ON CONFLICT` | Так |
| `GET news/{id}/discussion` | G | **усі відповіді, O(n·m)** | **Ні (05)** |
| `POST comments` | G | рядок у майстрі | Ні: потрібна межа (05) |
| `PUT`/`DELETE comments/{cid}` | G | мала | Так |
| `POST reactions/{kind}`, `POST comments/{cid}/reactions/{kind}` | G | мала | Бажано 60/хв (05) |
| `GET tickets/mine`, `GET tickets`, `GET tickets/handlers` | G | сторінки; власники права в усіх організаціях | Прийнятно |
| `POST tickets` | G, 51 МБ | диск + лист кожному оператору | Ні (01, 10) |
| `GET tickets/{id}` | G | усі повідомлення | Ні (05) |
| `POST tickets/{id}/messages` | G, 51 МБ | диск | Ні (01) |
| `PUT assignee`, `status`, `classification` | G, `tickets.manage` | мала | Так |
| `GET tickets/{id}/attachments/{aid}`, `…/thumb` | G | файл | Прийнятно |

### Документи й підписання

| Дія | Ліміт | Вартість | Досить? |
| --- | --- | --- | --- |
| `GET documents` | G | сторінка до 100, trigram-пошук | Так |
| `GET {id}`, `signatures`, `edit`, `author-units` | G | мала | Так |
| `GET documents/signers` | G + `people-search` | пошук | Так |
| `POST documents`, `PUT documents/{id}` | G, 26 МБ | диск до 25 МБ | Частково: немає квоти (01) |
| `PUT status`, `POST restore`, `DELETE`, `POST rejections` | G | мала | Так |
| `POST`/`DELETE signing-session` | G | мала, опитування кожні 5 с | Так |
| `POST documents/{id}/signatures` | G, 41 МБ | **~75–150 МБ пам'яті, CPU, потік** | **Ні (02)** |
| `GET file`, `signatures/{sid}/file`, `annulled-signatures/{sid}/file`, `…/document` | G | файл до 40 МБ | Прийнятно |
| `GET dashboard` | G | читання в кожній організації | Дороге читання (04) |
| `GET`/`POST`/`PUT`/`DELETE saved-routes` | G | не більше 50/100 записів | Так |
| `GET eusign/providers`, `GET eusign/certificates` | G | статичний список, ETag | Так |
| `GET`/`POST eusign/proxy` | G + 240/хв + 4 місця на особу, 16 на сервер, дедлайни | вихідний запит, до 30 МБ | Так, зразково |
| `GET signing/files`, `files/limits` | G | мала | Так |
| `POST signing/files` | G + 2 одночасно + квота + смуга | до 125 МБ, CPU | Так, зразково |
| `GET files/{id}/signature`, `…/originals/{oid}`, `DELETE files/{id}` | G | файл | Так |
| `POST tax-number/challenge` | G | Data Protection | Так |
| `POST tax-number/confirmation` | G + 20/год | перевірка підпису | Так |
| `GET tax-number-evidence/{userId}`, `…/{id}/signature` | G, адміністратор платформи | мала + аудит | Так |

### Вхід, активація, профіль, сповіщення

| Дія | Ліміт | Вартість | Досить? |
| --- | --- | --- | --- |
| `GET auth/context` (анонім) | G за адресою | antiforgery; з входом — читання по організаціях | Прийнятно |
| `POST auth/login` | A + throttle + guard | PBKDF2, аудит | Частково (08, 09) |
| `POST login/passkey/options`, `POST login/passkey` | A | Data Protection, ES256/RS256 | Частково (08) |
| `GET login/pending`, `GET login/authenticator` | G | мала | Так |
| `POST login/two-factor`, `login/recovery`, `login/authenticator` | A + `AccountLockout` | мала | Так |
| `POST auth/logout` | A | мала | **Ні: вихід не можна блокувати (08)** |
| `POST auth/password` | A + `AccountLockout` | PBKDF2 ×2 | Ключ має бути за особою (08) |
| `PUT auth/language` | G | мала | Так |
| `GET auth/activation`, `DELETE auth/activation` | G | мала | Так |
| `POST auth/activation` | A + 30/10 хв + бюджети кодів | лист | Так, крім IPv6 (09) |
| `POST activation/code`, `POST activation/password` | A + ліміти запиту й особи | Data Protection / PBKDF2 | Так |
| `GET profile`, `PATCH profile` | G + `AccountLockout` для коду | мала | Так |
| `PUT profile/tax-number`, `PUT profile/colors` | G | мала | Так |
| `PUT profile/photo` | G, 15 МБ + черга фото | CPU | Так |
| `POST profile/email/code` | A + 5/год | лист | Так |
| `POST profile/email/confirmation` | A + 5 спроб/год | мала | Так |
| `POST recovery-codes`, `POST sign-out-everywhere` | A | хеші | Ключ за особою (08) |
| `GET profile/passkeys`, `DELETE passkeys/{id}` | G | мала | Так |
| `POST passkeys/options`, `POST passkeys` | A | WebAuthn, до 10 ключів | Ключ за особою (08) |
| `GET notifications`, `unread-count` | G | по організаціях особи | Прийнятно |
| `PUT {id}/read`, `PUT read`, `DELETE {id}`, `DELETE read` | G | пакетне оновлення | Так |

### Адміністрування

| Дія | Ліміт | Вартість | Досить? |
| --- | --- | --- | --- |
| `GET organizations`, `GET organizations/{code}` | G, адмін платформи | розмір БД, обхід файлів | Прийнятно |
| `POST suspend`, `resume`, `rotate-passwords`, `DELETE organizations/{id}` | G + замок життєвого циклу | висока, послідовна | Так |
| `GET audit-entries` | G | `ILIKE` по журналах, для платформи — всі БД | Дороге читання (04) |
| `GET permissions`, `permissions/system-roles` | G | константи | Так |
| `GET roles`, `GET roles/{id}`, `POST`, `PUT`, `DELETE roles` | G | мала; видалення обходить організації | Так |
| `GET unit-types`, `GET {id}`, `POST`, `PUT`, `DELETE` | G | мала | Так |
| `GET organization-units`, `list`, `options`, `{id}`, `{id}/staff` | G | дерево цілком, межа — розмір структури | Прийнятно |
| `POST organization-units` | G | створення організації — БД у фоні | Так (лише адмін платформи) |
| `PUT organization-units/{id}` | G | мала | Так |
| `GET user-exports`, `POST user-exports` | G | **усі особи області, без сторінок** | Ні: потрібно ~10/год (04) |
| `POST user-imports` | G + 20/год, 5 МБ | до 10 000 рядків | Так |
| `GET user-imports/roles`, `GET user-imports/template` | G | мала | Так |
| `GET users`, `POST users/searches`, `GET users/units`, `GET users/roles`, `GET users/{id}` | G | сторінка до 100 | Так |
| `POST users`, `PUT users/{id}`, `PUT status` | G | лист, права по організаціях | Прийнятно |
| `POST users/{id}/invitations` | G | лист щоразу | Бажано паузу (10) |
| `POST password-resets`, `DELETE authenticator`, `DELETE sessions` | G | лист | Так |

### Поза контролерами

| Адреса | Ліміт | Досить? |
| --- | --- | --- |
| Хаб `/api/v1/live` | G лише на відкриття | Ні (07) |
| `/health/live` | немає | Так, без БД |
| `/health/ready` | немає | Ні (03) |
| SPA fallback, `/app/*` | немає, але автентифікація працює | Ні (03) |
| Невідомі `/api/*` | G | Так |
| Статичні файли | немає, до автентифікації | Так |

## Перевірено і добре

| Вимога | Джерело | Що робить код | Де | Висновок |
| --- | --- | --- | --- | --- |
| Довіряти `X-Forwarded-For` лише відомим проксі | Microsoft, forwarded headers | `ForwardLimit = 1`, списки довірених, типово loopback; nginx **перезаписує** заголовок | `WebServiceCollectionExtensions.cs:140-160`; `DEPLOYMENT.md:110`, `:124` | Підробка не проходить |
| Ключі розділів не з довільного вводу | Microsoft, rate limiting | лише ідентифікатор особи або адреса; IPv4-mapped зведено | `ClientAddress.cs`, `PersonRateLimits.cs:19-30` | Добре, крім RATE-09 |
| Обхід через `/o/{code}` | — | код переноситься в `PathBase` до лімітера | `WebApplicationExtensions.cs:43`, `:66` | Обходу немає |
| Перебір пароля | ASVS 6.3.1 | спроба резервується атомарно до хешу; окремо джерело, адреса, відомий пристрій | `SignInHandler.cs:64-73`, `SignInGuardStore.cs` | Сильніше за типову практику |
| Блокування не шкодить власнику | ASVS 6.1.1 | відомий пристрій має власний лічильник | `SignInHandler.cs:152-159` | Добре, крім RATE-08 |
| Обмежена пам'ять throttle | CWE-770 | не більше 100 000 джерел | `SignInThrottle.cs:145` | Добре |
| Коди поштою обмежені | ASVS 6.6.3 | 5/год на мережу, 20 на адресу, далі довгі коди | модуль Identity, активація | Добре |
| Розмір сторінки перевіряє сервер | API4:2023 | не більше 100; злиті списки обмежені | `PageRequest.cs:23` | Добре |
| Стиснені файли перевіряються до розпакування | ASVS 5.2.3 | `SafeZip`, `WorkbookGuard`, межі PDF/XML | `PdfLimits.cs:84`, `:114` | Добре |
| Піксельні бомби | ASVS 5.2.6 | межі пікселів, 20 с, справедлива черга | `ImageFairness.cs:44-48`, `VipsImageProcessor.cs` | Добре |
| Квота файлів | ASVS 5.2.4 | резервування під замком | `SignedFileQuota.cs:26` | Добре лише для інструмента підпису |
| Справедливий розподіл дорогої смуги | AWS, fairness | частка на особу, перша черга першою, межа пам'яті, дедлайни | `RelayLane.cs`, `EuSignRelay` | Зразково |
| HTTP/2 Rapid Reset, CVE-2023-44487 | F5 | nginx із типовими `keepalive_requests` і `http2_max_concurrent_streams`; до Kestrel — HTTP/1.1 | `DEPLOYMENT.md:91-131` | Приклад не послаблює типових меж |
| MadeYouReset, CVE-2025-8671 | CERT/CC VU#767506 | Kestrel: Microsoft — «Not Affected»; nginx: статус «Unknown» | — | Kestrel добре, nginx не підтверджено |
| Обхід мінімальної швидкості тіла, CVE-2026-133296 | бюлетень | виправлено в 11.0.1; старт відмовляє старішому runtime | `RuntimeVersion.cs:26` | Закрито |
| HTTP/3 | — | не вмикається | `WebServiceCollectionExtensions.cs:96` | Поверхні немає |
| Межа часу запиту до БД | API4:2023 | `statement_timeout` 2 хв на ролях застосунку | `OrganizationDatabaseAdmin` | Добре |

## Прийняті ризики, які варто переглянути

1. **Ліміти в пам'яті одного сервера** (`docs/threat-model.md:195`). Для одного сервера рішення слушне. Microsoft прямо пише, що фактичний ліміт множиться на кількість екземплярів. Варто додати попередження на старті, коли `Organizations:Servers > 1`: зараз така конфігурація мовчки послаблює захист входу за джерелом.
2. **Активація: чотири мережі вичерпують коди адреси** (R1-N01). Аргумент про «чотири мережі» слабкий для IPv6, де один абонент має 256 або більше /64. Ієрархія префіксів із RATE-09 повертає рішенню його зміст.
3. **Файли-сироти документів і чатів не прибираються** (огляд 2026-12-06, L29). Саме рішення обґрунтоване, але без квоти й моніторингу місця (RATE-01) воно робить заповнення диска незворотним без оператора.

## Кілька серверів: рекомендований дизайн

| Шар | Що тримає | Де стан | Якщо сховище недоступне |
| --- | --- | --- | --- |
| Край (nginx/балансувальник) | грубі ліміти за адресою, з'єднання, розмір тіла | пам'ять nginx | — |
| Безпека: вхід, коди, другий фактор | точні лічильники | **PostgreSQL**, як уже `sign_in_guards` і `AccountLockout`; перенести туди й `SignInThrottle` | відмова (fail closed) |
| Загальний API, коментарі, звернення | token bucket або лічильник із ковзним вікном | **Redis/Valkey**, один Lua-скрипт на рішення | локальний ліміт ÷ кількість серверів (fail open) |
| Одночасність і смуги (підписи, зображення, PDF, хеші) | ресурси *цього* сервера | пам'ять процесу | — |
| Квоти диска | байти | PostgreSQL | відмова |

Чому так:
- Читання й запис лічильника окремими командами дають гонку, тому Redis потребує атомарного скрипту.
- PostgreSQL для кожного запиту API не радю: рядок на запит навантажить саме той майстер, який треба берегти. Для рідкісних подій входу він доречний.
- Redis однаково потрібен для backplane SignalR, тож нового компонента заради лімітів не з'являється.
- Проміжний крок без Redis: поділити `RateLimits:Api` на `Organizations:Servers`. Це справедливо лише за рівномірного балансування.
- Нові ліміти спершу вмикати в режимі спостереження (рахувати, не відмовляти) і дивитися метрики `Microsoft.AspNetCore.RateLimiting`.

**Порядок робіт:** 1) RATE-01 п. 1, `ToLookup` у RATE-05, RATE-06, `logout` у RATE-08, RATE-11, `nginx -v` — малі зміни; 2) RATE-02, 03, 04, 07; 3) квоти, RATE-09, 10, 12, 13; 4) Redis — лише перед другим сервером.

## Не перевірено

- Нічого не навантажувалося: пороги падіння пам'яті, потоків і пулів — розрахунок.
- Версія й фактична конфігурація nginx на сервері, наявність IPv6, розкладка томів.
- Прибирання неактивних розділів у `PartitionedRateLimiter` відоме мені з роботи бібліотеки; її вихідний код у цьому аудиті не відкривався.
- Плани запитів PostgreSQL (`ILIKE`, список чатів) на великих даних.
- Час одного хешу пароля на цільовому сервері.
- Статус nginx щодо MadeYouReset: первинної заяви F5 не знайдено.
- Поведінка клієнта при 429 перевірена лише пошуком по коду, не в браузері.
- Дозвіл на читання тіла в `/eusign/proxy` після зниження глобальної межі до 1 МБ треба перевірити під час виправлення.

## Джерела

«Прочитано» означає, що сторінку відкрито; більшість читалася через інструмент, який повертає стислий переказ, тому дослівних цитат немає.

1. Rate limiting middleware in ASP.NET Core — https://learn.microsoft.com/en-us/aspnet/core/performance/rate-limit?view=aspnetcore-10.0 — прочитано. Порядок middleware, `RetryAfter`, ланцюжки, множення лімітів на екземпляри.
2. Configure options for Kestrel — https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/kestrel/options?view=aspnetcore-10.0 — прочитано. Межі з'єднань, розмір тіла, застереження щодо довільних чисел.
3. Security considerations in SignalR — https://learn.microsoft.com/en-us/aspnet/core/signalr/security?view=aspnetcore-10.0 — прочитано. Буфер 32 КБ на з'єднання.
4. Proxy servers and load balancers — https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0 — прочитано. `KnownProxies`, `ForwardLimit`.
5. ASP.NET Core Best Practices — https://learn.microsoft.com/en-us/aspnet/core/fundamentals/best-practices?view=aspnetcore-10.0 — прочитано. Блокування потоків, великі тіла в пам'яті.
6. OWASP API4:2023 — https://api-security.owasp.org/editions/2023/en/0xa4-unrestricted-resource-consumption — прочитано. Перелік обов'язкових меж.
7. OWASP API6:2023 — https://api-security.owasp.org/editions/2023/en/0xa6-unrestricted-access-to-sensitive-business-flows — прочитано. Зловживання бізнес-потоками.
8. ASVS 5.0 V2 — https://raw.githubusercontent.com/OWASP/ASVS/master/5.0/en/0x11-V2-Validation-and-Business-Logic.md — прочитано. 2.4.1.
9. ASVS 5.0 V5 — https://raw.githubusercontent.com/OWASP/ASVS/master/5.0/en/0x14-V5-File-Handling.md — прочитано. 5.2.1–5.2.6.
10. ASVS 5.0 V6 — https://raw.githubusercontent.com/OWASP/ASVS/master/5.0/en/0x15-V6-Authentication.md — прочитано. 6.1.1, 6.2.9, 6.3.1, 6.6.3.
11. ASVS 5.0 V15 — https://raw.githubusercontent.com/OWASP/ASVS/master/5.0/en/0x24-V15-Secure-Coding-and-Architecture.md — прочитано. 15.2.2, 15.4.4.
12. ASVS 5.0 V16 — https://raw.githubusercontent.com/OWASP/ASVS/master/5.0/en/0x25-V16-Security-Logging-and-Error-Handling.md — прочитано. 16.3.3.
13. OWASP DoS Cheat Sheet — https://cheatsheetseries.owasp.org/cheatsheets/Denial_of_Service_Cheat_Sheet.html — прочитано. Дешеві перевірки першими.
14. RFC 6585 — https://www.rfc-editor.org/rfc/rfc6585.html — прочитано. §4: `Retry-After` необов'язковий.
15. RFC 9110 — https://httpwg.org/specs/rfc9110.html — прочитано частково. §10.2.3.
16. draft-ietf-httpapi-ratelimit-headers — https://datatracker.ietf.org/doc/draft-ietf-httpapi-ratelimit-headers/ — прочитано. Версія 12, ще чернетка.
17. nginx limit_req — https://nginx.org/en/docs/http/ngx_http_limit_req_module.html — прочитано. Типовий статус 503, `burst`, `nodelay`.
18. nginx limit_conn — https://nginx.org/en/docs/http/ngx_http_limit_conn_module.html — прочитано. HTTP/2: кожен запит — з'єднання.
19. nginx core module — https://nginx.org/en/docs/ngx_core_module.html — прочитано. `worker_connections` 512, рахує й проксовані.
20. nginx http core module — https://nginx.org/en/docs/http/ngx_http_core_module.html — прочитано. Тайм-аути, буферизація тіла.
21. nginx security advisories — https://nginx.org/en/security_advisories.html — прочитано. Виправлені версії 2026 року.
22. Cloudflare, nginx2root — https://blog.cloudflare.com/nginx2root/ — прочитано. CVE-2026-123007 і CVE-2026-123633, уражені конфігурації.
23. F5, HTTP/2 Rapid Reset — https://www.f5.com/company/blog/http-2-rapid-reset-attack-impacting-f5-nginx-products — прочитано. Типові значення як захист.
24. CERT/CC VU#767506 — https://kb.cert.org/vuls/id/767506 — прочитано. MadeYouReset, статуси постачальників.
25. CVE-2026-133296 — https://corgea.com/advisories/vulnerabilities/CVE-2026-133296 — прочитано (вторинне джерело). Виправлено в 11.0.1.
26. Stripe, rate limiters — https://stripe.com/blog/rate-limiters — прочитано. Чотири типи лімітерів, fail open.
27. AWS, fairness in multi-tenant systems — https://builder.aws.com/content/3Eupj3d2bo4fEvlzYbICMZNhQ3B/fairness-in-multi-tenant-systems — прочитано. Квоти на орендаря, локальні й розподілені ліміти.
28. AWS, load shedding — https://builder.aws.com/content/3Eun1EEyX6p2e3VYNyRLSJzLuMV/using-load-shedding-to-avoid-overload — прочитано. Дешева відмова, обмежені черги.
29. GitHub REST rate limits — https://docs.github.com/en/rest/using-the-rest-api/rate-limits-for-the-rest-api?apiVersion=2022-11-28 — прочитано. Одночасність, бали, ліміт створення вмісту.
30. Cloudflare, rate limiting best practices — https://developers.cloudflare.com/waf/rate-limiting-rules/best-practices/ — прочитано. Рахувати невдачі, бюджет за складністю.
31. Figma, rate limiting — https://www.figma.com/blog/an-alternative-approach-to-rate-limiting/ — прочитано. Гонки token bucket у Redis.
32. Redis, rate limiters — https://redis.io/tutorials/howtos/ratelimiting/ — прочитано. Порівняння алгоритмів, Lua.
33. Google Cloud, rate limiting — https://docs.cloud.google.com/architecture/rate-limiting-strategies-techniques — прочитано. Загальні стратегії, про розподілену узгодженість нічого.
34. RIPE-690 — https://www.ripe.net/publications/docs/ripe-690/ — прочитано. /48 або /56 кінцевому абоненту.
35. Serilog.Sinks.File — https://github.com/serilog/serilog-sinks-file — прочитано. 1 ГБ типово, запис зупиняється.
36. RollingFileSink.cs — https://raw.githubusercontent.com/serilog/serilog-sinks-file/dev/src/Serilog.Sinks.File/Sinks/File/RollingFileSink.cs — прочитано (гілка dev, не точна версія 8.0.0). Переповнення не вважається збоєм.
37. CWE-770 — https://cwe.mitre.org/data/definitions/770.html — прочитано. Квоти на користувача.
38. CVE-2026-70186 (HTTP/3 у Kestrel) — https://osv.dev/vulnerability/CVE-2026-70186 — лише в пошуку. HTTP/3 тут не вмикається.
39. CVE-2025-54500 — https://nvd.nist.gov/vuln/detail/CVE-2025-54500 — лише в пошуку. Дані щодо nginx суперечливі.
40. Maxim Dounin про Rapid Reset — https://mailman.nginx.org/pipermail/nginx/2023-October/JZWRGUQ5KDKWRFUNTHGHNU6O2N5YO4JP.html — лише в пошуку.
41. CVE-2026-26130 (SignalR) — https://scout.docker.com/vulnerabilities/id/CVE-2026-26130 — лише в пошуку.
