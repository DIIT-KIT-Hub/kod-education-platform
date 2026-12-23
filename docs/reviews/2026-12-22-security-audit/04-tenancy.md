> Додаток до [основного звіту](../2026-12-22-security-audit.md). Де вони розходяться, чинний основний звіт: рівні й висновки там узгоджено, а повний доступ системного адміністратора визнано задуманою логікою.

# 04. Тенантність і адміністративна авторизація

Гілка `KOD/full-refactoring`, HEAD `3f541fb4`. Лише читання коду: нічого не збиралося, не запускалося й не тестувалося. Сценарії нижче простежено в коді, але не відтворено на працюючому сервері.

Скорочення шляхів: `P/` = `src/ODC.Platform/`, `People/` = `src/Modules/ODC.Modules.People/`, `Orgs/` = `src/Modules/ODC.Modules.Organizations/`, `Identity/` = `src/Modules/ODC.Modules.Identity/`.

## Підсумок

Міжорганізаційна ізоляція тримається добре: шляху, яким член чи адміністратор однієї організації верхнього рівня читає або змінює дані іншої, не знайдено (окрім оракула існування пошти, TEN-05). Слабке місце — **платформний рівень**: повноваження адміністратора платформи беруться з access-токена, їх відібрання через картку не завершує сеансів, найнебезпечніші дії не потребують повторної автентифікації, а останнього адміністратора можна втратити трьома шляхами.

| ID | Рівень | Назва | Стан |
| --- | --- | --- | --- |
| TEN-01 | Medium | Знятий адміністратор платформи до ~5 хв змінює дані й може повернути собі роль | CONFIRMED |
| TEN-02 | Medium | Картка користувача обходить step-up зміни власної пошти; найнебезпечніші дії без повторної автентифікації | CONFIRMED |
| TEN-03 | Medium | Призупинення організації, де працюють усі адміністратори платформи, лишає платформу без адміністратора | CONFIRMED |
| TEN-04 | Low | Перевірка «останній адміністратор» неатомарна, читає кеш і бачить лише посади | CONFIRMED |
| TEN-05 | Low | Адміністратор організації дізнається, чи має пошта обліковий запис в іншій організації | CONFIRMED |
| TEN-06 | Low | Зміна прапорця «організація» й видалення типу розширюють межі вкладених організацій; призупинені не враховано | CONFIRMED |
| TEN-07 | Low | Дозволи змішуються між вкладеними організаціями однієї бази (документи, призначення ролей, журнал аудиту) | CONFIRMED |
| TEN-08 | Info | Адреса без `/o/{code}` мовчки обирає іншу організацію, зокрема для запису | CONFIRMED |
| TEN-09 | Info | Анонім розрізняє наявні й відсутні коди організацій | CONFIRMED |

## Знахідки

### TEN-01. Знятий адміністратор платформи зберігає повноваження на запис і може повернути собі роль

**Medium.** Хто: адміністратор платформи (або власник `roles.manage`, `tickets.manage`, `news.manage`), у якого щойно забрали посаду чи індивідуальний дозвіл. Передумова: чинний access-токен (5 хв, плюс допуск годинника 30 с). Наслідок: повний контроль платформи, який можна зробити постійним. Не High, бо зловмисник уже був адміністратором, а вікно коротке; блокування облікового запису його закриває.

**CONFIRMED.** Код:

- `People/Users/Commands/UpdateUser/UpdateUserHandler.cs:110-150` змінює посади та індивідуальні дозволи й викликає `SaveMembersAsync`; сеансів не завершує. `UserDirectory.SaveMembersAsync` (`People/Users/Services/UserDirectory.cs:681-709`) і `Memberships.SyncAsync` (`P/Infrastructure/Tenancy/Members/Memberships.cs:113-126`) лише скидають кеш.
- `ImportUsersHandler.cs:317-320` завершує сеанси тільки при блокуванні, не при зміні посад.
- Для запису `JwtAuthenticationHandler.cs:115-118` перевіряє лише, що родина чинна й stamp не змінився (`P/Infrastructure/Identity/Tokens/RefreshTokenStore.cs:230-240`). Після зняття з посади stamp той самий, тож перевірка проходить.
- `OrganizationMiddleware` визначає адміністратора платформи з токена (`token` → `IsPlatformAdministrator`), а `OrganizationPermissions.Effective` (`P/Infrastructure/Tenancy/Authorization/OrganizationPermissions.cs:62-74`) для `Platform` повертає весь токен, для інших додає з нього платформні дозволи.
- `AccessScope.GetAdministrationScopeAsync` (`P/Shared/Access/AccessScope.cs:87-89`) за `administration.all` одразу дає `Cabinet`, без читання бази.
- `LoadForManagementAsync` пропускає перевірку ієрархії для власного запису (`UserDirectory.cs:627`), `CanAssign` задовольняється `roles.manage` з токена (`UserDirectory.cs:287-290`).

