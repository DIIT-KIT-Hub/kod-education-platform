> Додаток до [основного звіту](../2026-12-22-security-audit.md). Де вони розходяться, чинний основний звіт: рівні й висновки там узгоджено, а повний доступ системного адміністратора визнано задуманою логікою.

# 08. Введення, файли, виведення і браузерний клієнт

Гілка `KOD/full-refactoring`, HEAD `3f541fb4`. У репозиторії нічого не змінено, не збирано й не запускано. Поведінку бібліотек перевірено окремою програмою поза репозиторієм (`scratchpad\web-probe`), яка завантажує ті самі версії DLL з кешу NuGet: ClosedXML 0.105.1, HtmlSanitizer 11.0.90, AngleSharp 1.11.1, CsvHelper 34.1.0, Serilog 4.4.2. Код самого кабінету в ній не виконувався; де висновок спирається на поєднання проби й прочитаного коду, це сказано.

Збереженого чи відбитого XSS, відкритого перенаправлення, обходу шляху та ін'єкції заголовків листа не знайдено. Найсерйозніше: відмова в обслуговуванні через формулу в XLSX.

## Знахідки

### WEB-01. Імпорт XLSX обчислює формули з файлу: крихітний файл надовго займає процесор спільного сервера

**Medium**: потрібен дозвіл `users.import` в одній організації (фахівець з персоналу, адміністратор організації); наслідок зачіпає всі організації, бо процес один. **CONFIRMED** (шлях у коді простежено, обчислення відтворено на тій самій версії ClosedXML; через HTTP не запускалося).

Де:
- `src/Modules/ODC.Modules.People/Users/Services/UserSpreadsheet.cs:132-141`: після `WorkbookGuard` кожна клітинка читається через `row.Cell(c).GetFormattedString()`.
- `src/Modules/ODC.Modules.People/Users/Services/WorkbookGuard.cs`: `CheckPackage` і `UsedRange` рахують частини, розміри, стиснення та **заповнені** клітинки. Діапазон, на який посилається формула, заповненим не є.
- `src/Modules/ODC.Modules.People/Users/Commands/ImportUsers/ImportUsersHandler.cs:66`: `spreadsheet.Read(...)` синхронний, без токена скасування і без межі часу.
- `src/Modules/ODC.Modules.People/Users/Controllers/UserImportsController.cs:23,35`: дозвіл і ліміт `user-imports` (20 на годину на людину).

Чому так: ClosedXML позначає формулу без збереженого значення (`<v>`) як «брудну» і обчислює її під час читання `Value` / `GetFormattedString` (`XLWorkbook_Load.cs:1238-1240`, `XLCell.cs:471, 514-571`; те саме в документації [27]). `SUMPRODUCT` перебирає весь діапазон разом із порожніми клітинками (`MathTrig.cs:1044-1097`).

Виміри (файл близько 1,4 КБ, використаний діапазон `A1:A1`):

| Формула | Клітинок | Час обчислення |
|---|---|---|
| `SUMPRODUCT(B1:K1000000)` | 10 млн | 0,4 с |
| та сама з 10 аргументами | 100 млн | 1,6 с |
| `SUMPRODUCT(B1:XFD1048576)` | близько 17 млрд | не завершилося за 25 с, процес зупинено |

За лінійного зростання останній рядок означає хвилини на один аргумент; аргументів може бути кілька, клітинок із формулами багато (це екстраполяція, не вимір).

Сценарій:
1. Фахівець з персоналу організації А (або той, хто захопив його сесію) готує XLSX з однією клітинкою `<c r="A1"><f>SUMPRODUCT(B1:XFD1048576)</f></c>` без `<v>`.
2. Надсилає його на імпорт, достатньо пробного запуску.
3. Перевірка пакета проходить; читання першого рядка запускає обчислення ще до перевірки заголовків. Закриття з'єднання його не зупиняє.
4. До 20 таких запитів на годину займають до 20 потоків: повільніють вхід, підписання й чати всіх організацій.

Порушує: ASVS 5.0 **5.2.1** (L1, файли лише такого розміру, який можна обробити без відмови), **15.2.2** (L2, захист від ресурсомісткої функціональності), **1.3.3** (L2). OWASP Top 10 2025: A06 Insecure Design.

