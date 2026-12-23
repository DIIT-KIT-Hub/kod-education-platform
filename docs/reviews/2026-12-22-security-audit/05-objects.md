> Додаток до [основного звіту](../2026-12-22-security-audit.md). Де вони розходяться, чинний основний звіт: рівні й висновки там узгоджено, а повний доступ системного адміністратора визнано задуманою логікою.

# 05. Доступ до об'єктів і бізнес-логіка

Гілка `KOD/full-refactoring`, HEAD `3f541fb4`. Лише читання коду: нічого не збиралося, не запускалося й не змінювалося, тож жоден сценарій не відтворено на живій системі. «CONFIRMED» означає, що кожен крок простежено в коді.

Скорочення шляхів: `DOC` = `src/Modules/ODC.Modules.Documents`, `COM` = `src/Modules/ODC.Modules.Communication`, `NTF` = `src/Modules/ODC.Modules.Notifications/Notifications`, `IDN` = `src/Modules/ODC.Modules.Identity`, `PLT` = `src/ODC.Platform`.

**Підсумок.** Класичного IDOR не знайдено: кожен вкладений ідентифікатор прив'язаний до батьківського об'єкта й до особи. Слабкі місця інші: перевірений об'єкт може змінитися до збереження (OBJ-01), відібраний дозвіл не зупиняє доставку вмісту (OBJ-02, OBJ-05), а дорогі або масові дії мають лише загальний ліміт (OBJ-03, OBJ-04).