Це суперечить документації: `docs/SECURITY-DESIGN.md:32` («Відібрання платформних дозволів завершує сеанси власників одразу») і `docs/threat-model.md`, «Residual risks» («changes are refused at once»). Так працює лише зміна **ролі** (`UpdateRoleHandler.cs:62-65`).

**Сценарій.**
1. Адміністратор A знімає з B роль адміністратора в картці, не блокуючи запис.
2. B (або скрипт у його браузері) до кінця строку токена надсилає `PUT /api/v1/users/{id B}` з посадою `system-admin`, або `POST /api/v1/users` з новим адміністратором на свою пошту.
3. Запит проходить. Наступне оновлення токена читає базу, де роль уже повернута.
4. У журналі лишається звичайний запис «Змінено …» від імені B.

**Стандарти.** ASVS 5.0 **8.3.2** (L3): зміни значень, на яких ґрунтується авторизація, діють негайно, а для самодостатніх токенів потрібні контролі, що виявляють і скасовують таку дію. NIST SP 800-53 **AC-3(8)** (відкликання повноважень). Та сама помилка порядку описана як «new enemy problem».

**Виправлення.** Два шари:

1. У `SaveMembersAsync` (спільний для картки й імпорту) порівняти платформні дозволи до і після й завершити сеанси тих, хто їх втратив:

```csharp
// before: read from the database before the save; after: once positions and overrides are saved
var lost = before.Where(p => p.Value.Except(after[p.Key]).Any(OrganizationPermissions.PlatformWide.Contains));
foreach (var user in await db.Users.Where(u => lostIds.Contains(u.Id)).ToListAsync(ct))
{
    await identity.InvalidateSessionsAsync(user);
}
```

2. У `OrganizationMiddleware` для змінюючих методів не вірити токену щодо `PlatformWide`: перечитати об'єднання з бази (`IAccountPermissions`) і взяти перетин. Запис уже робить запит до майстра, тож ціна мала. Цей шар закриває й збій між збереженням і завершенням сеансів, і інші сервери. Якщо організація з посадою адміністратора недоступна, відповідь має бути 503, а не тихе звуження.

Заразом `EndHolderSessionsAsync` (`UpdateRoleHandler.cs:77-91`) варто перевести з `ReadEveryAsync` на читання, яке не пропускає недоступну організацію.

**Тест.** Інтеграційний: два адміністратори, A знімає роль з B; з тими самими cookie B `PUT` власної картки, `POST /users` і `POST /organizations/{id}/suspend` відповідають 401 або 403, роль не повернулася. Те саме для зняття індивідуального `roles.manage` та імпорту. Зараз покрито лише зміну ролі (`tests/Modules/ODC.Modules.People.UnitTests/Roles/RoleAndAuditTests.cs`).

### TEN-02. Картка користувача обходить step-up, а найнебезпечніші дії не потребують повторної автентифікації

**Medium.** Хто: той, хто діє в чужому сеансі адміністратора (XSS, залишений браузер, шкідливе розширення). Передумова: права `users.manage`, для скидань — `users.security`. Наслідок: короткий доступ до сеансу стає постійним.

**CONFIRMED.** Профіль вимагає код автентифікатора для зміни власної пошти, з поясненням «a stolen session must not move it» (`Identity/Profile/Commands/UpdateProfile/UpdateProfileHandler.cs:91-99`). Та сама зміна через `PUT /api/v1/users/{власний id}` коду не просить: `UpdateUserHandler.cs:130-136` викликає `ChangeEmail`, а власний ідентифікатор не лише не відхиляється, а й минає перевірку ієрархії (`UserDirectory.cs:627`). `ResetUserPassword` і `ResetUserAuthenticator` (`UserDirectory.LoadForSecurityAsync:465-469`) теж приймають власний ідентифікатор. Блокування й імпорт себе відхиляють (`SetUserStatusHandler.cs`, `ImportUsersHandler.cs:228`), тож правило непослідовне. У `People/` немає жодної перевірки `AuthenticatorCode`.

**Сценарій.**
1. У сеансі адміністратора зловмисник створює другий запис на свою пошту з роллю, яку може призначити (для адміністратора платформи — `system-admin`; для адміністратора організації — роль у межах його дозволів), й активує його.
2. З нового запису змінює пошту жертви та скидає їй пароль і автентифікатор. Або одразу переносить пошту самої жертви через її картку, без коду.
3. Сеанс жертви вже не потрібен.

Обмеження, які я перевірив: попередня підтверджена адреса отримує лист, усе потрапляє в журнал. Одним сеансом скинути собі **і** пароль, **і** автентифікатор не вийде: перше скидання змінює stamp і завершує цей сеанс (`IdentityService.cs:100-203`, `continues: false`). Тому потрібен другий запис.

