> Додаток до [основного звіту](../2026-12-22-security-audit.md). Де вони розходяться, чинний основний звіт: рівні й висновки там узгоджено, а повний доступ системного адміністратора визнано задуманою логікою.

# 01. Токени й сесії

Лише читання коду й відкритих джерел: нічого не збирав, не запускав і не змінював. **CONFIRMED** означає, що кожен крок простежено в коді (або в коді ASP.NET Core), а не що атаку відтворено на живому сервері.

Скорочення: AT — access-токен (`__Host-odc.at`), RT — refresh-токен (`__Host-odc.rt`), «родина» — рядок `refresh_token_families`.

Шляхи: `…/Tokens/`, `…/Authentication/`, `…/SignIn/` — це `src/ODC.Platform/Infrastructure/Identity/…`; `People/` — `src/Modules/ODC.Modules.People/`.

**Загалом.** Основа сильна: формат, перевірка й розділення токенів відповідають RFC 8725, ротація — RFC 9700, CSRF закрито на кожному контролері. Слабкі місця — на стиках: зняття посади адміністратора, гонка відкликання з ротацією, простій при відкритій вкладці, втрата cookie на помилці.

## Знахідки

### JWT-01. Знятий адміністратор платформи до 5,5 хв зберігає всі права, зокрема на зміни

**Medium** — потрібен зловмисний (або зламаний) адміністратор платформи й дія у вузькому вікні, але наслідок постійний: він встигає залишити собі іншого адміністратора. **CONFIRMED.**

**Де**
- `People/Users/Commands/UpdateUser/UpdateUserHandler.cs:112-150` — `SetPermissionOverrides`, `SetPositions`, `identity.UpdateAsync`, `SaveMembersAsync`; `InvalidateSessionsAsync` немає.
- `People/Users/Commands/ImportUsers/ImportUsersHandler.cs:319` — сесії завершуються лише для заблокованих; заміна посад (`:350-356`) їх не чіпає.
- `People/Roles/Commands/UpdateRole/UpdateRoleHandler.cs:87` — єдине місце, де втрата платформних дозволів завершує сеанси (зміна *ролі*, не *людини*).
- `src/ODC.Platform/Infrastructure/Tenancy/Authorization/OrganizationPermissions.cs:66-69` — платформні дозволи беруться з токена: `token.Where(PlatformWide.Contains)`, а для `Platform` — `[.. token]`.
- `…/Authentication/JwtAuthenticationHandler.cs:119-130` — зміна перевіряє родину, активність і stamp, але не дозволи. Посада stamp не змінює.

**Сценарій**
1. A і B — адміністратори платформи. A знімає з B посаду в картці.
2. Родина й stamp B не змінилися. Його AT ще містить `administration.all` і `roles.manage` (5 хв + 30 с допуску).
3. B надсилає `POST /api/v1/users` або змінює картку спільника, призначаючи роль адміністратора. `AccessScope.cs:87` дає `Cabinet` за токеном, `UserDirectory.CanAssign` (`People/Users/Services/UserDirectory.cs:287`) пропускає за `roles.manage` з токена.
4. Токен B спливає, але спільник уже адміністратор платформи.

Так само працює вкрадена сесія адміністратора, з якого поспіхом зняли роль замість «Завершити всі сесії».

**Що порушено.** ASVS 5.0 8.3.2 (L3): зміни даних, від яких залежить авторизація, діють негайно, а де ні — потрібні сповіщення й відкат. Також власна документація: `docs/SECURITY-DESIGN.md:32` — «Відібрання платформних дозволів завершує сеанси власників одразу», «Дозволи в access-токені … потрібні лише клієнтові». Обидва твердження для цього шляху хибні.

**Виправлення**
1. Швидке: у картці та імпорті порівняти платформні дозволи до й після; якщо якийсь зник — завершити сеанси **після** `SaveMembersAsync` (інакше оновлення між кроками поверне старі права):
   ```csharp
   var before = await permissions.GetUnionAsync(id, ct);      // до зміни
   …
   await directory.SaveMembersAsync(ct);
   var after = await permissions.GetUnionAsync(id, ct);
   if (before.Except(after).Any(OrganizationPermissions.PlatformWide.Contains))
       await identity.InvalidateSessionsAsync(entity);
   ```
   Найкраще місце — сам `SaveMembersAsync`, щоб новий шлях зміни посад не забув про це.
2. Ґрунтовне (закриває й JWT-06): `OrganizationMiddleware` бере платформні дозволи не з токена, а з бази — через `AccessCache` для читань і без кешу для змін. Токен лишається підказкою для клієнта.

**Тест.** Інтеграційний: увійти другим адміністратором, першим зняти з нього посаду, старим AT надіслати `POST /api/v1/users` → 401/403. Те саме для імпорту й індивідуального дозволу. Нині є лише `RoleAndAuditTests.cs:160` (зміна ролі).