| ID | Рівень | Назва | Стан |
|---|---|---|---|
| OBJ-01 | High | Підпис старого файлу зберігається як чинний на новому | CONFIRMED |
| OBJ-02 | Medium | Без `chats.use` людина й далі отримує повні повідомлення чатів | CONFIRMED |
| OBJ-03 | Medium | Пересилання множить файли без квоти | CONFIRMED |
| OBJ-04 | Medium | Немає окремих лімітів на звернення, коментарі й повторне надсилання документа | CONFIRMED |
| OBJ-05 | Low | Колишній обробник отримує текст відповідей у зверненні | CONFIRMED |
| OBJ-06 | Low | Пошта людини іншої організації розкривається через чернетку | CONFIRMED |
| OBJ-07 | Low | Видалений для всіх текст лишається у сповіщеннях | CONFIRMED |
| OBJ-08 | Low | Приватні зображення рік лежать у кеші браузера | CONFIRMED |
| OBJ-09 | Low | Підписант, зокрема гість, бачить чернетку до надсилання | CONFIRMED (намір не з'ясовано) |
| OBJ-10 | Info | Дрібні відхилення | CONFIRMED / PLAUSIBLE |

## Знахідки

### OBJ-01. Підпис старого файлу зберігається як чинний на новому (TOCTOU)

**High.** Хто: автор документа. Передумови: інший підписант саме надсилає перший підпис, а автор встигає зробити два запити, поки сервер його перевіряє. Наслідок: кабінет показує перевірений кваліфікований підпис на файлі, якого людина не бачила. Не Critical, бо сам файл підпису новому документу не відповідає, і зовнішня перевірка це покаже.
**CONFIRMED.** Цю саму ваду описано в `07-signing.md` як SIG-01; тут вона розглянута з боку станів документа.

**Місця**
- `DOC/Documents/Commands/AddSignature/AddSignatureHandler.cs:65`: документ прочитано; `:123-131`: підпис перевірено проти `document.File.StorageKey` цього читання.
- Там само `:144-166`: після `DbUpdateConcurrencyException` документ читається знову (`:160`), і `document.AddSignature(...)` викликається вдруге. Ні файл, ні видимість повторно не перевіряються.
- `DOC/Documents/Domain/Document.cs:528-587`: `AddSignature` перевіряє чергу, хід, формат і `baseSignatureId`, але не знає, який файл перевірено.
- `Document.cs:420-431`: `Withdraw` дозволено, поки підписант тримає хід; заважають лише вже наявні підписи.
- `DOC/Documents/Persistence/DocumentConfiguration.cs:32`: `xmin` працює як слід і виявляє конфлікт, але обробник після нього повторює дію замість відмови.

**Сценарій**
1. Автор надсилає договір v1. Підписант відкриває вікно, читає v1, підписує, браузер надсилає `POST /documents/{id}/signatures`.
2. Сервер перевіряє підпис. Це триває помітний час: OCSP/CRL, черга до бібліотеки ІІТ.
3. Автор відкликає документ (`Withdraw`), а тоді зберігає його з файлом v2 і `Submit = true`. Підписів ще немає, тож усе дозволено.
4. Збереження підписанта програє за `xmin`. Обробник читає вже v2: статус `InSigning`, підписант очікується, `LatestSignature` порожній, `baseSignatureId` теж. Перевірки проходять.
5. Підпис під v1 збережено на v2 з ознакою «перевірено сервером». Якщо підписант один, документ стає `Signed`.
6. Файл v1 видалено (`DOC/Documents/Commands/UpdateDocument/UpdateDocumentHandler.cs:146-151`), бо на нього ніщо не посилається. Для відокремленого підпису доказ того, що саме підписано, у кабінеті зникає.

У паралельному маршруті замість кроку 3 досить відмови іншого підписанта: відхилений документ теж можна редагувати. Другий і наступні підписи в кумулятивних форматах захищені: їхній `baseSignatureId` після заміни файлу вже не збігається. Незалежні формати (XAdES, ASiC-S) вразливі завжди.

**Стандарт.** OWASP Transaction Authorization Cheat Sheet, 2.6 (зміна даних має скасовувати авторизацію, названо саме TOCTOU) і 2.8 (остання перевірка прив'язана до виконання). CWE-367. ASVS 5.0 2.3.1 (порядок кроків) і 2.3.3 (цілісність бізнес-операції).

**Виправлення.** Передавати в домен хеш перевіреного файлу й відмовляти, якщо він інший:

```csharp
// AddSignatureHandler: зафіксувати до перевірки
var verifiedSha256 = document.File.Sha256;
...
document.AddSignature(me, verifiedSha256, command.Format, ...);

// Document.AddSignature: першою умовою
if (!string.Equals(File.Sha256, signedSha256, StringComparison.Ordinal))
{
    throw new DomainException(Texts.T("Поки Ви підписували, автор замінив файл. Перегляньте документ і підпишіть ще раз."));
}
```

Крім того: після повторного читання знову викликати `desk.IsVisibleAsync`; зберігати хеш підписаного файлу в `DocumentSignature` (в `AnnulledSignature` він уже є); відмовляти у `Withdraw`, поки хтось тримає хід.

**Тест.** У `DocumentSigningTests`: підставний `ISignatureVerifier` під час `Verify` в окремому контексті відкликає документ, замінює файл і надсилає знову. Очікування: відмова, `Signatures` порожній, файл підпису видалено. Другий варіант: замінено лише опис, файл той самий, підпис приймається.

### OBJ-02. Без `chats.use` людина й далі отримує повні повідомлення чатів

**Medium.** Хто: працівник, якому адміністратор забрав `chats.use` (роль або особиста заборона), але який лишився в організації. Наслідок: вміст чатів надходить без обмеження в часі. Стосується лише чатів, де людина вже була.
**CONFIRMED.**

**Місця**
- `COM/Chats/Services/ChatService.cs:185-186`: `GetMemberIdsAsync` повертає всі рядки `chat_members` без перевірки дозволу.
- `COM/Chats/Commands/PostChatMessage/PostChatMessageHandler.cs:117-118`, `ChatService.cs:353`, `ForwardChatMessagesHandler.cs:133-136`: повний `ChatMessageDto` іде всім цим людям.
- `src/ODC.Web/Realtime/LiveMessages.cs:15-46`: `Clients.Users(...)` без перевірок. Хаб має лише `[Authorize]` (`LiveHub.cs:24`); `chats.use` перевіряє тільки `Typing` (`:67`).
- `NTF/EventHandlers/ChatNotifications.cs:27-28` і `NTF/Services/NotificationRecipients.cs:38-58`: сповіщення з уривком тексту отримує кожен, хто має посаду чи допуск. Дозвіл не перевіряється.

**Сценарій**
1. Адміністратор забирає в людини `chats.use`. REST одразу відмовляє (`ChatService.Me`, `:92`), чати зникають з меню.
2. Людина відкриває кабінет: з'єднання SignalR встановлюється, бо вхід чинний.
3. Кожне нове повідомлення її групових чатів надходить повністю (видно в інструментах браузера), а уривок з'являється у дзвіночку. Закриття з'єднання після спливу токена не допомагає: клієнт з'єднується знову.

Вихід з організації закрито окремо (`ChatOffboarding`), блокування облікового запису теж. Не закрито саме відбирання дозволу.

**Стандарт.** ASVS 5.0 8.2.2 і 8.3.2 (зміна прав діє одразу), OWASP API1:2023, OWASP WebSocket Security Cheat Sheet (відкрите з'єднання не дає необмеженого доступу). Microsoft описує, що SignalR не перевіряє права протягом з'єднання, тож отримувачів має відбирати застосунок.

**Виправлення.** Один метод для всіх подій чату, наприклад `ChatService.GetAudienceAsync(chatId)`: учасники, перетнуті з `db.GetMembersWithAsync(catalog, Permissions.Chats.Use)` і допущеними гостями. Його ж використати в `ICommunicationFacts.GetChatMessageAsync` для списку сповіщень. Членство не чіпати, щоб повернення дозволу повертало чати.

**Тест.** Учасник групи з особистою забороною `chats.use`: після чужого повідомлення `IChatEvents` не містить його серед отримувачів, а сповіщення не створюється.

### OBJ-03. Пересилання множить файли без квоти

**Medium.** Хто: будь-який учасник чату, зокрема гість. Наслідок: заповнений диск зупиняє запис файлів у всіх організаціях, бо сховище спільне. Дія лишає записи в базі під іменем винуватця.
**CONFIRMED.** Див. також `03-rate-limits.md`, RATE-01.

**Місця.** `COM/Chats/Commands/ForwardChatMessages/ForwardChatMessagesHandler.cs:80-91` і `ChatService.CopyFileAsync` (`:489-495`): кожне вкладення фізично копіюється. До 100 повідомлень за запит (`ChatService.MaxForwarded`, `:77`), до 50 МБ у кожному. Окремого ліміту на дії чату немає, діє загальний `Api = 300` (`PLT/Security/RateLimitOptions.cs:28`). Квота є лише для файлів інструмента підпису.

**Сценарій**
1. Надіслати одне повідомлення з файлами на 50 МБ.
2. Переслати його в той самий чат: `chatId` може дорівнювати `sourceChatId`, це не заборонено. Далі пересилати 2, 4, 8… повідомлень.
3. Приблизно за вісім запитів маємо 100 таких повідомлень. Кожен наступний запит додає близько 5 ГБ без жодного завантаження з боку клієнта.

**Стандарт.** ASVS 5.0 5.2.4 (квота на особу) і 2.4.1, OWASP API4:2023, OWASP File Upload Cheat Sheet (обмеження для захисту сховища).

**Виправлення.** Не копіювати файл, а посилатися на той самий об'єкт сховища й видаляти його, коли не лишилося посилань (як `Document.Uses` для документів). Разом із тим: межа обсягу на одне пересилання (наприклад, 200 МБ) і квота вкладень на особу й організацію за зразком `SignedFileQuota`.

**Тест.** Пересилання повідомлення з файлом не збільшує кількість об'єктів сховища; видалення оригіналу лишає файл доступним у копії; видалення останнього посилання прибирає файл.

### OBJ-04. Немає окремих лімітів на звернення, коментарі й повторне надсилання документа

**Medium.** Хто: будь-який користувач зі входом. Наслідок: засмічені скриньки обробників, затримка листів активації, зайве навантаження. Даних не розкриває.
**CONFIRMED** за кодом; тривалість затримки листів не вимірювалась. Перетинається з RATE-05 і RATE-10.

**Місця**
- Звернення: `[NoPermission]`, без `EnableRateLimiting`. Кожне створює лист кожному обробнику (`COM/Tickets/EventHandlers/TicketMail.cs:40-100`) і сповіщення. Черга листів спільна й іде за часом створення по 50 (`PLT/Infrastructure/Email/SmtpEmailSender.cs:79,178`), тож коди активації стають у кінець.
- Коментарі: без ліміту, кожна відповідь створює сповіщення (`NTF/EventHandlers/NewsNotifications.cs:27-34`). `COM/News/Discussion/Queries/GetNewsDiscussion/GetNewsDiscussionHandler.cs:59-63` читає всі відповіді гілок сторінки без межі.
- Документи: `OnceSince = document.SubmittedAt` (`NTF/EventHandlers/DocumentNotifications.cs:44`). Кожне нове надсилання змінює `SubmittedAt`, тож цикл «відкликати, надіслати» щоразу сповіщає до 50 підписантів.

**Сценарій.** 300 звернень за хвилину за десяти обробників дають 3000 листів. Новий працівник, який просить код активації (дійсний 10 хвилин), отримує його після них.

**Стандарт.** OWASP API6:2023 (створення коментарів названо чутливим потоком) і API4:2023, ASVS 5.0 2.3.2 і 2.4.1, WSTG «Number of Times a Function Can Be Used Limits».

**Виправлення.** Політики за зразком наявних у `RateLimitPolicies`: звернення, наприклад 10 на годину; коментарі 10 на хвилину; надсилання того самого документа 5 на годину. Пріоритет у `email_outbox`, щоб коди активації й підтвердження йшли першими. Межа відповідей на гілку зі значенням «показати ще».

**Тест.** Одинадцяте звернення за годину отримує 429 `too_many_requests`. Лист з кодом, поставлений після 100 листів про звернення, береться в першу партію.

### OBJ-05. Колишній обробник отримує текст відповідей у зверненні

**Low.** Хто: призначений обробник, який втратив `tickets.manage`. Наслідок: до 300 знаків кожної нової відповіді автора, доки звернення не перепризначено.
**CONFIRMED.**

**Місця.** `Ticket.CounterpartsOf` (`COM/Tickets/Domain/Ticket.cs:245-252`) повертає `AssigneeId`; `COM/PublicApi/TicketFactsReader.cs:16-19` передає його без перевірки; `NTF/EventHandlers/TicketNotifications.cs:93-94` перевіряє дозвіл лише тоді, коли обробника немає. `NotificationRecipients.cs:41-43` для подій платформи пропускає всіх. Втрата ролі `AssigneeId` не очищає. Саме звернення колишній обробник відкрити вже не може.

**Додатковий ефект.** Чинні обробники про таку відповідь не дізнаються, бо вона «адресована» людині без доступу.

**Стандарт.** ASVS 5.0 8.3.2, OWASP API1:2023.

**Виправлення.** У `GetCounterpartsAsync` перетинати призначеного з `FindHoldersAsync(Permissions.Tickets.Manage)`; якщо нікого не лишилося, сповіщати всіх обробників. Автора звернення не відфільтровувати.

**Тест.** Призначеному забрали `tickets.manage`, автор відповів: сповіщення отримують чинні обробники, колишній нічого.

### OBJ-06. Пошта людини іншої організації розкривається через чернетку

**Low.** Хто: працівник з `documents.create`. Передумова: відомий ідентифікатор людини. Наслідок: її адреса, тобто ім'я входу. Проєкт прямо обіцяє адресу не повертати (`CLAUDE.md`, «People of other organizations»).
**CONFIRMED.**

**Місця.** Ідентифікатор автора видно в обговоренні новин, спільному для всіх організацій (`GetNewsDiscussionHandler.cs:83`, `UserRefDto.Id`). `DOC/Documents/Services/DocumentService.cs:93-139` приймає підписанта за ідентифікатором і під час збереження чернетки копіює профіль у базу організації. `DOC/Documents/Queries/GetDocumentForEdit/GetDocumentForEditHandler.cs:53,71` повертає `UserLookupItemDto` разом з `Email`. Сусідній `ListSavedRoutesHandler.cs:108` адресу таких людей прибирає, отже правило відоме, але тут пропущене.

**Сценарій**
1. Відкрити обговорення новини, взяти `author.id` людини іншої організації.
2. `POST /documents` як чернетку з цим ідентифікатором у маршруті. Людина має десь мати `documents.sign`. Сповіщення не надсилається.
3. `GET /documents/{id}/edit`: у відповіді її пошта. Ліміт `people-search` цього шляху не стосується.

Після допуску людину з адресою показує також пошук підписантів (`ListSignerOptionsHandler.cs:36-43`): `DescribeGuestsAsync` змінює лише посаду.

**Стандарт.** OWASP API3:2023, ASVS 5.0 8.2.3 і 14.2.6.

**Виправлення.** Прибирати `Email` у самому `ExternalParticipants.DescribeGuestsAsync` для всіх без посади тут і викликати його в `GetDocumentForEdit`. Перевірити той самий метод у `SearchChatPeople`.

**Тест.** Гість у чернетці: `edit` і `signer-options` повертають порожню адресу, а для працівника організації заповнену.

### OBJ-07. Видалений для всіх текст лишається у сповіщеннях

**Low.** Хто: отримувач сповіщення. Наслідок: до 300 знаків видаленого повідомлення чи прибраного модератором коментаря доступні до 180 днів (прочитані) або 365 днів (непрочитані).
**CONFIRMED.**

**Місця.** `Notification.Preview` і `Subject` зберігають текст (`NTF/Domain/Notification.cs:56-57`). `COM/Chats/Commands/DeleteChatMessage/DeleteChatMessageHandler.cs` і `COM/News/Discussion/Commands/DeleteNewsComment/DeleteNewsCommentHandler.cs` не створюють події для сповіщень. `ItemDeleted` є лише для чату, статті й документа. Так само назва й опис документа лишаються у знятого з маршруту підписанта: `SettleAsync` лише позначає сповіщення прочитаним.

**Стандарт.** ASVS 5.0 14.2.7 (непотрібні дані видаляються).

**Виправлення.** Інтеграційна подія «вміст видалено» з ідентифікатором повідомлення чи коментаря; обробник очищає `Preview`. Для цього сповіщення має пам'ятати, з якого повідомлення взято уривок. Для знятого підписанта очищати опис.

**Тест.** Повідомлення надіслано, видалено: у сповіщенні отримувача `Preview` порожній.

### OBJ-08. Приватні зображення рік лежать у кеші браузера

**Low.** Хто: наступна людина за спільним комп'ютером з доступом до того самого профілю браузера. Наслідок: фото з чатів, звернень і чернеток новин доступні після виходу, видалення чи вилучення з чату.
**CONFIRMED.**

**Місця.** `PLT/Endpoints/CachePolicies.cs:14`: `private, max-age=31536000, immutable`. Використано в `COM/Chats/Controllers/ChatsController.cs:382-385`, `COM/Tickets/Controllers/TicketsController.cs:226-229`, `COM/Media/Controllers/MediaController.cs:121`. Решта відповідей `/api` мають `no-store` (`PLT/Security/SecurityHeadersMiddleware.cs:81-83`); документи й підписи теж.

**Стандарт.** ASVS 5.0 14.3.2 (`no-store` для чутливих даних) і 14.3.1. MDN: `private` дозволяє браузеру зберігати відповідь, `no-store` забороняє.

**Виправлення.** Для фото чатів і звернень `private, no-cache` з `ETag`: перевірка доступу відбувається щоразу, а вміст не передається повторно. Якщо потрібне повне дотримання 14.3.2, то `no-store`. Річний кеш лишити аватарам і зображенням опублікованих новин. Під час виходу додати `Clear-Site-Data: "cache"`.

**Тест.** Інтеграційний: заголовок для зображення чату й чернетки новини не містить `immutable`.

### OBJ-09. Підписант, зокрема гість, бачить чернетку до надсилання

**Low.** Хто: людина, яку автор вписав у маршрут чернетки. Наслідок: недописаний документ і його файл видно до того, як автор вирішив його надіслати, також людині іншої організації.
**CONFIRMED** як поведінка. Опису цього правила в перевірених документах я не знайшов, тому намір невідомий.

**Місця.** `DOC/Documents/Services/DocumentVisibility.cs:85-91,107-112`: умова `Signers.Any(s => s.UserId == userId)` не зважає на статус. `UpdateDocumentHandler.cs` викликає `AdmitSignersAsync` і для чернетки, тож гостя допущено одразу. Ця сама видимість відкриває файл (`GetDocumentFileHandler.cs:23`). Сповіщення немає, але документ є у списку й за адресою.

**Стандарт.** ASVS 5.0 8.1.2 і 8.2.2: правило має враховувати стан об'єкта й бути описаним. OWASP Authorization Cheat Sheet, найменші повноваження.

**Виправлення.** Підписант бачить документ, якщо `Status != Draft` або він уже має на ньому підпис чи анульований підпис. `AdmitSignersAsync` викликати лише під час надсилання. Якщо поведінка навмисна, записати її в модель загроз і попередити автора у формі.

**Тест.** Чернетка з гостем у маршруті: список порожній, картка й файл дають 404; після надсилання доступні.

### OBJ-10. Дрібні відхилення

**Info.** Окремо жодне не дає доступу.

1. **Файли-сироти.** CONFIRMED. `AddSignatureHandler.cs:168-171` і `UpdateDocumentHandler.cs:153-156` прибирають файл лише за невдалого `Result`. Виняток поза `RunGuardedAsync` (скасування, обрив бази) лишає зашифрований файл назавжди. Виправити через `try/finally`, як у `SaveSignedFileHandler`.
2. **Історія групи для нових учасників.** CONFIRMED. `Chat.AddMembers` (`COM/Chats/Domain/Chat.cs:171-184`) не задає `ClearedSequence`, тож новий учасник, зокрема гість, бачить усю попередню переписку. Поширена поведінка, але користувачам варто про це сказати.
3. **Відхилення зникає з картки.** CONFIRMED. Автор може зняти з маршруту того, хто відмовив, і надіслати знову; якщо решта вже підписала, документ одразу `Signed` (`Document.cs:408-412`). У журналі слід є, на картці немає. Варто зберігати відмови поруч з анульованими підписами.
4. **Редагування свого повідомлення одночасно з видаленням.** PLAUSIBLE. `ChatMessage` не має токена паралельності, тож текст може лишитися в рядку з `IsDeleted = true`. Не перевірено, які саме стовпці оновить EF за такої послідовності.

## Перевірено і добре

| Вимога | Джерело й розділ | Що робить код | Де | Висновок |
|---|---|---|---|---|
| Доступ до кожного об'єкта перевіряється за особою | API1:2023; ASVS 8.2.2 | `IsVisibleAsync` перед кожною дією й завантаженням документа | `DOC/.../GetDocumentFileHandler.cs:23`, `GetSignatureFileHandler.cs:26`, `GetAnnulledSignatureFileHandler.cs:25` | добре |
| Вкладені ідентифікатори прив'язані до батьківських | WSTG «Insecure Direct Object References» | Вкладення шукається за чатом і членством, повідомлення за `ChatId`, підпис за документом, коментар за статтею | `DownloadChatAttachmentHandler.cs:33-36`, `ChatService.cs:320-334`, `DeleteNewsCommentHandler.cs:30` | добре |
| Однакова відповідь для чужого й відсутнього | IDOR Prevention Cheat Sheet | 404 до перевірки прав; 403 лише тому, хто об'єкт уже бачить | `UpdateDocumentHandler.cs:48-56`, `SavedRouteService.cs:47-55` | добре |
| Пересилати можна лише те, що людина бачить | API1:2023 | Членство в обох чатах; приховані, очищені, видалені й системні повідомлення відкинуто | `ForwardChatMessagesHandler.cs:45-73` | добре (крім OBJ-03) |
| Файли інструмента підпису лише власникові | ASVS 8.2.2, 5.2.4 | `OwnerId == me` у читанні й видаленні; квота резервується наперед | `GetSignedFileHandler.cs:31`, `DeleteSignedFileHandler.cs:34`, `SaveSignedFileHandler.cs:98` | добре |
| Збережені маршрути | API1:2023, API5:2023 | Чужий особистий дає 404; спільний змінює лише `documents.routes` | `SavedRouteService.cs:27,47-55` | добре |
| Профіль: лише власні дані | API3:2023 | Ідентифікатор береться з входу, а не з тіла; зміна пошти потребує коду; ПІБ змінює лише той, кому дозволено | `UpdateProfileHandler.cs:52-101`, `ProfileAccount.cs:71-99` | добре |
| Passkey належить особі | API1:2023 | `p.Id == request.Id && p.UserId == user.Id` | `RemovePasskeyHandler.cs:47` | добре (step-up: AUTH-04) |
| Докази РНОКПП | API5:2023 | `administration.all`, рядок прив'язаний до особи, читання аудитується | `SigningController.cs:199-223`, `GetTaxNumberEvidenceSignatureHandler.cs:28-38` | добре |
| Порядок кроків маршруту | ASVS 2.3.1; WSTG «Circumvention of Work Flows» | Черга, хід і база підпису перевіряються в домені; редагувати можна лише чернетку або відхилений | `Document.cs:528-587`, `:254-263` | добре (крім OBJ-01) |
| Подвійне надсилання й подвійний підпис | PortSwigger, race conditions | `xmin`; другий підпис тієї самої людини відхилено після перечитування | `DocumentConfiguration.cs:32`, `Document.cs:544` | добре |
| Повторне надсилання повідомлення | ASVS 2.3.3 | Унікальний `ClientId`, програна гонка повертає перше | `PostChatMessageHandler.cs:103-115` | добре |
| Гість не допускає третіх осіб | ASVS 8.4.1 | `MayAdmit` лише для працівника, платформи чи сервера | `ExternalParticipants.cs:49,159,254` | добре |
| Колишній працівник бачить лише нові допуски | ASVS 8.2.2 | `AdmittedAt > LeftAt` | `DocumentVisibility.cs:107-112`, `DocumentFacts.cs:40-44` | добре |
| Призначення полів клієнтом | API3:2023 | Окремі записи запитів; автор, статус і час задає сервер | `UpdateSavedRouteCommand.cs`, `ForwardChatMessagesHandler.cs:107-110` | добре |
| Розмір сторінок | API4:2023 | `PageSize` не більше 100, `Page` не більше 1 000 000 | `PageRequest.cs:23-52` | добре (гілки: OBJ-04) |
| Походження WebSocket | ASVS 4.4.2; WebSocket Cheat Sheet | Лише власне походження; з'єднання закривається зі спливом токена | `src/ODC.Web/Realtime` | добре |
| Завантаження файлів | ASVS 5.4.1, 5.2.2, 4.1.1 | Вкладення з іменем, `nosniff`, перелік типів, перевірка перших байтів | `UpdateDocumentHandler.cs:77-93`, `SecurityHeadersMiddleware.cs:75` | добре |
| Лічильник переглядів | WSTG «Number of Times…» | Один рядок на читача, `ON CONFLICT DO NOTHING` | `RecordNewsViewHandler` | добре |

## Прийняті ризики, які варто переглянути

**Читання до 5 хвилин після відкликання входу** (`docs/threat-model.md`, «Residual risks»). Для вмісту чатів і документів ASVS 5.0 8.3.2 (рівень 3) вимагає негайної дії або компенсації. Компромісний крок без відмови від stateless-токенів: перевіряти родину токена й для завантаження файлів документів і підписів. Це один запит до бази на дію, яка й так читає файл.

## Не перевірено

- Жоден сценарій не виконано; тривалість вікна OBJ-01 і затримку листів OBJ-04 не виміряно.
- Рядки звернень, що лишилися в `COM/Tickets/Persistence`, і `Persistence` сповіщень не читалися.
- Клієнт (`src/ODC.Client`) не аналізувався: висновки стосуються сервера.
- Робота SignalR з кількома серверами й Redis.
- Чи навмисно видно чернетки підписантам (OBJ-09): потрібне рішення власника.
- Антивірусна перевірка файлів (ASVS 5.4.3): у цій ділянці коду її не видно, інші місця не досліджено.
- Окремі сторінки тестів WSTG не відкрилися (404), прочитано лише зміст розділів, тож ідентифікаторів тестів не наведено.

## Джерела

Прочитано 29 сторінок (з них дві лише як зміст розділу), ще 3 лише в пошуку. Більшість прочитано через інструмент, який повертає виклад сторінки, а не весь її текст; дослівних цитат тому немає.

1. OWASP API1:2023 Broken Object Level Authorization, https://api-security.owasp.org/editions/2023/en/0xa1-broken-object-level-authorization: прочитано; перевірка в кожній функції, що бере ідентифікатор від клієнта.
2. OWASP API3:2023 Broken Object Property Level Authorization, https://api-security.owasp.org/editions/2023/en/0xa3-broken-object-property-level-authorization: прочитано; зайві поля й масове присвоєння.
3. OWASP API4:2023 Unrestricted Resource Consumption, https://api-security.owasp.org/editions/2023/en/0xa4-unrestricted-resource-consumption: прочитано; кількість операцій в одному запиті, окремі ліміти.
4. OWASP API5:2023 Broken Function Level Authorization, https://api-security.owasp.org/editions/2023/en/0xa5-broken-function-level-authorization: прочитано; заборона за замовчуванням.
5. OWASP API6:2023 Unrestricted Access to Sensitive Business Flows, https://api-security.owasp.org/editions/2023/en/0xa6-unrestricted-access-to-sensitive-business-flows: прочитано; спам коментарями як приклад.
6. ASVS 5.0 V2 Validation and Business Logic, https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x11-V2-Validation-and-Business-Logic.md: прочитано; 2.3.1–2.3.4, 2.4.1.
7. ASVS 5.0 V4 API and Web Service, https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x13-V4-API-and-Web-Service.md: прочитано; 4.1.1, 4.4.2.
8. ASVS 5.0 V5 File Handling, https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x14-V5-File-Handling.md: прочитано; квота 5.2.4, імена 5.4.1.
9. ASVS 5.0 V8 Authorization, https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x17-V8-Authorization.md: прочитано; 8.2.2, 8.2.3, 8.3.2.
10. ASVS 5.0 V14 Data Protection, https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x23-V14-Data-Protection.md: прочитано; 14.2.6, 14.2.7, 14.3.1, 14.3.2.
11. OWASP IDOR Prevention Cheat Sheet, https://cheatsheetseries.owasp.org/cheatsheets/Insecure_Direct_Object_Reference_Prevention_Cheat_Sheet.html: прочитано; пошук у межах власника, однакова відповідь.
12. OWASP Authorization Cheat Sheet, https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Cheat_Sheet.html: прочитано; найменші повноваження, тести.
13. OWASP Transaction Authorization Cheat Sheet, https://cheatsheetseries.owasp.org/cheatsheets/Transaction_Authorization_Cheat_Sheet.html: прочитано; 2.6 і 2.8, основа OBJ-01.
14. OWASP WebSocket Security Cheat Sheet, https://cheatsheetseries.owasp.org/cheatsheets/WebSocket_Security_Cheat_Sheet.html: прочитано; авторизація дій, походження, ліміти.
15. OWASP File Upload Cheat Sheet, https://cheatsheetseries.owasp.org/cheatsheets/File_Upload_Cheat_Sheet.html: прочитано; обмеження обсягу, доступ до завантажень.
16. OWASP WSTG, Business Logic, https://wstg.owasp.org/latest/14-Business_Logic/: прочитано лише зміст розділу.
17. OWASP WSTG, Authorization, https://wstg.owasp.org/latest/09-Authorization/: прочитано лише зміст розділу.
18. PortSwigger, Smashing the state machine, https://portswigger.net/research/smashing-the-state-machine: прочитано; проміжні стани, гонки між різними адресами, приклади GitLab.
19. PortSwigger, Race conditions, https://portswigger.net/web-security/race-conditions: прочитано; класи гонок і атомарність.
20. PortSwigger, Access control, https://portswigger.net/web-security/access-control: прочитано; горизонтальні й контекстні порушення.
21. PortSwigger, Business logic vulnerabilities, https://portswigger.net/web-security/logic-flaws: прочитано; неперевірені припущення про стан.
22. CWE-367, https://cwe.mitre.org/data/definitions/367.html: прочитано; повторна перевірка після використання.
23. Microsoft, EF Core concurrency conflicts, https://learn.microsoft.com/en-us/ef/core/saving/concurrency: прочитано; після конфлікту повторюють усю операцію на нових даних. OBJ-01 повторює лише запис.
24. Microsoft, SignalR authentication and authorization, https://learn.microsoft.com/en-us/aspnet/core/signalr/authn-and-authz: прочитано; права не перевіряються протягом з'єднання.
25. Microsoft, SignalR security considerations, https://learn.microsoft.com/en-us/aspnet/core/signalr/security: прочитано; походження, розмір повідомлень.
26. MDN, Cache-Control, https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Headers/Cache-Control: прочитано; `private` проти `no-store`.
27. CVE-2026-131845, Poppler `signDocument()`, https://cve.threatint.com/CVE/CVE-2026-131845: прочитано; той самий клас вади: підпис над підміненим вмістом.
28. CVE-2026-32995, Rocket.Chat, https://osv.dev/vulnerability/CVE-2026-32995: прочитано; читання повідомлень без перевірки членства в кімнаті.
29. HackerOne, How a Race Condition Vulnerability Could Cast Multiple Votes, https://www.hackerone.com/blog/how-race-condition-vulnerability-could-cast-multiple-votes: прочитано; перевірка й запис без блокування.
30. ZeroPath про CVE-2026-32995, https://eu.zeropath.com/blog/cve-2026-32995-rocketchat-autotranslate-idor: лише в пошуку (з'єднання обірвалося).
31. InfoSec Write-ups, WebSocket authorization bypass, https://infosecwriteups.com/6-websocket-authorization-bypass-vulnerability-leads-to-7dd3aa376558: лише в пошуку (403).
32. NVD, CVE-2026-32995, https://nvd.nist.gov/vuln/detail/CVE-2026-32995: лише в пошуку (сторінка відкрилася без вмісту).
