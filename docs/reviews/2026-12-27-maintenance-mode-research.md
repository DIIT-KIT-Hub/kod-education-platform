# Режим обслуговування: дослідження до ADR 0011

Дата: 2026-12-27. Рішення, яке спирається на це дослідження, — [ADR 0011](../adr/0011-maintenance-mode.md). Тут сказано, що
роблять інші, що з цього взято і що свідомо відкинуто.

Як читати позначки:

- `[12]` — номер джерела з розділу 9 або з додатка.
- **(висновок)** — наше міркування, а не текст джерела.
- «Не сказано» — у прочитаних сторінках цього немає. Це не означає, що продукт так не вміє.

## 1. Підсумок

1. Більшість розглянутих систем відокремлює **оголошення** від **початку робіт**. Оголошують заздалегідь, а стан беруть з одного запису.
2. Початок зазвичай настає сам. Кінець зазвичай лише оцінка: завершує людина. Автоматичний кінець буває, але на вибір.
3. Рівнів два: «лише читання» і «закрито». Обидва поширені, жоден не замінює іншого.
4. «Лише читання» не означає, що в базу нічого не пишуть. Confluence і Jira кажуть про це прямо [31], [33].
5. Правильна відповідь HTTP — 503: стандарт прямо називає планове обслуговування [54]. `Retry-After` надсилають не всі.
6. Обслуговування не має ламати перевірку живучості, інакше оркестратор перезапускатиме справний процес [63].
7. Потрібні два вимикачі: у застосунку (розклад, рівні, обхід) і в проксі (коли застосунку немає).
8. Перед відкриттям систему перевіряють. Тому потрібен обхід для адміністраторів, явний і видимий.
9. Спільного стандарту, за скільки днів попереджати, **немає**. Практика — від пів години до кількох тижнів.
10. Для людини найважливіше: наслідок і час замість слова «роботи», збережене введення, повернення без перезавантаження.

## 2. Питання й метод

**Питання.** Як провідні хмарні платформи, продукти й системи дизайну оголошують, починають, показують і завершують планове
обслуговування? Що з цього підходить кабінетові: власному серверу організації, кільком процесам, людям із незбереженими
документами й підписами?

**Метод.** Чотири паралельні дослідження за офіційною документацією, усі 27 грудня 2026 року:

| Дослідження | Про що | Джерел |
| --- | --- | --- |
| A | Хмарні платформи: AWS, Azure, Microsoft 365, Google Cloud | 35 |
| B | Продукти й платформи розробників: GitHub, GitLab, Atlassian, Stripe, Cloudflare, Salesforce та інші | 37 |
| C | Протокол, проксі, оркестрація, повтори клієнтів | 44 |
| D | Люди: системи дизайну, доступність, оголошення, незбережена робота | 54 |

Разом 170 записів, 162 різних сторінок: 8 з них знадобилися двом дослідженням.

**Застереження.**

- Більшість сторінок прочитано через засіб, що витягує і стисло переказує текст. Отже, тут **перекази, а не цитати**. Перш ніж
  цитувати їх деінде, звірте слова з джерелом. Сторінки Google Cloud у дослідженні A прочитано лише уривками.
- Жодної конфігурації nginx, HAProxy чи Kubernetes під час дослідження не запускали. Зразки в `deploy/` перевіряють окремо.
- Строки GitHub, Stripe й Cloudflare взято з кількох останніх записів їхніх сторінок статусу. Це приклади, а не обіцянки.
- Дані про типові строки попередження [96] — з блогу постачальника, шість сторінок статусу. Це слабке джерело.
- Поради дослідників — їхні міркування. Де рішення від них відступає, сказано в розділі 7.

**Чого не вдалося прочитати.**

- Старіша адреса сторінки App Offline для IIS, запитання й відповіді про статус Google Cloud, сторінка `find-maintenance-windows`
  Cloud SQL, старіша сторінка Confluence про «лише читання» — 404. Замість них прочитано інші сторінки з переліку.
- Блог розробників Salesforce про зміну майданчика, опис Apex `MaintenanceInfo` і допис про «My Trust Center» — 403.
- Окреме обслуговування на `status.salesforce.com` і сайт Material (`material.io`) без скриптів порожні. Для Material прочитано README
  компонента [83].
- Допис AWS Architecture про jitter не віддав тексту, тож його формул тут немає.
- Envoy і Traefik не досліджували. HAProxy `http-request return` і `monitor fail` прочитано не повністю.
- Режиму «лише читання» для Exchange Online, правил обслуговування Shopify і поведінки API Stripe під час обслуговування не знайдено.

## 3. Спільне

1. **Один запис про подію.** AWS Health і Azure Service Health ведуть подію з ідентифікатором, станом, початком, кінцем і часом
   останньої зміни, а всі канали читають її [2], [10].
2. **Один життєвий шлях.** Оголошено → триває → завершено, або скасовано. Так у Cloud SQL [19], [20], Statuspage [34] і
   Slack [53]. GitHub Enterprise Server має стани `off`, `scheduled`, `on` [26].
3. **Планове — не аварія.** Microsoft 365 показує їх у різних місцях [14]. GOV.UK має різні сторінки для «закрито навмисно» і для
   збою [75], [76].
4. **Початок за розкладом, кінець — оцінка.** Вікно RDS визначає початок, а роботи можуть вийти за його межі [6]. У Jira час кінця
   лише для довідки й нічого не вимикає [33].
5. **Дві міри обмеження:** «ніхто не заходить» (GitHub Enterprise Server, Heroku, Laravel, Nextcloud, WordPress) і «лише читання»
   (GitLab, Confluence, Jira, Discourse, Salesforce).
6. **Явна й тимчасова відмова.** Зазвичай 503. Машинний код причини мають Confluence [32] і Salesforce [43].
7. **Шлях назад для оператора** зазвичай передбачено окремо: командний рядок, адреса налаштувань, перелік IP, секретна cookie або роль.
8. **Перевірка до відкриття.** Перелік IP у GitHub Enterprise Server [25], стан `Verifying` у Statuspage [34], обхід у
   Laravel [46], порядок обслуговування сервера Exchange [18].