---

### JWT-02. Відкликання родини губиться, коли збігається з ротацією

**Medium** — для атаки потрібен викрадений RT і влучання у вікно в мілісекунди; але збій мовчазний і стосується виходу та виявлення крадіжки. **CONFIRMED** за кодом; частоту не вимірював.

**Де**
- `…/Tokens/RefreshTokenStore.cs:314-325` — `DeleteAsync` ковтає `DbUpdateConcurrencyException`: «Rotated or deleted by a parallel request: it is ended either way at the next attempt».
- `src/ODC.Platform/Infrastructure/Persistence/Configurations/RefreshTokenFamilyConfiguration.cs:25` — `Generation` є concurrency token, тож EF виконує `DELETE … WHERE id = @id AND generation = @прочитане`.
- Виклики: вихід (`RefreshTokenStore.cs:248-283`), повторне використання (`:155-161`), новий вхід замість старого.

**Сценарій**
1. Нападник має RT жертви. Жертва натискає «Вийти»: сервер читає родину з `generation = N`.
2. До `DELETE` запит нападника ротує родину до `N+1`. `DELETE` зачіпає 0 рядків, виняток проковтнуто.
3. Жертва отримує успіх, її cookie видалено. «Наступної спроби» не буде: спробувати вже нікому.
4. Нападник працює далі, до 12 год.

Гірше з повторним використанням: сервер повертає `Reused` і пише в аудит «вхід завершено» (`JwtAuthenticationHandler.cs:275`), хоча родина жива. Нападник може збільшувати шанс, безперервно ротуючи токен: на не-`/api` адресах ліміту немає (JWT-08).

Без нападника: вихід збігається з перепідключенням SignalR, яке ротує токен; відповідь ротації може прийти після виходу й повернути чинні cookie на спільному комп'ютері.

Суміжне: `RevokeAsync` отримує `Context.RequestAborted` (`JwtAuthenticationHandler.cs:207,211`), тож закрита вкладка може скасувати вихід.

**Що порушено.** ASVS 5.0 7.4.1 (L1): після виходу сесія не використовується. NIST SP 800-63B-4, розд. 5.1: секрети стираються або анулюються при виході. RFC 9700 §4.14.2: при виявленні повтору чинний токен відкликається.

**Виправлення.** Видаляти без умови на покоління й без токена скасування запиту:
```csharp
private static Task DeleteAsync(MasterDbContext db, Guid familyId)
    => db.RefreshTokenFamilies.Where(f => f.Id == familyId).ExecuteDeleteAsync(CancellationToken.None);
```
Паралельна ротація після цього оновить 0 рядків, перечитає `null` і поверне `Invalid` (`:142-146`) — цю гілку вже написано. Аудит повторного використання теж писати з `CancellationToken.None`.

**Тест.** У `RefreshTokenRotationTests`: перехоплювач EF між `SELECT` і `DELETE` ротує родину; після `RevokeAsync` новий токен має дати `Invalid`. Другий тест — те саме для гілки `Reused`.

---

### JWT-03. Година простою не спрацьовує, поки відкрита вкладка кабінету

**Medium** — потрібен доступ до залишеного розблокованого комп'ютера, але контроль фактично не діє для кожного, хто не закрив вкладку. **CONFIRMED** за кодом сервера й клієнта; у браузері не перевіряв (заморожена браузером вкладка може поводитися інакше).

**Де**
- `src/ODC.Web/Hosting/WebApplicationExtensions.cs:78` — `CloseOnAuthenticationExpiration = true`.
- `src/ODC.Client/src/shared/realtime/live.ts:120-157` — `onclose` → `scheduleRestart` → новий `start()`.
- `src/ODC.Client/src/app/layout/AppShell.tsx:231-232` — слухачі `ChatSync` і `NotificationSync` змонтовано завжди.
- `…/Tokens/RefreshTokenStore.cs:132` — кожна ротація пересуває `ExpiresAt`.

**Сценарій**
1. Людина відходить, лишивши вкладку.
2. Що 5 хв AT спливає, хаб закривається, клієнт одразу надсилає `negotiate`.
3. Запит автентифікується через RT: ротація, година простою починається знову.
4. Через 3 години кабінет відкритий. Межа — лише абсолютні 12 год.

**Що порушено.** ASVS 5.0 7.3.1 (L2): тайм-аут простою діє відповідно до задокументованих рішень. Документація (`docs/SECURITY-DESIGN.md`) і посібник (`features/help/content/en/account-sessions.tsx:15`) обіцяють вихід після 1 год неактивності.

Чесне застереження: NIST SP 800-63B-4, розд. 5.2, каже, що «session activity SHALL reset the inactivity timeout», і не визначає активності, тож прямого порушення NIST тут немає. Але мета розділу — підтвердити присутність людини, а фоновий запит її не підтверджує.