Виправлення:
```csharp
// UserSpreadsheet.ReadXlsx: значення з файлу ніколи не обчислюється
private static string TextOf(IXLCell cell)
    => cell.HasFormula
        ? throw new InvalidDataException(Texts.T("Файл містить формули. Збережіть його зі значеннями й спробуйте ще раз."))
        : cell.GetFormattedString();
```
М'якший варіант: для `HasFormula` брати `cell.CachedValue`, який не перераховується. Додатково: перевірити, що `RangeUsed()` і сам конструктор `XLWorkbook` не обчислюють (у пробі завантаження тривало менше 0,8 с і від діапазону не залежало); пускати імпорти через вузьку смугу, як `PdfInspection`.

Тест: книга з «брудною» `SUMPRODUCT(B1:XFD1048576)` відхиляється як `InvalidDataException` менш ніж за 5 с; звичайна книга читається як раніше.

### WEB-02. Фото з приватних чатів і звернень лишаються в кеші браузера на рік, вихід їх не прибирає

**Low**: потрібен доступ до того самого профілю браузера (спільний комп'ютер); розкриваються фото, серед яких можуть бути скани документів. **CONFIRMED** за кодом; збереження в кеші конкретного браузера не перевірялося.

Де: `src/Modules/ODC.Modules.Communication/Chats/Controllers/ChatsController.cs:384`, `Tickets/Controllers/TicketsController.cs:228`, `Media/Controllers/MediaController.cs:121` ставлять `CachePolicies.PrivateImmutable` = `private, max-age=31536000, immutable` (`src/ODC.Platform/Endpoints/CachePolicies.cs:14`). `Clear-Site-Data` у `src` не надсилається ніде, зокрема у `POST /api/v1/auth/logout` (`AuthController.cs:211-216`).

Сценарій:
1. Людина відкриває в чаті фото документа на спільному комп'ютері й виходить.
2. Наступний користувач того самого профілю відкриває адресу фото (з журналу мережі чи дискового кешу) або читає кеш із диска. Свіжу відповідь браузер віддає без запиту до сервера, тож перевірка членства не виконується.
3. Те саме після видалення повідомлення, чату чи виключення з нього.

Порушує: ASVS 5.0 **14.3.2** (L2, `Cache-Control: no-store` для чутливих даних), **14.3.1** (L1, дані прибираються після завершення сесії; згадано `Clear-Site-Data`).

Виправлення:
- чати й звернення: `no-store` або щонайменше `CachePolicies.PrivateRevalidated` (`private, no-cache`) з `ETag`, щоб кожен показ проходив перевірку доступу. Фото профілів і зображення опублікованих новин можна лишити як є; чернетки новин краще теж перевіряти щоразу;
- вихід: `Clear-Site-Data: "cache"`. Підтримка значень у браузерах різна [12], тому це доповнення, а не заміна першого пункту.

Тест: інтеграційний, вкладення чату і звернення мають `no-store` (або `no-cache`), відповідь на вихід містить `Clear-Site-Data`.

### WEB-03. Анонімний запит може підробити рядок у текстовому журналі

**Low**: будь-хто без входу; наслідок: фальшиві рядки у файлі й консолі журналу, що плутають розслідування. Журнал аудиту, таблиця `logs` і формат JSON не зачеплені. **CONFIRMED** за частинами: код, джерело Kestrel, документація nginx і проба шаблону Serilog; наскрізного HTTP-запиту не було.

Де: `src/ODC.Web/Logging/LoggingExtensions.cs`: `TextTemplate` (рядок 34) використовує `{Message:lj}`, тобто рядки без лапок і екранування; `UseRequestLogging` додає `{RequestPath}`. Типовий формат файлу `Text` (`src/ODC.Web/appsettings.json:132`, `LoggingOptions.cs:48`).

Сценарій:
1. `GET /x%0A2026-12-22%2010:00:00.000%20+02:00%20[INF]%20Auth%20abc:%20...%20/` (кінцевий `/` потрібен, щоб `Path.HasExtension` не понизив подію до Debug).
2. nginx із `proxy_pass http://127.0.0.1:5000;` без URI передає адресу як її надіслав клієнт [24]. Декодер Kestrel розкодовує `%0A`; особливо обробляє лише `%2F` і нульовий символ [23].
3. У файлі з'являється окремий рядок, невідрізненний від справжнього. Проба з тим самим шаблоном дала саме два рядки.

Порушує: ASVS 5.0 **16.4.1** (L2, кодування проти log injection); OWASP Logging Cheat Sheet; CWE-117.

Виправлення: збагачувач або обгортка форматувальника, що для текстових приймачів замінює керівні символи (`\r`, `\n`, U+0085, U+2028, U+2029, ESC) у рядкових властивостях на видимі послідовності. Простіше: `{Message:j}` замість `{Message:lj}` (рядки стають JSON-літералами в лапках) або `Logs:FileFormat=Json` типово в Production; консоль при цьому теж треба змінити.

Тест: подія з `RequestPath = "/x\nFORGED"` дає у текстовому приймачі рівно один рядок.

### WEB-04. Файли, якими обмінюються люди, не перевіряє антивірус, і це ніде не записано як рішення

**Low**: будь-який користувач чатів, автор документа чи звернення; потрібно, щоб отримувач сам відкрив файл. **CONFIRMED** (перевірки немає в коді; у `docs/*.md` і `SECURITY.md` пошук за «malware», «антивірус», «шкідлив» нічого доречного не дав).

Де: `src/ODC.Platform/Shared/Files/AttachmentStore.cs:62-99`, `FileRules.cs`, `FileSignatures.cs`. Дозволені розширення й перші байти перевіряються, але DOCX/XLSX/PDF/ZIP зі шкідливим вмістом проходять. Файл приходить від колеги з довіреного кабінету, тож довіра до нього вища, ніж до листа.

Порушує: ASVS 5.0 **5.4.3** (L2, антивірусна перевірка файлів із недовірених джерел), **5.1.1** (L2, документація описує поведінку з шкідливим файлом). Те саме радять OWASP File Upload Cheat Sheet і Microsoft [10, 20].

Виправлення: інтерфейс `IContentScanner` у платформі, реалізація через ClamAV (`clamd`, протокол INSTREAM) на тому ж сервері, виклик до `files.SaveAsync` для чатів, звернень і документів; недоступний сканер відповідає 503, а не пропускає. Файли не повинні йти до зовнішніх сервісів. Якщо власник вирішить не робити, записати це в `docs/threat-model.md` як прийнятий ризик.

Тест: рядок EICAR у дозволеному типі відхиляється, а недоступний сканер дає 503.

### WEB-05. Експорт CSV: формула після коми всередині значення не знешкоджується

**Low**: потрібен той, хто може змінювати ПІБ чи назви посад (адміністратор організації, кадри), і жертва, що відкриває CSV у програмі з комою як роздільником списку. **PLAUSIBLE**: вихід бібліотеки перевірено, поведінку Excel ні.

Де: `src/Modules/ODC.Modules.People/Users/Services/UserSpreadsheet.cs:95` (`Neutralize` дивиться лише на перший символ: `=`, `+`, `-`, `@`, `\t`, `\r`) і `:187` (роздільник `;`).

Проба CsvHelper з тими самими параметрами: значення `Іван,=1+1` записується без лапок, повноширинне `＝1+1` теж проходить. За українських налаштувань роздільник `;` і формула лишається текстом; за англійських кома починає нову клітинку з `=`. Перенесення рядка всередині значення бібліотека бере в лапки.

Порушує: ASVS 5.0 **1.2.10** (L3; буква вимоги про перший символ виконана, крім `\0`); OWASP CSV Injection прямо вимагає зважати на роздільники, лапки й повноширинні варіанти [11].

Виправлення: `ShouldQuote = _ => true`, у `Neutralize` додати `\n`, `＝＋－＠` і префікс, коли в значенні трапляється `[,;\t]\s*[=+\-@＝＋－＠]`. XLSX-експорт записує текстові клітинки (`:232`) і цієї вади не має, тож варто зробити його типовим.

Тест: `Іван,=1+1`, `＝1+1`, `a;=1` після експорту не дають поля, що починається з формули, за жодного з роздільників `,` `;` `\t`.

### WEB-06. Посилання `//host` і `/\host` у повідомленнях та новинах вважаються внутрішніми

**Low**: будь-який учасник чату через прямий запит до API; наслідок: зручніший фішинг. **CONFIRMED** (код і проба санітизатора з тими самими схемами).

Де: `src/ODC.Platform/Infrastructure/Text/RichTextSanitizer.cs:135-146`: `target="_blank"` і `rel="noopener noreferrer nofollow"` отримують лише `http://` та `https://`; в інших посилань ці атрибути **прибираються**. HtmlSanitizer пропускає `//evil.example/x` і `/\evil.example` як відносні.

Сценарій: учасник надсилає `<a href="//evil.example/login">Документ на підпис</a>`. Клік відкриває чужий сайт **у вкладці кабінету**, де копія сторінки входу виглядає природно. Звичайне зовнішнє посилання відкрилося б у новій вкладці. Крадіжки даних через `opener` немає: `Cross-Origin-Opener-Policy: same-origin`.

Порушує: ASVS 5.0 **1.2.2** (L1, безпечне формування URL) частково; **3.7.3** (L3, попередження про перехід за межі застосунку) не виконано для жодних зовнішніх посилань.

Виправлення: у гілці `"a"` розбирати адресу відносно фіктивного `https://cabinet.invalid`; якщо хост інший або в адресі є `\` чи керівні символи, вважати її зовнішньою (або прибрати `href`). `MarkdigRenderer` зворотну риску вже відхиляє.

Тест: `//evil.example`, `/\evil.example`, `\\evil.example` або без `href`, або з `_blank` і `noopener`.

### WEB-07. Немає Trusted Types, звітів CSP і `base-uri 'none'`

**Info**: ешелонований захист; відомого XSS, який це зупинило б, немає. **CONFIRMED**.

Де: `src/ODC.Platform/Security/SecurityHeadersMiddleware.cs:21-24`. `script-src 'self'` без inline-коду й `eval` тут сильніший за типовий список хостів, бо сервер не віддає вміст користувачів як скрипт (вкладення, `nosniff`).

- `base-uri 'self'`: ASVS **3.4.3** (L2) називає мінімумом `base-uri 'none'`, те саме радить Google [14, 15]. Клієнт `<base>` не використовує, зміна безпечна.
- `report-to` / `report-uri`: ASVS **3.4.7** (L3). Порушення CSP зараз ніхто не побачить.
- `require-trusted-types-for 'script'`: радить OWASP XSS Cheat Sheet. Сирий HTML вставляють лише два місця (`MessageItem.tsx:253`, `ArticleBody.tsx:77`), тож політика мала б один `createHTML`. Сумісність Tiptap/ProseMirror і pdf.js спершу перевірити в режимі `Report-Only`.
- ASVS 3.4.3 для **L3** вимагає nonce або хешів на відповідь; для статичного SPA підходить варіант із хешами [14].

Тест: наявний тест заголовків доповнити `base-uri 'none'` та адресою звітів.

### WEB-08. Невдалий вихід не прибирає нічого локально

**Info**: спільний комп'ютер і збій мережі саме під час виходу; людина бачить повідомлення про помилку. **CONFIRMED**.

Де: `src/ODC.Client/src/app/layout/UserMenu.tsx:43-51`: `forgetSignedOut` викликається лише після успішного `authApi.logout()`. ASVS 5.0 **14.3.1** (L1): клієнт має вміти прибрати дані й тоді, коли сервер недоступний.

Виправлення: у `catch` від'єднати SignalR, викликати `forgetSignedOut`, показати сторінку «Вихід не завершено: закрийте браузер або повторіть» і повторити запит, щойно з'явиться зв'язок. Cookie `HttpOnly` клієнт сам не прибере, тож текст має це чесно казати.

Тест: у `shell.test.tsx` (випадок із 500) перевірити, що кеш запитів порожній.

### WEB-09. JSON приймає повторені й невідомі властивості

**Info**: обходу не знайдено; контракти є окремими записами, тож зайве поле нікуди не потрапляє (ASVS 15.3.3 виконано). **CONFIRMED**.

Де: `src/ODC.Web/Hosting/WebServiceCollectionExtensions.cs:232-236`. З `{"a":1,"a":2}` береться останнє значення; проксі чи WAF може прочитати перше. ASVS 5.0 **1.5.3**, **15.3.7** (L2); Microsoft додала параметр саме з цієї причини [21].

Виправлення: `options.AllowDuplicateProperties = false;`. `UnmappedMemberHandling.Disallow` розглянути окремо: він зламає старішу вкладку клієнта після оновлення сервера.

Тест: запит із повтореною властивістю дає 400.

### WEB-10. Метадані лишаються у файлах, які не перекодовуються

**Info**: координати зйомки бачать лише учасники чату чи звернення. **CONFIRMED**.

Де: `src/ODC.Platform/Shared/Files/AttachmentStore.cs:67-96`: перекодовуються фото з `ChatPhotoExtensions` до `MaxImageSize`; HEIC, GIF, більші та нечитані фото зберігаються як є, з EXIF/GPS. ASVS 5.0 **14.2.8** (L3).

Виправлення: декодувати HEIC, якщо збірка libvips це дозволяє (кодека HEVC може не бути, не перевірено), інакше попереджати в інтерфейсі, що файл надсилається з даними про місце зйомки.

### WEB-11. `ws` 8.23.3 і 7.5.15 у lock-файлі мають відомі вразливості, до браузера не потрапляють

> **Спростовано під час перевірки.** Встановлені версії 7.5.15 і 8.23.3 новіші за виправлені 7.5.14 і 8.23.0, `pnpm audit` чистий. До основного звіту не ввійшло.

**Info**: на роботу кабінету не впливає. **CONFIRMED** за версіями й кодом SignalR.

Де: `src/ODC.Client/pnpm-lock.yaml:3248,3260`; перевизначення `pnpm-workspace.yaml:93-94`. GHSA-8862-65x6-997w і GHSA-25qv-j4h4-x525 (18.12.2026, high) виправлено у 8.23.4 та 7.5.16. `@microsoft/signalr` бере `ws` лише поза браузером (`HttpConnection.js:41`). Проте `pnpm audit --prod --audit-level high` (`ci.yml:311`), імовірно, вже не проходить.

Виправлення: підняти перевизначення до `^8.23.4` і `^7.5.16`. ASVS 5.0 **15.2.1**.

## Перевірено і добре

| Вимога | Джерело, розділ | Що робить код | Де | Висновок |
|---|---|---|---|---|
| HTML редакторів очищає відома бібліотека | ASVS 1.3.1 | Вузький список тегів без `svg`, `math`, `style`, `form`; схеми http/https/mailto/tel; зображення лише `/media/{id}` | `RichTextSanitizer.cs` | Добре |
| Mutation XSS | PortSwigger [16], GHSA AngleSharp | Потрібні для мутації елементи заборонено; 15 відомих і крайових рядків у пробі не дали активного вмісту | там само | Добре |
| Глибоко вкладений HTML не валить процес | власна гіпотеза | 66 000 вкладених `<b>` на стеку 1,5 МБ: 1,0 с, без переповнення; 20 000 символів різних форм: до 1,1 с разом із запуском | проба | Спростовано |
| Markdown | ASVS 1.3.5 | Сирий HTML вимкнено, адреси перевірено, далі санітизатор | `MarkdigRenderer.cs` | Добре |
| Сирий HTML у клієнті | ASVS 3.2.2 | Лише два місця, обидва з HTML сервера | `MessageItem.tsx:253`, `ArticleBody.tsx:77` | Добре |
| Відкриті перенаправлення | ASVS 3.7.2 | Адреса повернення без `//`, `\`, керівних символів; `/app/*` через `LocalRedirect` | `navigation.ts`, `SpaHostingExtensions.cs` | Добре |
| Заголовки `nosniff`, `frame-ancestors`, COOP, CORP, Referrer-Policy | ASVS 3.4.4-3.4.6, 3.4.8, 3.5.8 | Є на всіх відповідях; воркери мають власні політики | `SecurityHeadersMiddleware.cs:21-83` | Добре |
| CSRF | ASVS 3.5.1 | Токен для всіх небезпечних методів, тіло лише `application/json` або форма | `AntiforgeryEndpointFilter.cs`, `ApiControllers.cs:50` | Добре |
| Тип файлу за вмістом | ASVS 5.2.2 | Список розширень і перші байти; `%PDF-` шукається в перших 1024 байтах, тож поліглот можливий, але віддається лише як вкладення | `FileSignatures.cs` | Добре |
| ZIP-бомба в XLSX | ASVS 5.2.3 | До 2000 частин, 100 МБ, стиснення до 200 | `WorkbookGuard.cs:17-32` | Добре (формули: WEB-01) |
| Піксельна бомба | ASVS 5.2.6 | 50 / 25 Мп, черга, межа часу між кроками | `VipsImageProcessor.cs` | Добре |
| Обхід шляху | ASVS 5.3.2 | Ключі створює сервер, вираз і перевірка префікса | `LocalFileStorage.cs`, `LocalMediaStorage.cs` | Добре |
| Імена файлів у заголовку | ASVS 5.4.1, 5.4.2 | `TypedResults.File` кодує ім'я, завжди `attachment` | `ResultHttpExtensions.cs:85` | Добре |
| Ін'єкція в листи | ASVS 1.3.11 | Значення кодуються для HTML; тема й адреси через MimeKit, адреси лише ASCII | `EmailLayout.cs`, `TicketMail.cs`, `SmtpEmailSender.cs:138` | Добре |
| Помилки без подробиць | OWASP Top 10 2025, A10 | Загальні тексти, код і `traceId` | `ApiExceptionHandler.cs:43-60` | Добре |
| Сховище браузера | ASVS 14.3.3 | Лише тема, кольори, меню, остання сторінка; чернетки в пам'яті; service worker немає | `theme.ts`, `session.ts:50` | Добре |
| Перегляд PDF | CVE-2024-4367, CVE-2026-16633 | pdfjs-dist 6.5.438 (виправлено в 4.2.67 і 6.2.108); пісочницю скриптів не постачено, `enableXfa: false`, воркер без мережі | `pdfDocument.ts:115-150` | Добре |
| React Server Components, CVE-2025-55182 | react.dev | Серверних компонентів немає, клієнтських застосунків вада не стосується | `package.json` | Не стосується |
| react-router | GHSA 18.11.2026 | 8.5.5, усі переглянуті записи виправлено до 8.5.1 | `pnpm-lock.yaml:2787` | Добре |
| Tiptap | GHSA-cp6q-959q-f8rh, GHSA-j95f-988m-3j2f | 3.35.3, виправлено в 3.30.4 і 3.30.5 | `pnpm-lock.yaml:1087` | Добре |
| HtmlSanitizer, AngleSharp | GHSA-8crh-89q9-8jfm, GHSA-h5fx-ppwm-hhh5, GHSA-c6vv-7gh5-8942 | 11.0.90 і 1.11.1; остання вада (без виправлення в 11.0.90) потребує дозволеного `<style>`, а він заборонений | `packages.lock.json` | Добре |
| libvips, libheif | GHSA серпня і жовтня 2026 | 8.18.8 і вбудований libheif 1.23.7: обидві версії з виправленнями | `versions.json` пакета `netvips.native.win-x64` | Добре |
| MimeKit, MailKit 5.1.1 | GHSA 22.12.2026 | Переглянуті описи стосуються розбору вхідних листів, IMAP, NTLM, S/MIME; кабінет лише надсилає. Виправлена MimeKit 5.2.0 вийшла сьогодні, оновити після триденної витримки | `packages.lock.json` | Добре |

## Прийняті ризики, які варто переглянути

**HSTS без піддоменів.** `Security:Hsts:IncludeSubDomains` типово `false` (`WebServiceCollectionExtensions.cs:91`, `appsettings.json:80`), `docs/CONFIGURATION.md:36` пояснює: вмикати, лише коли весь домен ваш. Для коду це розумно, але ASVS 5.0 **3.4.1** від L2 вимагає піддоменів. Пропозиція: зробити це пунктом контрольного списку в `docs/DEPLOYMENT.md` і попереджати на старті Production, коли вимкнено. Cookies з префіксом `__Host-` уже закривають підміну cookie з піддомену, тож ризик малий.

## Не перевірено

- Жодного запиту до працюючого кабінету: WEB-01, WEB-02, WEB-03 і WEB-06 підтверджено кодом і пробами бібліотек, а не через HTTP.
- Поведінка Excel і LibreOffice з файлом WEB-05.
- Чи обмежує `ZipArchive` розпакування оголошеним розміром (від цього залежить захист `WorkbookGuard` від неправдивих розмірів): джерело .NET не читав.
- Пам'ять під час читання аркуша близько 100 МБ: кількість клітинок перевіряється після завантаження книги.
- Сумісність Trusted Types із Tiptap, ProseMirror і pdf.js.
- Нативні бібліотеки зображень фаззингом не перевірялися; версію libheif прочитано лише в пакеті для Windows.
- Списки GHSA брав по одній сторінці на проєкт; для React і serilog-aspnetcore API відповів перенаправленням, для linkifyjs «Not Found», тож їх цим шляхом не перевірено.
- Транзитивні пакети ClosedXML (SixLabors.Fonts 1.0.0, System.IO.Packaging 8.0.1) поза GHSA їхніх репозиторіїв не досліджено.

## Джерела

Прочитано (відкрито сторінку, вихідний файл або запис API; великі документи читано в частинах, що стосуються теми):

1. OWASP ASVS 5.0, V1. https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x10-V1-Encoding-and-Sanitization.md. Прочитано: санітизація, CSV, узгоджені парсери.
2. ASVS 5.0, V2. https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x11-V2-Validation-and-Business-Logic.md. Прочитано: перевірка введення.
3. ASVS 5.0, V3. https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x12-V3-Web-Frontend-Security.md. Прочитано: CSP, HSTS, COOP, перенаправлення.
4. ASVS 5.0, V5. https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x14-V5-File-Handling.md. Прочитано: файли, антивірус.
5. ASVS 5.0, V14. https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x23-V14-Data-Protection.md. Прочитано: кеш і дані після виходу.
6. ASVS 5.0, V15. https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x24-V15-Secure-Coding-and-Architecture.md. Прочитано: ресурсомісткі функції, компоненти.
7. ASVS 5.0, V16. https://raw.githubusercontent.com/OWASP/ASVS/v5.0.0/5.0/en/0x25-V16-Security-Logging-and-Error-Handling.md. Прочитано: 16.4.1.
8. OWASP XSS Prevention Cheat Sheet. https://raw.githubusercontent.com/OWASP/CheatSheetSeries/master/cheatsheets/Cross_Site_Scripting_Prevention_Cheat_Sheet.md. Прочитано: Trusted Types.
9. OWASP Logging, HTTP Headers, HTML5 Security і CSP Cheat Sheets (чотири файли тієї ж теки). Прочитано вибірково: журнал, `no-store`, tabnabbing, суворий CSP.
10. OWASP File Upload Cheat Sheet. https://raw.githubusercontent.com/OWASP/CheatSheetSeries/master/cheatsheets/File_Upload_Cheat_Sheet.md. Прочитано: антивірус, CDR, метадані.
11. OWASP CSV Injection. https://raw.githubusercontent.com/OWASP/www-community/master/pages/attacks/CSV_Injection.md. Прочитано: роздільники, повноширинні знаки.
12. MDN, Clear-Site-Data. https://raw.githubusercontent.com/mdn/content/main/files/en-us/web/http/reference/headers/clear-site-data/index.md. Прочитано: значення `"cache"`; відомості про підтримку браузерами з пошуку.
13. MDN, Trusted Types API. https://raw.githubusercontent.com/mdn/content/main/files/en-us/web/api/trusted_types_api/index.md. Прочитано: політики, `default`.
14. web.dev, Strict CSP. https://web.dev/articles/strict-csp. Прочитано: хеші для SPA, `base-uri 'none'`.
15. Google, Strict CSP. https://csp.withgoogle.com/docs/strict-csp.html. Прочитано: рекомендована політика.
16. PortSwigger, Bypassing DOMPurify again with mutation XSS. https://portswigger.net/research/bypassing-dompurify-again-with-mutation-xss. Прочитано: які елементи дають мутацію.
17. W3C CSP Level 3. https://www.w3.org/TR/CSP3/. Прочитано частково (перша третина): `wasm-unsafe-eval`, звіти.
18. React, вразливість RSC. https://react.dev/blog/2025/12/03/critical-security-vulnerability-in-react-server-components. Прочитано: клієнтські застосунки не зачеплені.
19. OWASP Top 10 2025, вступ і A05. https://raw.githubusercontent.com/OWASP/Top10/master/2025/docs/en/0x00_2025-Introduction.md. Прочитано: перелік категорій.
20. Microsoft, Upload files in ASP.NET Core. https://raw.githubusercontent.com/dotnet/AspNetCore.Docs/main/aspnetcore/mvc/models/file-uploads.md. Прочитано: сканування, сигнатури.
21. Microsoft, .NET 10 libraries. https://raw.githubusercontent.com/dotnet/docs/main/docs/core/whats-new/dotnet-10/libraries.md. Прочитано: `AllowDuplicateProperties`.
22. Microsoft, System.Text.Json: missing members і configure options. https://raw.githubusercontent.com/dotnet/docs/main/docs/standard/serialization/system-text-json/missing-members.md. Прочитано: невідомі властивості.
23. ASP.NET Core 11.0.1, `UrlDecoder.cs`. https://raw.githubusercontent.com/dotnet/aspnetcore/v11.0.1/src/Shared/UrlDecoder/UrlDecoder.cs. Прочитано: `%0A` розкодовується.
24. nginx, `proxy_pass`. https://nginx.org/en/docs/http/ngx_http_proxy_module.html. Прочитано: адреса без URI передається незмінною.
25. serilog-aspnetcore, `RequestLoggingMiddleware.cs`. https://raw.githubusercontent.com/serilog/serilog-aspnetcore/dev/src/Serilog.AspNetCore/AspNetCore/RequestLoggingMiddleware.cs. Прочитано: `RequestPath` без екранування.
26. ClosedXML 0.105.1, вихідний код (`XLCell.cs`, `XLWorkbook_Load.cs`, `MathTrig.cs`, `Array.cs`, `SignatureAdapter.cs`). https://github.com/ClosedXML/ClosedXML/tree/0.105.1. Прочитано: обчислення формул.
27. ClosedXML, Formula calculation. https://docs.closedxml.io/en/latest/concepts/formula-calculation.html. Прочитано: «брудні» формули, `CachedValue`.
28. pdf.js, GHSA-hq66-cqwq-w95j і GHSA-wgrm-67xf-hhpq. https://github.com/mozilla/pdf.js/security/advisories. Прочитано: виправлені версії.
29. Tiptap, GHSA-cp6q-959q-f8rh, GHSA-j95f-988m-3j2f, GHSA-pmh9-4rj3-c67g. https://github.com/ueberdosis/tiptap/security/advisories. Прочитано: виправлені версії.
30. HtmlSanitizer, GHSA-c6vv-7gh5-8942. https://github.com/mganss/HtmlSanitizer/security/advisories/GHSA-c6vv-7gh5-8942. Прочитано: потрібен дозволений `<style>`.
31. MimeKit, GHSA-m55h-wv4j-87m6. https://github.com/jstedfast/MimeKit/security/advisories/GHSA-m55h-wv4j-87m6. Прочитано: лише розбір, старі платформи.
32. ws, GHSA-8862-65x6-997w. https://github.com/websockets/ws/security/advisories/GHSA-8862-65x6-997w. Прочитано: DoS розпакуванням.

Лише в пошуку або лише рядок у списку (опис не відкрито):

33. Списки GHSA AngleSharp, MailKit, react-router, libvips, libheif (`https://github.com/<проєкт>/security/advisories`): назви й діапазони версій. Для ClosedXML, Markdig, CsvHelper, net-vips, SixLabors.Fonts і prosemirror-model списки порожні.
34. caniuse, `Clear-Site-Data: "cache"`. https://caniuse.com/mdn-http_headers_clear-site-data_cache. Часткова підтримка в окремих браузерах.
35. EPPlus, THREAT_MODEL.md. https://appsheet-third-party.googlesource.com/epplus/+/refs/heads/main/THREAT_MODEL.md. Інша бібліотека теж називає обчислення чужих формул ризиком DoS.
36. OWASP DOM XSS, Unvalidated Redirects і Clickjacking Cheat Sheets: завантажено, але не прочитано.