9. **Сторінку віддає шар, що переживе застосунок.** CloudFront радить не тримати сторінки помилок на самому сервері застосунку [8].
10. **Спершу — обійтися без вікна.** Слоти App Service [11] і жива міграція Compute Engine [23] прибирають перерву зовсім.

## 4. Де вони різняться

### 4.1. Хмарні платформи

| Платформа | За скільки попереджає | Хто починає | Кінець | Де повідомляє |
| --- | --- | --- | --- | --- |
| AWS EC2, RDS | EC2: наперед, скільки днів — не сказано [4]; зміни життєвого циклу — 180 або 90 днів [3] | AWS; клієнт може перенести до певного моменту [5] | RDS: може вийти за вікно [6] | лист, AWS Health, EventBridge [1] |
| AWS Systems Manager | вікно клієнта | розклад | 1–24 год; за заданий час до кінця нових завдань не починають [7] | сторінки для людей не згадано |
| Azure VM | власне вікно клієнта типово близько 35 днів; машині — близько 15 хв [9] | клієнт, потім Azure | перезапуск типово близько 25 хв | портал, сповіщення на вибір, лист — лише для малої частини подій |
| Microsoft 365 | планове обслуговування — не пізніше ніж за 5 днів [16]; великі зміни — щонайменше 30 [15] | Microsoft | не сказано | Message center для адміністраторів, тижневий лист |
| SharePoint | не сказано | адміністратор вручну, для кожного сайту [17] | вручну | напис на сайті «лише читання» |
| Cloud SQL | щонайменше тиждень, лист — для тих, хто його ввімкнув [19] | розклад; перенести можна до 24 год | повідомляє про завершення | лист, консоль, журнали |
| GKE | 72–96 год (попередній перегляд) [22] | розклад | наприкінці вікна намагається призупинити й продовжити в наступному [21] | журнали, Pub/Sub |

Строк залежить від того, що має зробити людина (висновок): 60 секунд для непомітної міграції [24], кілька днів для короткої
перерви, місяці для оновлення, яке робить клієнт.

Документація Microsoft суперечить сама собі: одна сторінка відносить планове обслуговування до «Stay informed» [15], інша — до
«Plan for change» [14].

### 4.2. Продукти

| Продукт | Рівень | Початок / кінець | Відмова | Обхід | Фонова робота |
| --- | --- | --- | --- | --- | --- |
| GitHub Enterprise Server [25], [26] | закрито | сам / людина | 503 | перелік IP | чекають завершення активних процесів [28] |
| GitLab [30] | лише читання | людина / людина | 503 на зміни | адміністратор змінює лише налаштування | триває; призупиняють вручну |
| Confluence [31], [32] | лише читання | людина / людина | 405 з `READ_ONLY` | адміністратор керує людьми й дозволами, вміст не змінює | триває |
| Jira [33], [99] | лише читання | людина / людина | 503 за посібником для розробників | адміністратори системи пишуть як завжди | автоматизацію призупиняють вручну |
| Statuspage [34] | лише оголошення | сам або людина / сам або людина | — | — | — |
| Cloudflare, сніпет [39] | закрито | людина / людина | 503, `Retry-After: 3600` | перелік IP | — |
| Cloudflare Waiting Room [40] | закрито | сам / сам | код не сказано | не сказано | — |
| Salesforce [42], [43] | лише читання або недоступно | розклад постачальника | власний код помилки API; статус HTTP не сказано | не сказано | у черзі, виконується після |
| Heroku [44], [45] | закрито | людина / людина | 503, сторінка маршрутизатора | не сказано | воркери працюють далі |
| Laravel [46] | закрито | людина / людина | 503, `Retry-After` на вибір | секретна адреса дає cookie | черги стоять |
| Discourse [47] | лише читання або «пише лише персонал» | людина / людина | читання працює; вхідні вебхуки — 503 | другий рівень | вихідні вебхуки з черги надсилаються |
| Nextcloud [48] | закрито | людина / людина | екран стану | немає, навіть для адміністраторів | застосунки не завантажено [49] |
| WordPress [50], [51] | закрито | оновлення / файл, старший за 10 хв, ігнорують | 503, `Retry-After: 600` | не сказано | — |

У Stripe опису власного режиму обслуговування не знайдено. Натомість він дає клієнтові договір: заголовок `Stripe-Should-Retry`, ключі
ідемпотентності, повтори з паузами [37]. Його вихідні вебхуки повторюються до трьох днів [38].

### 4.3. Як кажуть людям

- GitHub Enterprise Server: щойно вікно заплановано, банер бачать усі. Радять планувати щонайменше за 30 хвилин [25].
- GitHub.com: записи про Codespaces з'являлися приблизно від 30 хвилин до 6 днів наперед; нагадування — за 60 хвилин [29].
- Cloudflare: у переглянутих записах 17–20 днів [41]. Stripe: приблизно 4–41 день [36].
- CircleCI: щонайменше 48 годин, за помітного впливу — 2 тижні [95].
- Mattermost радить за 7, 3 і 1 день, з датою, початком, кінцем, часовим поясом і контактом [52].
- Confluence показує банер ще до ввімкнення режиму; поки режим діє, сховати його не можна [31].

## 5. Протокол, проксі й оркестрація

### 5.1. HTTP

- **503** — тимчасове перевантаження або планове обслуговування. `Retry-After` каже, скільки служба ймовірно буде недоступна [54].
- **405** означає, що ресурс не підтримує метод, вимагає `Allow` і може кешуватися. **409** — конфлікт, який може розв'язати сам
  користувач [54]. **423** — замок WebDAV на ресурсі [57]. Жоден не каже «спробуйте згодом» (висновок).
- 503 не належить до кодів, які кешують за замовчуванням [54], але з явним дозволом його можна зберегти [55]. Тому потрібен `no-store`.
- Problem details дозволяють власні члени; клієнт має ігнорувати незнайомі [56].
- Google радить для короткого закриття 503 з `Retry-After`, а для `robots.txt` 503 не радить: це зупиняє все сканування [58].