**Виправлення**
1. Сервер: ротація без ознаки дії людини не пересуває простій. Окреме поле `LastActivityAt`; фонові запити (хаб, `negotiate`) його не оновлюють.
2. Клієнт: на введення, клік чи перехід — не частіше ніж раз на кілька хвилин позначати запит заголовком на кшталт `X-User-Activity: 1` або надсилати `POST /api/v1/auth/activity`.
3. Клієнт: попередження за 2 хв до кінця (рекомендація NIST у розділі про зручність) і локальний вихід.

Увага: нова в .NET 11 опція `EnableAuthenticationRefresh` для SignalR без пункту 1 лише закріпить проблему.

**Тест.** Інтеграційний: 13 разів просунути годинник на 5 хв, щоразу надсилаючи лише `POST /api/v1/live/negotiate`; після 65 хв `GET /api/v1/documents` → 401. Наявний `A_session_left_idle_for_over_an_hour_ends` перевіряє клієнта без хабу.

---

### JWT-04. Викрадений RT у 30-секундному інтервалі не лишає сліду

**Low** — потрібна вже викрадена `HttpOnly`-cookie; сам інтервал прийнято свідомо (I1), нове тут — повна відсутність сигналу. **CONFIRMED.**

**Де.** `…/Tokens/RefreshTokenStore.cs:150-153`: покоління `N-1` протягом 30 с отримує **поточний** токен. Ні запису в журнал, ні порівняння IP чи User-Agent, хоча родина зберігає обидва.

**Сценарій.** Нападник із копією cookie надсилає запит у ті самі 30 с, що й браузер жертви. Обидва мають токен `N+1`. Далі він робить так щоразу, коли спливає AT (раз на 5 хв, момент передбачуваний). Поки обидва встигають у вікно, поколінь не розходиться, виявлення не спрацьовує, до 12 год.

Другий відомий обхід — дочекатися, поки жертва закриє вкладку, і користуватися токеном одноосібно; його описує Auth0. Ротація від нього не захищає в принципі.

**Що порушено.** RFC 9700 §4.14.2 інтервалу не передбачає. Практика галузі його допускає: Okta — 30 с за замовчуванням (0–60), Auth0 — вимкнено, у прикладі 3 с. В обговоренні OAuth WG головне заперечення саме таке: атака у вікні непомітна.

**Виправлення**
1. У гілці інтервалу порівнювати IP (мережу) і User-Agent із записаними; розбіжність — запис `auth.session-anomaly` і лист власникові. Не блокувати: IP змінюється законно.
2. Скоротити інтервал до 10 с: паралельним запитам браузера цього досить.
3. Повідомляти власника про `Reused` — тепер є лише запис аудиту.
4. Перспектива: Device Bound Session Credentials. У Chrome для Windows доступні з версії 145; ключ у TPM робить викрадену cookie непридатною на іншому пристрої. Для решти браузерів нічого не змінюється.

**Тест.** `RefreshAsync` з поколінням `N-1` і іншим User-Agent → є запис аудиту; з тим самим — немає.

---

### JWT-05. Помилка у відповіді стирає щойно ротовані cookie

**Low** — не злом, а випадковий вихід із хибним записом про крадіжку. **CONFIRMED** (код кабінету й `release/11.0` ASP.NET Core).

**Де**
- `WebApplicationExtensions.cs:47` і `:58` — автентифікація (отже, й ротація) виконується всередині `UseExceptionHandler`.
- `ExceptionHandlerMiddlewareImpl.cs:163,298-300` (ASP.NET Core) — перед обробником викликається `context.Response.Clear()`, який очищує всі заголовки, зокрема `Set-Cookie`.
- `src/ODC.Web/Hosting/ApiExceptionHandler.cs:31-75` — через винятки йдуть і очікувані відповіді (409, 503).

**Сценарій**
1. AT сплив; перший запит ротує родину до `N+1`, потім отримує 409 `concurrency` чи 503.
2. Відповідь іде без `Set-Cookie`; у браузері лишився RT `N`.
3. Якщо наступний запит прийде пізніше ніж за 30 с, це «повторне використання»: родину видалено, в аудиті — «Повторно використано старий refresh-токен».

Те саме, коли відповідь не дійшла (обрив мережі, закрита вкладка). Коментар у `JwtAuthenticationHandler.cs:90-93` («rotated only when the browser is certain to receive its successor») обіцяє більше, ніж є. Хибні записи ще й привчають не зважати на справжні.

**Виправлення.** Додавати cookie в `Response.OnStarting` — так уже зроблено із заголовками безпеки (`SecurityHeadersMiddleware.cs:60`), і `Clear()` цих обробників не знімає. Для втрачених відповідей: зберігати, чи наступник хоч раз пред'явлено; якщо ні, повтор безпосереднього попередника — причина завершити вхід, але не подія «крадіжка».