**Стандарти.** ASVS 5.0 **7.5.1** (L2): повна повторна автентифікація перед зміною пошти, MFA та інших атрибутів відновлення. **7.5.3** (L3): додатковий фактор перед особливо чутливими операціями. **8.4.2** (L3): кілька шарів захисту адміністративних інтерфейсів.

**Виправлення.**
1. Одразу: в `UpdateUserHandler` за `id == currentUser.Id` відхиляти зміну пошти, а в обох скиданнях — власний запис, з підказкою «зробіть це в профілі».
2. Далі: спільний step-up за зразком `VerifyAuthenticatorCodeAsync` або passkey для скидання пароля й автентифікатора, надання ролі чи дозволу з `PlatformWide`, зміни ролі з такими дозволами, призупинення, видалення й зміни паролів організації. Практично — позначка «підтверджено о …», прив'язана до родини токенів, на 5–10 хв, щоб не питати код щоразу.
3. Повідомляти всіх адміністраторів платформи листом про нового власника `administration.all`.

**Тест.** `PUT /users/{власний id}` з новою поштою → `step_up_required` або 403, пошта не змінилась; скидання власного пароля й автентифікатора через адмінські адреси → 403.

### TEN-03. Призупинення організації з усіма адміністраторами платформи замикає платформу

**Medium.** Хто: сам адміністратор платформи, найімовірніше помилково. Передумова: усі посади з `administration.all` в одній організації, і є ще хоча б одна активна. Це типовий стан після першого запуску: перший адміністратор отримує посаду в першій організації (`P/Infrastructure/Persistence/Seeding/DatabaseInitializer.cs:991-1022`). Наслідок: ніхто не може відновити організацію, керувати ролями чи створити адміністратора; вихід лише через ручний SQL.

**CONFIRMED.** Код:

- `OrganizationProvisioning.SuspendAsync` (`P/Infrastructure/Tenancy/Lifecycle/OrganizationProvisioning.cs:240-291`) перевіряє тільки, що організація не остання активна (`:259`), і завершує сеанси тих, хто працює лише в ній (`:280-288`).
- Об'єднання дозволів для нового токена пропускає неготові організації (`P/Infrastructure/Tenancy/Authorization/AccountPermissions.cs:90-100`, `OrganizationScopes.TryRunAsync:101-107`), тож `administration.all` зникає.
- `ResumeOrganizationCommand` вимагає `administration.all`. Серед операторських команд немає `resume` чи призначення адміністратора (`src/ODC.Web/Hosting/OperatorCommands`, гілки `case`, рядки 312-503).
- Посів адміністратора не спрацює, якщо в майстрі є інші записи.
- Попередження в клієнті (`OrganizationActions.tsx`) про це не каже.

Споріднене: коли база цієї організації просто недоступна, адміністратори теж втрачають платформні права з наступним токеном — саме під час аварії.

**Стандарти.** Microsoft Entra радить мати щонайменше два аварійні записи адміністратора, щоб не замкнутися. Azure Architecture Center описує важкі наслідки втрати площини керування. Прямої вимоги ASVS немає.

**Виправлення.**
1. У `SuspendAsync` під `MasterLocks.Suspensions` відмовляти, якщо в решті активних організацій немає активного власника `administration.all` (читати базу, не кеш).
2. Операторська команда `grant-administrator EMAIL --yes`, з аудитом у журналі платформи, як аварійний вихід.
3. Довгостроково: тримати платформні повноваження в майстер-базі, а не виводити їх із посади в базі однієї організації. Це спрощує й TEN-01 та TEN-04.

**Тест.** Дві активні організації, адміністратори лише в A: призупинення A → 400, A активна; після призначення адміністратора в B → успіх.

### TEN-04. Перевірка «останній адміністратор платформи» неатомарна й неповна

**Low.** Хто: два адміністратори платформи одночасно (або один злий). Наслідок той самий, що в TEN-03.

**CONFIRMED** за кодом `UserDirectory.IsLastPlatformAdministratorDroppedAsync` (`UserDirectory.cs:549-561`):

- **Гонка.** Читання й збереження без блокування: A знімає B, а B знімає A; обидві перевірки бачать іншого.
- **Кеш.** `FindHoldersAsync` кешується (`P/Infrastructure/Tenancy/Across/AcrossOrganizations.cs:124-132`), а `AccessCache` живе хвилину на кожному сервері окремо (`AccessCache.cs:16`, `:47`). На другому сервері щойно знятий B ще рахується, і точного збігу в часі не треба.
- **Неповнота.** Перевіряються лише посади. Індивідуальний `administration.all`, який забирає `SetPermissionOverrides` (`UpdateUserHandler.cs:110-112`), і зміна власної ролі, з якої прибрали цей дозвіл (`UpdateRoleHandler.cs:46`), не перевіряються. `SetUserStatusHandler` такої перевірки не має зовсім: себе заблокувати не можна, але взаємне блокування можливе.