### 5.2. Проксі

- nginx уміє перевірити наявність файлу й повернути 503 [60], а `error_page` з іменованим місцем віддає сторінку, не змінюючи
  адреси й методу [59].
- `add_header` без `always` не діє для 503. Один заголовок на рівні скасовує всі успадковані, зокрема заголовки безпеки [61].
- `proxy_intercept_errors` типово вимкнено, тож власна відповідь застосунку проходить незмінною. 503 не вважається збоєм сервера, доки
  цього не вкажуть у `proxy_next_upstream` [62].
- Application Gateway так само пропускає 503 самого застосунку [12]. `app_offline.htm` належить лише модулеві IIS [13].

### 5.3. Перевірки стану

- Невдала перевірка живучості перезапускає контейнер, невдала перевірка готовності прибирає його з балансування [63].
- Kubernetes пропонує готовність для контейнера, що сам іде на обслуговування [63]. Це підходить **одному з кількох**. Якщо підуть
  усі, сторінку обслуговування не віддасть ніхто (висновок).
- У Compose залежність `service_healthy` чекає на здорову службу [64]. Готовність 503 завадила б запустити інші (висновок).
- В ASP.NET Core `Degraded` за замовчуванням дає 200, `Unhealthy` — 503 [71].

### 5.4. Клієнти після відмови

- Повтори множаться між шарами. Тому повторює один шар, з експоненційною паузою, межею і випадковим розкидом; розкид потрібен і
  періодичній роботі [65].
- Клієнт не повинен сам повторювати неідемпотентний запит, якщо не знає, що це безпечно [54].
- SCIM: таблиця статусів RFC 7644 не містить 503, а в прочитаному тексті немає `Retry-After` [67]. Entra повторює невдалі
  зміни в наступному циклі, дедалі рідше, а після багатьох невдач ставить завдання в карантин [68].
- OAuth: про обслуговування кажуть кодом `temporarily_unavailable` [69]. 401 під час обслуговування змусив би клієнта викинути
  чинний вхід (висновок).
- SignalR без налаштування не з'єднується знову, а невдалий перший старт не повторює ніколи [70].

### 5.5. Вимикач і міграції

- Операційний перемикач має діяти без випуску, а його стан має бути видно [74]. Шлях, яким ніколи не ходять, часто не
  працює [66]. Тому режим варто час від часу вмикати насправді.
- Microsoft радить застосовувати міграції окремим кроком розгортання; робота застосунку з базою під час чужої міграції може
  спричинити серйозні збої [72].
- `default_transaction_read_only` у PostgreSQL — лише значення за замовчуванням, сеанс може його змінити [73].

## 6. Люди: сторінка, банер, доступність

- **Зміст.** Сторінка каже, коли служба повернеться, що сталося з введеними відповідями й до кого звернутися [75]. GOV.UK вважає
  слова «maintenance» та «improvements» розмитими [75], а HMRC уживає «scheduled maintenance» [79]. Отже, спершу наслідок і
  час, а причина потім (висновок).
- **Банери часто не помічають** [77], [94]. Їх показують рідко, по одному. NHS має для планового простою інформаційний банер без
  перенесення фокуса [78].
- **Чи можна сховати.** Системи дизайну не згодні між собою: Atlassian не дає сховати банер [80], Polaris дає, якщо не треба діяти
  негайно [82], Fluent повертає схований у наступному сеансі [81]. Розв'язання: далеко від початку можна, близько — ні (висновок).
- **Оголошення для програм читання з екрана.** Зміни стану мають доходити без фокуса (WCAG 2.2, 4.1.3) [84]. Жива область має
  існувати до появи тексту [85], [86].
- **Відлік.** Кожен крок не оголошують: MDN радить одне оголошення на порозі [87]. Те, що оновлюється саме, потребує паузи,
  приховування або рідшого оновлення (2.2.2) [89]. Лічильник із секундами ризикований (висновок).
- **Обмеження часу.** Критерій 2.2.1 передбачає попередження й продовження [88], але прочитані джерела нічого не кажуть про планову
  недоступність. Ми вважаємо початок суттєвим обмеженням, а втрату часу відшкодовуємо раннім попередженням і збереженим введенням (висновок).
- **Модальний шар.** Вміст під ним має бути `inert`, а фокус після закриття повертається [90].
- **Оновлення без згоди.** Критерій 3.2.5 (AAA) вважає помилкою автоматичне перезавантаження і заміну основного вмісту, яких не можна
  вимкнути [91].
- **Незбережене.** `beforeunload` ненадійний на мобільних [98]. Confluence дозволяє друкувати далі, але нічого не
  зберігає [31]: це пастка, якої треба уникнути (висновок). Посібник Jira називає 503 без пояснення незрозумілим для людини [99].
- **Якщо роботи затяглися,** новий час кажуть до того, як мине старий [96], а новини подають регулярно [97].
- `navigator.onLine` — лише підказка [100].

## 7. Що бере кабінет

### 7.1. Рішення й підстави