**Тест.** Інтеграційний: просунути годинник на 6 хв, надіслати запит, що дає 409 через виняток; у відповіді мають бути обидві `Set-Cookie`.

---

### JWT-06. Витік ключа підпису дає повні права, зокрема на зміни

**Low** — передумова важка (читання PEM або ключа в `App_Data/keys` разом із ключами Data Protection), наслідок — повний контроль. **CONFIRMED.**

**Де.** `OrganizationPermissions.cs:66-69`; `JwtAuthenticationHandler.cs:107-139`.

**Що може власник ключа**
- **Читання:** AT із будь-яким `sub` і `administration.all` — усе в усіх організаціях. `GET` родину не перевіряє.
- **Зміни:** `FindCurrentStampAsync` перевіряє лише пару `sub` + `sid`. Звичайний користувач із ключем бере **власні** `sub` і `sid`, дописує `administration.all` — і змінює дані як адміністратор платформи.
- **Не може:** підробити крок 2FA (у `2fa+jwt` відбиток stamp, якого немає в токенах) чи RT (окремий ключ у кожної родини).

**Що порушено.** Прямої вимоги немає: будь-який JWT тримається на ключі. Ризик збільшує те, що сервер читає найвищі права з токена, хоча джерело істини — база (ASVS 5.0 8.3.2).

**Виправлення.** Друга частина JWT-01: платформні дозволи — з бази. Тоді підроблений AT дає щонайбільше чуже читання на час життя ключа, а не адміністрування. Плюс заміна ключа за JWT-07.

**Тест.** Підписати тестовим ключем AT звичайного користувача з `administration.all` і його справжнім `sid` → `POST /api/v1/users` дає 403.

---

### JWT-07. Немає періоду, коли чинні старий і новий ключі підпису

**Low** — збій доступності під час заміни ключа або за хибного налаштування кількох серверів. Відсутність другого ключа **CONFIRMED**; масові виходи **PLAUSIBLE** (залежать від балансувальника, не відтворював).

**Де.** `…/Tokens/JwtTokenService.cs:285,294` — один `IssuerSigningKey`; `JwtSigningKey.cs:54-56` — один ключ. Попередження про кілька серверів без `SigningKeyPath` немає: `Organizations:Servers` перевіряє лише `DatabaseInitializer.cs:606` (папка резервних копій) і підрахунок з'єднань.

**Сценарій.** Під час почергової заміни PEM сервер 1 має новий ключ, сервер 2 — старий. Кожен відхиляє AT другого й ротує RT. Паралельні запити сторінки розходяться між серверами, покоління зростає на 2 й більше за секунди, і запізнілий запит із поколінням `N-2` вважається повтором: інтервал пробачає лише `N-1`. Родину видалено. Pending-вхід 2FA на іншому сервері теж не перевіриться.

Отже, «Заміна ключа не завершує входи» (`SECURITY-DESIGN.md:31`) правдиве для одного сервера.

**Виправлення**
```csharp
IssuerSigningKeys = [_key.Current, .. _key.Previous],   // Authentication:Jwt:PreviousSigningKeyPaths
TryAllIssuerSigningKeys = false,                        // вибір лише за kid
```
Порядок заміни: новий ключ додати як перевірочний на всі сервери → зробити підписувальним → старий прибрати через 10 хв. RFC 7517 §4.5 призначає `kid` саме для цього. На старті: `Organizations:Servers > 1` без `SigningKeyPath` — відмова поза Development.

**Тест.** AT, підписаний попереднім ключем, приймається; з невідомим `kid` — ні; старт із двома серверами без PEM відхиляється.

---

### JWT-08. Оновлення токена виконується до обмеження частоти

**Low** — навантаження на базу без межі, але від автентифікованої людини, яку видно. **CONFIRMED** за кодом; навантаження не вимірював.

**Де**
- `WebApplicationExtensions.cs:58,66` — `UseAuthentication` перед `UseRateLimiter`.
- `WebServiceCollectionExtensions.cs:205-216` — для адрес поза `/api` — `GetNoLimiter("none")`.
- `JwtAuthenticationHandler.cs:270-308` — оновлення: `SELECT` + `UPDATE` родини, користувач, членства, дозволи **в базі кожної організації** людини.

**Сценарій.** Клієнт надсилає лише RT (без AT) на `/media/…` або довільний маршрут, щоразу беручи новий токен. Кожен запит — повне оновлення. На `/api` ліміт 300/хв спрацює лише після цієї роботи. Анонім із правильно сформованим RT дістає один `SELECT` на запит.