**Стандарти.** NIST SP 800-53 AC-3 (рішення на актуальних даних); це перевірка-потім-дія (TOCTOU, CWE-367).

**Виправлення.** `MasterLocks.PlatformAdministrators` за зразком `Suspensions`; під ним — некешоване читання, зміна, збереження. Один метод «чи лишиться активний власник після цієї зміни» для картки, блокування, ролі, імпорту й призупинення (TEN-03).

**Тест.** Паралельне взаємне зняття й взаємне блокування лишають щонайменше одного адміністратора; окремо — зняття індивідуального дозволу з єдиного власника відхиляється.

### TEN-05. Оракул існування пошти для адміністратора організації

**Low.** Хто: власник `users.manage` або `users.import` в одній організації. Наслідок: дізнається, що людина має обліковий запис в іншій організації. Імен і назв організацій не видно.

**CONFIRMED.** `CreateUserHandler.cs:50` і `UpdateUserHandler.cs` повертають «Користувач із такою електронною поштою вже існує». Пробний імпорт каже прямо: запис «уже існує й має посади в організаціях, якими Ви не керуєте» (`ImportUsersHandler.cs:221-223`). Файл — до 10 000 рядків (`UserSpreadsheet.cs:17`), ліміт — 20 імпортів за годину (`RateLimitOptions.cs:53`), тобто до 200 000 адрес за годину на людину.

Це не узгоджено з рештою системи: вхід і активація не розкривають існування адрес, а для РНОКПП такий самий оракул в імпорті закрито (review R2-V02, R2-W01). Серед прийнятих ризиків пошти немає.

**Стандарти.** ASVS 5.0 **8.4.1** формально не порушено (операція не впливає на іншу організацію); це витік відомостей між тенантами, API3:2023 щодо зайвих даних у відповіді.

**Виправлення.** Повністю прибрати важко, бо пошта — глобальний ключ входу. Розумний мінімум: нейтральний текст («Цю адресу не можна використати. Зверніться до адміністратора платформи»), однаковий для всіх причин поза межами адміністратора; окремий денний ліміт таких рядків; запис пробного імпорту в аудит із кількістю відмов.

**Тест.** Відповідь для пошти з іншої організації не містить згадки про інші організації; перевищення ліміту → 429.

### TEN-06. Тип «організація» змінює межі вкладених організацій без перевірки

**Low.** Хто: лише адміністратор платформи, помилково. Наслідок: адміністратор вкладеної організації отримує межі всієї батьківської.

**CONFIRMED.** Межі адміністратора — найближчий предок із типом-організацією, інакше корінь (`P/Shared/Access/OrganizationTree.cs:71-83`).

- `UpdateUnitTypeHandler` забороняє зняти прапорець, лише якщо тип мають **кореневі** підрозділи (`u.ParentId == null`). Для вкладених прапорець знімається мовчки. Водночас `UpdateUnitHandler.cs:61-68` ту саму дію для одного підрозділу вважає розширенням прав і обмежує.
- `DeleteUnitTypeHandler.cs:39` і зняття прапорця рахують через `ReadEveryCompleteAsync`, а той бере тільки активні організації (`AcrossOrganizations.cs:145`). Тип, ужитий лише в призупиненій, видаляється; після відновлення вкладена організація перестає бути організацією.

**Стандарти.** NIST SP 800-53 AC-6; OWASP Multi-Tenant Security Cheat Sheet (не звужувати ізоляцію побічно).

**Виправлення.** Зняття прапорця відхиляти, якщо тип має будь-який підрозділ, або вимагати підтвердження з переліком. Видалення типу й ролі відхиляти, коли є призупинені організації, які неможливо прочитати, або позначати тип архівним замість видалення.

**Тест.** Вкладена організація з типом T: зняття прапорця → 409; тип, ужитий лише в призупиненій організації, не видаляється.

### TEN-07. Дозволи змішуються між вкладеними організаціями однієї бази

**Low.** Хто: людина з посадами у двох вкладених організаціях або аудитор однієї з них. Організацій верхнього рівня це не стосується: у них окремі бази.

**CONFIRMED.** Дозвіл рахується на всю базу (`P/Shared/Access/PermissionResolver.cs:43-54`), а межі — за посадою, що його надає (`AccessScope.cs:97-108`). Де межі не застосовано, діє об'єднання:

- `DocumentVisibility.GetUnitScopeAsync` (`src/Modules/ODC.Modules.Documents/Documents/Services/DocumentVisibility.cs:48-51`) перевіряє `documents.view.organization` за об'єднанням, а потім бере організації **всіх** посад (`AccessScope.cs:61-76`), а не лише тих, що надають дозвіл. Керівник N2, який у N1 — рядовий працівник, бачить усі документи N1. Довідка описує дозвіл приблизно так само («organization where you hold a position»), тож це може бути свідомим рішенням.
- `CanAssign` (`UserDirectory.cs:287-290`) порівнює роль з об'єднанням: маючи `users.manage` в N1 і ширшу роль лише в N2, можна призначити цю роль у N1 іншим.
- `ListAuditEntriesHandler.cs:55-65` дає власнику `audit.view` у вкладеній організації журнал **усієї** бази, разом із батьківською. Довідка каже «every organization has its own audit log» і водночас що вкладені зберігаються разом із «батьком», тож очікування неоднозначне.

**Стандарти.** NIST SP 800-53 AC-6. Kubernetes перевіряє надання ролі «at the same scope» — саме цієї умови тут бракує.

**Виправлення.** Для документів — той самий підхід, що в `GetAdministrationScopeAsync`: лише організації посад, які надають дозвіл. У `ValidatePositionsAsync` та імпорті для кожного дозволу ролі вимагати `(await GetAdministrationScopeAsync(permission)).Contains(position.UnitId)`. Для журналу — або фільтр за підрозділом, або `audit.view` лише для посади, межі якої охоплюють корінь; щонайменше — чітко написати в довідці.

**Тест.** Керівник в одній вкладеній організації та працівник в іншій не бачить чужих документів другої. Людина з HR у S і ширшою роллю в іншій вкладеній організації не може призначити цю роль у S.

### TEN-08. Адреса без коду організації мовчки обирає іншу організацію

**Info.** Без `/o/{code}` `OrganizationMiddleware` бере перше готове членство, а адміністраторові платформи — першу активну організацію. Якщо звична організація призупинена чи відстала схемою, той самий запит потрапляє в іншу. Прав це не додає (вони рахуються для обраної), але запис може опинитися не там: наприклад, новий користувач в іншій організації. **CONFIRMED** за кодом; впливу на безпеку не знайдено.

**Виправлення.** Для змінюючих запитів до даних організації без коду відповідати 400 `organization_required`. OWASP Multi-Tenant Security Cheat Sheet радить відмовляти за відсутнього чи недійсного контексту тенанта.

### TEN-09. Анонім розрізняє коди організацій

**Info.** `OrganizationMiddleware` відповідає 404 `organization_not_found` ще до перевірки входу, а для наявного коду анонім отримує 401. Так можна перебрати коди (короткі, часто вгадувані); призупинену не відрізнити від відсутньої. **CONFIRMED.** Код не є секретом і не дає доступу.

**Виправлення.** Для анонімних запитів до `/o/{code}/api/*` завжди 401; 404 — лише після автентифікації.

## Зріз за зрізом

«Межі» — `AdministrationScope`: підрозділи організацій, де посада людини надає саме цей дозвіл (позиції читаються з бази щоразу). «Ієрархія» — `LoadForManagementAsync`: ціль не має дозволів, яких немає в того, хто діє, з урахуванням усіх організацій; для власного запису не перевіряється. Дозвіл кожного запиту перевіряють і контролер, і `AuthorizationDecorator`.

### People

| Команда чи запит | Хто може | Що надходить від клієнта | Де перевірено |
| --- | --- | --- | --- |
| `CreateUser` | `users.manage` | підрозділи, ролі, дозволи, пошта, РНОКПП | межі для кожного підрозділу; `CanAssign`; індивідуальні дозволи лише з `roles.manage`. TEN-05, TEN-07 |
| `UpdateUser` | `users.manage` | id, те саме | `LoadForManagementAsync`; чужі посади лише повторюються; запис загалом — тільки якщо немає інших членств. TEN-01, 02, 04 |
| `SetUserStatus` | `users.manage` | id, стан | межі на всі посади, інші членства, ієрархія; себе не можна |
| `ImportUsers` | `users.import` | коди підрозділів і ролей, пошти | межі, `CanAssign`, інші членства, ієрархія; себе не можна. TEN-01, TEN-05 |
| `ResetUserPassword`, `ResetUserAuthenticator`, `RevokeUserSessions`, `SendUserInvitation` | `users.security` | id | `LoadForSecurityAsync` (весь запис). TEN-02 |
| `GetUser` | `users.view` | id | перетин меж, інакше 404; РНОКПП — власникові й тому, хто змінює запис загалом |
| `ListUsers`, `ExportUsers` | `users.view` / `users.export` | фільтри | вибірка обмежена межами; фільтр за РНОКПП лише для адміністратора платформи |
| `GetUserImportTemplate`, `ListRoleOptions` | `users.import` / `users.view` або `users.import` | — | лише довідкові дані |
| `CreateUnit` | `structure.manage` | батьківський підрозділ, тип | межі; верхній рівень — лише адміністратор платформи (`CreateUnitHandler.cs:36-50`) |
| `UpdateUnit` | `structure.manage` | id, батько, тип, код | межі для підрозділу й нового батька; корінь не рухається; код кореня й організація → підрозділ — лише адміністратор платформи (`UpdateUnitHandler.cs:38-76`) |
| `GetUnit`, `GetUnitTree`, `ListUnitStaff` | `structure.view` | id | наявність у базі організації; уся структура бази видима навмисно |
| `ListUnits`, `ListUnitOptions` | `structure.manage` / один із трьох | дозвіл для меж | межі |
| `CreateUnitType`, `UpdateUnitType`, `DeleteUnitType` | `structure.manage` **і** `administration.all` | id, прапорець | `UnitTypeCatalog.CheckEditor:29-32`. TEN-06 |
| `ListUnitTypes`, `GetUnitType` | `structure.manage` | id | спільний каталог |
| `CreateRole`, `UpdateRole`, `DeleteRole`, `ListRoles`, `GetRole` | `roles.manage` | id, коди дозволів | невідомі коди відхиляються (`Role.cs:171-192`); роль адміністратора завжди повна; межі «не більше, ніж маю» немає (див. «Прийняті ризики») |
| `ListAuditEntries` | `audit.view` | журнал, фільтри | чужий журнал → 404 (`ListAuditEntriesHandler.cs:55-65`). TEN-07 |
| `GET /permissions`, `/permissions/system-roles` | будь-хто, хто ввійшов | — | статичний каталог |