| Рішення ADR 0011 | На чому тримається |
| --- | --- |
| Один запис: оголошено → триває → завершено або скасовано | Так побудовано події AWS, Azure, Cloud SQL, Statuspage [2], [10], [19], [34] |
| Початок настає сам | GitHub Enterprise Server [25], Statuspage [34], Cloud SQL [19] |
| Завершує людина; автоматичний кінець — на вибір | RDS і Jira вважають кінець оцінкою [6], [33]; Statuspage дає обидва способи [34] |
| Два рівні: `ReadOnly` і `Full` | Обидва поширені (розділ 4.2). «Лише читання» лишає людям пошук і завантаження |
| Лише весь кабінет | GitHub Enterprise Server діє на весь екземпляр [25]. Для однієї організації в кабінеті вже є призупинення (висновок) |
| 503 з `Retry-After`, `no-store` і власним кодом | RFC 9110, 9111, 9457 [54], [55], [56]; машинний код — як у Confluence й Salesforce [32], [43] |
| Розкид у `Retry-After` і після повернення | AWS: без розкиду клієнти б'ють одночасно [65] |
| Ніколи 401 і стирання cookie | Клієнт викинув би чинний вхід (висновок із [69]) |
| Готовність лишається здоровою | Інакше балансувальник прибере всі процеси, що вміють показати сторінку (висновок із [63], [64]) |
| Файл-перемикач і статична сторінка в проксі | Сторінка має пережити застосунок [8]; засоби nginx — [59], [60], [61] |
| Дозвіл за методом і явний перелік винятків | GitLab: методи й короткий перелік дозволених записів [30]; безпечні методи — RFC 9110 [54] |
| Обхід за роллю, увімкнений явно | Jira дає запис усім адміністраторам [33], Confluence — майже нікому [31]. Обрано середнє: лише свідомо й під помітною смугою (висновок) |
| Команда оператора | GitHub Enterprise Server [27], Nextcloud [48], Laravel [46] |
| Банер: далеко можна сховати, близько — ні; пороги 60, 15, 5, 2 хв | Правила WCAG і ARIA [84], [85], [87], [89]; самі пороги — наш вибір, 60 хвилин є в Statuspage [34] |
| Шар, що лишає сторінку змонтованою | Введене має вціліти [93]; вміст під шаром — `inert` [90] |
| Повернення без перезавантаження, опитування з розкидом | WCAG 3.2.5 [91]; повтори з паузами [66], [65] |
| Самий плановий кінець нічого не відкриває | Кінець — оцінка (розділ 3, пункт 4) |
| Повідомлення «триває довше, ніж планували» | Новий час кажуть заздалегідь [96] |
| Оголошення в кабінеті; лист — лише адміністраторам платформи | Банер дає контекст [92], а зайві повідомлення привчають їх не читати [92] |
| Буденна робота воркера чекає й рушає врозкид | GitLab попереджає про сплеск після завершення [30]; Laravel зупиняє черги [46] |
| Аудит кожної зміни | Jira записує кожне перемикання [33]. Норми, яка цього вимагає, дослідники не знайшли |
| Свіже підтвердження другим фактором | Jira питає пароль адміністратора знову [33] |

### 7.2. Де рішення відступає від порад дослідників

- **`Retry-After`.** Радили додавати до 60 с, а після планового кінця відповідати 60–180 с. Обрано до 30 с і 60–120 с, а зверху межу 15 хв,
  бо роботи можуть скінчитися раніше.
- **Готовність.** Радили показувати обслуговування в тілі або як `Degraded`. Обрано не погіршувати стан: планова подія не має піднімати
  тривогу. Стан видно в метриці.
- **Вихідні вебхуки.** Радили притримати їх у черзі. Вони надсилаються далі, бо повідомляють про вже збережене, як у Discourse [47].
- **Кнопка «Продовжити» після повернення.** Радили, щоб сторінку відкривала людина. Шар знімається сам. Під ним та сама сторінка з тими
  самими даними, тож ми вважаємо, що зміст 3.2.5 збережено. Сам критерій має рівень AAA і не є обов'язковим.
- **Чернетки й `beforeunload`.** Радили локальні чернетки. Їх не додано: сторінка лишається змонтованою, а зберігати вміст документів
  у браузері — окреме рішення щодо безпеки. Отже, закрита вкладка втрачає незбережене.
- **Листи всім за 7 днів і за добу.** Не робимо; підстави нижче.

### 7.3. Що свідомо не взято

| Не взято | Хто так робить | Чому |
| --- | --- | --- |
| Обслуговування однієї організації | SharePoint — для кожного сайту [17] | Є призупинення; третій стан ускладнив би гостей і спільні списки |
| Власна публічна сторінка статусу | GitHub, Stripe, Cloudflare [29], [35], [41] | Сторінка на тому самому сервері зникне разом із ним. Організація може мати зовнішню |
| Масовий лист усім | Mattermost [52] | У тій самій черзі стоять коди входу; не всі адреси підтверджено. Для вагомих робіт є новина |
| Автоматичний обхід для адміністраторів | Jira [33] | Випадкова зміна зникла б разом із перенесеною базою |
| Перелік IP | GitHub Enterprise Server, Cloudflare [25], [39] | За проксі видно адреси офісів, а не людей |
| Секрет в адресі | Laravel [46] | Адресу можна переслати, вона потрапляє в журнали |
| Примусовий вихід усіх | Nextcloud блокує всі сеанси [48] | Люди втратили б введене й усі разом входили б знову (висновок) |
| Черга змін для повтору | Salesforce ставить завдання в чергу [42] | Підпис і рішення прив'язані до моменту й версії; відкладена зміна могла б застаріти |
| 405 для «лише читання» | Confluence [32] | Це не властивість ресурсу; загальні клієнти краще розуміють 503 |
| Режим, що сам гасне після збою | WordPress — через 10 хв [50] | Відкрити кабінет посеред незавершених робіт гірше. Замість цього є найдовше вікно й команда `maintenance off` |

## 8. Межі й відкриті питання

- «Лише читання» — не замок бази. Сеанси, аудит, позначки прочитаного й частина фонової роботи пишуть далі. Для незмінного знімка
  процеси треба зупинити.
- Процеси з різними годинниками перемкнуться з різницею цих годинників. Зміна «зараз» без брокера доходить до інших за час до 15 с.
- Статична сторінка проксі не знає планового часу.
- Поведінка систем SCIM щодо 503 з `Retry-After` у стандарті не описана. Entra, судячи з документації, просто повторить у наступному
  циклі. На живій системі цього не перевіряли.
- Скільки часу попереджати, вирішує адміністратор. Кабінет показує банер, але найменшого строку не вимагає. Розумна практика —
  щонайменше доба, для довгих робіт кілька днів.
- Чи справді люди помічають банер, покаже лише використання. Джерела кажуть, що банери пропускають [94].
- Поведінку шару з програмами читання з екрана треба перевірити з живими NVDA і VoiceOver: документація цього не замінить.
- Режим, яким не користуються, псується непомітно [66]. Варто домовитися, як часто його випробовувати.

