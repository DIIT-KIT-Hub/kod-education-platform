# Фільтри, відступи й поля введення: правила інтерфейсу КОД (грудень 2026)

Цей документ фіксує, як у кабінеті влаштовано фільтри списків, відступи, ширину сторінок від 320 до 2560 px, поля
введення і вибір дати, і на чому ці рішення ґрунтуються. Він доповнює [огляд інтерфейсу](UI-REVIEW.md) і розділ «Design
system» у `src/ODC.Client/CLAUDE.md`. Правила прив'язано до наявних токенів дизайн-системи
(`src/ODC.Client/src/shared/styles/global.module.css`) і спільних компонентів (`src/ODC.Client/src/shared/ui`).

Привід — зауваження власника до виробничої збірки: кнопки календарів і значки в полях стоять не на місці, фільтри
перевантажують сторінки й не згруповані, текст у полях обрізається, а на 2560 px сторінка — це розтягнута сторінка 1920 px.
Причини описано в розділі «Що було зламано і чому».

Незмінні рішення власника: шрифт Manrope і згортуване бічне меню лишаються.

## Джерела

119 джерел, прочитаних під час роботи: дизайн-системи, дослідження зручності, стандарти доступності та специфікації
вебплатформи. Біля кожного — одне, що з нього взято. Назви подано мовою оригіналу.

### Фільтри