### Organizations

Усі сім — лише `administration.all`, на контролері та на запиті.

| Команда чи запит | Що надходить від клієнта | Де перевірено |
| --- | --- | --- |
| `ListOrganizations`, `GetOrganization` | код | реєстр; 404 |
| `SuspendOrganization` | id | блокування життєвого циклу й `Suspensions`; не остання активна. TEN-03 |
| `ResumeOrganization` | id | лише призупинена; права й схема відновлюються до відкриття |
| `RotateOrganizationPasswords` | id | блокування життєвого циклу |
| `DeleteOrganization` | id, код для підтвердження | код звірено (`DeleteOrganizationHandler.cs:31`); лише призупинена; журнал спершу експортується |

## Перевірено і добре

| Вимога | Джерело, розділ | Що робить код | `file:line` | Висновок |
| --- | --- | --- | --- | --- |
| Доступ до функцій лише з явним дозволом | ASVS 8.2.1; API5:2023 | дозвіл на контролері та на кожному запиті, декоратор перевіряє в організації запиту | атрибути `[RequirePermission]` у `People/`, `Orgs/`; `P/Messaging/AuthorizationDecorator.cs` | відповідає |
| Доступ до об'єкта за ідентифікатором | ASVS 8.2.2; API1:2023 | база організації плюс межі; чужий ідентифікатор → 404 | `UserDirectory.cs:612-637` | відповідає |
| Доступ до полів, масове присвоєння | ASVS 8.2.3; API3:2023; Mass Assignment CS | явні записи-контракти; дозволи застосовуються лише з `roles.manage` | `UpdateUserHandler.cs:110-112` | відповідає |
| Ізоляція тенантів | ASVS 8.4.1; Multi-Tenant CS | окрема база й роль; організація одиниці роботи незмінна; без організації — виняток | `P/Infrastructure/Tenancy/Routing/OrganizationContext.cs:28` | відповідає |
| Контекст тенанта з перевіреної особи | Multi-Tenant CS §1 | код з адреси лише обирає організацію; права — з її посад | `OrganizationMiddleware.EnterAsync` | відповідає (платформні — TEN-01) |
| Трюки з кодом в адресі | A01:2025 (зміна URL) | `^[A-Za-z0-9_-]{1,32}$`, префікс знімається один раз, до маршрутизації | `OrganizationPathMiddleware.cs:40-52` | відповідає |
| Тенант у ключі кешу | Multi-Tenant CS §4 | `permissions:{user}:{org}`; зміна під час обчислення не потрапляє в нове покоління | `AccessCache.cs:33-47` | відповідає |
| Знятий адміністратор **організації** одразу втрачає межі | ASVS 8.3.2 | посади читаються з бази на кожному запиті, навіть коли кеш іншого сервера застарів | `AccessScope.cs:95-108`, `:120-142` | відповідає |
| Ієрархія рахує всі організації | AC-6 | повне об'єднання; недоступна активна організація → 503 | `AccountPermissions.cs:58-61`, `:97-100` | відповідає, відмовляє безпечно |
| Спільний запис не змінює місцевий адміністратор | ASVS 8.4.1 | членство деінде → лише адміністратор платформи | `UserDirectory.cs:483`, `:622-625` | відповідає |
| Платформні дозволи не роздає місцевий адміністратор | AC-6 | `CanAssign` відхиляє ролі з `PlatformWide` | `UserDirectory.cs:287-290` | відповідає |
| Заборона сильніша за надання | AC-3 | у межах організації заборони віднімаються останніми; роль адміністратора їх ігнорує | `PermissionResolver.cs:44-53` | відповідає; варто описати в довідці |
| Права ініціатора, не посередника | ASVS 8.3.3 | робота в іншій організації — з правами людини **там**; реакції — як система, лише з даними події | `OrganizationScopes.cs` | відповідає |
| SignalR | документація Microsoft | організація входить у кожен виклик; з'єднання закривається зі строком токена | `OrganizationHubFilter.cs:22-61`; `WebApplicationExtensions.cs` | відповідає |
| Гості | API1:2023 | пошук лише за повною адресою; допускає тільки член, адміністратор платформи або система | `ExternalParticipants.cs:49`, `:159`, `:254` | відповідає |
| Завершення сеансів | ASVS 7.4.2, 7.4.5 | блокування завершує сеанси; є «Завершити всі сесії» | `SetUserStatusHandler.cs`; `RevokeUserSessionsHandler.cs:24` | відповідає |
| Гонки життєвого циклу організацій | — | одне блокування на організацію, стан перечитується під ним | `OrganizationProvisioning.cs:242-262`, `:301-315` | відповідає |
| Журнал привілейованих дій | AC-6(9) | кожна команда; дії платформи в чужій організації — у двох журналах | `PendingAuditInterceptor.cs:262-305` | відповідає |