## 9. Джерела

Відкрито 27 грудня 2026 року. Тут 100 сторінок, на які спирається рішення; решту прочитаних подано в додатку. Адреси перенесено з
записів дослідників без змін.

### Хмарні платформи

1. AWS, Concepts for AWS Health — https://docs.aws.amazon.com/health/latest/ug/aws-health-concepts-and-terms.html — види подій, канали, 90 днів історії.
2. AWS, Event (AWS Health API) — https://docs.aws.amazon.com/health/latest/APIReference/API_Event.html — поля й стани події.
3. AWS, Planned lifecycle events — https://docs.aws.amazon.com/health/latest/ug/aws-health-planned-lifecycle-events.html — попередження за 180 або 90 днів.
4. AWS, Scheduled events for EC2 — https://docs.aws.amazon.com/AWSEC2/latest/UserGuide/monitoring-instances-status-check_sched.html — лист із часом початку й кінця.
5. AWS, Reschedule a scheduled event — https://docs.aws.amazon.com/AWSEC2/latest/UserGuide/reschedule-event.html — межі перенесення.
6. AWS, Maintaining a DB instance (RDS) — https://docs.aws.amazon.com/AmazonRDS/latest/UserGuide/USER_UpgradeDBInstance.Maintenance.html — вікно визначає початок, роботи можуть вийти за нього.
7. AWS, CreateMaintenanceWindow — https://docs.aws.amazon.com/systems-manager/latest/APIReference/API_CreateMaintenanceWindow.html — тривалість і припинення нових завдань перед кінцем.
8. AWS, Configure error response behavior (CloudFront) — https://docs.aws.amazon.com/AmazonCloudFront/latest/DeveloperGuide/custom-error-pages-procedure.html — сторінки помилок — окремо від сервера застосунку.
9. Microsoft, Maintenance notifications (Azure VM) — https://learn.microsoft.com/en-us/azure/virtual-machines/maintenance-notifications — власне вікно клієнта, потім планове.
10. Microsoft, Planned maintenance (Azure Service Health) — https://learn.microsoft.com/en-us/azure/service-health/service-health-planned-maintenance — поля події обслуговування.
11. Microsoft, Set up staging environments (App Service) — https://learn.microsoft.com/en-us/azure/app-service/deploy-staging-slots — прогрів і перемикання без перерви.
12. Microsoft, Application Gateway custom error pages — https://learn.microsoft.com/en-us/azure/application-gateway/custom-error — власна 503 застосунку проходить без змін.
13. Microsoft, App Offline file — https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/app-offline — `app_offline.htm` діє лише в модулі IIS.
14. Microsoft, How to check Microsoft 365 service health — https://learn.microsoft.com/en-us/microsoft-365/enterprise/view-service-health — планове й аварійне показано окремо.
15. Microsoft, Message center — https://learn.microsoft.com/en-us/microsoft-365/admin/manage/message-center — 30 днів для великих змін, хто їх бачить.
16. Microsoft, Service health and continuity — https://learn.microsoft.com/en-us/office365/servicedescriptions/office-365-platform-service-description/service-health-and-continuity — щонайменше 5 днів для планового обслуговування.
17. Microsoft, Lock and unlock sites (SharePoint) — https://learn.microsoft.com/en-us/sharepoint/manage-lock-status — «лише читання» для сайту з написом; `NoAccess` дає 403.
18. Microsoft, Manage database availability groups (Exchange) — https://learn.microsoft.com/en-us/exchange/high-availability/manage-ha/manage-dags — зупинити, перевірити, виконати, знову перевірити.
19. Google Cloud, About maintenance on Cloud SQL — https://docs.cloud.google.com/sql/docs/postgres/maintenance — вікно, сповіщення, перенесення.
20. Google Cloud, Set a Cloud SQL maintenance window — https://docs.cloud.google.com/sql/docs/postgres/set-maintenance-window — сповіщення вмикає кожен сам; повідомлення про скасування.
21. Google Cloud, GKE maintenance windows and exclusions — https://docs.cloud.google.com/kubernetes-engine/docs/concepts/maintenance-windows-and-exclusions — пауза наприкінці вікна.
22. Google Cloud, GKE cluster notifications — https://docs.cloud.google.com/kubernetes-engine/docs/concepts/cluster-notifications — сповіщення про план, початок і кінець.
23. Google Cloud, Compute Engine host maintenance — https://docs.cloud.google.com/compute/docs/instances/host-maintenance-overview — жива міграція замість зупинки.
24. Google Cloud, Live migration notices — https://docs.cloud.google.com/compute/docs/metadata/getting-live-migration-notice — 60 секунд або 60 хвилин попередження.

### Продукти

