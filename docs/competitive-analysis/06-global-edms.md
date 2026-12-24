# Світові платформи керування документами: DMS / ECM / workflow / CLM / open source

Стан на 24.12.2026. Мова звіту — українська, терміни функцій подекуди в оригіналі.

---

## 0. Метод і межі достовірності — прочитайте спершу

- **Два рівні доказів.** Позначка **[П]** — я відкрив саму сторінку й узяв факт із неї. Позначка **[В]** — факт узято з витягу, який повернув пошук за цією адресою; усю сторінку я не читав. Перед цитуванням у продажах чи договорах факти [В] варто перевідкрити.
- **«Не підтверджено»** означає, що джерела я не знайшов, а **не** що функції немає.
- Повні звіти Gartner, Forrester та IDC платні. Місця в квадрантах — із заяв самих вендорів.
- G2 і Capterra показують різні кількості відгуків на різних сторінках одного продукту. Кількості орієнтовні, стан — друга половина 2026 року.
- Сторінки, які відмовили в доступі (HTTP 403): Gartner, laserfiche.com/pricing, blogs.opentext.com, прес-реліз DocuWare, документація Paperless-ngx. Для них використано витяги або вторинні джерела.
- **Reddit і Hacker News:** пошук майже нічого придатного не дав. Єдина знайдена тема HN — [стара й дуже коротка](https://news.ycombinator.com/item?id=1661209) [В] (суть: SharePoint поганий, але конкуренти не кращі). Reddit-відгуків у звіті **немає**.
- Частина ціноутворення — з блогів конкурентів (FlowForma, LexWorkplace, Kissflow, Signeasy, Hyperstart). Це щоразу зазначено.
- Висновки про «наш продукт» зроблено з опису MVP у завданні. Код я не аналізував, тож пункт «цього немає» слід звірити.

---

## 1. Головне за одну сторінку

1. **Ринок розділився на три шари.** Платформи з AI-агентами (Microsoft, Box, OpenText, Hyland, M-Files, Laserfiche, IBM); операційні DMS для середнього бізнесу (DocuWare, d.velop, ELO, Doxis); дешеві чи відкриті сховища (Nextcloud, Paperless-ngx, Mayan, OpenKM). Наш природний суперник — другий шар і державні e-records системи (Fabasoft, Objective).
2. **Кваліфікований підпис — слабке місце світових лідерів.** Власний eSignature у SharePoint — лише *простий* електронний підпис за eIDAS ([Microsoft Learn, оновлено 10.12.2026](https://learn.microsoft.com/en-us/microsoft-365/documentprocessing/esignature-overview) [П]). У решти КЕП переважно приходить через партнера. Нативний КЕП у браузері з перевіркою на сервері — наша найсильніша відмінність.
3. **Документ «файл + опис + номер» — нижче базового рівня категорії.** Типи документів, власні поля, повнотекстовий пошук, версії, зв'язки, справи й строки зберігання є майже в усіх розглянутих DMS, навіть безкоштовних.
4. **Маршрут підписання ще не workflow.** Очікують окремих ролей (погодити / підписати / ознайомитися / виконати), строків, нагадувань, ескалації, заступників, умов.
5. **Records management — перепустка до держави.** File plan, строки зберігання, legal hold, знищення за процедурою з доказом, передача до архіву.
6. **AI став стандартом 2026 року, але коштує окремо й непередбачувано.** За переказом звіту Gartner, до 2030 р. AI у DMS спричинить незаплановане перевищення бюджету у 80 % корпоративних впроваджень ([Templafy](https://www.templafy.com/how-to-think-about-ai-in-document-management-in-2026/) [П], вторинне джерело). Локальна модель без лічильника — продажний аргумент.
7. **Найчастіші скарги в усіх — ті самі:** крута крива навчання, ціна, повільність, складні права, поганий пошук.
8. **Бітрікс24 не конкурент в Україні:** компанія під санкціями РНБО з квітня 2023 р., хмара припинила роботу в Україні 01.06.2023 (розділ 4.8).

---

## 2. Хто лідирує за оцінками аналітиків

| Звіт | Дата | Що відомо | Джерело |
|---|---|---|---|
| Gartner Magic Quadrant for Document Management | 28.04.2026 | Про місце Leader оголосили **Microsoft, Box, Hyland, M-Files, Laserfiche**. DocuWare, Doxis, Dropbox є серед розглянутих, їхні місця не підтверджено. OpenText був Leader у випуску від 18.12.2024; місце 2026 р. не підтверджено | [Gartner](https://www.gartner.com/en/documents/7773353), [Microsoft](https://techcommunity.microsoft.com/t5/microsoft-sharepoint-blog/microsoft-named-a-leader-in-the-2026-gartner-magic-quadrant-for/ba-p/4516252), [Box](https://www.nasdaq.com/press-release/box-named-leader-2026-gartnerr-magic-quadranttm-document-management-2026-04-28), [Hyland](https://www.hyland.com/en/company/newsroom/hyland-named-leader-2026-gartner-magic-quadrant-document-management), [M-Files](https://www.m-files.com/press-releases/2026-gartner-magic-quadrant-leader/), [Laserfiche](https://www.businesswire.com/news/home/20260505339086/en/) [В] |
| Forrester Wave: Content Platforms | Q1 2025 | 12 вендорів, 24 критерії. OpenText — Leader, Hyland — Strong Performer. Випуску 2026 р. не знайдено | [Forrester](https://www.forrester.com/blogs/highlights-from-the-forrester-wave-content-platforms-q1-2025) [В] |
| IDC MarketScape: Intelligent Content Services | 09.2026 | OpenText — Leader. У випуску 2024 р. — Google, Box, OpenText | [OpenText](https://blogs.opentext.com/opentext-named-a-leader-in-the-idc-marketscape-for-intelligent-content-services/) [В] |
| Gartner MQ Contract Life Cycle Management | 10.11.2025 | Docusign заявляє про місце Leader; за вторинним аналізом Leaders також Sirion, Ironclad, Agiloft, Malbek, а Icertis — Visionary | [Gartner](https://www.gartner.com/en/documents/7159730), [Docusign](https://www.docusign.com/blog/docusign-clm-named-a-leader-in-gartner-magic-quadrant-for-contract-lifecycle-management) [В] |

**Розмір ринку.** Doxis, переказуючи MQ 2026, називає 18,9 млрд дол. за 2025 р. і зростання 7,5 % на рік; там само — розрізнення «платформ для співпраці» та «операційних платформ» ([Doxis](https://www.doxis.com/en/blog/expert-insights/5-insights-gartner-magic-quadrant) [П]). Ми належимо до других.

**Попередження Forrester (17.06.2026):** перевага окремих ECM-вендорів під загрозою, бо Microsoft і OpenText вбудовують подібне врядування в уже куплені пакети ([Forrester](https://www.forrester.com/blogs/hyland-communitylive-2026-a-call-to-action-for-enterprise-content-management-leaders/) [П]). Отже «ще одне сховище» продати важко; продаватиметься юридично значущий процес.

---

## 3. Порівняльна матриця

**Як читати.** Матрицю зведено з моїх нотаток до карток розділу 4, посилання в самих клітинках немає. Це орієнтир для відбору, а не доказ: перед використанням у продажах перевірте потрібну клітинку за джерелами картки. Багато «?» означає лише те, що я цього не з'ясував.

Позначки: **+** знайдено в джерелах; **±** частково, лише у вищому тарифі, як додаток чи через партнера; **–** джерело прямо вказує на відсутність або обмеження; **?** не підтверджено.

### 3.1. Корпоративні та середні DMS

| Можливість | SharePoint + Purview | OpenText | Hyland | M-Files | DocuWare | Laserfiche | Box | IBM | Egnyte | d.velop | ELO | Fabasoft eGov |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| OCR / IDP | + | ? | + | ± | + | + | ± | + | ± | + | + | + |
| Метадані / типи | + | ? | + | + | + | + | + | + | ± | ? | + | + |
| AI-заповнення полів | ± | ? | + | ± | + | ± | ± | + | ± | ± | + | + |
| Версії | + | ? | ? | + | + | + | + | + | ? | ? | + | ? |
| Повнотекстовий пошук | + | ? | ? | ? | + | + | ? | + | ? | + | ? | + |
| Візуальний workflow | ± | ? | + | + | + | ± | ± | ? | ± | ± | + | + |
| Строки / заступники | ± | ? | ? | ? | + | ? | ? | ? | ? | ? | ? | ? |
| Строки зберігання | + | + | + | ± | + | ± | ± | + | ± | ± | ± | ± |
| Legal hold | ? | ? | ? | ? | ? | ± | ± | + | ? | ? | ? | ? |
| Незмінність запису | + | ? | ? | ? | ? | ± | ± | ? | ? | ± | ? | ? |
| Власний КЕП (QES) | – | ? | ? | ? | ± | ? | ? | ? | ? | ? | ? | ? |
| Зовнішні користувачі | + | ? | ? | ± | + | + | + | ? | + | + | ? | ? |
| AI-асистент | ± | + | + | + | + | ± | ± | + | ± | ± | + | + |
| AI-агенти | ± | + | + | ± | ? | + | ± | + | ± | ? | ? | ? |
| Мобільний застосунок | ? | ± | ? | ? | + | + | ? | ? | ? | + | ? | ± |
| On-prem | ? | + | + | ? | + | + | ? | + | ? | + | + | + |

### 3.2. Офісні пакети, SMB, відкритий код

| Можливість | Google Workspace | Zoho WorkDrive | Odoo | Nextcloud | Paperless-ngx | Mayan | OpenKM | LogicalDOC | SeedDMS | ONLYOFFICE DocSpace |
|---|---|---|---|---|---|---|---|---|---|---|
| OCR | ? | ? | ? | ? | + | ? | + | + | ? | ? |
| Власні поля | ? | ± | ? | ? | ? | + | + | + | ? | ? |
| Версії | + | + | ? | + | + | + | + | + | + | ? |
| Погодження | ± | + | ± | ± | – | + | + | + | + | ? |
| Правила зберігання | ? | + | ? | ± | ? | + | ± | + | ? | ? |
| Власний КЕП | ? | ? | ± | ± | – | ± | ? | ± | ? | ? |
| AI | + | + | ± | ± | + | ? | ? | ± | ? | + |
| Самостійне розгортання | ? | ? | ± | + | + | + | + | + | + | + |

*Mayan перевіряє вбудовані криптографічні підписи й приймає від'єднані, але це не КЕП. OpenKM і LogicalDOC декларують «електронний підпис» без підтвердження рівня.*

---

## 4. Картки конкурентів

### 4.1. Microsoft SharePoint + Purview + Power Automate + Copilot

**Хто.** Стандарт де-факто, входить до Microsoft 365. Leader у MQ 2026.

**Ціна.**
- З 01.07.2026 ціни пакетів зросли: Business Basic 6→7 $, Business Standard 12,50→14 $, Office 365 E3 23→26 $, Microsoft 365 E3 36→39 $, E5 57→60 $ за користувача на місяць, з Teams ([Microsoft](https://www.microsoft.com/en-us/licensing/news/2026-m365-packaging-pricing-updates), [Neowin](https://www.neowin.net/amp/microsoft-announces-major-microsoft-365-commercial-price-hike-effective-2026/) [В]). Heise подає інші цифри для E3/E5.
- SharePoint eSignature — 2 $ за запит, через Azure ([Microsoft Adoption](https://adoption.microsoft.com/sharepoint-premium/esignature) [В]).
- Розширені AI-функції споживають Copilot Credits.

**Функції.**
- *Захоплення й метадані.* Autofill columns: AI пропонує колонки й промпти, далі нові файли обробляються самі. Обмеження: до 20 файлів при початковому налаштуванні, не працює в бібліотеках підсайтів і з зашифрованими файлами ([Learn](https://learn.microsoft.com/en-us/sharepoint/knowledge-agent-organize-files) [В]).
- *Погодження в бібліотеці.* Вмикаються з меню Automate, додають колонку «Approval status»; колонки показують лише останню дію, повна історія — у застосунку Teams Approvals ([Microsoft Support](https://support.microsoft.com/en-us/office/approvals-in-lists-2bd0954d-5797-4be3-b78a-846f26338e17) [В]).
- *Power Automate approvals* ([відомі проблеми, оновлено 29.10.2026](https://learn.microsoft.com/en-us/power-automate/approvals-known-issues) [П]): потік чекає 28 днів і тоді падає, а погодження лишається «покинутим»; гостю потрібна ліцензія Power Automate; картка в Teams не оновлюється, якщо відповіли листом. Інша сторінка Microsoft говорить про 30 днів. Перепризначення є; ескалацію будують самі.
- *Records management* ([Purview, оновлено 08.12.2026](https://learn.microsoft.com/en-us/purview/records-management) [П]): retention labels; record (заблокований / розблокований) і **regulatory record**, мітку якого не зніме навіть глобальний адміністратор, а строк можна лише подовжити; file plan з імпортом; строк від події; disposition review; доказ знищення; експорт переліку знищеного.
- *Підпис* ([Learn](https://learn.microsoft.com/en-us/microsoft-365/documentprocessing/esignature-overview) [П]): **лише простий підпис за eIDAS**; PDF і Word; зовнішній підписувач — через гостьовий доступ Entra B2B; журнал у Purview; інтеграції Adobe Acrobat Sign і Docusign.
- *AI* ([анонс 25.09.2026](https://techcommunity.microsoft.com/blog/spblog/sharepoint-ai-innovations-hit-ga-powering-new-copilot-app-and-agents/4555724) [П]): Copilot in SharePoint — GA з 30.09.2026; автозаповнення майже в реальному часі — за Copilot Credits.
- *Врядування AI.* Restricted Content Discovery ховає сайт від Copilot і загального пошуку без зміни прав; access reviews; SharePoint Advanced Management входить до ліцензії Copilot ([Learn](https://learn.microsoft.com/sharepoint/sharepoint-copilot-best-practices) [В]).

**Плюси.** Уже куплений клієнтом; редагування й співавторство Office; найглибше врядування; екосистема.
**Мінуси.** Збирається з багатьох продуктів і ліцензій; складні права; ліміт погоджень 28 днів; підпис не кваліфікований; AI-витрати за лічильником.

**Відгуки.** G2 4,0/5 (≈8 951), Capterra 4,4 (≈5 466). Теми: складне налаштування і права, незграбна навігація, пошук не знаходить наявного; хвалять інтеграцію з M365 і версії ([G2](https://g2.com/products/microsoft-sharepoint/reviews), [Capterra](https://www.capterra.com/p/1167/SharePoint/reviews/) [В]).

### 4.2. OpenText (Content Management, Documentum, Content Manager, Core)

**Хто.** Найбільший класичний ECM-вендор. *Content Management* (колишній Extended ECM), *Documentum* (регульовані галузі), *Content Manager* (колишні HPE TRIM / Micro Focus — державні записи). Ціни не публічні.

**Функції й новинки** [В]:
- Content Aviator доступний із Microsoft Copilot (26.1, січень 2026) і в мобільному застосунку Documentum (26.2) ([Aviator](https://blogs.opentext.com/whats-new-in-opentext-content-aviator/), [Documentum](https://blogs.opentext.com/whats-new-in-opentext-documentum-2/)).
- Content Cloud 26.4: готові агенти, створення агентів без коду в Aviator Studio, вибір моделі, REST API чату й пошуку, контент Documentum у Copilot для Teams / Word / PowerPoint з посиланнями на джерела ([26.4](https://blogs.opentext.com/put-agentic-ai-to-work-with-opentext-content-cloud-26-4/)).
- Архівування завершених Business Workspaces просто з інтерфейсу ([Information Archive](https://blogs.opentext.com/whats-new-in-opentext-information-archive/)).
- Content Manager — ECM для державних і регульованих установ «від створення до знищення» ([Gartner](https://www.gartner.com/reviews/market/document-management/vendor/opentext/product/opentext-content-manager)). Extended ECM for Government — FedRAMP, IRAP, Protected B ([OpenText](https://www.opentext.com/products/content-management/opentext-extended-ecm-for-government)).

**Плюси.** Глибина records management, SAP, масштаб, безпека.
**Мінуси.** Дорого; застарілий інтерфейс; складні оновлення при кастомізації; багато продуктів, що перетинаються.

**Відгуки** [В]. Documentum: [G2 3,7/5, ≈57](https://www.g2.com/products/opentext-documentum-content-management/reviews) — дорогі ліцензії й оновлення, крута крива. Content Management: [G2 4,1/5, 68](https://www.g2.com/products/opentext-content-management/reviews) — потрібне значне навчання. Content Manager: Gartner 4,8 (47), [G2 4,4 лише з 4 відгуків](https://www.g2.com/products/opentext-content-manager/reviews), [Capterra 3,8 з 5](https://www.capterra.com/p/169889/Content-Manager/).

### 4.3. Hyland (OnBase, Alfresco, Nuxeo, Content Innovation Cloud)

**Хто.** Leader у MQ 2026. OnBase — процеси й справи (медицина, держава, фінанси); Alfresco — відкрита платформа; Nuxeo — low-code і DAM.

**Ціна.** Не публічна. Орієнтир з AWS Marketplace, наведений у витягу: 333 750 $ за 36 міс. до 50 стандартних користувачів OnBase ([AWS](https://aws.amazon.com/marketplace/pp/B095HRZD59) [В], перевірити).

**Функції.**
- OnBase: захоплення й класифікація, workflow, форми, case management (WorkView), зберігання, звітні панелі ([AWS](https://aws.amazon.com/marketplace/pp/B095HRZD59) [В]).
- Q1 2026 ([Hyland](https://www.hyland.com/en/resources/product-news/hyland-2026-q1-product-release) [П]): Content Federation Service (доступ до кількох сховищ, зокрема SharePoint, без міграції); IDP з порогами впевненості та правилами перевірки полів; Knowledge Discovery з централізованими обмежувачами агентів; інтеграція SAP S/4HANA; коди рахунків з оцінкою впевненості й людиною в контурі.
- Enterprise Agent Mesh — «диспетчерська» агентів, GA в червні 2026 ([Help Net Security](https://www.helpnetsecurity.com/2026/06/01/hyland-platform-innovations/) [В], [Forrester](https://www.forrester.com/blogs/hyland-communitylive-2026-a-call-to-action-for-enterprise-content-management-leaders/) [П]).
- Alfresco Community 26.1 — березень 2026, 26.2 — липень 2026 із заміною Solr на OpenSearch/Elasticsearch ([26.1](https://connect.hyland.com/t5/alfresco-blog/alfresco-community-edition-26-1-release-notes/ba-p/497107), [блог](https://connect.hyland.com/t5/alfresco-blog/bg-p/alfresco1blog-board) [В]).

**Плюси.** Сильні галузеві процеси; федерація без міграції; гібрид і on-prem; відкритий код.
**Мінуси.** Ціна; складність; підтримка; три ядра з різною долею.

**Відгуки** [В]. OnBase: [G2 4,4/5, 324](https://www.g2.com/products/hyland-onbase/reviews), Capterra 4,3 (81); типове впровадження за G2 — **6 місяців**; мінуси — ціна, старий вигляд, слабка підтримка й документація, блокування документів у хмарі. Alfresco: [G2 3,8 (55)](https://www.g2.com/compare/hyland-alfresco-vs-ibm-filenet-content-manager); Community — 4,6 лише з 12; застарілий інтерфейс. Nuxeo: [Gartner 3,8 (49)](https://www.gartner.com/reviews/product/hyland-nuxeo).

### 4.4. M-Files

**Хто.** Фінський вендор, Leader у MQ 2026. Ідея: документ шукають за тим, *чим він є*, а не де лежить.

**Ціна** ([M-Files](https://m-files.com/editions) [П]). Essentials — 65 € за місце на місяць, з ємністю AI. Enterprise — за запитом.

**Функції.**
- Essentials: метадані, вбудованість у Microsoft 365, Aino (AI), графічні workflow, права, версії, аудит.
- Enterprise: агенти, що витягують метадані й класифікують; federated authentication; власні ключі; власні схеми версій і паралельні workflow; розширений аудит з експортом; no-code автоматизація документів; зовнішня співпраця (Hubshare ліцензується окремо).
- 2026: відкат версій у лютневому випуску, інтеграція з Microsoft 365 Copilot у 26.3 ([огляд](https://idp-software.com/vendors/m-files/) [В]); новий Desktop як основний клієнт ([квітень 2026](https://community.m-files.com/blogs-65091858/b/product-news/posts/m-files-april-2026-product-update) [В]); галузеві застосунки (податкове консультування, якість, договори) ([реліз](https://m-files.com/press-releases/m-files-industry-solutions-launch/) [В]).

**Плюси.** Найкраща модель метаданих; M365; AI у базовому тарифі.
**Мінуси.** Метаданий підхід важко дається новачкам; зовнішня співпраця й федерація — лише в Enterprise; висока вхідна ціна.

**Відгуки** [В]. [G2 4,4/5 (≈272)](https://www.g2.com/products/m-files), [Capterra 4,4 (278)](https://www.capterra.com/p/122215/M-Files/reviews). Головна скарга — крива навчання. У березні 2026 — оцінка 1,0 через умови ліцензії.

### 4.5. DocuWare

**Хто.** Німеччина/США, сильний у середньому бізнесі: рахунки, HR.

**Ціна** ([DocuWare FAQ](https://start.docuware.com/faq/docuware-pricing) [П]). Приблизно 30–125+ $ за користувача на місяць. Два типи: повні та **Workflow Users** (лише завдання, форми, перегляд). Додатково — SAP, підписи (пакетами), IDP. On-prem — безстрокова ліцензія, з другого року ≈20 % на рік за підтримку.

**Функції** ([перелік](https://start.docuware.com/features-and-capabilities) [П]):
- *Захоплення:* класифікація, OCR/HTR, інтелектуальне індексування, штрихкоди, імпорт із папок, Outlook і будь-якої пошти, Teams, потік друку.
- *Процеси:* візуальний редактор, винятки, **строки й заступники**, ліміти повноважень, панель контролю, готові рішення для рахунків та онбордингу, видалення за правилами.
- *Робота:* штампи й анотації без зміни оригіналу, пов'язані документи, цифрові справи, «лоток» із нагадуваннями, посилання для спільного доступу.
- *Інтеграції:* понад 1 000 застосунків через iPaaS; підпис через постачальника довірчих послуг.
- *Новий DocuWare (28.09.2026):* новий веб і мобільний застосунок, асистент Aura, що дотримується прав користувача, Data Matching (звірка витягнутого з даними ERP), WCAG 2.2 AA; класичний і новий клієнти працюють поруч ([IT Brief](https://itbrief.co.uk/story/docuware-launches-ai-assisted-document-platform-upgrade), [Reworked](https://www.reworked.co/information-management/docuware-debuts-ai-assistant-in-platform-overhaul/) [В]).

**Плюси.** Найповніший «операційний» набір для середнього бізнесу; готові сценарії.
**Мінуси.** Непрозора ціна; підпис і IDP окремо; новий клієнт спершу для нових хмарних клієнтів.

**Відгуки** [В]. [G2 4,4/5 (≈250)](https://www.g2.com/products/docuware/reviews): плюси — простота, інтеграції; мінуси — навчання, складність, повільний пошук на великих обсягах.

### 4.6. Laserfiche

**Хто.** США; держава, освіта, фінанси. Leader у MQ 2026.

**Ціна** (за конкурентом [FlowForma, оновлено 23.12.2026](https://www.flowforma.com/blog/laserfiche-pricing) [П]). Starter 53 $; Professional 73 $ (від 5 користувачів); Business 93 $ (від 25), усе за користувача на місяць при річній оплаті. **Workflow і AI — лише з Professional; legal hold, retention, SCIM, розширений аудит — лише з Business.** Self-hosted — за запитом.

**Функції.**
- Шаблони метаданих, повнотекстовий пошук, конструктор процесів, форми, публічні портали, мобільний офлайн, WORM-сховище як опція (там само [П]).
- Записи проходять життєвий цикл від створення до розпорядження ([документація](https://doc.laserfiche.com/laserfiche/en-us/content/rm-overview.htm) [В]).
- Типи користувачів: full, participant, community ([документація](https://doc.laserfiche.com/laserfiche/en-us/content/admin-laserfiche-plan.htm) [П]).
- Smart Fields: поле описують звичайною мовою; автокласифікація — січень 2026 ([реліз](https://www.businesswire.com/news/home/20260128228490/en/) [В]). AI Agents у Smart Chat із перемикачем **Ask / Agent**, GA 07.05.2026 ([реліз](https://www.businesswire.com/news/home/20260428506937/en/) [В]).

**Плюси.** Найвищий рейтинг серед великих; записи; форми з процесами.
**Мінуси.** Ключове для регульованих — у найдорожчому тарифі; крута крива для складних функцій.

**Відгуки** [В]. [G2 4,7/5 (≈1 245)](https://www.g2.com/products/laserfiche). Мінуси: крива навчання, ціна, плутані модулі.

### 4.7. Box, Egnyte, IBM

#### Box
**Ціна.** За сторонніми джерелами: Business 15 $, Business Plus 25 $, Enterprise 35 $, Enterprise Plus 50 $; Enterprise Advanced — за запитом ([usagepricing](https://usagepricing.com/blueprint/box), [beri.net](https://www.beri.net/article/box-ai-units-pricing-enterprise-advanced-agents-api-overage-2026) [В]). AI Units на компанію за місяць: 1 000 / 2 000 / від 20 000 у трьох верхніх тарифах ([Box](https://www.box.com/pricing/) [П]).
**Функції** ([ціни](https://www.box.com/pricing/) [П]). Необмежені підписи з Business; понад 1 500 інтеграцій; Hubs; класифікації та виявлення загроз; Forms, генерація документів, Archive і власні агенти — в Enterprise Advanced; Governance (retention, legal hold) — додаток. **Box Automate** — no-code редактор процесів з агентами, GA 28.04.2026 ([Nasdaq](https://www.nasdaq.com/press-release/box-launches-box-automate-orchestrate-agentic-workflows-2026-04-28) [В]). КЕП у Box Sign — не підтверджено.
**Плюси.** Сучасний вигляд, зовнішня співпраця, екосистема. **Мінуси.** Врядування й безпека докуповуються; AI за лічильником.
**Відгуки.** [G2 4,2/5 (≈5 225)](https://www.g2.com/products/box/reviews) [В]: повільність (≈31 згадка), ціна (≈29).

#### Egnyte
**Ціна** ([Egnyte](https://egnyte.com/pricing) [П]). Business 22 $, Enterprise Lite 39 $, Elite 48 $, Ultimate — за запитом (річна оплата). Розширені workflow і життєвий цикл — з Enterprise Lite; AI, розмітка PDF, підпис, динамічні водяні знаки — з Elite; класифікація чутливих даних — в Ultimate.
**Плюси.** Прозора ціна; захист від ransomware. **Мінуси.** Потрібне для процесів — від 39–48 $.
**Відгуки.** [G2 4,4/5 (≈1 162)](https://www.g2.com/products/egnyte/reviews) [В]: повільна синхронізація, брак функцій; окремий відгук про нав'язування дорожчих планів.

#### IBM FileNet → Content Cortex
**Ціна.** SaaS від 680 $ на місяць за підписку; решта — за запитом ([IBM](https://www.ibm.com/products/content-cortex) [П]).
**Функції** ([IBM](https://www.ibm.com/products/content-cortex) [П]). Агенти редагування конфіденційного, legal hold і класифікації, **кожну дію схвалює людина**; строки, видалення й права поширюються на AI-індекси та embeddings; журнал дій агентів; MCP-сервер. Версія 26.0.0 GA 26.06.2026, оновлення з FileNet 5.5.8+ ([GitHub](https://github.com/ibm-ecm/ibm-content-cortex-containers/releases) [В]).
**Плюси.** Масштаб; найзріліше врядування AI. **Мінуси.** Потрібні консультанти; важкий інтерфейс.
**Відгуки.** [G2 4,0/5 (139)](https://www.g2.com/products/ibm-filenet-content-manager/reviews), [PeerSpot 4,1/5](https://www.peerspot.com/products/ibm-filenet-pros-and-cons) [В].

### 4.8. Європейські DMS, держава, юристи, офісні пакети

#### Fabasoft eGov-Suite — найважливіший орієнтир для держсектору
**Хто.** Ядро федеральної E-Akte Німеччини (понад 200 установ) і австрійського ELAK з 2004 р. ([Fabasoft](https://www.fabasoft.com/egov-suite/overview) [П]). Ціна не публічна.
**Функції E-Akte Bund** ([FAQ МВС Німеччини, серпень 2020](https://media.frag-den-staat.de/files/foi/538704/cdr_2020_booklet_faq_e_akte_bund.pdf) [П]; документ старий, частина могла змінитися):
- трирівнева структура **справа → провадження → документ**, кілька номенклатур (Aktenplan) паралельно з власними правилами індексів, незмінний ID кожного об'єкта;
- workflow ad hoc і структуровані: візування (Mitzeichnung), **ознайомлення**, розпорядження;
- видалення записів **за принципом чотирьох очей** з обов'язковою причиною;
- «відкрита справа»: доступна всій установі, закриті ділянки задають окремо;
- робочі області для неформальної співпраці поза реєстром;
- Outlook, Office, Windows Explorer через SSO; е-рахунки, форми, проміжний цифровий архів зі збереженням доказової сили підписів;
- окремі навчальні модулі для користувача, реєстратури, адміністратора.

**AI.** Mindbreeze: класифікація вхідних, витяг даних, прив'язка до справи, відповіді мовою користувача ([Fabasoft](https://www.fabasoft.com/egov-suite/overview) [П]). Розгортання AI в ELAK Австрії мали завершити до кінця 2026 р. ([канцелярія, 09.2026](https://www.bundeskanzleramt.gv.at/bundeskanzleramt/nachrichten-der-bundesregierung/2026/09/ki-zieht-in-den-elektronischen-akt-ein.html) [В]).
**Плюси.** Справжнє діловодство. **Мінуси** (за FAQ 2020 р.): дані документів зберігалися незашифрованими; набір метаданих змінюється лише офіційним запитом; міграція — окремий проєкт; лише Windows-клієнти; мобільного застосунку не передбачали. Відгуків на G2/Capterra не знайдено.

#### Objective Nexus / ECM
Держсектор Британії та Австралії. Життєвий цикл записів, доступ за політиками, аудит, процеси погодження з позначкою часу як доказом, Microsoft 365, зовнішній обмін через Objective Connect; on-prem, хостинг або SaaS ([Objective](https://www.objective.co.uk/products/objective-nexus) [П]). AI-пошук і редагування для запитів на інформацію — в окремому 3Sixty ([G-Cloud](https://www.applytosupply.digitalmarketplace.service.gov.uk/g-cloud/services/268794227431413) [В]). Ціни й відгуки не підтверджено.

#### d.velop documents
**Ціна** ([d.velop](https://www.d-velop.com/software/edms) [П]). Basic 27 €, Business 39 € (workflow, AI-асистент), Ultimate 55 € (безлімітні workflow, більше підписів); 30 днів безкоштовно.
**Функції** [П]. OCR, AI-класифікація, цифрові справи, архів, перевірений за IDW PS880, пошук і чат, ad hoc та складні процеси, REST API, мобільний офлайн, доступність BITV 2.0; хмара, on-prem, гібрид.
**Відгуки** [В]. [OMR 4,4 (24)](https://omr.com/en/reviews/product/d-velop-documents): ціна, лише підписка, повільний перегляд великих документів.

#### ELO ECM Suite
ELO Assistant (**власна мовна модель або провайдер на вибір**), DocXtractor, low-code процеси, eRecords, канбан; SaaS, керований сервіс або власні сервери ([ELO](https://ecm-suite.elo.com/en-de.html) [П]). Ціни — за запитом; оцінка 25–40 € за хмару ([ki-syndikat](https://www.ki-syndikat.de/tools/elo-ecm/) [В], неофіційно). [OMR 4,4 лише з 4 відгуків](https://omr.com/de/reviews/product/elo-ecm-suite) [В].

#### Doxis (колишня SER Group)
Перейменована в січні 2026; купила Klippa (IDP) у 2025; рушій AI.dp з листопада 2025 ([реліз](https://www.doxis.com/en/about-us/news-press/ser-group-rebrands-to-doxis), [AI.dp](https://www.doxis.com/en/about-us/news-press/launch-doxis-aidp) [В]). Акцент — SAP і процеси закупівель. Ціни закриті. [Gartner](https://www.gartner.com/reviews/market/document-management/vendor/doxis) [В]: стабільна й гнучка, але є скарги на кімнати співпраці **без заступництва** й довге усунення збоїв.

#### iManage і NetDocuments (юридичні DMS)
- **iManage.** Ціна закрита; за конкурентом — 50–75 $ на місяць, від ≈10 користувачів, впровадження 10–25 тис. $+ ([LexWorkplace](https://lexworkplace.com/imanage-pricing/) [В]). MCP-сервер з читанням і записом, політики доступу діють і на агентів, їхня активність видна у звітах; зовнішні співавтори без облікового запису ([Artificial Lawyer, 20.05.2026](https://www.artificiallawyer.com/2026/05/20/imanage-rolls-out-multiple-new-features/) [В]). [G2 4,3 (288)](https://www.g2.com/products/imanage-work/reviews) [В]: гальма, збої.
- **NetDocuments.** Smart Answers з 31.03.2026 ([Business Wire](https://www.businesswire.com/news/home/20260304253287/en/) [В]); PatternBuilder (шаблони й автоматизація), CollabSpaces із успадкуванням правил зберігання. [G2 3,8 (32)](https://www.g2.com/compare/netdocuments-vs-imanage-work), [Capterra 4,2 (51)](https://capterra.com/p/225425/NetDocuments/) [В]; фірма з 23 людей повідомила про майже 30 000 $ на рік без AI.

#### Google Workspace
Business Starter / Standard / Plus — 7 / 14 / 22 $ при річній оплаті ([Google](https://support.google.com/a/answer/15400543) [В]). **Drive approvals** ([Google](https://support.google.com/drive/answer/9387535?hl=en) [П]): банер «Схвалити / Відхилити» над документом, строк, зміна погоджувача, замок, скидання погоджень при зміні тексту, порівняння «від мого останнього погодження», фільтр «Очікує мого погодження», перегляд погоджених версій. Обмеження: сторінка називає лише Enterprise і Education Plus; інші сторінки згадують також Business Standard/Plus. Рівень підпису не підтверджено.

#### Zoho WorkDrive
Стандартні процеси погодження й правила зберігання вже у Starter; власні процеси, шаблони даних, DLP — у Business; Zia AI у всіх планах ([Zoho](https://www.zoho.com/workdrive/pricing.html) [П]). Від 3 / 6 / 11 € при місячній оплаті ([Software Advice](https://www.softwareadvice.com/cms/zoho-workdrive-profile) [В]). [G2 4,4 (709)](https://g2.com/products/zoho-workdrive/reviews?page=2) [В]: повільне завантаження, синхронізація.

#### Notion / Confluence / Coda
- **Notion.** Business 20 $; власних погоджень немає, їх збирають із властивостей та автоматизацій ([огляд](https://www.smartsuite.com/blog/coda-vs-notion-vs-smartsuite) [В]). Корисне: **верифікація сторінки зі строком дії**, верифіковане вище в пошуку та відповідях AI ([Notion](https://www.notion.com/help/guides/verify-knowledge-your-teammates-can-trust-with-page-verification) [В]).
- **Confluence.** Вбудовані погодження — відкрита бета для Premium і Enterprise, лише сторінки ([Atlassian](https://community.atlassian.com/forums/Confluence-Cloud-Admins-articles/Approvals-in-Confluence-now-on-Open-Beta/bc-p/3261117) [В]).
- **Coda** стала Superhuman Docs; погодження — кнопками й автоматизаціями [В].
- **Висновок.** Це бази знань, а не юридично значущий документообіг.

#### Odoo Documents / Sign
Один застосунок безкоштовно; Standard ≈35,20 CAD, Custom ≈57,90 CAD за користувача зі знижкою першого року ([Odoo](https://www.odoo.com/pricing) [П], текст сторінки пошкоджений — перевірити). Sign: **КЕП через itsme** у 32 країнах Європи ([Odoo](https://odoo.com/app/sign-features) [В]). 19.4: запит кількох файлів одним зверненням, AI-перейменування, статус кожного підписувача, збереження надісланого як шаблону, MCP ([нотатки](https://www.odoo.com/odoo-19-4-release-notes) [П]). На G2 лише по 3 відгуки на Documents (3,8) і Sign (4,5) [В].

#### Bitrix24
0–399 $+ на місяць **за організацію**, підпис зі Standard ([ціни](https://www.bitrix24.com/prices/) [П]); [Capterra 4,2 (1 009)](https://capterra.com/p/113540/Bitrix24/pricing/) [В]. **Для України неприйнятний:** указ № 227/2023 від 15.04.2023 ввів 10-річні санкції ([Chamber.ua](https://chamber.ua/news/1s-parus-galaktika-bitrix-24-will-be-under-sanctions-until-2033/)), хмара припинила роботу 01.06.2023 ([Mind.ua](https://mind.ua/news/20256811-rosijskij-hmarnij-servis-bitriks24-ostatochno-pripinyae-robotu-v-ukrayini-z-1-chervnya)). До того ним користувалися понад 10 тис. українських компаній ([Forbes.ua](https://forbes.ua/innovations/zhest-dobroi-voli-rosiyska-crm-sistema-bitriks24-ide-z-ukraini-kudi-pospikhom-perekhodyat-ukrainski-kompanii-y-khto-vid-tsogo-naybilshe-vigrae-09052023-13550)) [В].

### 4.9. CLM: керування договорами

| Продукт | Ціна | Що сильне | Слабке / відгуки |
|---|---|---|---|
| **Ironclad** | За запитом; медіана покупців ≈40–41 тис. $ на рік ([Vendr](https://www.vendr.com/marketplace/ironclad), [markaicode](https://markaicode.com/pricing/ironclad-pricing/) [В]) | Візуальний Workflow Designer, агенти за кредитами з 01.09.2026 | [G2 4,5 (≈285)](https://www.g2.com/products/ironclad/reviews): **поганий пошук** — головна скарга; впровадження ≈4 міс. |
| **Juro** | За запитом | Створення, погодження, підпис в одному місці; AI Extract / Draft / Review, MCP | [G2 ≈4,5 (≈180–227)](https://ai.g2.com/product/juro): неточність AI, слабкі правки сторін |
| **Icertis** | За запитом; AI та впровадження окремо ([Hyperstart](https://www.hyperstart.com/blog/icertis-pricing/), конкурент) | Великі підприємства, аналітика | G2 4,2 (93), Gartner 4,7 (202): трудомісткий |
| **Agiloft** | 3 редакції, за запитом | No-code, дані як основа, власна мовна модель у Prompt Lab ([KMWorld](https://www.kmworld.com/Articles/News/News/Agiloft-powers-new-GenAI-Prompt-Lab-to-bolster-contract-lifecycle-management-164109.aspx)) | G2 4,5; низькі оцінки AI-генерації |
| **Leah** (колишня ContractPodAi, ребрендинг 05.01.2026) | Не публічна | Agentic OS + CLM ([SiliconANGLE](https://siliconangle.com/2026/01/05/contractpodai-rebrands-leah-expand-agentic-automation-beyond-contract-lifecycle-management/)) | [G2 4,6 (48)](https://www.g2.com/products/leah-formerly-contractpodai-leah/reviews): звіти, крива навчання |
| **Concord** | Від 399–499 $ на місяць, джерела розходяться ([Capterra](https://www.capterra.com/p/144154/Concord/pricing/)) | Доступний для SMB | Capterra 4,6 (235) |
| **Docusign IAM** *(доданий)* | Starter 40 $ на рік. оплаті ([Docusign](https://ecom.docusign.com/plans/iam)); 100 конвертів на рік на користувача | Реєстр угод, Agreement Desk, агенти, рев'ю у Word | Ліміт конвертів |

Усі дані таблиці — [В]. **Що запозичити:** картку договору (сторони, сума, строк, автопролонгація), нагадування до закінчення, шаблони з умовними розділами, протокол розбіжностей із порівнянням версій, єдиний вхід для заявок до юристів.

### 4.10. BPM і low-code погодження

- **Kissflow.** Прайсу немає; річний договір «за цінністю», без доплат за AI та API ([Kissflow](https://kissflow.com/pricing/) [П]); агрегатори подають від 1 500 $ на місяць. [Capterra](https://www.capterra.com/p/149470/KiSSFLOW/) [В]: добрі форми й погодження; мінуси — ціна для малих, звіти, **пропущені сповіщення про погодження**, негнучкість із часом. G2 ≈4,3 (591).
- **Pipefy.** Business ≈26 $, Enterprise ≈54 $ (річна оплата); безкоштовно до 10 користувачів і 5 процесів ([Pipefy](https://pipefy.com/pricing/) [В]); студія агентів із власною моделлю. [Capterra 4,6 (326)](https://www.capterra.com/p/144848/Pipefy/pricing/) [В]; критикують доплати.
- **ProcessMaker.** За запитом; AI перетворює опис словами на чернетку BPMN, слабшає на складній логіці ([Kissflow](https://kissflow.com/alternatives/processmaker-ai-review/) [В], конкурент). [G2 4,3 (305)](https://www.g2.com/products/processmaker/details) [В]: брак функцій, баги.
- **Nintex.** За запитом; «Agentic Business Orchestration», K2 — самостійне розгортання для суворих вимог до даних ([TrustRadius](https://www.trustradius.com/products/nintex-process-platform), [Tallyfy](https://tallyfy.com/nintex-review/) [В]). Легко будувати, дорого купувати.
- **Camunda 8.9** (14.04.2026). MCP-сервер, централізований аудит дій над завданнями ([нотатки](https://docs.camunda.io/docs/reference/announcements-release-notes/890/whats-new-in-89/) [В]). **Промислове самостійне розгортання потребує платної Enterprise-ліцензії** ([ціни](https://camunda.com/pricing/) [В]) — вагомий довід проти вбудовування Camunda 8 у наш продукт без договору.

### 4.11. Відкритий код і самостійне розгортання

- **Nextcloud Hub 26.** Standard / Premium / Ultimate — 71,29 / 104,99 / 204,75 € за користувача **на рік** (від 100); Flow — лише в Ultimate, асистент — в Ultimate або за доплату ([ціни](https://nextcloud.com/pricing/) [П]). Погодження просте: лише взимку 2026 з'явилася примітка при відхиленні ([datasheet](https://nextcloud.com/c/uploads/2026/02/Datasheet-Features.pdf) [П]). Застосунок Governance (зберігання, класифікація, аудит) — для Enterprise ([Computerwoche](https://www.computerwoche.de/article/4183486/euro-office-wird-teil-von-nextcloud-hub.html) [В]). КЕП — через партнерів на кшталт eID Easy, що підписує хеш без передавання документа ([Nextcloud, 2021](https://nextcloud.com/de/blog/nextcloud-22-makes-getting-your-document-signatures-easy/) [В]). [G2 4,4 (171–200)](https://www.g2.com/products/nextcloud/reviews) [В]: повільність, складні оновлення.
- **Paperless-ngx v3.** Версії файлів, новий рушій пошуку Tantivy, AI-функції, набори посилань для спільного доступу; **підтримку шифрування документів вилучено** ([v3.0.0](https://github.com/paperless-ngx/paperless-ngx/releases/tag/v3.0.0) [П]); 3.5.1 — 18.11.2026 [В]. **Погоджень немає:** запит із 2023 р. закрив бот за неактивність, відповіді розробників немає ([обговорення](https://github.com/paperless-ngx/paperless-ngx/discussions/3625) [П]).
- **Mayan EDMS.** Apache 2.0, версія щонайменше 4.10.6; workflow, метадані, кабінети, індекси, правила зберігання, перевірка вбудованих і приймання від'єднаних підписів ([PyPI](https://pypi.org/project/mayan-edms/4.10.6/), [функції](https://docs.mayan-edms.com/parts/features.html) [В]).
- **OpenKM.** Послідовні й паралельні погодження, автозапуск за папкою чи типом, порівняння версій, строк дії документа, водяні знаки, OCR, CMIS/REST ([функції](https://www.openkm.com/en/features.html) [П]). [Capterra 4,6 (17)](https://www.capterra.com/p/125417/OpenKM/) [В].
- **LogicalDOC.** Повний набір DMS, спільні календарі, панелі, інтеграції OnlyOffice і DocuSign ([функції](https://www.logicaldoc.com/features) [П]); безкоштовна Community, решта — за запитом. [Capterra 4,5 (93)](https://capterra.com/p/100251/LogicalDOC/) [В].
- **SeedDMS.** PHP; 6.0 замінила статичне погодження рушієм workflow ([журнал змін](https://seeddms.org/changelog) [В]). Без співредагування, мало підтримки.
- **Docspell.** Останній стабільний випуск — 0.43.0, березень 2025 ([огляд](https://blog.elest.io/docspell-turn-scanned-paperwork-into-a-searchable-archive/) [В]). **Papermerge** 3.5.3 — групи-власники, спільний доступ [В]. Обидва — архіви сканів, а не документообіг.
- **ONLYOFFICE DocSpace 3.7** (червень 2026). Кімнати за призначенням (заповнення форм, VDR із ролями), збір відповідей у таблицю, AI-агенти створюють файли, вимикач AI для всієї системи ([блог](https://onlyoffice.com/blog/2026/06/onlyoffice-docspace-3-7) [В]). Орієнтир 20 $ ([GetApp](https://www.getapp.com/collaboration-software/a/onlyoffice-docspace) [В]).

**Висновок.** Відкриті продукти сильні в архіві та OCR, але жоден не показав зв'язки «маршрут за оргструктурою + КЕП + незаперечний аудит». Це вільна ніша.

---

## 5. Базовий рівень проти відмінностей (2026)

*Групування — мій висновок із розділів 3–4.*

**Базове (без цього не потрапити в короткий список)**
1. Типи документів із власними полями та правилами нумерації.
2. Повнотекстовий пошук із фільтрами, OCR для сканів.
3. Версії з порівнянням і відновленням.
4. Перегляд у браузері з коментарями чи анотаціями.
5. Погодження: послідовно, паралельно, строки, нагадування, перепризначення.
6. Права, аудит, SSO.
7. Імпорт із пошти, масове завантаження.
8. REST API, webhooks.
9. Мобільний доступ до завдань.
10. Правила зберігання хоча б у простому вигляді.

**Відмінності**
- Нативний КЕП і довгострокова доказовість.
- Regulatory records, legal hold, знищення з доказом.
- AI-витяг полів з оцінкою впевненості та людиною в контурі.
- Агенти під врядуванням, MCP-сервер.
- Федерація інших сховищ.
- Організаційно-орієнтовані маршрути («керівник підрозділу автора»).
- Галузеві пакети.

**Новинки 2025–2026**

| Тренд | Приклади | Що робити нам |
|---|---|---|
| Агенти, що діють над документами | Box Automate, Laserfiche Ask/Agent, OpenText Aviator Studio, Hyland Agent Mesh | Спершу помічник лише для читання; дії — тільки з підтвердженням |
| Поля з опису звичайною мовою | Laserfiche Smart Fields, SharePoint autofill | Найбільша користь за найменшу ціну; взяти першою |
| Врядування AI | IBM (права й строки на індексах), iManage (політики на агентів), Microsoft RCD | Закласти відразу: права, аудит, вимикач на організацію |
| MCP-сервери | iManage, IBM, Box, Odoo, Camunda | Дешеве розширення готового API; лише після ключів API |
| Своя модель | ELO, Agiloft, Pipefy, Nextcloud | Головний аргумент для держави: дані не йдуть назовні |
| Оплата за AI-одиниці | Box, Laserfiche, Microsoft, Ironclad | Не копіювати |

---

## 6. Що потрібно, аби нас сприймали серйозно

### Середнє підприємство
- **SSO (OIDC/SAML) і SCIM.** У Laserfiche SCIM лише у верхньому тарифі, у M-Files federated authentication — лише в Enterprise. Дати це в базі — перевага.
- Публічний API, webhooks, ключі з правами, документація.
- Пошта та Office: зберегти лист як документ, відкрити й повернути файл.
- Ролі «лише погоджую» без повної ліцензії (як Workflow Users у DocuWare).
- Звіти: де застрягло, хто прострочує, середній час циклу.
- Аудит з експортом, SIEM, резервні копії, документи про безпеку.

### Публічна установа
- **Структура справ:** номенклатура → справа → документ, реєстраційні індекси, перенумерація за роком.
- **Вхідні / вихідні / внутрішні** з резолюціями, дорученнями й контролем виконання.
- **Строки зберігання** від події (закриття справи), експертиза цінності, акт знищення з подвійним підтвердженням, передача до архіву.
- **Legal hold** — заборона видалення незалежно від строку.
- **Збереження доказової сили підписів** роками: Німеччина виділяє це в окремий сценарій архіву.
- **Доступність:** DocuWare заявляє WCAG 2.2 AA, d.velop — BITV 2.0.
- Самостійне розгортання та суверенітет даних.

### Стандарти як чек-лист
- **ISO 16175-1:2020** — функціональні вимоги до систем із цифровими записами ([огляд](https://www.naa.gov.au/information-management/standards/iso-16175-what-you-need-know) [В]).
- **MoReq2010** — модульна європейська специфікація.
- **DoD 5015.02 скасовано**, замість нього DoDM 8180.01 від 04.08.2023 ([JITC](https://jitc.fhu.disa.mil/projects/rma/index.aspx) [В]). Посилання вендорів на «сертифікацію 5015.2» застарілі.
- **NARA Universal ERM Requirements v3** (червень 2023) — самосертифікація, зручний безкоштовний перелік вимог ([NARA](https://records-express.blogs.archives.gov/2023/06/23/release-of-universal-electronic-records-management-requirements-version-3) [В]).
- Українські вимоги (діловодство, архіви, КСЗІ) — поза цим зрізом.

---

## 7. UX-патерни, варті копіювання

1. **Рішення поруч із документом.** Банер «Схвалити / Відхилити» з приміткою над файлом (Google Drive). В Alfresco користувачі скаржилися, що доводиться йти із завдання до перегляду й назад ([Hyland Connect](https://connect.hyland.com/t5/alfresco-forum/task-document-previewer/m-p/3116) [В]).
2. **«Що змінилося від мого останнього погодження»** — три режими порівняння в Google Drive. Для повторного погодження безцінне.
3. **Явне правило правок:** чи скидає нова версія попередні погодження (прапорець у Google).
4. **Скринька завдань із масовими діями**, які з'являються лише після вибору рядків і залежать від стану ([Carta](https://support.carta.com/kb/guide/en/working-with-documents-zE5amIGTQM/Steps/4916579) [В]). *Наш нюанс: масове підписання КЕП має показувати перелік і хеші та одну сесію ключа.*
5. **Перегляд у бічній панелі** без виходу зі списку.
6. **Штампи й анотації окремим шаром**, оригінал незмінний (DocuWare). З підписаними PDF це єдино правильний шлях.
7. **«Лоток»** із наближенням строку та простроченим (DocuWare).
8. **Перемикач Ask / Agent** (Laserfiche): видно, коли AI лише відповідає, а коли діє.
9. **AI-поля з оцінкою впевненості** й чергою перевірки (Hyland, IBM).
10. **Статус кожного підписувача** в розкривному списку; «зберегти надіслане як шаблон» (Odoo).
11. **Строк чинності перевірки** (Notion) — для положень та інструкцій.
12. **Кімната за призначенням** (DocSpace) замість абстрактної папки з правами.
13. **Конструктор процесу:** редагований ланцюжок для більшості, схема — для складного. Поетапна форма покриє типові погодження дешевше за повний BPMN *(моє судження)*.

---

## 8. Незакриті болі ринку — де виграє сфокусований продукт

| Біль | Доказ | Наша відповідь |
|---|---|---|
| Складність і навчання | Повторюється у SharePoint, M-Files, DocuWare, Laserfiche, OnBase, OpenText | Готові типи документів і маршрути; перше погодження за годину |
| Довге впровадження | OnBase ≈6 міс., Ironclad ≈4 міс. (G2) | Імпорт структури з XLSX уже є; додати пакети-шаблони |
| Непрозора ціна | Більшість — «за запитом» | Публічний прайс, КЕП і аудит у базі |
| Оплата за модулі | Laserfiche, Box, Egnyte, DocuWare | Без доплат за SSO, зберігання, аудит |
| AI-лічильники | Box, Microsoft, Ironclad | Локальна модель або власний ключ клієнта |
| Повільність | Box, iManage, Nextcloud, Zoho, d.velop | Публічні цілі швидкості, тести на 100 тис. документів |
| Поганий пошук | SharePoint, Ironclad, DocuWare | Повнотекст з українською морфологією, збережені фільтри |
| Погодження «вмирають» | Power Automate: 28 днів | Маршрут без граничного строку, з ескалацією |
| Гості-погоджувачі | Power Automate вимагає ліцензію | Гостьовий підпис уже є — показувати першим |
| Довіра до журналу | Захищений від підробки ланцюжок у жодного джерела не трапився (не доведено, що його немає) | Наш ланцюжок + самостійна перевірка клієнтом |
| Немає КЕП | SharePoint — лише простий | Наша основа |

---

## 9. Що зробити нам: пріоритети за цим сегментом

### P0 — без цього програємо короткий список
1. **Типи документів і поля:** конструктор полів, обов'язковість, шаблон номера, типовий маршрут і типова видимість за типом.
2. **Повнотекстовий пошук і OCR** українською та англійською; фільтри за полями; збережені подання. Права застосовувати в самому запиті.
3. **Ролі кроків маршруту:** погодити, підписати, ознайомитися, виконати, зареєструвати; крок «будь-хто з групи» і «посада», а не лише людина.
4. **Строки, нагадування, ескалація, заступники** на період відпустки, з позначкою «за дорученням» в аудиті. Заступник підписує **своїм** КЕП.
5. **Версії з порівнянням**, коментарі та анотації окремим шаром.
6. **Справи, номенклатура, зв'язки** «на виконання», «у відповідь», «додаток».

### P1 — відкриває середній бізнес і держсектор
7. **Зберігання записів:** строки від події, legal hold, перегляд перед знищенням двома особами, акт, пакет для архіву. Утримувати доказовість підписів повторними позначками часу.
8. **SSO (OIDC/SAML), SCIM, API-ключі, webhooks.**
9. **Шаблони й форми:** Word-шаблон із полями → документ → маршрут.
10. **Редагування Office у браузері** через готовий редактор (ONLYOFFICE Docs Enterprise — від 33 $ за з'єднання на рік, від 50 з'єднань; [ціни](https://www.onlyoffice.com/docspace-prices.aspx) [П]).
11. **Пошта:** адреса для вхідних, доповнення Outlook, погодження з листа для кроків без КЕП.
12. **Панель керівника:** прострочене, вузькі місця, час циклу.
13. **Мобільний PWA:** скринька, перегляд, погодження, push.

### P2 — чим обігнати
14. **AI під повним контролем:** автозаповнення полів, стислий виклад, «відмінності версій простою мовою», питання до справи з посиланням на сторінку. Права користувача, аудит кожного запиту, вимикач на організацію, локальна модель.
15. **Публічна перевірка документа** за QR чи посиланням без входу.
16. **Кімната угоди** для кількох організацій: документи, чат, маршрут, спільний аудит.
17. **MCP-сервер** лише для читання.
18. **Картка договору** з нагадуванням про пролонгацію.
19. **Конструктор умовних маршрутів** («якщо сума > X — додати фінансового директора»).

### Чого не робити
- Не будувати BPMN-платформу чи синхронізацію файлів на диск: там Camunda, Egnyte, Box мають багаторічну фору.
- Не додавати автономних агентів до врядування.
- Не ставити безпеку й зберігання за дорожчий тариф: це найдратівливіша практика лідерів.
- Не вкладатися далі в чати й новини, доки не закрито P0: у жодній картці вони не були причиною вибору DMS.

### Позиціонування одним реченням
**«Рішення з юридичною силою від проєкту до архіву»**: маршрут за оргструктурою, КЕП у браузері, перевірка на сервері, журнал, який не можна непомітно змінити, — на ваших серверах, без доплат за безпеку.

---

## 10. Що лишилося неперевіреним

- Місця DocuWare, Doxis, OpenText у MQ 2026; повні тексти аналітичних звітів.
- Рівень підпису в Box Sign, Google Workspace, Laserfiche, M-Files, Doxis, ELO, Fabasoft.
- Ціни OpenText, Hyland, Objective, Fabasoft, Doxis, Icertis, Leah, Nintex, Camunda.
- Поточні можливості E-Akte Bund: використаний FAQ датовано серпнем 2020.
- Чи має хтось із конкурентів криптографічно зв'язаний журнал аудиту.
- Живі думки з Reddit.
- Чинність санкцій проти Бітрікс24 на грудень 2026 (рішення 2023 р. — на 10 років).