1. [Filtering — IBM Carbon](https://carbondesignsystem.com/patterns/filtering/) — закрита кнопка фільтрів завжди показує, скільки їх застосовано, і дає очистити їх, не відкриваючи панелі.
2. [Index filters — Shopify Polaris](https://raw.githubusercontent.com/Shopify/polaris/main/polaris.shopify.com/content/components/selection-and-input/index-filters.mdx) — на видноті лише найуживаніші фільтри, не більше двох-трьох; текст мітки має бути зрозумілим сам по собі.
3. [Filter patterns — AWS Cloudscape](https://cloudscape.design/patterns/general/filter-patterns/) — фільтр діє на весь набір записів, а не лише на видиму сторінку; для більшості завдань досить умови «і» без вибору операторів.
4. [Property filter — AWS Cloudscape](https://cloudscape.design/components/property-filter/index.html.md) — мітка має вигляд «Назва: значення», натискання на її текст відкриває фільтр для зміни, а зайві мітки згортаються.
5. [Saved filter sets — AWS Cloudscape](https://cloudscape.design/patterns/general/filter-patterns/saved-filter-sets/) — фільтри з адреси сторінки важливіші за збережений типовий набір, а змінений набір позначено як незбережений.
6. [Filtering — GitLab Pajamas](https://design.gitlab.com/patterns/filtering/) — пошук ліворуч, за ним 3–5 фільтрів, сортування праворуч; якщо фільтри не вміщаються, у нижній рядок переходять усі разом.
7. [Filter pattern — Twilio Paste](https://raw.githubusercontent.com/twilio-labs/paste/main/packages/paste-website/src/pages/patterns/filter/index.mdx) — не більше трьох швидких фільтрів у рядку, решта — у бічній панелі; окрема панель не потрібна, якщо додаткових фільтрів менше трьох.
8. [Filter — GitHub Primer](https://primer.style/product/scenario-patterns/filter/) — стан фільтрів сторінки зберігається в адресі, а порожній результат називає фільтри, які його спричинили.
9. [Filters — PatternFly](https://www.patternfly.org/patterns/filters/design-guidelines) — між категоріями діє «і», у межах однієї — «або»; «Очистити фільтри» стоїть після останньої мітки.
10. [Search filters — Australian Government Agriculture Design System](https://design-system.agriculture.gov.au/patterns/search-filters) — 1–2 фільтри завжди на видноті, від шести — права висувна панель із кнопкою «Застосувати»; закриття панелі відкидає незастосовані зміни.
11. [Filtering — TimelyCare Helix](https://helix.internal.timelycare.com/patterns/filtering) — фільтри в рядку діють одразу, а в панелі — після «Застосувати»; кнопка неактивна, доки нічого не змінено.
12. [Filtering patterns — eBay Playbook](https://playbook.ebay.com/design-system/patterns/filtering-patterns) — головна кнопка панелі показує кількість результатів («Показати 120»), а застосований фільтр не змінює свого місця в рядку.
13. [Filter component — UK Ministry of Justice](https://design-patterns.service.justice.gov.uk/components/filter/) — люди не завжди помічають, що список можна фільтрувати, тож потрібна підписана кнопка поруч із таблицею.
14. [Filters — UK Department for Work and Pensions](https://design-system.dwp.gov.uk/contribute/filters) — кілька фільтрів краще застосовувати разом: миттєве оновлення відволікає і провокує випадкові натискання.
15. [Applying filters consistently in DfE — UK Department for Education](https://dfedigital.blog.gov.uk/2025/03/03/applying-filters-consistently-in-dfe/) — бліду сіру кнопку «Показати фільтри» далеко від результатів частина людей не помітила, тому кнопка має бути виразною і близько до списку.
16. [Filters — NSW Government Design System](https://designsystem.nsw.gov.au/components/filters) — на малому екрані фільтри відкриваються на весь екран: угорі закріплено «Назад», унизу — «Застосувати».
17. [QueryFilter — Ant Design ProComponents](https://unpkg.com/@ant-design/pro-form@2/es/layouts/QueryFilter/index.js) — кількість колонок залежить від ширини контейнера, а не вікна: 1 до 513 px, 2 до 701, 3 до 1352, далі 4.
18. [Applying filters: interactive or batch — Nielsen Norman Group](https://www.nngroup.com/articles/applying-filters/) — миттєве застосування доречне, лише якщо результат з'являється приблизно за секунду; інакше потрібна кнопка.
19. [Mobile faceted search — Nielsen Norman Group](https://www.nngroup.com/articles/mobile-faceted-search/) — кнопка має слово «Фільтри», а не лише значок, а кількість результатів лишається на видноті під час прокручування панелі.
20. [How to design applied filters — Baymard Institute](https://baymard.com/blog/how-to-design-applied-filters) — самої кількості «Фільтри (3)» не досить: 28 % перевірених сайтів не показують переліку застосованих фільтрів, і люди губляться.
21. [Truncation design — Baymard Institute](https://baymard.com/blog/truncation-design) — у групі видно від 6 до 10 значень, решта — за «Показати ще»; одне-єдине значення ніколи не ховають.
22. [Broken and frozen filters — Smashing Magazine](https://www.smashingmagazine.com/2021/07/frustrating-design-patterns-broken-frozen-filters/) — вибір фільтра не блокує сторінки, не прокручує її сам і не згортає груп; мітки стоять над результатами.
23. [Enterprise filtering — Pencil & Paper](https://www.pencilandpaper.io/articles/ux-pattern-analysis-enterprise-filtering) — фільтрувати можна за кожною властивістю, видимою в рядках, а для дат потрібні готові періоди і довільний проміжок.
24. [Filters — Linear](https://linear.app/docs/filters) — застосований фільтр змінюють на місці, а складні умови «і/або» винесено в окремий розширений режим.
25. [Filtering and searching issues — GitHub Docs](https://docs.github.com/en/issues/tracking-your-work-with-issues/using-issues/filtering-and-searching-issues-and-pull-requests) — одна дія скидає пошук, фільтри й сортування разом, а адресу з фільтрами можна надіслати іншому.
26. [Views, filters, sorts — Notion](https://www.notion.com/help/views-filters-and-sorts) — зміна фільтрів особиста, доки її не збережено для всіх; вкладки, що не вмістилися, переходять під «Ще».

### Відступи, сітка і широкі екрани

27. [Spacing — IBM Carbon](https://carbondesignsystem.com/elements/spacing/overview/) — відстані беруться лише зі шкали (2, 4, 8, 12, 16, 24, 32 px і далі), а проміжки задає батьківський блок, не самі компоненти.
28. [Spacing — Atlassian Design System](https://atlassian.design/foundations/spacing/) — три діапазони: 0–8 px усередині елемента, 12–24 px у більших компонентах, 32–80 px між частинами сторінки.
29. [Grid — Atlassian Design System](https://atlassian.design/foundations/grid/) — ширина сторінки залежить від її призначення: 1296 px типова, 864 px для довгого тексту або без обмеження.
30. [Layout — GitHub Primer](https://primer.style/foundations/layout) — одна колонка до 768 px, до двох від 768 px і до трьох від 1400 px.
31. [Spacing — AWS Cloudscape](https://cloudscape.design/foundation/visual-foundation/spacing/) — відступи за ролями: 4 px від назви до поля, 8 px між кнопками, 20 px між полями форми.
32. [Content density — AWS Cloudscape](https://cloudscape.design/foundation/visual-foundation/content-density/) — типова щільність — вільна; щільний режим вмикає сама людина, і він єдиний для всього застосунку.
33. [App layout defaults — AWS Cloudscape](https://raw.githubusercontent.com/cloudscape-design/components/main/src/app-layout/defaults.ts) — форма має граничну ширину 800 px, а таблиця її не має.
34. [Responsive development — AWS Cloudscape](https://cloudscape.design/get-started/dev-guides/responsive-development/) — компонент зважає на ширину свого контейнера, бо вона змінюється, коли відкривають чи згортають меню.
35. [Layout — Microsoft Fluent 2](https://fluent2.microsoft.design/layout) — екрани від 1920 px — окремий клас: на них показують більше даних або список поруч із подробицями, а не збільшують проміжки.
36. [Spacing — GitLab Pajamas](https://design.gitlab.com/product-foundations/spacing/) — проста драбина: 8 px між пов'язаними елементами, 16 між непов'язаними, 24 між підрозділами, 32 між розділами.
37. [Spacing — GOV.UK Design System](https://design-system.service.gov.uk/styles/spacing/) — три найменші кроки однакові на всіх екранах, а більші на малих екранах зменшуються приблизно на третину.
38. [Layout — GOV.UK Design System](https://design-system.service.gov.uk/styles/layout/) — обмежують ширину тексту, а не сторінки: не більше 75 знаків у рядку.
39. [Layout — Ant Design](https://ant.design/docs/spec/layout) — бічне меню має сталу ширину, а робоча ділянка займає решту.
40. [Spacing — Adobe Spectrum](https://spectrum.adobe.com/page/spacing/) — відступи всередині компонента і відступи компонування сторінки — дві окремі родини.
41. [Window size classes — Android Developers](https://developer.android.com/develop/ui/compose/layouts/adaptive/use-window-size-classes) — клас ширини визначає вікно, а не пристрій: межі 600, 840, 1200 і 1600 dp.
42. [Canonical layouts — Android Developers](https://developer.android.com/develop/ui/compose/layouts/adaptive/canonical-layouts) — допоміжна панель стоїть поруч у співвідношенні 70/30 від 840 dp, а на вузькому екрані переходить під основну частину.
43. [Line length — Baymard Institute](https://baymard.com/blog/line-length-readability) — зручний рядок має 50–75 знаків, межа — 80.
44. [Understanding 1.4.10 Reflow — W3C](https://www.w3.org/WAI/WCAG22/Understanding/reflow.html) — за ширини 320 px сторінка не прокручується вбік; виняток — сама таблиця, але не пошук і фільтри біля неї.
45. [min(), max() and clamp() — web.dev](https://web.dev/articles/min-max-clamp) — бічні поля і ширину тексту задають плавно в межах від найменшого до найбільшого значення, перевіряючи збільшення тексту до 200 %.
46. [Container queries — MDN](https://developer.mozilla.org/en-US/docs/Web/CSS/Guides/Containment/Container_queries) — вміст сторінки перебудовується за шириною названого контейнера, а не вікна.
47. [Proximity — Nielsen Norman Group](https://www.nngroup.com/articles/gestalt-proximity/) — близькість групує сильніше за колір і форму; заголовок стоїть ближче до свого тексту, ніж до попереднього розділу.
48. [Form design: white space — Nielsen Norman Group](https://www.nngroup.com/articles/form-design-white-space/) — відстань між групами полів більша, ніж між полями, а між полями — більша, ніж від назви до її поля.
49. [Content dispersion — Nielsen Norman Group](https://www.nngroup.com/articles/content-dispersion/) — на зібраній сторінці люди знаходять потрібне легше, ніж на розтягнутій, тож ширина має зменшувати прокручування.
50. [Surveying the Big Screen — A List Apart](https://alistapart.com/article/surveying-the-big-screen/) — пропорційне збільшення всієї сторінки на великому екрані показує менше вмісту, а не більше.

### Поля введення

51. [Text input — GOV.UK Design System](https://design-system.service.gov.uk/components/text-input/) — заповнювач не замінює ні назви поля, ні підказки: він зникає, щойно людина починає писати.
52. [Error message — GOV.UK Design System](https://design-system.service.gov.uk/components/error-message/) — поле пов'язане і з підказкою, і з повідомленням про помилку, а введене ніколи не стирається.
53. [Text input — USWDS](https://designsystem.digital.gov/components/text-input/) — ширина поля відповідає очікуваній довжині відповіді; для неї є шкала із семи кроків, від 5ex до 50ex.
54. [Select — USWDS](https://designsystem.digital.gov/components/select/) — до семи варіантів — перемикачі, 7–15 — список, понад 15 — список із пошуком.
55. [Text input: usage — IBM Carbon](https://carbondesignsystem.com/components/text-input/usage/) — висоти 32, 40 (типова) і 48 px, одна для всіх полів на сторінці; позначають лише меншість — обов'язкові або необов'язкові поля.
56. [Search: style — IBM Carbon](https://carbondesignsystem.com/components/search/style/) — значок має 16 px, а бічний відступ тексту дорівнює висоті поля, тож значок не налягає на текст.
57. [Forms pattern — IBM Carbon](https://carbondesignsystem.com/patterns/forms-pattern/) — заповнювач має вміщатися в поле цілком; проміжок між групами на крок більший, ніж між полями.
58. [TextInputWrapper — GitHub Primer](https://raw.githubusercontent.com/primer/react/main/packages/react/src/internal/components/TextInputWrapper.module.css) — рамка належить обгортці, а значок, поле і кнопка стоять у ній поруч, з проміжком 8 px, а не одне поверх одного.
59. [Text fields — Material Components for Android](https://raw.githubusercontent.com/material-components/material-components-android/master/docs/components/TextField.md) — поле має і найменшу, і найбільшу ширину: рекомендовано 245 dp, не більше 488 dp.
60. [Text field: usage — Atlassian Design System](https://atlassian.design/components/textfield/usage) — заповнювачів не використовують; єдиний виняток — пошук зі значком і доступною назвою.
61. [Forms pattern — GitLab Pajamas](https://gitlab.com/gitlab-org/gitlab-services/design.gitlab.com/-/raw/main/contents/patterns/forms.md) — п'ять найбільших ширин поля: 80, 160, 240, 320 і 560 px; помилка стоїть під полем над підказкою, а не у спливному вікні.
62. [Input — Ant Design](https://ant.design/components/input) — для щільного робочого екрана звична висота поля 32 px із текстом 14 px.
63. [TextField — Pinterest Gestalt](https://gestalt.pinterest.systems/web/textfield) — три висоти — 32, 40 і 48 px; в одному рядку стоять лише пов'язані поля.
64. [Input — Zendesk Garden](https://garden.zendesk.com/components/input) — якщо назву поля приховано, його призначення пояснює видимий знак, наприклад значок пошуку.
65. [Placeholders in form fields are harmful — Nielsen Norman Group](https://www.nngroup.com/articles/form-design-placeholders/) — заповнювач навантажує пам'ять, заважає перевірити введене, і його плутають зі значенням; підказка має бути поза полем.
66. [Web form design — Nielsen Norman Group](https://www.nngroup.com/articles/web-form-design/) — люди частіше помиляються, коли не бачать усього введеного, тому поле приблизно таке завширшки, як очікуваний текст.
67. [Magnifying-glass icon — Nielsen Norman Group](https://www.nngroup.com/articles/magnifying-glass-icon/) — поле пошуку вміщує щонайменше 27 знаків, а згортається до значка лише на малому екрані.
68. [Form field usability: matching expectations — Baymard Institute](https://baymard.com/blog/form-field-usability-matching-user-expectations) — і задовге, і закоротке поле змушує сумніватися, чи правильно зрозуміли його назву.
69. [Avoid multi-column forms — Baymard Institute](https://baymard.com/blog/avoid-multi-column-forms) — форма має одну колонку; у рядок стають лише поля, що утворюють одне ціле.
70. [Learn forms: design basics — web.dev](https://web.dev/learn/forms/design-basics) — текст у полі на телефоні — не менше 16 px, інакше iOS Safari збільшує сторінку.
71. [Understanding 1.4.3 Contrast — W3C](https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html) — контраст тексту, зокрема заповнювача, — не менше 4,5:1.
72. [Understanding 1.4.11 Non-text Contrast — W3C](https://www.w3.org/WAI/WCAG22/Understanding/non-text-contrast.html) — межа поля, потрібні значки і позначка фокуса мають контраст не менше 3:1.
73. [Understanding 2.5.8 Target Size (Minimum) — W3C](https://www.w3.org/WAI/WCAG22/Understanding/target-size-minimum.html) — кнопка всередині поля чи мітки має щонайменше 24 × 24 px, навіть якщо сам значок менший.
74. [field-sizing — MDN](https://developer.mozilla.org/en-US/docs/Web/CSS/field-sizing) — поле може рости за вмістом, але лише в межах найменшої та найбільшої ширини.

### Вибір дати і спливні панелі

75. [Date pickers — Material Design 3](https://m3.material.io/components/date-pickers/guidelines) — на середніх і великих екранах календар відкривається під полем, на телефоні — вікном на весь екран; на великому екрані його не збільшують.
76. [Date picker: usage — IBM Carbon](https://carbondesignsystem.com/components/date-picker/usage/) — календар вирівняно за лівим краєм поля, значок стоїть біля правого, а дату завжди видно повністю.
77. [Date picker: style — IBM Carbon](https://carbondesignsystem.com/components/date-picker/style/) — клітинка дня 40 × 40 px, увесь календар 288 × 336 px, тож він уміщається й на екрані 320 px.
78. [Date picker — Shopify](https://shopify.dev/docs/api/app-home/latest/web-components/forms/date-picker.md) — спершу пропонують готові періоди: «Сьогодні», «Останні 7 днів», «Цей місяць».
79. [Popover — Adobe React Aria](https://react-aria.adobe.com/Popover) — спливна панель стоїть за 8 px від поля і не ближче 12 px до краю вікна, а зайве прокручується всередині.
80. [Date input — GOV.UK Design System](https://design-system.service.gov.uk/components/date-input/) — фокус ніколи не перестрибує між полями сам, а помилка називає саме ту частину дати, яка хибна.
81. [Date picker — USWDS](https://designsystem.digital.gov/components/date-picker/) — дату завжди можна ввести з клавіатури, а її вибір не спричиняє інших дій на сторінці.
82. [Date range picker — AWS Cloudscape](https://cloudscape.design/components/date-range-picker/index.html.md) — проміжок дат — один елемент: готові періоди, останнім довільний, далі «Застосувати» і «Скасувати».
83. [DatePicker / RangePicker — Ant Design](https://ant.design/components/date-picker) — проміжок може лишатися відкритим з одного боку: тільки «від» або тільки «до».
84. [Datepicker — Uber Base Web](https://baseweb.design/components/datepicker/) — проміжок можна показувати одним полем, а жорстку маску введення — вимкнути, бо з деякими форматами вона заважає.
85. [Date-Input Form Fields — Nielsen Norman Group](https://www.nngroup.com/articles/date-input/) — приймати крапки, скісні риски, дефіси й пробіли; після вибору першої дати показані місяці не зсуваються.
86. [Designing The Perfect Date And Time Picker — Smashing Magazine](https://www.smashingmagazine.com/2017/07/designing-perfect-date-time-picker/) — календар відкриває значок, а не натискання на поле, у якому пишуть; дату вибирають не більш як за 3 дотики, проміжок — за 6.
87. [Date Picker Dialog — W3C WAI-ARIA APG](https://www.w3.org/WAI/ARIA/apg/patterns/dialog-modal/examples/datepicker-dialog/) — фокус переходить на вибраний день або на сьогодні, стрілки рухають по днях і тижнях, Esc закриває і повертає фокус на кнопку.
88. [Understanding 2.4.11 Focus Not Obscured (Minimum) — W3C](https://www.w3.org/WAI/WCAG22/Understanding/focus-not-obscured-minimum.html) — елемент у фокусі не може бути повністю закритий панеллю чи закріпленою смугою.
89. [CSS Anchor Positioning — Can I use](https://caniuse.com/css-anchor-positioning) — прив'язку панелі засобами CSS, повну чи часткову, мають близько 88 % відвідувачів, тож єдиним способом вона бути не може.
90. [Using the Popover API — MDN](https://developer.mozilla.org/en-US/docs/Web/API/Popover_API/Using) — браузер типово ставить спливну панель посередині вікна, тому `inset` і `margin` треба скинути.
91. [CSS Positioned Layout 4 — W3C CSSWG](https://drafts.csswg.org/css-position-4/) — панель верхнього шару з `position: fixed` відлічує місце від вікна, а не від батьківських блоків.
92. [Top layer troubles: popover vs. dialog — HTMHell](https://htmhell.dev/adventcalendar/2025/1) — календар для поля в модальному вікні має лежати всередині цього вікна, інакше його видно, але натиснути не можна.
93. [flip — Floating UI](https://floating-ui.com/docs/flip) — якщо панель не вміщається з бажаного боку, вона переходить на протилежний, і лише потім зсувається.
94. [shift — Floating UI](https://floating-ui.com/docs/shift) — панель під полем зсувається тільки вбік, щоб не закрити самого поля.
95. [size — Floating UI](https://floating-ui.com/docs/size) — останній крок — обмежити висоту панелі вільним місцем і прокручувати її вміст.
96. [autoUpdate — Floating UI](https://floating-ui.com/docs/autoUpdate) — місце панелі обчислюють знову після прокручування, зміни розміру чи зсуву сторінки, але тільки доки вона відкрита.
97. [detectOverflow — Floating UI](https://floating-ui.com/docs/detectOverflow) — вільне місце міряють за видимою частиною вікна, що враховує збільшення і екранну клавіатуру.

### Списки, таблиці й панелі інструментів

98. [Data table: usage — IBM Carbon](https://carbondesignsystem.com/components/data-table/usage/) — пошук ліворуч тягнеться до дій праворуч; назва колонки — одне-два слова, щонайбільше два рядки.
99. [Data table: style — IBM Carbon](https://carbondesignsystem.com/components/data-table/style/) — бічний відступ у клітинці й заголовку — 16 px; значок 16 px має ділянку натискання 32 px.
100. [Overflow content — IBM Carbon](https://carbondesignsystem.com/patterns/overflow-content/) — заголовків сторінок, назв полів і повідомлень про помилки не обрізають трьома крапками.
101. [Table view — AWS Cloudscape](https://cloudscape.design/patterns/resource-management/view/table-view/) — «ще нічого немає», «нічого не знайдено» і «не вдалося завантажити» — три різні стани; у другому є одна дія: скинути фільтр.
102. [Table — AWS Cloudscape](https://cloudscape.design/components/table/index.html.md) — загальна кількість стоїть біля заголовка, а пошук і фільтри не зникають, коли результатів лишилося мало.
103. [Split view — AWS Cloudscape](https://cloudscape.design/patterns/resource-management/view/split-view/) — панель перегляду поруч зі списком спершу закрита і не замінює сторінки з подробицями.
104. [App layout — AWS Cloudscape](https://cloudscape.design/components/app-layout/index.html.md) — сторінка з таблицею може займати всю ширину, тоді як більшість інших мають найбільшу ширину вмісту.
105. [Toolbar — PatternFly](https://www.patternfly.org/components/toolbar/design-guidelines) — у панелі інструментів не більше двох кнопок, решта — у меню «Ще», де ніколи не буває лише одного пункту.
106. [Pagination — PatternFly](https://www.patternfly.org/components/pagination/design-guidelines/) — на телефоні лишається одне стисле гортання сторінок унизу, посередині, без кнопок «перша» й «остання».
107. [DataTable — GitHub Primer](https://primer.style/product/components/data-table/guidelines/) — потрібна колонка, що росте: якщо всі обмежено, зайва ширина дістається останній; перенесення краще за обрізання.
108. [Table — GitLab Pajamas](https://design.gitlab.com/components/table/) — ширина, за якої рядки стають картками, рахується за контейнером; дії рядка видно завжди, а не лише під вказівником.
109. [Filter patterns — HashiCorp Helios](https://helios.hashicorp.design/patterns/filter-patterns) — згори вниз: панель фільтрів, мітки, таблиця з проміжками 16 px; між мітками 8 px, між їхніми рядками 12 px.
110. [Tables: layout guidelines — Elastic EUI](https://eui.elastic.co/docs/components/tables/layout-guidelines/) — кожна колонка має звичайну, найменшу й найбільшу ширину; числа і короткі номери не переносять і не обрізають.
111. [Index table — Shopify Polaris](https://raw.githubusercontent.com/Shopify/polaris/main/polaris.shopify.com/content/components/tables/index-table.mdx) — натискання на рядок відкриває запис; числа разом із заголовком колонки вирівняно праворуч.
112. [Page header — Atlassian Design System](https://atlassian.design/components/page-header/usage) — заголовок на сторінці один, головні дії стоять праворуч від нього, а обрізання заголовка уникають.
113. [Toolbar — Microsoft Fluent 2](https://fluent2.microsoft.design/components/web/react/core/toolbar/usage) — дії не переносяться на другий рядок: що не вмістилося, переходить у меню, де кожен пункт має значок і текст.
114. [Data Tables: Four Major User Tasks — Nielsen Norman Group](https://www.nngroup.com/articles/data-tables/) — перша колонка — зрозуміла людині назва, а не згенерований номер; якщо таблиця більша за екран, її та рядок заголовків закріплюють.
115. [Icon Usability — Nielsen Norman Group](https://www.nngroup.com/articles/icon-usability/) — значок потребує видимого напису; без нього зрозумілі лише поодинокі, як-от «друк» чи «пошук».
116. [Enterprise data tables — Pencil & Paper](https://www.pencilandpaper.io/articles/ux-pattern-analysis-enterprise-data-tables) — висота рядка 40, 48 або 56 px; тонкі лінії кращі за смуги, які плутаються з виділенням.
117. [Under-Engineered Responsive Tables — Adrian Roselli](https://adrianroselli.com/2020/11/under-engineered-responsive-tables.html) — вбік прокручується лише обгортка таблиці, яка має назву і приймає фокус, а не вся сторінка.
118. [A Responsive Accessible Table — Adrian Roselli](https://adrianroselli.com/2017/11/a-responsive-accessible-table.html) — коли рядки стають картками, ролі таблиці треба повернути явно, бо зміна `display` їх прибирає.
119. [Display options — Linear](https://linear.app/docs/display-options) — вигляд списку (порядок, групування, видимі властивості) — за однією кнопкою праворуч, окремо від фільтрів.

**Як читали.** Сторінки відкривали по одній 26 грудня 2026 року інструментом, який здебільшого повертає витяг зі сторінки, а не її дослівний текст, і зображень на них не бачили; тому перед офіційним цитуванням число слід звірити за вказаною адресою. Не вдалося прочитати Salesforce Lightning, Workday Canvas, Orbit і SAP Fiori, а Material Design 3 та Adobe Spectrum прочитано лише частково: таблиці розмірів першої та кілька сторінок другої були недоступні. Evergreen не переглядали.

## Правила

Числа у квадратних дужках — номери джерел зі списку вище. Правило без номера випливає з уже наявних рішень дизайн-системи
(`src/ODC.Client/CLAUDE.md`, «Design system») або з вимірювань самого кабінету.

### Фільтри

Усі списки кабінету мають одну панель: `FilterBar` із `shared/ui`. Сторінка не складає власного рядка з фільтрів.

**Порядок на сторінці.** Заголовок → вкладки (якщо є) → панель фільтрів → рядок результату → список → гортання сторінок
[98, 109].

**Рядок панелі** — зліва направо:

1. Пошук. Має місце для свого підказувального тексту (18rem, щонайбільше 28rem), а в рядку, вужчому за 34rem, займає
   окремий рядок [67, 98].
2. Швидкі фільтри — **не більше трьох**: ті, які змінюють найчастіше (статус, вид, один перемикач). Усе інше — у панелі
   [2, 7, 10]. Для кожної вкладки набір може бути своїм: у «Очікують на мене» це вид і «Прострочені», у «Мої» — статус і вид.
3. Кнопка «Фільтри» — зі словом, а не лише зі значком, і з кількістю ввімкнених фільтрів панелі: «Фільтри (2)»
   [1, 13, 15, 19].
4. Дії зі списком (експорт, «Розкласти по справах») — у кінці рядка, притиснуті до правого краю [98, 105].

Усі елементи рядка мають одну висоту — `--ds-control-height-sm` (2,25rem; 2,75rem на сенсорних екранах до 1024 px):
`SearchInput compact`, `Select compact`, `DatePicker compact`, `Button size="sm"` [55, 63].

**Панель «Фільтри».** Поля стоять у названих групах (`FilterGroup`), завжди в такому порядку, якщо група є: «Документ»
(вид, походження, теги, статусні ознаки) → «Дати» → «Люди й підрозділи» → «Пов'язане» (контрагент, справа, журнал). У групі
від одного до чотирьох полів, кожне — з видимою назвою [47, 48, 57]. Груп стає стільки в ряд, скільки вміщається за ширини
щонайменше 17rem кожна: кількість колонок залежить від ширини панелі, а не вікна [17, 34, 46].

**Проміжок дат** — завжди в панелі, ніколи в рядку: одна назва («Створено»), два поля поруч («від» і «до», названі через
`aria-label`), пов'язані між собою через `min` і `max`; будь-який бік може лишатися порожнім [82, 83]. Компонент —
`FilterRange`.

**Застосування.** Фільтр діє одразу, без кнопки «Застосувати»: список відповідає швидко, а стан зберігається в історії
переглядача (`useViewParams`), тож «Назад» повертає попередній набір [8, 18, 22]. Зміна фільтра повертає на першу сторінку,
не прокручує сторінку і не згортає панель [22].

**Увімкнені фільтри.** Під рядком, коли щось звужує список, стоять: «Знайдено: N» (`role="status"`), мітки фільтрів панелі
у вигляді «Назва: значення», кожна знімає лише свій фільтр, і «Скинути все» — останнім [4, 9, 12, 20]. Швидкий фільтр і
пошук показують своє значення самі, тому мітки не мають. «Скинути все» очищає пошук і всі фільтри, але лишає вкладку,
порядок і розмір сторінки [25].

**Діапазон дат** — одна назва («Створено», «Період») і два поля поруч із тире між ними (`FilterRange`); кожне поле має
власну назву для читача екрана («Створено від», «Створено до»). Де два поля не вміщаються в рядок (телефон, вузька
колонка панелі — менше 22,5rem), вони стають одне під одним, кожне після свого слова «від» і «до»: тире наприкінці
першого рядка нічого не каже.

**Порожній результат.** Список, у якому фільтри нічого не лишили, пропонує «Скинути фільтри» (`ResetFilters` у
`emptyAction`), а панель із фільтрами не зникає [8, 101, 102].

**За шириною.**

| Ширина | Рядок | Панель |
|---|---|---|
| 320–767 px | пошук окремим рядком; швидкі фільтри, «Фільтри» і дії переносяться під нього й займають свої рядки на всю ширину | вікно на весь екран: групи одна під одною, внизу «Скинути все» і «Показати (N)» [12, 16, 19] |
| 768–1279 px | пошук і швидкі фільтри в один рядок, дії переносяться за потреби | під рядком, дві колонки груп |
| 1280–1919 px | усе в один рядок; у реєстрі документів із розгорнутим меню на 1280 px кнопки експорту переходять у другий рядок праворуч | під рядком, три-чотири колонки груп |
| 1920–2560 px | усе в один рядок; пошук не ширший за 28rem | під рядком, усі групи в один ряд |

### Відступи

Відстані беруться лише зі шкали `--ds-space-*` (0,25 · 0,5 · 0,75 · 1 · 1,25 · 1,5 · 2 · 2,5 · 3 · 4rem); числа «на око» в
модулях не пишуть [27, 28]. Кожен крок має свою роль [31, 36, 40, 47, 48]:

| Токен | Розмір | Де |
|---|---|---|
| `--ds-space-1` | 0,25rem | від назви поля до поля; значок і цифра лічильника |
| `--ds-space-2` | 0,5rem | між елементами одного рядка: кнопки, швидкі фільтри, мітки фільтрів; значок і текст кнопки |
| `--ds-space-3` | 0,75rem | між рядком панелі та рядком результату; усередині щільної групи |
| `--ds-space-4` | 1rem | між полями форми чи групи; поля картки на телефоні; від панелі фільтрів до списку |
| `--ds-space-5` | 1,25rem | поля панелі фільтрів і невеликих карток |
| `--ds-space-6` | 1,5rem | між блоками сторінки (заголовок, вкладки, картки); між групами фільтрів; поля картки від 768 px |
| `--ds-space-8`, `--ds-space-10` | 2 і 2,5rem | між розділами довгої сторінки |
| `--ds-gutter` | 1 → 1,5 → 2 → 2,5rem | бічні поля сторінки на 320, 768, 1280 і 1600 px [37, 45] |

Близьке стоїть ближче: назва — до свого поля, підказка — до свого поля, поля однієї групи — одне до одного, а групи — далі
одна від одної [47, 48]. Проміжки задає батьківський елемент (`gap`), а не поля окремих дітей [27].

### Ширина сторінки й сітка

Корінний розмір шрифту плавно росте від 16 px (до 1280 px) до 20 px (2560 px), тому всі розміри в `rem` ростуть разом із
вікном. Але саме збільшення не є використанням широкого екрана [50]: на 1600 px і ширше сторінка показує **більше**, а не
лише більше за розміром [35, 41].

Ширину визначає призначення сторінки [29, 33, 104]; її називає заголовок (`PageHeader width`):

| Вид сторінки | `width` | Найбільша ширина | Що відбувається на 2560 px |
|---|---|---|---|
| Реєстр (таблиця від чотирьох колонок) | `wide` | 120rem | таблиця займає все вікно поруч із меню; колонки отримують місце, назви не переносяться |
| Звичайна сторінка (картка документа, огляд, головна) | — | `--ds-container`: 85rem, від 1600 px 96rem | від 1600 px поруч з основним вмістом стоїть бічна колонка 22–28rem [35, 42] |
| Форма в одну колонку | `form` | 56rem | форма посередині; рядок тексту не довшає [33, 69] |
| Текст для читання (довідка, новина) | власний | 40–48rem | рядок 50–75 знаків [38, 43] |

Меню має сталу ширину, робоча ділянка — решту [39]. Сітки карток (`layout.cols`, `auto-fit`/`auto-fill` із найменшою
шириною колонки) самі додають колонки. Компонент перебудовується за шириною свого контейнера (`@container`), а не вікна:
таблиця закріплює першу колонку, панель фільтрів змінює кількість колонок, пошук переходить на свій рядок [34, 46].

На 320 px сторінка не прокручується вбік [44]. Вбік може прокручуватися лише те, що інакше не показати: рядок вкладок і
таблиця [44, 117]. Таблиця лишається таблицею за будь-якої ширини (рішення власника від 27 грудня 2026 року): якщо їй
бракує місця, вона гортається вбік у власній рамці, а рядки ніколи не стають картками.

### Поля введення

- **Назва поля видима завжди** (`Field`). Заповнювач не заміняє ні назви, ні підказки: він зникає, щойно людина починає
  писати [51, 60, 65].
- **Заповнювач** — лише короткий приклад або формат, до 24 знаків українською **і** англійською, щоб уміститися в поле на
  телефоні 320 px [57]. Усе, що довше, — у підказці під полем (`Field hint`). У полі пошуку заповнювач каже, за чим
  шукають: «Назва або номер», «Прізвище або пошта», «Назва або ЄДРПОУ» [64]. Його контраст — не менше 4,5:1
  (`--ds-color-text-subtle`) [71].
- **Ширина поля відповідає тому, що в нього пишуть** [53, 59, 66, 68]: дата — 10,5–13rem, а не весь рядок; пошук —
  щонайменше 18rem; поле в картці на 320 px лишає для тексту щонайменше 11rem. Де вкладені картки з'їдають ширину, на
  телефоні зменшують їхні поля або дають полю окремий рядок.
- **Рамка належить обгортці** (`InputShell`): значок, саме поле і кнопки («очистити», «показати пароль», «календар») стоять у
  ній поруч, в один ряд. Нічого не кладуть поверх поля через `position: absolute`: таке або закриває текст, або виходить за
  рамку, щойно інше правило CSS стає сильнішим [56, 58]. Кнопка всередині поля має щонайменше 24 × 24 px, на сенсорному
  екрані — всю висоту поля і 2,75rem завширшки [73].
- **Висоти три**, в одному рядку — одна [55, 62, 63]: `--ds-control-height` 3rem (форми, вікна, панель фільтрів),
  `--ds-control-height-sm` 2,25rem (рядки панелей інструментів), `--ds-control-height-lg` 3,5rem (вхід).
- На сенсорних екранах текст у полі не менший за 16 px, інакше iOS збільшує сторінку [70].
- Помилка стоїть під полем, над підказкою, і пов'язана з полем (`aria-describedby`); введене не стирається [52, 61].
- Тексту не обрізають трьома крапками там, де він може перенестися; заголовки, назви полів і помилки не обрізають ніколи
  [100]. Обрізання з повним текстом у `title` — лише для однорядкових клітинок, які не можуть рости.
- У рядок стають лише поля, що утворюють одне ціле («від» і «до», дата й номер) [63, 69].

### Вибір дати

- Поле приймає дату, набрану з клавіатури, у порядку день-місяць-рік із крапками, рисками, дефісами чи пробілами; маски
  введення немає [81, 84, 85]. Заповнювач «дд.мм.рррр» показує формат і вміщається повністю.
- Календар відкриває кнопка зі значком біля правого краю поля, а не натискання на саме поле [76, 86]. Кнопка стоїть у
  рамці поля (`ShellAction`), тож не може з неї виїхати.
- Календар — панель верхнього шару (`popover="manual"`), тому відкривається й над модальними вікнами [90, 91, 92]. Його
  місце обчислює скрипт: під полем, вирівняно за лівим краєм; якщо не вміщається праворуч — за правим краєм поля; якщо не
  вміщається знизу — над полем; якщо місця мало з обох боків — висоту обмежено (не менше 200 px), а вміст прокручується
  [75, 76, 79, 93, 94, 95]. До краю вікна лишається щонайменше 8 px.
- Після прокручування сторінки чи зміни розміру вікна календар **переходить за своїм полем**, а не закривається; він
  закривається, коли поле виходить за межі вікна, коли натискають поза ним і за Escape [96, 97].
- Клітинка дня 2,25rem, увесь календар 19,5rem і не ширший за вікно без 1rem, тож уміщається на 320 px [77]. Фокус після відкриття — на вибраному
  дні або на сьогоднішньому; стрілки рухають по днях і тижнях [87].
- Вибір дати не спричиняє інших дій, крім зміни значення [81].
- Мала панель, покладена поруч зі своєю кнопкою стилями (меню реакцій під новиною й коментарем), починається там, де
  кнопка. Біля правого краю вікна її зсуває назад `shiftIntoWindow` (`shared/lib/keepInWindow.ts`): панель лишається
  над кнопкою, до краю вікна — 8 px, а ширша за вікно починається від лівого краю. Так само на телефоні: панель не
  переїжджає до початку рядка, далеко від кнопки, яка її відкрила.
- Ширину вікна для розміщення панелі дає `pageWidth()` (`shared/lib/keepInWindow.ts`), а не `clientWidth` кореня:
  сторінка тримає місце для смуги прокручування (`scrollbar-gutter: stable`), і в Chromium `clientWidth` кореня
  рахує це місце разом зі сторінкою — на 15 px більше, ніж сторінка справді має. Панель, розміщена за такою шириною,
  заходить під смугу прокручування, а панель у потоці сторінки ще й змушує сторінку гортатися вбік.
- Кнопка під відкритою панеллю може зрушити: змінилися реакції перед нею, ширина рядка чи шрифт. Панель тоді
  розміщується заново (залежність від даних і `ResizeObserver` рядка та його елементів), а не лише під час відкриття
  й зміни розміру вікна.
- Панель усередині списку, який гортається (реакції біля повідомлення чату), тримається в межах цього списку, а не
  вікна (`shiftInside`): усе, що виходить за край списку, він обрізає й починає гортатися вбік. Якщо над рядком дій
  немає місця (перше повідомлення на екрані), панель відкривається під ним.

### Значки, кнопки, таблиці

- Значки — Lucide через `Icon`; значок стоїть у рамці свого елемента і не виходить за неї. Значок без напису — лише там,
  де він зрозумілий сам («очистити», «закрити», «календар»), і завжди з `aria-label` та `title` [115].
- У рядку дій не більше двох-трьох кнопок; головна дія сторінки — одна, у заголовку [105, 112].
- Перша колонка таблиці — назва, зрозуміла людині. Числа вирівняно праворуч [111, 114].
- Рядок, який відкриває запис, натискається цілим (рішення власника від 27 грудня 2026 року): вказівник-рука, виділення
  рядка під вказівником і рамка фокуса навколо всього рядка. У клітинках немає посилань: рядок веде в одне місце, а
  назва виглядає як текст, без підкреслення. Під нею лишається справжнє посилання (`GridPrimary`), тож клавіша Tab
  доходить до рядка, Enter його відкриває, читач екрана чує одне посилання з назвою запису, а Ctrl, ⌘, Shift або
  колесо миші відкривають запис у новій вкладці. Натискання на кнопку, прапорець, меню чи межу стовпця в рядку
  належить їм і рядка не відкриває (`followRow` у `shared/lib/rowLink.ts`; власний елемент із обробником позначають
  `data-row-stop`); не відкриває його й натискання, яким закінчили виділяти текст. Рядок, що нікуди не веде, не має
  ні руки, ні виділення.
- Текст клітинки стоїть в один рядок; те, що не вміщається, обрізано трьома крапками. Увесь текст лишається на
  сторінці (для читача екрана) і з'являється в підказці, коли на обрізаний текст навели вказівник або фокус
  (`titleCutText`); клітинка, у якій обрізано рядок її вмісту (ім'я поруч із фото, другий рядок під назвою), показує
  в підказці весь свій текст, хоч де в ній стоїть вказівник. Поки людина нічого не змінювала, ширину стовпців визначає
  вміст: стовпець росте до 22rem (назва запису — до 32rem; інша межа — властивість `width` стовпця), далі текст
  обрізається. Таблиця бере ширину своїх стовпців і ніколи не вужча за рамку (`width: max-content; min-width: 100%`):
  затиснута в рамку, вона забирала б місце в клітинок, що можуть стиснутися (ім'я з фото, позначки), і різала б їх до
  кількох літер, хоча однаково гортається вбік. Перевірка макета (`e2e/support/layout.ts`) вважає обрізаний підпис у
  клітинці таблиці приміткою, а не помилкою.
- Ширину кожного стовпця можна змінити: на правій межі заголовка стоїть ручка (`role="separator"`,
  `aria-orientation="vertical"`, `aria-valuenow`). Її тягнуть мишею або пальцем (`touch-action: none` лише на ручці,
  тож рух пальцем по решті таблиці й далі гортає її вбік), з клавіатури ширину змінюють стрілки ліворуч і праворуч,
  Home звужує стовпець до найменшого (5.5rem), а подвійне натискання або Enter підбирає ширину за вмістом. Ціль ручки —
  24 px, на сенсорному екрані 44 px. Натискання на ручку ніколи не впорядковує список. Від першої зміни таблиця має
  задані ширини (`table-layout: fixed`); ширша за рамку таблиця гортається у власній рамці. Вибрані ширини живуть у
  пам'яті сторінки до її перезавантаження або виходу (`shared/lib/columnWidths.ts`), окремо для кожної таблиці; у
  сховище браузера нічого не пишеться.
- Таблиця списку (`DataGrid`) — таблиця за будь-якої ширини, від 320 px: рядки не стають картками, а списку
  «Сортувати» немає (рішення власника від 27 грудня 2026 року; до нього таблицю міряли й за браку місця показували
  картками). Таблиця, ширша за своє місце, гортається вбік у власній рамці — пальцем, колесом або клавішами зі
  стрілками, — а сторінка лишається на місці (`overflow-x: auto`, `overscroll-behavior-x: contain`) [44, 117].
- Край рамки, за яким є ще колонки, має тінь; тінь зникає, коли таблицю догорнуто до цього краю. Поки таблиця ширша
  за рамку, рамка приймає фокус клавіатури й має назву таблиці (`tabindex="0"`, `role="region"`), інакше людина без
  миші не дісталася б останніх колонок [117]. Коли таблиця вміщається, рамка фокуса не приймає. Стежить за цим
  `watchScrollEdges` (`shared/lib/scrollEdges.ts`) поза React: він міряє рамку, коли змінюється її ширина, сама
  таблиця або її прокручування.
- У контейнері від 40rem перша колонка (назва запису) і колонка з кнопками рядка стоять на місці, а решта гортається
  під ними. У вужчому контейнері гортається вся таблиця: закріплена колонка забирала б більше половини екрана
  телефона. Назва запису тримає ширину щонайменше 15rem, але не більше 62 % контейнера, тож на 320 px поруч із нею
  видно початок наступної колонки.
- Заголовок кожної колонки — кнопка, що впорядковує список: перше натискання за зростанням, друге за спаданням; порядок
  названо в `aria-sort`. Без порядку лишається тільки колонка з кнопками. На сенсорному екрані кнопка заголовка має область
  натискання 44 px, а рядок, що відкриває запис, — усю свою висоту.
- Кожен список рядків поділено на сторінки: 10 рядків спочатку, на вибір 10, 20, 50 або 100. Список, який сервер віддає
  цілим, таблиця впорядковує й ділить сама; у вікні замість вибору розміру стоять дві стрілки.
- Реєстр документів на вкладці «Очікують на мене» має вісім колонок і просить близько 62rem. Поруч із розгорнутим меню
  на 1280 і 1366 px він гортається вбік під закріпленою назвою документа; зі згорнутим меню й від 1440 px вміщається
  цілим.
- Назву файлу показують повністю: за назвою файл вибирають. У повідомленні чату вона переноситься на наступні рядки й
  не обрізається: розширення стоїть у кінці назви, і обмеження в три рядки на 320 px ховало саме його. Трикрапка в один
  рядок лишається тільки в малій плашці файлу, ще не надісланого; повна назва там є в підказці.
- У таблиці ім'я людини тримає ширину найдовшого слова й посередині не переноситься: бракує місця — таблиця
  гортається вбік.
- Вкладені відповіді під новиною зсуваються праворуч лише до третього рівня на вузькому екрані. Обговорення, відкрите
  в широкому вікні, зберігає шість рівнів, коли вікно звужується (телефон повернули вертикально: гілки, які людина
  читає, не перегруповуються), тому від четвертого рівня відповідь стоїть під тією, на яку відповідає, без власної
  лінії: кожен рівень забирав би ще 2,5rem і виштовхував сторінку вбік.
- Рядок вкладок, ширший за екран, гортається вбік, а поточну вкладку видно одразу. Край, за яким є ще вкладки, тьмяніє
  (`Tabs`): без цього ніщо не каже, що рядок продовжується.

## Що було зламано і чому

1. **Кнопка календаря, значки в полях і відступи «з'їжджали» залежно від того, які сторінки відкривали раніше.** Причина —
   `composes: клас from "інший.module.css"`. Збирач кладе повну копію того файлу в таблицю стилів кожної частини
   застосунку, яка його так використовує. Стилі сторінок завантажуються частинами й лишаються в порядку надходження. Копія,
   що прийшла з пізнішою сторінкою, стає після власних правил компонента і перекриває їх: `.ink { position: relative }`
   перекривало `position: absolute` кнопки календаря, копії `layout.module.css` — відступи сторінок. У збірці було 12 таких
   місць. У режимі розробки й після прямого відкриття сторінки цього не видно — лише після переходів
   усередині застосунку у виробничій збірці.
2. **Значки й кнопки лежали поверх полів** (`position: absolute` із відступом у полі). Коли їхнє правило програвало
   іншому, вони опинялися під полем або ліворуч від нього.
3. **Рядки фільтрів були зібрані на кожній сторінці по-своєму**: до дев'яти елементів різної висоти в одному рядку з
   переносами, без груп; дати стояли поруч із пошуком.
4. **Заповнювачі несли зміст** («Людина в маршруті: прізвище», «Контрагент: назва або код ЄДРПОУ») і на телефоні
   обрізалися: на 320 px поле лишало 119–150 px, а текст потребував 220–280 px.
5. **Сторінки з таблицями на 2560 px** займали 96rem посередині, решта вікна лишалася порожньою.
6. **Таблиця, ширша за своє місце, ховала останні колонки під кнопкою дії.** Кнопка рядка лишалася на видноті, а
   таблиця гортала під нею вбік: у реєстрі документів на 1280 px із розгорнутим меню колонку «Створено» не було видно,
   а ім'я автора обрізалося. Видно це лише з даними: колонка з кнопкою з'являється, коли документ чекає на людину.
7. **Меню реакцій виходило за вікно, а назви файлів у чаті обрізалися.** Меню починалося від лівого краю своєї кнопки
   й мало десять значків у рядок: під коментарем у правій частині сторінки на 1280 px чотири останні реакції
   опинялися за краєм вікна, а на телефоні меню стояло біля початку рядка, за 90 px від кнопки. Назва вкладеного
   файлу мала один рядок із трикрапкою: на 320 px від «Проєкт відповіді на лист.docx» лишалося 91 px із 235. Обидва
   видно лише в наповненому кабінеті: коли під новиною вже є реакції й коментарі, а в чатах — файли.
8. **Реакції біля повідомлення чату виходили за край списку повідомлень**, а список через це гортався вбік: панель
   починалася від рядка дій праворуч від повідомлення, і біля повідомлення на всю ширину їй бракувало 9–12 px.
9. **Обговорення новини виштовхувало сторінку вбік після звуження вікна**: кількість рівнів відповідей визначається
   один раз, коли обговорення відкривають, а шість рівнів на 320 px потребують 428 px.
10. **Панелі рахували вікно на 15 px ширшим, ніж сторінка**: меню реакцій, список `Select` і календар `DatePicker`
    брали ширину з `clientWidth` кореня, який разом зі сторінкою рахує місце смуги прокручування. Зсунуте до краю
    меню реакцій закінчувалося за 7 px під смугою, і сторінка починала гортатися вбік; список і календар біля правого
    краю ховали під смугою свої останні 7 px. Обхід мав ту саму помилку у своїй перевірці, тому не бачив переповнення
    до 15 px; тепер і він міряє справжню ширину сторінки.
11. **Ім'я людини виходило за картку списку на 320 px**: у картці доручення значення «Відповідальний» вужче за слово
    «Володимирівна», а ім'я переносилося лише між словами. Сторінка ставала ширшою за вікно на 2,5 px — знайшла це
    вже точніша перевірка обходу.

## Як це тримається

- `scripts/check-styles.mjs` (остання дія `pnpm build`) зупиняє збірку, якщо те саме правило є у двох таблицях стилів.
- `src/test/architecture.test.ts` забороняє `composes … from` у модулях CSS.
- `e2e/layout.spec.ts` обходить кожну сторінку за кожної ролі на ширинах 320–2560 px, відкриває фільтри, списки, календарі
  й вікна і перевіряє вимірюванням: сторінка не прокручується вбік, елемент не виходить за свій контейнер і за вікно,
  заповнювач і значення вміщаються, значок і напис стоять у рамці свого елемента, кнопка в полі стоїть у полі, спливна
  панель — у вікні й біля того, що її відкрило. Як запускати — `src/ODC.Client/CLAUDE.md`, «End-to-end tests».
- Обхід переходить між сторінками так само, як посилання застосунку, і чекає, доки попередня сторінка зникне: на
  завантаженій машині скрипт і дані наступної надходять за секунди, і без цього попередню сторінку було виміряно під
  назвою наступної.
- Вікна, які відкриває звичайна кнопка сторінки («Продовжити строк», «Повернути заявнику», «Дати доручення»), обхід
  вимірює на ширинах `LAYOUT_PRESS_WIDTHS`: натискає кожну кнопку вмісту сторінки, вимірює вікно, запитання чи
  сповіщення, яке вона відкрила, відкриває в ньому списки й календарі та закриває його. У формі з полем файлу він
  спершу обирає файл (текст листа з реквізитами або зображення) і вимірює сторінку з пропозиціями з файлу. Щоб
  натискання нічого не створило, не надіслало й не видалило, кожну зміну, яку сторінка просить у сервера, обхід
  затримує і відповідає на неї 503; після цього сторінку завантажує заново. `LAYOUT_EXTRA_ROUTES` додає картки в
  станах, яких перша знайдена картка не має (звернення кожного статусу, документ із блоком «Перевірка»).