## Прийняті ризики, які варто переглянути

1. **`roles.manage` фактично дорівнює адміністраторові платформи.** Довідка (`admin-hierarchy.tsx`) і модель загроз приймають, що власник `roles.manage` призначає будь-яку роль. Але наслідок не названо: він може додати `administration.all` до власної ролі (`UpdateRoleHandler.cs:46`, `Role.cs:171-192`) або собі індивідуально (`Member.cs:213-234`). Зі стандартних ролей цей дозвіл має лише `system-admin`, тож ризик виникає з власною роллю на кшталт «редактор ролей». Kubernetes за замовчуванням дозволяє створити чи змінити роль, лише якщо людина вже має всі її дозволи, а виняток робить окремим правом `escalate` (`bind` — для призначення). Пропоную те саме: надавати `administration.all` може лише його власник. Якщо лишити — попередити в редакторі ролей.
2. **До хвилини старих дозволів на інших серверах** (review L7). Для дій у межах організації прийнятно, бо межі читаються з бази. Для платформних рішень — ні: див. TEN-04. Достатньо не кешувати саме ці читання; `LISTEN/NOTIFY` не обов'язковий.
3. **Зміна чужого запису адміністратором, чий вхід щойно завершили** (review R1-A02, розділ 4). Вікно — один запит, і з виправленням TEN-01 ризик малий. Перегляду не потребує.

## Не перевірено

- Нічого не запускалося: сценарії TEN-01…TEN-04 простежено лише в коді.
- Поведінку кількох серверів виведено з коду кешу, не спостережено.
- `OrganizationCreationService`, зміну паролів і завершення видалення переглянуто побіжно; `ListUsers` та `ExportUsers` — на рівні меж, без аналізу кожного фільтра.
- Доступ до об'єктів у Documents, Communication і Notifications — в іншого аудитора.
- Чи пропонує інтерфейс зміну власної пошти й скидання в картці, не перевірено: для TEN-02 важить API.
- Матрицю `IsolationMatrixTests` на повноту не звірено.
- Стаття AWS про ізоляцію тенантів не відкрилася: адреса переспрямувала на вступ до SaaS Lens.

## Джерела

«Прочитано» — сторінку завантажено, прочитано розділи, потрібні для звірки, не обов'язково весь документ.