25. GitHub, Enabling and scheduling maintenance mode — https://docs.github.com/en/enterprise-server@latest/admin/administering-your-instance/configuring-maintenance-mode/enabling-and-scheduling-maintenance-mode — 503, банер, перелік IP, попередження за 30 хвилин.
26. GitHub, REST API for managing GitHub Enterprise Server — https://docs.github.com/en/enterprise-server@latest/rest/enterprise-admin/manage-ghes — стани `off`, `scheduled`, `on`.
27. GitHub, Command-line utilities — https://docs.github.com/en/enterprise-server@latest/admin/administering-your-instance/administering-your-instance-from-the-command-line/command-line-utilities — `ghe-maintenance`.
28. GitHub, Upgrading with an upgrade package — https://docs.github.com/en/enterprise-server@3.20/admin/upgrading-your-instance/performing-an-upgrade/upgrading-with-an-upgrade-package — чекати завершення активних процесів.
29. GitHub Status, scheduled maintenances — https://www.githubstatus.com/api/v2/scheduled-maintenances.json — приклади строків, нагадування за 60 хвилин.
30. GitLab, Maintenance Mode — https://docs.gitlab.com/administration/maintenance_mode/ — заборона за методом, перелік дозволених записів, фонова робота.
31. Atlassian, Read-only mode (Confluence) — https://confluence.atlassian.com/conf102/using-read-only-mode-for-site-maintenance-1875249544.html — банер, ролі, застереження про записи в базу.
32. Atlassian, Read-only mode for app developers (Confluence) — https://developer.atlassian.com/server/confluence/how-to-make-your-add-on-compatible-with-read-only-mode/ — 405, `READ_ONLY`, адреса стану.
33. Atlassian, Read-only mode (Jira) — https://confluence.atlassian.com/jirakb/using-read-only-mode-for-site-maintenance-1822851117.html — кінець лише для довідки, повторне введення пароля, аудит.
34. Atlassian, Statuspage: Schedule maintenance — https://support.atlassian.com/statuspage/docs/schedule-maintenance/ — стани, автоматичний початок і кінець, нагадування.
35. Stripe Status — https://www.stripestatus.com/ — етапи планових робіт.
36. Stripe Status, scheduled maintenances — https://www.stripestatus.com/api/v2/scheduled-maintenances.json — приклади строків.
37. Stripe, Advanced error handling — https://docs.stripe.com/error-low-level — повтори й ідемпотентність.
38. Stripe, Webhooks — https://docs.stripe.com/webhooks — повтори до трьох днів.
39. Cloudflare, Maintenance page (Snippets) — https://developers.cloudflare.com/rules/snippets/examples/maintenance/ — 503, `Retry-After`, адреси адміністраторів.
40. Cloudflare, Create scheduled events (Waiting Room) — https://developers.cloudflare.com/waiting-room/additional-options/create-events/ — подія з обов'язковими початком і кінцем.
41. Cloudflare Status, upcoming maintenances — https://www.cloudflarestatus.com/api/v2/scheduled-maintenances/upcoming.json — приклади строків і формулювань.
42. Salesforce, How is my org impacted during maintenance — https://help.salesforce.com/apex/HTViewSolution?urlname=How-is-my-org-impacted-during-Salesforce-maintenance&language=en_US — рівні доступності, черги завдань.
43. Salesforce, Read-Only Mode Overview — https://help.salesforce.com/s/articleView?id=000386834&language=en_US&type=1 — межі режиму, власний код помилки.
44. Heroku, Maintenance Mode — https://devcenter.heroku.com/articles/maintenance-mode — воркери працюють далі, власна сторінка.
45. Heroku, Error Codes — https://devcenter.heroku.com/articles/error-codes — H80 зі статусом 503.
46. Laravel, Configuration: Maintenance Mode — https://laravel.com/docs/12.x/configuration — `--retry`, секретна адреса, зупинка черг.
47. Discourse, Read Only Modes — https://meta.discourse.org/t/read-only-modes-in-discourse/296976 — два рівні, вебхуки.
48. Nextcloud, System commands (occ) — https://docs.nextcloud.com/server/latest/admin_manual/occ_system.html — замикає всі сеанси.
49. Nextcloud, Using the occ command — https://docs.nextcloud.com/server/latest/admin_manual/occ_command.html — застосунки не завантажуються.
50. WordPress, `wp_is_maintenance_mode()` — https://developer.wordpress.org/reference/functions/wp_is_maintenance_mode/ — файл діє 10 хвилин.
51. WordPress, `wp_maintenance()` — https://developer.wordpress.org/reference/functions/wp_maintenance/ — 503 і `Retry-After: 600`.
52. Mattermost, Communicate scheduled maintenance — https://docs.mattermost.com/administration-guide/upgrade/communicate-scheduled-maintenance — попередження за 7, 3 і 1 день.
53. Slack, Slack Status API — https://docs.slack.dev/reference/slack-status-api — стани планових робіт.

### Протокол, проксі й оркестрація

54. IETF, RFC 9110, HTTP Semantics — https://www.rfc-editor.org/rfc/rfc9110.html — 503, `Retry-After`, безпечні методи, 405, 409.
55. IETF, RFC 9111, HTTP Caching — https://www.rfc-editor.org/rfc/rfc9111.html — що можна зберігати в кеші.
56. IETF, RFC 9457, Problem Details — https://www.rfc-editor.org/rfc/rfc9457.html — формат відповіді й власні члени.
57. IETF, RFC 4918, WebDAV — https://www.rfc-editor.org/rfc/rfc4918.html — значення 423.
58. Google, Pause a website — https://developers.google.com/search/docs/crawling-indexing/pause-online-business — 503 і `Retry-After` для короткого закриття.
59. nginx, core module — https://nginx.org/en/docs/http/ngx_http_core_module.html — `error_page`, іменовані місця.
60. nginx, rewrite module — https://nginx.org/en/docs/http/ngx_http_rewrite_module.html — `if (-f …)`, `return`.
61. nginx, headers module — https://nginx.org/en/docs/http/ngx_http_headers_module.html — `add_header`, `always`, успадкування.
62. nginx, proxy module — https://nginx.org/en/docs/http/ngx_http_proxy_module.html — `proxy_intercept_errors`, `proxy_next_upstream`.
63. Kubernetes, Probes — https://kubernetes.io/docs/concepts/workloads/pods/probes/ — наслідок кожної перевірки, обслуговування.
64. Docker, Compose startup order — https://docs.docker.com/compose/how-tos/startup-order/ — `service_healthy`.
65. Amazon Builders' Library, Timeouts, retries and backoff with jitter — https://builder.aws.com/content/3EumjoZascWd1oZiEgL8ORlv3qE/timeouts-retries-and-backoff-with-jitter — повтори, межі, розкид.
66. Google SRE, Addressing Cascading Failures — https://sre.google/sre-book/addressing-cascading-failures/ — повтори на одному рівні; шлях, яким не ходять, псується.
67. IETF, RFC 7644, SCIM Protocol — https://www.rfc-editor.org/rfc/rfc7644.html — таблиця статусів без 503.
68. Microsoft Entra, How provisioning works — https://learn.microsoft.com/en-us/entra/identity/app-provisioning/how-provisioning-works — повтори й карантин.
69. IETF, RFC 6749, OAuth 2.0 — https://www.rfc-editor.org/rfc/rfc6749.html — `temporarily_unavailable`.
70. Microsoft, SignalR JavaScript client — https://learn.microsoft.com/en-us/aspnet/core/signalr/javascript-client — повторне з'єднання.
71. Microsoft, ASP.NET Core health checks — https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/health-checks — типові коди станів.
72. Microsoft, EF Core: Applying migrations — https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying — міграції окремим кроком.
73. PostgreSQL, client settings — https://www.postgresql.org/docs/current/runtime-config-client.html — `default_transaction_read_only` — лише типове значення.
74. Martin Fowler, Feature Toggles — https://martinfowler.com/articles/feature-toggles.html — операційні перемикачі, видимість стану.