**Виправлення**
1. Не ротувати, якщо родину щойно ротовано (наприклад, менш ніж 10 с тому) з цим самим поколінням: видати лише AT.
2. Лічильник оновлень на родину (скажімо, 30/хв) до читання дозволів.
3. Грубий ліміт за адресою перед автентифікацією — у nginx (`limit_req`); у `docs/DEPLOYMENT.md` його немає.

**Тест.** 100 запитів поспіль лише з RT → після межі 429, а кількість SQL-команд не зростає.

---

### JWT-09. Access-токен у cookie містить ім'я та пошту відкритим текстом

**Low** — cookie `HttpOnly`, тож прочитати її може лише той, хто має профіль браузера чи знімок трафіку на проксі. Але це пряма заборона стандарту. **CONFIRMED.**

**Де.** `…/SignIn/AppUserClaimsPrincipalFactory.cs:37-46` додає `odc:full_name`, `odc:short_name`, `odc:photo`; базова фабрика Identity додає `name` (логін, тобто пошту) й `email` (`DependencyInjection.cs:221-222`). `JwtTokenService.cs:178-181` копіює все в підписаний, але не зашифрований JWT.

**Що порушено.** NIST SP 800-63B-4, розд. 5.1.1: cookie сесії «SHALL NOT contain cleartext personal information». Base64url — не шифрування. RFC 9068 §6 радить шифрувати або прибирати такі твердження. Чернетка OAuth для браузерних застосунків (§6.1.3.2) — SHOULD шифрувати cookie з AT.

**Виправлення.** Лишити `sub`, `sid`, `auth_time`, `amr`, мову й ознаку фото. Ім'я та пошту `GET /api/v1/auth/context` читатиме з бази (тепер `AuthController.cs:64` бере їх із токена). Інші місця, де читаються `FullName` і `Identity.Name`, треба перевірити. Альтернатива без зміни коду читання — загорнути AT у Data Protection.

**Тест.** Розібрати виданий AT: набір claims збігається зі списком дозволених.

---

### JWT-10. Дрібне зміцнення

**Info**, усе **CONFIRMED**.

| Що | Де | Порада |
|---|---|---|
| Межі налаштувань не перевіряються: можна задати AT на добу, допуск на годину чи абсолютний строк на рік | `SettingsValidation.cs:50,198-208`; `JwtOptions.cs:34-51` | поза Development відмовляти: AT > 15 хв, допуск > 2 хв, інтервал > 60 с, простій > 1 год, абсолютний > 24 год (NIST AAL2) |
| Немає `client_id`, обов'язкового за RFC 9068 §2.2, хоча токен названо `at+jwt` | `JwtTokenService.cs:310-322` | додати сталу `client_id: "odc-web"` або написати, що профіль дотримано частково |
| Немає списку активних сесій: лише «Вийти на інших пристроях» | `features/profile/pages/SecurityPage.tsx:243` | ASVS 7.5.2 (L2): показати пристрій, мережу, час; дані в родині вже є |
| Відповідь із новими токенами поза `/api` не має власного `no-store` | `JwtAuthenticationHandler.cs:330-338`; `SecurityHeadersMiddleware.cs:81-84` | ставити `Cache-Control: no-store` там, де додаються cookie (RFC 6749 §5.1 вимагає цього для відповідей із токенами) |
| Вихід не надсилає `Clear-Site-Data` | `JwtAuthenticationHandler.cs:202-215` | `Clear-Site-Data: "cache", "storage"` (OWASP Session Management) |
| Файл ключа пишеться неатомарно, права звужуються після запису | `JwtSigningKey.cs:136-139` | тимчасовий файл одразу з `0600`, потім перейменування. Вміст зашифровано, тож ризик малий |
| Origin хабу перевіряється вже після з'єднання | `src/ODC.Web/Realtime/LiveHub.cs:47-57` | перенести перевірку перед `MapHub`: тепер чуже походження сусіднього піддомену встигає створити з'єднання |
| Немає перевірки `Sec-Fetch-Site` | `src/ODC.Platform/Endpoints/AntiforgeryEndpointFilter.cs` | другий шар: `cross-site` і `same-site` на змінах → 400. Автоматичний захист .NET 11 тут не діє: він зважає лише на кінцеві точки з `IAntiforgeryMetadata` |

## Перевірено і добре