| № | Назва | URL | Стан | Що дало |
| --- | --- | --- | --- | --- |
| 1 | OWASP ASVS 5.0, V8 Authorization | https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x17-V8-Authorization.md | прочитано | 8.2.1–8.4.2, основа звірки |
| 2 | OWASP ASVS 5.0, V7 Session Management | https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x16-V7-Session-Management.md | прочитано | 7.4.x, 7.5.1, 7.5.3 (TEN-02) |
| 3 | OWASP Multi-Tenant Application Security Cheat Sheet | https://raw.githubusercontent.com/OWASP/CheatSheetSeries/master/cheatsheets/Multi_Tenant_Security_Cheat_Sheet.md | прочитано | контекст тенанта, ключі кешу, відмова без контексту |
| 4 | OWASP Authorization Cheat Sheet | https://raw.githubusercontent.com/OWASP/CheatSheetSeries/master/cheatsheets/Authorization_Cheat_Sheet.md | прочитано | найменші права, заборона за замовчуванням |
| 5 | OWASP Mass Assignment Cheat Sheet | https://raw.githubusercontent.com/OWASP/CheatSheetSeries/master/cheatsheets/Mass_Assignment_Cheat_Sheet.md | прочитано (вступ) | прив'язування полів запиту |
| 6 | OWASP API1:2023 | https://raw.githubusercontent.com/OWASP/API-Security/master/editions/2023/en/0xa1-broken-object-level-authorization.md | прочитано | перевірка об'єкта в кожній функції |
| 7 | OWASP API3:2023 | https://raw.githubusercontent.com/OWASP/API-Security/master/editions/2023/en/0xa3-broken-object-property-level-authorization.md | прочитано | доступ до полів |
| 8 | OWASP API5:2023 | https://raw.githubusercontent.com/OWASP/API-Security/master/editions/2023/en/0xa5-broken-function-level-authorization.md | прочитано | адміністративні функції |
| 9 | OWASP Top 10:2025, A01 | https://owasp.org/Top10/2025/A01_2025-Broken_Access_Control/ | прочитано | короткі JWT, зміна URL |
| 10 | NIST SP 800-53 r5, AC-3 | https://csf.tools/reference/nist-sp-800-53/r5/ac/ac-3/ | прочитано | AC-3(8), відкликання повноважень |
| 11 | NIST SP 800-53 r5, AC-6 | https://csf.tools/reference/nist-sp-800-53/r5/ac/ac-6/ | прочитано | AC-6(9), найменші права |
| 12 | NIST SP 800-53 r5, AC-2 | https://csf.tools/reference/nist-sp-800-53/r5/ac/ac-2/ | прочитано | дії при зміні посади |
| 13 | NIST CSRC Glossary: RBAC | https://csrc.nist.gov/glossary/term/role_based_access_control | прочитано | визначення RBAC |
| 14 | Kubernetes: Using RBAC Authorization | https://kubernetes.io/docs/reference/access-authn-authz/rbac/ | прочитано | `escalate`, `bind`, «at the same scope» (TEN-07) |
| 15 | Azure: Considerations for multitenant control planes | https://learn.microsoft.com/en-us/azure/architecture/guide/multitenant/considerations/control-planes | прочитано | ризики площини керування |
| 16 | Microsoft Entra: Emergency access accounts | https://learn.microsoft.com/en-us/entra/identity/role-based-access-control/security-emergency-access | прочитано | два аварійні записи (TEN-03) |
| 17 | Microsoft Entra: Continuous access evaluation | https://learn.microsoft.com/en-us/entra/identity/conditional-access/concept-continuous-access-evaluation | прочитано | критичні події завершують сеанс майже одразу; зміни груп поширюються довше |
| 18 | ASP.NET Core SignalR: authentication and authorization | https://learn.microsoft.com/en-us/aspnet/core/signalr/authn-and-authz | прочитано | права з'єднання кешуються на час його життя |
| 19 | ASP.NET Core: policy-based authorization | https://learn.microsoft.com/en-us/aspnet/core/security/authorization/policies | прочитано | запасна політика |
| 20 | Zanzibar (USENIX ATC '19) | https://www.usenix.org/conference/atc19/presentation/pang | прочитано (лише анотація) | причинний порядок змін прав |
| 21 | AuthZed: New Enemies | https://authzed.com/blog/new-enemies | прочитано | «new enemy problem» (TEN-01) |
| 22 | D. Mollema: Actor tokens (CVE-2025-55241) | https://dirkjanm.io/obtaining-global-admin-in-every-entra-id-tenant-with-actor-tokens/ | прочитано | реальний збій: API не звіряв тенант токена; тут організацію й права рахує сервер |
| 23 | AWS SaaS Lens (вступ) | https://docs.aws.amazon.com/wellarchitected/latest/saas-lens/saas-lens.html | відкрито, корисного для звірки немає | — |
| 24 | OWASP Access Control Cheat Sheet | https://raw.githubusercontent.com/OWASP/CheatSheetSeries/master/cheatsheets/Access_Control_Cheat_Sheet.md | відкрито: застаріла, веде на № 4 | — |
| 25 | Kubernetes: RBAC Good Practices | https://kubernetes.io/docs/concepts/security/rbac-good-practices | лише в пошуку | те саме про `escalate` |
| 26 | AWS: Multi-tenant SaaS authorization and API access control | https://docs.aws.amazon.com/prescriptive-guidance/latest/saas-multitenant-api-access-authorization/introduction.html | лише в пошуку (не відкрилася) | — |
| 27 | Azure: multitenant checklist | https://learn.microsoft.com/en-gb/azure/architecture/guide/multitenant/checklist | лише в пошуку | — |
| 28 | CSA: Entra ID vulnerability | https://cloudsecurityalliance.org/blog/2025/12/08/microsoft-entra-id-vulnerability-the-discovery-that-shook-identity-security | лише в пошуку | — |

Разом: 22 прочитано, 2 відкрито без користі, 4 лише в пошуку.