### Люди, доступність, оголошення

75. GOV.UK, Service unavailable pages — https://design-system.service.gov.uk/patterns/service-unavailable-pages/ — зміст сторінки планового закриття.
76. GOV.UK, Problem with the service — https://design-system.service.gov.uk/patterns/problem-with-the-service-pages/ — окрема сторінка для збою.
77. GOV.UK, Notification banner — https://design-system.service.gov.uk/components/notification-banner/ — банери показують рідко.
78. NHS, Notification banners — https://service-manual.nhs.uk/design-system/components/notification-banners — інформаційний банер для планового простою.
79. HMRC, Service availability — https://design.tax.service.gov.uk/patterns-hmrc-govuk-team/service-availability-and-service-issues — формулювання про простій.
80. Atlassian Design System, Banner usage — https://atlassian.design/components/banner/usage — банер не ховають.
81. Microsoft Fluent, MessageBar — https://fluent2.microsoft.design/components/web/react/core/messagebar/usage — наміри й повернення схованого.
82. Shopify Polaris, Banner — https://shopify.dev/docs/api/app-home/polaris-web-components/feedback-and-status-indicators/banner — коли банер можна сховати.
83. Material Components, Banner README — https://github.com/material-components/material-components-web/blob/8d5b84fb260506c69fa93246aee538db89db8fc3/packages/mdc-banner/README.md — один банер, не модальний.
84. W3C, Understanding SC 4.1.3 — https://www.w3.org/WAI/WCAG22/Understanding/status-messages.html — зміни стану без фокуса.
85. MDN, Live regions — https://developer.mozilla.org/en-US/docs/Web/Accessibility/ARIA/Guides/Live_regions — область має існувати до тексту.
86. W3C, Technique ARIA19 — https://www.w3.org/WAI/WCAG22/Techniques/aria/ARIA19 — порожня область під час завантаження.
87. MDN, timer role — https://developer.mozilla.org/en-US/docs/Web/Accessibility/ARIA/Reference/Roles/timer_role — оголошення лише на порозі.
88. W3C, Understanding SC 2.2.1 — https://www.w3.org/WAI/WCAG22/Understanding/timing-adjustable.html — обмеження часу.
89. W3C, Understanding SC 2.2.2 — https://www.w3.org/WAI/WCAG22/Understanding/pause-stop-hide.html — вміст, що оновлюється сам.
90. W3C, Understanding SC 2.4.3 — https://www.w3.org/WAI/WCAG22/Understanding/focus-order.html — порядок фокуса й модальний вміст.
91. W3C, Understanding SC 3.2.5 — https://www.w3.org/WAI/WCAG22/Understanding/change-on-request.html — зміна вмісту на вимогу людини.
92. Atlassian, Scheduled maintenance messages — https://www.atlassian.com/blog/statuspage/scheduled-maintenance-message-examples-inspiration — зміст, канали, нагадування.
93. Nielsen Norman Group, Error messages — https://www.nngroup.com/articles/error-message-guidelines/ — тон, збереження введеного.
94. Nielsen Norman Group, Banner blindness — https://www.nngroup.com/articles/banner-blindness-old-and-new-findings/ — банери пропускають.
95. CircleCI, Planned maintenance notices — https://support.circleci.com/en/articles/15091474-how-circleci-notifies-you-about-planned-maintenance-and-service-changes — 48 годин або 2 тижні.
96. Pulsetic, Maintenance messages — https://pulsetic.com/blog/maintenance-messages/ — виміряні строки, затримки (блог постачальника).
97. Google SRE Workbook, Incident response — https://sre.google/workbook/incident-response/ — регулярні новини, шаблони.
98. MDN, beforeunload — https://developer.mozilla.org/en-US/docs/Web/API/Window/beforeunload_event — межі попередження браузера.
99. Atlassian, Read-only mode for app developers (Jira) — https://developer.atlassian.com/server/jira/platform/make-your-app-compatible-with-read-only-mode/ — 503 потребує пояснення для людини.
100. MDN, Navigator.onLine — https://developer.mozilla.org/en-US/docs/Web/API/Navigator/onLine — лише підказка.

## Додаток. Решта прочитаних сторінок

Нумерація триває. Назви подано так, як у записах дослідників.

### Хмарні платформи

101. Maintenance window scheduling and active period options — https://docs.aws.amazon.com/systems-manager/latest/userguide/maintenance-windows-schedule-options.html
102. Action types for listener rules (ALB) — https://docs.aws.amazon.com/elasticloadbalancing/latest/application/rule-action-types.html
103. FixedResponseActionConfig — https://docs.aws.amazon.com/elasticloadbalancing/latest/APIReference/API_FixedResponseActionConfig.html
104. Condition types for listener rules — https://docs.aws.amazon.com/elasticloadbalancing/latest/application/rule-condition-types.html
105. Control how long CloudFront caches errors — https://docs.aws.amazon.com/AmazonCloudFront/latest/DeveloperGuide/custom-error-pages-expiration.html
106. Change response codes returned by CloudFront — https://docs.aws.amazon.com/AmazonCloudFront/latest/DeveloperGuide/custom-error-pages-response-code.html
107. Azure Service Health portal — https://learn.microsoft.com/en-us/azure/service-health/service-health-portal-update
108. What is Azure Service Health? — https://learn.microsoft.com/en-us/azure/service-health/overview
109. Azure Front Door FAQ — https://learn.microsoft.com/en-us/azure/frontdoor/front-door-faq
110. Configure GKE maintenance windows and exclusions — https://docs.cloud.google.com/kubernetes-engine/docs/how-to/maintenance-windows-and-exclusions
111. Personalized Service Health overview — https://docs.cloud.google.com/service-health/docs/overview