| Вимога | Джерело | Що робить код | Де | Висновок |
|---|---|---|---|---|
| Алгоритм задає сервер, `none` відхилено | RFC 8725 §3.1–3.2; ASVS 9.1.2 | `ValidAlgorithms = [ES256]`, `RequireSignedTokens` | `JwtTokenService.cs:286,292` | добре |
| Ключ лише з налаштувань, `kid` не шукає файлів чи адрес | RFC 8725 §3.10; ASVS 9.1.3 | один ключ у пам'яті, `TryAllIssuerSigningKeys = false` | `JwtTokenService.cs:285-294` | добре |
| ES256 лише з P-256 | RFC 7518 §3.4 | `EnsureP256PrivateKey` | `JwtSigningKey.cs:85-92,120-150` | добре |
| Різні типи токенів не взаємозамінні | RFC 8725 §3.11–3.12; ASVS 9.2.2–9.2.4 | різні `typ` і `aud` | `JwtTokenService.cs:280-299` | добре |
| Строк обов'язковий, один годинник | RFC 7519 §4.1.4; ASVS 9.2.1 | власний `LifetimeValidator` на `TimeProvider`, без `exp` — відмова; допуск 30 с | `JwtTokenService.cs:249-269` | добре |
| AT не переживає родину | RFC 9700 | `notAfter` обрізає `exp` | `JwtTokenService.cs:169-173` | добре |
| Ротація або прив'язка RT | RFC 9700 §2.2.2, §4.14.2 | нове покоління на кожне оновлення, старе відкликає родину | `RefreshTokenStore.cs:130-161` | добре, крім JWT-02 |
| Ентропія й підробка RT | ASVS 7.2.3 | HMAC з окремим ключем родини, порівняння за сталий час; підробка родину не чіпає | `RefreshToken.cs:52-119`; `RefreshTokenStore.cs:119-122` | добре |
| Абсолютний строк не подовжується | NIST розд. 2.2; ASVS 7.3.2 | 12 год від `CreatedAt` (NIST: SHOULD ≤ 24) | `RefreshTokenStore.cs:132` | добре |
| Нова сесія на вхід, стара завершується | ASVS 7.2.4 | нова родина, стара відкликається | `JwtAuthenticationHandler.cs:178-195` | добре |
| Блокування завершує сесії | ASVS 7.4.2, 7.4.5 | новий stamp, зміни відмовляються одразу | `SetUserStatusHandler.cs:72`; `RevokeUserSessionsHandler.cs:33` | добре |
| Вхід не переживає дії адміністратора | — | `FOR SHARE` при створенні, умовна прив'язка stamp | `RefreshTokenStore.cs:49-89,188-200` | добре |
| Крок 2FA одноразовий | — | `jti` у спільній таблиці, відбиток stamp | `TwoFactorRedemptions.cs`; `TwoFactorJwtHandler.cs` | добре |
| Атрибути cookie | 6265bis §4.1.3.2; ASVS 3.3.1–3.3.4 | `__Host-`, `Secure`, `HttpOnly`, `Path=/`, `Lax` (2FA й antiforgery — `Strict`) | `JwtAuthenticationHandler.cs:239-247` | добре |
| Підкидання cookie з піддомену | PortSwigger «Cookie Chaos» | розбір ASP.NET Core пропускає лише SP/HT, ім'я — тільки символи `token`; ім'я з U+2000 чи U+0085 відкидається, а не обрізається | `CookieHeaderParserShared.cs` (`release/11.0`) | не вразливо |
| CSRF, CSRF входу й виходу | ASVS 3.5.1; OWASP CSRF | заголовок `X-CSRF-TOKEN` на кожному контролері, також анонімному | `ApiControllers.cs:82-87` | добре |
| `GET` не змінює даних | ASVS 3.5.3 | пошук команд за `HttpGet` нічого не дав; перегляд новини — `POST` | контролери модулів | добре |
| Виклики хабу | Microsoft, SignalR authn/authz | єдиний метод — `Typing`; з'єднання закривається зі строком AT | `LiveHub.cs:64-87` | добре |
| Ключі Data Protection | Microsoft, DP overview | у майстер-базі, спільне ім'я застосунку, сертифікат обов'язковий у Production, підтримано старі сертифікати | `DependencyInjection.cs:280-310` | добре |
| Відомі вразливості | метадані випусків .NET | мінімум 11.0.1 — останній випуск від 08.12.2026. CVE-2026-40372 (Data Protection) стосується 10.0.0–10.0.6 | `Hosting/RuntimeVersion` | добре |

**Порівняння з DPoP і BFF.** DPoP (RFC 9449) прив'язує токен до ключа в браузері, але потребує заголовка на кожному запиті, якого не мають переходи, зображення й WebSocket. Модель кабінету — по суті BFF: токени недоступні скриптам. Відмова від DPoP обґрунтована; ближча заміна — DBSC (JWT-04).

## Прийняті ризики, які варто переглянути

1. **Читання до 5 хв після відкликання** (`docs/threat-model.md:194`). Довід — економія запиту до бази. Але `OrganizationMiddleware` і так на кожен запит звертається до членств, тож перевірка родини з кешем на 5–10 с майже нічого не коштує. ASVS 7.4.1 (рівень 1) вимагає припинити **будь-яке** використання сесії; для документів організації п'ять хвилин читання після блокування — помітне вікно. Раджу закрити.
2. **Інтервал 30 с** (review I1). Залишити можна, але коротший і зі слідом: JWT-04.
3. **Кеш дозволів на інших серверах до 1 хв** (`SECURITY-DESIGN.md:32`). Для одного сервера неістотно. Коли серверів стане кілька, для змін варто читати дозволи без кешу або скидати його через `LISTEN/NOTIFY`.