### Продукти

112. Initiating a failover to your replica appliance — https://docs.github.com/en/enterprise-server@3.19/admin/monitoring-and-managing-your-instance/configuring-high-availability/initiating-a-failover-to-your-replica-appliance
113. GitHub Status – Incident History — https://www.githubstatus.com/history
114. Planned GitHub Enterprise Importer (GEI) maintenance — https://blog.github.com/changelog/2025-03-18-planned-github-enterprise-importer-gei-maintenance-notice/
115. Maintenance mode — https://developers.cloudflare.com/fundamentals/performance/maintenance-mode/
116. Queueing method — https://developers.cloudflare.com/waiting-room/reference/queueing-methods/
117. Available Notifications — https://developers.cloudflare.com/notifications/notification-available/
118. What do I need to do about my upcoming Salesforce site switch? — https://help.heroku.com/GXAW850T/what-do-i-need-to-do-about-my-upcoming-salesforce-site-switch
119. framework source — https://github.com/laravel/framework/blob/11.x/src/Illuminate/Foundation/Http/Middleware/PreventRequestsDuringMaintenance.php

### Протокол та інфраструктура

120. Google, HTTP status codes and errors — https://developers.google.com/search/docs/crawling-indexing/http-network-errors
121. Kubernetes, Configure probes — https://kubernetes.io/docs/tasks/configure-pod-container/configure-liveness-readiness-startup-probes/
122. Kubernetes, Pod termination — https://kubernetes.io/docs/concepts/workloads/pods/pod-termination/
123. Kubernetes, Safely drain a node — https://kubernetes.io/docs/tasks/administer-cluster/safely-drain-node/
124. Kubernetes, Disruptions — https://kubernetes.io/docs/concepts/workloads/pods/disruptions/
125. Dockerfile reference — https://docs.docker.com/reference/dockerfile/
126. Compose services — https://docs.docker.com/reference/compose-file/services/
127. systemd.service — https://www.freedesktop.org/software/systemd/man/latest/systemd.service.html
128. HAProxy 3.0 management guide — https://docs.haproxy.org/3.0/management.html
129. HAProxy 3.0 configuration — https://docs.haproxy.org/3.0/configuration.html
130. AWS Well-Architected REL05-BP03 — https://docs.aws.amazon.com/wellarchitected/latest/reliability-pillar/rel_mitigate_interaction_failure_limit_retries.html
131. Google SRE, Handling Overload — https://sre.google/sre-book/handling-overload/
132. Standard Webhooks specification — https://github.com/standard-webhooks/standard-webhooks/blob/main/spec/standard-webhooks.md
133. RFC 6455, WebSocket — https://www.rfc-editor.org/rfc/rfc6455.html
134. IANA WebSocket registry — https://www.iana.org/assignments/websocket/websocket.xhtml
135. SignalR Hub Protocol — https://raw.githubusercontent.com/dotnet/aspnetcore/main/src/SignalR/docs/specs/HubProtocol.md
136. .NET Generic Host — https://learn.microsoft.com/en-us/dotnet/core/extensions/generic-host
137. ASP.NET Core middleware — https://learn.microsoft.com/en-us/aspnet/core/fundamentals/middleware/
138. Parallel Change — https://martinfowler.com/bliki/ParallelChange.html
139. Azure App Configuration, feature management — https://learn.microsoft.com/en-us/azure/azure-app-configuration/concept-feature-management

### Люди й доступність

140. USWDS Site alert — https://designsystem.digital.gov/components/site-alert/
141. Atlassian Banner examples — https://atlassian.design/components/banner/examples
142. Carbon Notifications — https://carbondesignsystem.com/patterns/notification-pattern/
143. Apple HIG Alerts — https://developer.apple.com/tutorials/data/design/human-interface-guidelines/alerts.json
144. WAI-ARIA 1.2 — https://www.w3.org/TR/wai-aria-1.2/
145. APG Alert — https://www.w3.org/WAI/ARIA/apg/patterns/alert/
146. Home Office timing out — https://design.homeoffice.gov.uk/design-system/patterns/help-users-to/manage-service-timing-out
147. ONS Timeout modal — https://service-manual.ons.gov.uk/design-system/components/timeout-modal
148. SC 2.2.6, data-loss warning — https://www.w3.org/WAI/WCAG22/Understanding/timeouts.html
149. SC 2.3.3, reduced motion — https://www.w3.org/WAI/WCAG22/Understanding/animation-from-interactions.html
150. SC 1.4.10, 320 px, sticky content — https://www.w3.org/WAI/WCAG22/Understanding/reflow.html
151. SC 1.4.3, text contrast — https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html
152. SC 1.4.11, icons, controls — https://www.w3.org/WAI/WCAG22/Understanding/non-text-contrast.html
153. GOV.UK style guide — https://guidance.publishing.service.gov.uk/writing-to-gov-uk-standards/style-guides/a-to-z-style-guide/
154. NN/g Indicators and notifications — https://www.nngroup.com/articles/indicators-validations-notifications/
155. GOV.UK publishing — https://guidance.publishing.service.gov.uk/accounts-support/make-content-requests/ask-downtime-messages
156. GOV.UK Service Manual — https://www.gov.uk/service-manual/operations/uptime-and-availability
157. web.dev bfcache — https://web.dev/articles/bfcache
158. HMRC Service timeout — https://design.tax.service.gov.uk/hmrc-design-patterns/service-timeout/
159. SC 2.2.5, no data loss after expiry — https://www.w3.org/WAI/WCAG22/Understanding/re-authenticating.html
160. MDN 503 — https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Status/503
161. MDN Retry-After — https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Headers/Retry-After
162. web.dev Offline UX — https://web.dev/articles/offline-ux-design-guidelines