## Не перевірено

- Жодної атаки не відтворено: заборонено запускати сервер, тести й базу. Для JWT-02, JWT-07 і JWT-08 немає виміряної частоти чи навантаження.
- JWT-03 не перевірено в браузері, зокрема із замороженими вкладками.
- Розмір AT з найдовшими іменами: за моєю оцінкою близько 3 КБ за межі 4096 байтів (ASVS 3.3.5), але не вимірював.
- З 24 CVE випуску 11.0.1 відкрив опис чотирьох. Advisories саме для `Microsoft.IdentityModel` 8.25.0 пошук не знайшов; це не доказ їх відсутності.
- Чи .NET 11 зачіпала CVE-2026-70175 (листи Identity на неперевірену адресу): OSV версій 11 не називає, але CVE є у списку 11.0.0. Кабінет має власну активацію.
- OWASP JWT Cheat Sheet не відкрився.
- Реальні налаштування nginx і робочого середовища.

## Джерела

«Частково» — прочитано потрібні розділи, не весь документ.

1. RFC 9700, OAuth 2.0 Security BCP — https://www.rfc-editor.org/rfc/rfc9700.txt — прочитано (частково) — ротація, відкликання; інтервалу не передбачено.
2. RFC 8725, JWT BCP — https://www.rfc-editor.org/rfc/rfc8725.txt — прочитано — перелік вимог §3.1–3.12.
3. draft-ietf-oauth-rfc8725bis-09 — https://www.ietf.org/archive/id/draft-ietf-oauth-rfc8725bis-09.html — прочитано — нові §3.13–3.15 стосуються JWE/PBES2, яких тут немає.
4. RFC 9068 — https://www.rfc-editor.org/rfc/rfc9068.txt — прочитано — `client_id` обов'язковий; §6 про приватність.
5. RFC 9449, DPoP — https://www.rfc-editor.org/rfc/rfc9449.txt — прочитано (частково) — що дає прив'язка до ключа.
6. RFC 7519 — https://www.rfc-editor.org/rfc/rfc7519.txt — прочитано (частково) — допуск «не більше кількох хвилин».
7. RFC 7518 — https://www.rfc-editor.org/rfc/rfc7518.txt — прочитано (частково) — §3.4, ES256 і P-256.
8. RFC 7517 — https://www.rfc-editor.org/rfc/rfc7517.txt — прочитано (частково) — §4.5, `kid` для заміни ключів.
9. RFC 6749 — https://www.rfc-editor.org/rfc/rfc6749.txt — прочитано (частково) — §5.1, `no-store`.
10. draft-ietf-httpbis-rfc6265bis-22 — https://www.ietf.org/archive/id/draft-ietf-httpbis-rfc6265bis-22.txt — прочитано (частково) — правила `__Host-`, порівняння без регістру.
11. draft-ietf-oauth-browser-based-apps — https://datatracker.ietf.org/doc/html/draft-ietf-oauth-browser-based-apps — прочитано (частково) — вимоги до BFF.
12. NIST SP 800-63B-4 — https://pages.nist.gov/800-63-4/sp800-63b.html — прочитано (частково) — строки AAL2, розд. 5 про сесії й cookie.
13. OWASP ASVS 5.0 V7 — https://raw.githubusercontent.com/OWASP/ASVS/master/5.0/en/0x16-V7-Session-Management.md — прочитано — сесії.
14. OWASP ASVS 5.0 V8 — https://raw.githubusercontent.com/OWASP/ASVS/master/5.0/en/0x17-V8-Authorization.md — прочитано (частково) — 8.3.2, негайна дія змін.
15. OWASP ASVS 5.0 V9 — https://raw.githubusercontent.com/OWASP/ASVS/master/5.0/en/0x18-V9-Self-contained-Tokens.md — прочитано — самодостатні токени.
16. OWASP ASVS 5.0 V3 — https://raw.githubusercontent.com/OWASP/ASVS/master/5.0/en/0x12-V3-Web-Frontend-Security.md — прочитано (частково) — cookie і CSRF.
17. OWASP Session Management Cheat Sheet — https://cheatsheetseries.owasp.org/cheatsheets/Session_Management_Cheat_Sheet.html — прочитано — простій, вихід, `Clear-Site-Data`.
18. OWASP CSRF Prevention Cheat Sheet — https://cheatsheetseries.owasp.org/cheatsheets/Cross-Site_Request_Forgery_Prevention_Cheat_Sheet.html — прочитано — Fetch Metadata, CSRF входу.
19. Microsoft, Prevent CSRF attacks (.NET 11) — https://learn.microsoft.com/en-us/aspnet/core/security/anti-request-forgery?view=aspnetcore-11.0 — прочитано (частково) — межі автоматичного захисту.
20. Microsoft, Data Protection overview — https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/overview?view=aspnetcore-11.0 — прочитано — запис у сховище ключів = повний доступ.
21. Microsoft, SignalR authn/authz — https://learn.microsoft.com/en-us/aspnet/core/signalr/authn-and-authz?view=aspnetcore-11.0 — прочитано — кешований користувач з'єднання, `EnableAuthenticationRefresh`.
22. ASP.NET Core, ExceptionHandlerMiddlewareImpl.cs — https://raw.githubusercontent.com/dotnet/aspnetcore/release/11.0/src/Middleware/Diagnostics/src/ExceptionHandler/ExceptionHandlerMiddlewareImpl.cs — прочитано (частково) — очищення відповіді.
23. ASP.NET Core, ResponseExtensions.cs — https://raw.githubusercontent.com/dotnet/aspnetcore/main/src/Http/Http.Extensions/src/ResponseExtensions.cs — прочитано — `Headers.Clear()`.
24. ASP.NET Core, CookieHeaderParserShared.cs — https://raw.githubusercontent.com/dotnet/aspnetcore/release/11.0/src/Http/Shared/CookieHeaderParserShared.cs — прочитано — розбір імен cookie.
25. ASP.NET Core, RequestCookieCollection.cs — https://raw.githubusercontent.com/dotnet/aspnetcore/main/src/Http/Http/src/Internal/RequestCookieCollection.cs — прочитано — імена без урахування регістру.
26. ASP.NET Core, DefaultCsrfProtection.cs — https://raw.githubusercontent.com/dotnet/aspnetcore/release/11.0/src/DefaultBuilder/src/Internal/DefaultCsrfProtection.cs — прочитано (частково) — рішення за `Sec-Fetch-Site`.
27. PortSwigger, Cookie Chaos — https://portswigger.net/research/cookie-chaos-how-to-bypass-host-and-secure-cookie-prefixes — прочитано — обхід префіксів.
28. Auth0, Refresh Token Rotation — https://auth0.com/docs/secure/tokens/refresh-tokens/refresh-token-rotation.md — прочитано — виявлення повтору.
29. Auth0, Configure Refresh Token Rotation — https://auth0.com/docs/secure/tokens/refresh-tokens/configure-refresh-token-rotation.md — прочитано — інтервал вимкнено за замовчуванням.
30. Auth0, Detecting Hijacking and Misuse — https://auth0.com/blog/refresh-token-security-detecting-hijacking-and-misuse-with-auth0/ — прочитано — порівняння IP і User-Agent, обхід виявлення.
31. Okta, Refresh tokens — https://developer.okta.com/docs/guides/refresh-tokens/main/ — прочитано — 30 с, журнал подій повтору.
32. OAuth WG, Rotating RTs and grace periods — https://mailarchive.ietf.org/arch/msg/oauth/S7EcjSChU0x7qklzRWLEtnuW7D4/ — прочитано — доводи проти інтервалу.
33. Curity, Token Handler — https://curity.io/resources/learn/token-handler-overview/ — прочитано — токени в cookie завжди шифруються.
34. Chrome, DBSC on Windows — https://developer.chrome.com/blog/dbsc-windows-announcement — прочитано — Chrome 145, ключ у TPM.
35. Advisory CVE-2026-40372 — https://github.com/dotnet/announcements/issues/395 — прочитано — Data Protection 10.0.0–10.0.6.
36. OSV CVE-2026-70175 — https://osv.dev/vulnerability/CVE-2026-70175 — прочитано — потоки пошти Identity.
37. Метадані випусків .NET 11 — https://builds.dotnet.microsoft.com/dotnet/release-metadata/11.0/releases.json — прочитано (частково) — 11.0.1 останній, список CVE.
38. Google Workspace Updates, DBSC GA — https://workspaceupdates.googleblog.com/2026/05/prevent-account-takeovers-with-DBSC-now-generally-available-in-the-Chrome-browser-for-Windows.html — лише в пошуку.
39. Google Security Blog, DBSC — https://security.googleblog.com/2026/04/protecting-cookies-with-device-bound.html — лише в пошуку.
40. Duende, .NET 11 automatic CSRF protection — https://duendesoftware.com/blog/20260901-understanding-dotnet-11-automatic-csrf-protection — лише в пошуку.
41. Andrew Lock, Automatic CSRF protection — https://andrewlock.net/exploring-the-dotnet-11-preview-6-automatic-csrf-protection-based-on-fetch-metadata-http-headers — лише в пошуку.
42. Tenable, ASP.NET Core July 2026 — https://www.tenable.com/plugins/nessus/326871 — лише в пошуку.
