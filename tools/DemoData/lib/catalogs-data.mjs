// The documents' catalogs of the demo organizations as data: types with their fields, letterheads, templates.

/** A field of a type. */
const field = kind => (key, label, isRequired = false, more = {}) => ({ key, label, kind, isRequired, maxLength: null, options: [], ...more });
const text = field('Text');
const multiline = field('Multiline');
const number = field('Number');
const date = field('Date');
const flag = field('Flag');

/** A field with a list of values. */
const choice = (key, label, options, isRequired = false) => field('Choice')(key, label, isRequired, { options });

/** What a letterhead prints of a document. */
const print = (letterhead, shown = {}) => ({
    letterhead,
    kindName: null,
    place: null,
    hasRegistration: true,
    hasHeading: true,
    hasAddressee: false,
    hasReference: false,
    hasSignature: true,
    hasExecutor: false,
    ...shown,
});

/**
 * The organizations' own types. `route` names the shared route offered by default, `letterhead` what the type prints on.
 * The own numbers end in a suffix: the journals' indexes begin with their code, so the two never read the same.
 */
export const documentTypes = {
    ORG: [
        {
            code: 'PROCUREMENT-REQUEST',
            name: 'Заявка на закупівлю',
            description: 'Потреба підрозділу в товарах, роботах або послугах: що, навіщо, на яку суму та до якої дати.',
            sortOrder: 121,
            numberTemplate: '{yyyy}/{n}-ЗК',
            hasOwnNumbers: true,
            route: 'Закупівля: погодження за сумою',
            fields: [
                text('subject', 'Предмет закупівлі', true, { maxLength: 200 }),
                choice('category', 'Категорія', ['Товари', 'Роботи', 'Послуги', 'Програмне забезпечення'], true),
                number('amount', 'Очікувана вартість, грн', true),
                date('needed_by', 'Потрібно до'),
                flag('urgent', 'Термінова потреба'),
                multiline('justification', 'Обґрунтування', false, { maxLength: 2000 }),
            ],
        },
        {
            code: 'EXPENSE-REPORT',
            name: 'Авансовий звіт',
            description: 'Звіт працівника про використання коштів, виданих під звіт.',
            sortOrder: 122,
            numberTemplate: '{yy}/{n}-АЗ',
            hasOwnNumbers: true,
            route: 'Авансовий звіт',
            fields: [
                text('purpose', 'Призначення авансу', true),
                number('advance', 'Отримано, грн'),
                number('spent', 'Витрачено, грн', true),
                date('period_from', 'Початок періоду'),
                date('period_to', 'Кінець періоду'),
                flag('has_receipts', 'Підтвердні документи додано'),
            ],
        },
        {
            code: 'TECHNICAL-TASK',
            name: 'Технічне завдання',
            description: 'Вимоги до розробки, впровадження або доопрацювання системи.',
            sortOrder: 123,
            route: 'Технічне завдання на розробку',
            fields: [
                text('project', 'Проєкт', true),
                text('version', 'Версія документа', false, { maxLength: 20 }),
                choice('priority', 'Пріоритет', ['Низький', 'Звичайний', 'Високий', 'Критичний']),
                date('deadline', 'Термін виконання'),
                number('effort', 'Оцінка трудовитрат, годин'),
                multiline('scope', 'Обсяг робіт'),
            ],
        },
        {
            code: 'ACCESS-REQUEST',
            name: 'Заявка на доступ до інформаційних систем',
            description: 'Надання, зміна або припинення доступу працівника до системи.',
            sortOrder: 124,
            numberTemplate: '{yyyy}-{mm}/{n}-ДС',
            hasOwnNumbers: true,
            route: 'Доступ до інформаційних систем',
            fields: [
                text('employee', 'Кому надається доступ', true),
                choice('system', 'Система', ['Бухгалтерська система', 'Сховище файлів', 'Система обліку заявок', 'Середовище розробки', 'Корпоративна пошта'], true),
                choice('level', 'Рівень доступу', ['Перегляд', 'Редагування', 'Адміністрування'], true),
                date('valid_until', 'Доступ до'),
                flag('remote', 'Віддалене підключення'),
            ],
        },
        {
            code: 'SUPPLY-CONTRACT',
            name: 'Договір постачання',
            description: 'Договір на постачання товарів. Реєстраційний індекс надається під час реєстрації.',
            sortOrder: 125,
            numberedAt: 'OnRegistration',
            isContract: true,
            route: 'Договір постачання: погодження за сумою',
            fields: [
                text('goods', 'Предмет постачання', true),
                choice('payment', 'Умови оплати', ['Передоплата 100 %', 'Передоплата 50 %', 'Після постачання', 'Частинами за графіком']),
                number('delivery_days', 'Строк постачання, днів'),
                flag('framework', 'Рамковий договір'),
            ],
        },
        {
            code: 'SERVICE-AGREEMENT',
            name: 'Договір про надання послуг',
            description: 'Договір із виконавцем або замовником послуг.',
            sortOrder: 126,
            numberTemplate: '{yy}/{n}-{unit}-ДП',
            hasOwnNumbers: true,
            isContract: true,
            route: 'Договір про надання послуг',
            fields: [
                text('service', 'Вид послуг', true),
                choice('payment', 'Порядок розрахунків', ['Щомісяця', 'Щокварталу', 'Одноразово', 'За актами']),
                multiline('acceptance', 'Порядок приймання послуг'),
            ],
        },
        {
            code: 'OFFICIAL-LETTER',
            name: 'Вихідний лист на бланку',
            description: 'Лист до іншої організації на бланку для листів. Індекс надається під час реєстрації.',
            sortOrder: 127,
            numberedAt: 'OnRegistration',
            route: 'Вихідний лист',
            print: print('Бланк листа', { hasAddressee: true, hasReference: true, hasExecutor: true }),
            fields: [
                multiline('addressee', 'Адресат', false, { maxLength: 500 }),
                text('reference_number', 'На № (вхідний номер кореспондента)', false, { maxLength: 60 }),
                date('reference_date', 'Дата листа кореспондента'),
                text('executor_phone', 'Телефон виконавця', false, { maxLength: 40 }),
                choice('delivery', 'Спосіб надсилання', ['Електронна пошта', 'Поштою', 'Кур\'єром']),
            ],
        },
        {
            code: 'MEETING-MINUTES',
            name: 'Протокол виробничої наради',
            description: 'Хід і рішення оперативної або виробничої наради.',
            sortOrder: 128,
            numberTemplate: '{yyyy}/{n}-ПН',
            hasOwnNumbers: true,
            route: 'Протокол наради: ознайомлення учасників',
            print: print('Загальний бланк', { kindName: 'ПРОТОКОЛ НАРАДИ', place: 'м. Київ' }),
            fields: [
                date('meeting_date', 'Дата наради', true),
                text('chair', 'Головував'),
                text('secretary', 'Секретар'),
                number('attended', 'Кількість присутніх'),
                multiline('agenda', 'Порядок денний'),
            ],
        },
        {
            code: 'FACILITY-ORDER',
            name: 'Наказ з адміністративно-господарських питань',
            description: 'Утримання приміщень, транспорт, пропускний режим, матеріальна відповідальність.',
            sortOrder: 129,
            numberTemplate: '{yyyy}/{n}-аг',
            hasOwnNumbers: true,
            route: 'Наказ по організації',
            print: print('Бланк наказу', { place: 'м. Київ' }),
            fields: [
                choice('area', 'Напрям', ['Приміщення', 'Транспорт', 'Охорона праці', 'Пропускний режим', 'Матеріальні цінності'], true),
                date('effective_date', 'Набирає чинності'),
                text('responsible', 'Відповідальна особа'),
            ],
        },
        {
            code: 'POWER-OF-ATTORNEY',
            name: 'Довіреність',
            description: 'Повноваження представляти організацію.',
            sortOrder: 130,
            numberTemplate: '{yyyy}/{n}-ДВ',
            hasOwnNumbers: true,
            print: print('Загальний бланк', { kindName: 'ДОВІРЕНІСТЬ', place: 'м. Київ' }),
            fields: [
                text('representative', 'Представник', true),
                date('valid_until', 'Діє до', true),
                flag('substitution', 'З правом передоручення'),
                multiline('powers', 'Повноваження'),
            ],
        },
        {
            code: 'ACCEPTANCE-ACT',
            name: 'Акт приймання-передачі',
            description: 'Передавання майна, документів або результатів робіт.',
            sortOrder: 131,
            fields: [
                text('object', 'Що передається', true),
                number('quantity', 'Кількість'),
                number('cost', 'Вартість, грн'),
                date('handover_date', 'Дата передачі'),
                choice('condition', 'Стан', ['Новий', 'Задовільний', 'Потребує ремонту']),
            ],
        },
        {
            code: 'TELEPHONE-MESSAGE',
            name: 'Телефонограма',
            description: 'Більше не використовується: термінові повідомлення надсилають у чаті.',
            sortOrder: 901,
            isActive: false,
            fields: [text('received_from', 'Хто передав'), text('received_by', 'Хто прийняв')],
        },
        {
            code: 'PASS-REQUEST',
            name: 'Заявка на перепустку (стара форма)',
            description: 'Замінено електронною системою пропуску.',
            sortOrder: 902,
            isActive: false,
            fields: [text('visitor', 'Відвідувач'), date('visit_date', 'Дата візиту')],
        },
    ],
    FUND: [
        {
            code: 'GRANT-APPLICATION',
            name: 'Заявка на грант',
            description: 'Проєктна пропозиція до донора або грантової програми.',
            sortOrder: 121,
            numberTemplate: '{yyyy}/{n}-ГР',
            hasOwnNumbers: true,
            route: 'Заявка на грант: погодження за сумою',
            fields: [
                text('project', 'Назва проєкту', true),
                text('donor', 'Донор або програма', true),
                number('amount', 'Запитувана сума, грн', true),
                date('submission_date', 'Кінцевий термін подання'),
                choice('direction', 'Напрям', ['Освіта', 'Медична допомога', 'Соціальна підтримка', 'Відновлення житла'], true),
                multiline('summary', 'Стислий опис'),
            ],
        },
        {
            code: 'DONATION-AGREEMENT',
            name: 'Договір пожертви',
            description: 'Договір із благодійником про грошову або майнову пожертву.',
            sortOrder: 122,
            numberedAt: 'OnRegistration',
            isContract: true,
            route: 'Договір пожертви',
            fields: [
                choice('kind', 'Вид пожертви', ['Грошова', 'Майнова', 'Послуги'], true),
                text('purpose', 'Цільове призначення'),
                flag('anonymous', 'Благодійник просить не розголошувати'),
            ],
        },
        {
            code: 'AID-REPORT',
            name: 'Звіт про використання благодійної допомоги',
            description: 'Скільки допомоги отримано, кому передано й що залишилося.',
            sortOrder: 123,
            route: 'Звіт фонду',
            print: print('Загальний бланк фонду', { place: 'м. Львів' }),
            fields: [
                date('period_from', 'Початок періоду', true),
                date('period_to', 'Кінець періоду', true),
                number('received', 'Отримано, грн'),
                number('used', 'Використано, грн'),
                number('beneficiaries', 'Кількість отримувачів'),
            ],
        },
        {
            code: 'VOLUNTEER-AGREEMENT',
            name: 'Угода з волонтером',
            description: 'Умови волонтерської діяльності та відшкодування витрат.',
            sortOrder: 124,
            numberTemplate: '{yy}/{n}-ВЛ',
            hasOwnNumbers: true,
            fields: [
                text('volunteer', 'Волонтер', true),
                date('valid_until', 'Діє до'),
                flag('expenses', 'Відшкодування витрат'),
            ],
        },
        {
            code: 'VOLUNTEER-FORM',
            name: 'Анкета волонтера (паперова)',
            description: 'Замінено онлайн-формою.',
            sortOrder: 901,
            isActive: false,
            fields: [text('volunteer', 'Волонтер')],
        },
    ],
    NORD: [
        {
            code: 'SHIPMENT-REQUEST',
            name: 'Заявка на відвантаження',
            description: 'Відвантаження товару зі складу покупцеві.',
            sortOrder: 121,
            numberTemplate: '{yyyy}-{mm}/{n}-ВВ',
            hasOwnNumbers: true,
            route: 'Відвантаження товару',
            fields: [
                text('customer', 'Покупець', true),
                number('amount', 'Сума відвантаження, грн', true),
                date('ship_on', 'Дата відвантаження', true),
                choice('transport', 'Транспорт', ['Самовивіз', 'Транспорт товариства', 'Перевізник']),
                flag('deferred', 'Відтермінування оплати'),
            ],
        },
        {
            code: 'SALE-CONTRACT',
            name: 'Договір поставки',
            description: 'Договір із покупцем або постачальником товару.',
            sortOrder: 122,
            numberedAt: 'OnRegistration',
            isContract: true,
            route: 'Договір поставки',
            fields: [
                choice('side', 'Товариство виступає', ['Постачальник', 'Покупець'], true),
                number('credit_days', 'Відтермінування оплати, днів'),
                text('delivery_terms', 'Умови поставки'),
            ],
        },
        {
            code: 'CLAIM',
            name: 'Рекламація',
            description: 'Претензія щодо якості або кількості товару.',
            sortOrder: 123,
            route: 'Розгляд рекламації',
            fields: [
                text('counterparty', 'Контрагент', true),
                choice('reason', 'Причина', ['Пошкодження', 'Нестача', 'Невідповідність якості', 'Порушення строку'], true),
                date('delivered_on', 'Дата поставки'),
                number('loss', 'Сума збитку, грн'),
                multiline('details', 'Обставини'),
            ],
        },
        {
            code: 'RECONCILIATION-ACT',
            name: 'Акт звіряння розрахунків',
            description: 'Звіряння взаємних розрахунків за період.',
            sortOrder: 124,
            numberTemplate: '{yyyy}/{n}-ЗВ',
            hasOwnNumbers: true,
            print: print('Загальний бланк товариства', { kindName: 'АКТ ЗВІРЯННЯ', place: 'м. Чернігів' }),
            fields: [
                text('counterparty', 'Контрагент', true),
                date('as_of', 'Станом на', true),
                number('balance', 'Сальдо, грн'),
            ],
        },
        {
            code: 'OFFER-OLD',
            name: 'Комерційна пропозиція (стара форма)',
            description: 'Пропозиції надсилають листом на бланку.',
            sortOrder: 901,
            isActive: false,
            fields: [text('customer', 'Покупець')],
        },
    ],
};

/** What the built-in types offer by default, by their codes; `pack` — the types of a pack that get a route here. */
export const defaultRoutes = {
    ORG: {
        ORDER: 'Наказ по організації',
        DIRECTIVE: 'Наказ по організації',
        MEMO: 'Службова записка керівництву',
        LETTER: 'Вихідний лист',
        REGULATION: 'Положення та інструкції',
        'HR-HIRE': 'Кадровий наказ організації',
        'HR-DISMISSAL': 'Кадровий наказ організації',
        'HR-TRANSFER': 'Кадровий наказ організації',
        'HR-LEAVE': 'Кадровий наказ організації',
        'HR-TRIP': 'Кадровий наказ організації',
        'HR-INCENTIVE': 'Кадровий наказ організації',
        'HR-LEAVE-REQUEST': 'Заява працівника',
    },
    FUND: { ORDER: 'Рішення правління' },
    NORD: { ORDER: 'Наказ по товариству' },
};

/** The letterheads. The addresses, phones and sites are made up. */
export const letterheads = {
    ORG: [
        { name: 'Загальний бланк', kind: 'General', layout: 'Centered' },
        {
            name: 'Бланк листа',
            kind: 'Letter',
            layout: 'Centered',
            address: 'вул. Кабінетна, 1, м. Київ, 00001',
            phone: '+380 44 000-10-10',
            email: 'office@odc.local',
            website: 'odc.local',
        },
        {
            name: 'Бланк листа Львівської філії',
            kind: 'Letter',
            layout: 'Cornered',
            unit: 'Львівська філія',
            address: 'вул. Паперова, 12, м. Львів, 00002',
            phone: '+380 32 000-20-20',
            email: 'lviv@odc.local',
        },
        { name: 'Бланк наказу', kind: 'Specific', layout: 'Centered', kindName: 'НАКАЗ' },
        { name: 'Бланк структурного підрозділу', kind: 'General', layout: 'Cornered', usesDocumentUnit: true },
        { name: 'Бланк розпорядження (до 2026 року)', kind: 'Specific', layout: 'Centered', kindName: 'РОЗПОРЯДЖЕННЯ', isActive: false },
    ],
    FUND: [
        { name: 'Загальний бланк фонду', kind: 'General', layout: 'Centered' },
        {
            name: 'Бланк листа фонду',
            kind: 'Letter',
            layout: 'Centered',
            address: 'вул. Доброчинна, 7, м. Львів, 00003',
            phone: '+380 32 000-30-30',
            email: 'fund@odc.local',
        },
    ],
    NORD: [
        { name: 'Загальний бланк товариства', kind: 'General', layout: 'Centered' },
        {
            name: 'Бланк листа товариства',
            kind: 'Letter',
            layout: 'Cornered',
            address: 'вул. Складська, 24, м. Чернігів, 00004',
            phone: '+380 46 200-00-00',
            email: 'nord@odc.local',
        },
    ],
};

/** The .docx templates: the type by its code, the heading and the paragraphs with their places to fill in. */
export const templates = {
    ORG: [
        {
            type: 'MEMO',
            name: 'Службова записка',
            title: 'СЛУЖБОВА ЗАПИСКА',
            paragraphs: ['{{date_long}} № {{number}}', '{{unit}}', 'Про: {{title}}', 'Прошу розглянути питання, викладене в цій записці, та ухвалити рішення.', '{{author_position}} {{author_name}}'],
        },
        {
            type: 'APPLICATION',
            name: 'Заява довільної форми',
            title: 'ЗАЯВА',
            paragraphs: ['{{organization}}', '{{author_position}} {{author_name}}', '{{title}}', 'Прошу задовольнити мою заяву.', '{{date}}'],
        },
        {
            type: 'PROCUREMENT-REQUEST',
            name: 'Заявка на закупівлю',
            title: 'ЗАЯВКА НА ЗАКУПІВЛЮ № {{number}}',
            paragraphs: ['Підрозділ-замовник: {{unit}}', 'Предмет закупівлі: {{subject}}', 'Категорія: {{category}}', 'Очікувана вартість: {{amount}} грн', 'Потрібно до: {{needed_by}}', 'Обґрунтування: {{justification}}', 'Замовник: {{author_position}} {{author_name}}', 'Погоджує: {{signer1_position}} {{signer1_name}}'],
        },
        {
            type: 'PROCUREMENT-REQUEST',
            name: 'Заявка на закупівлю програмного забезпечення',
            title: 'ЗАЯВКА НА ЗАКУПІВЛЮ ПРОГРАМНОГО ЗАБЕЗПЕЧЕННЯ',
            paragraphs: ['№ {{number}} від {{date}}', 'Програмний продукт: {{subject}}', 'Вартість ліцензій: {{amount}} грн', 'Для чого потрібно: {{justification}}', 'Департамент інформаційних технологій перевіряє сумісність із наявними системами.', '{{author_position}} {{author_name}}'],
        },
        {
            type: 'EXPENSE-REPORT',
            name: 'Авансовий звіт',
            title: 'АВАНСОВИЙ ЗВІТ № {{number}}',
            paragraphs: ['{{organization}}, {{unit}}', 'Підзвітна особа: {{author_name}}, {{author_position}}', 'Призначення авансу: {{purpose}}', 'Період: {{period_from}} – {{period_to}}', 'Отримано: {{advance}} грн, витрачено: {{spent}} грн', '{{date_long}}'],
        },
        {
            type: 'ACCESS-REQUEST',
            name: 'Заявка на доступ',
            title: 'ЗАЯВКА НА ДОСТУП ДО ІНФОРМАЦІЙНОЇ СИСТЕМИ',
            paragraphs: ['№ {{number}} від {{date}}', 'Працівник: {{employee}}', 'Система: {{system}}', 'Рівень доступу: {{level}}', 'Доступ до: {{valid_until}}', 'Працівник зобов\'язується не передавати свої облікові дані іншим особам.', '{{author_position}} {{author_name}}'],
        },
        {
            type: 'SERVICE-AGREEMENT',
            name: 'Договір про надання послуг',
            title: 'ДОГОВІР ПРО НАДАННЯ ПОСЛУГ № {{number}}',
            paragraphs: ['{{date_long}}', '{{organization}}, в особі {{signer1_position}} {{signer1_name}}, з однієї сторони, та Виконавець, з іншої сторони, уклали цей договір.', '1. Виконавець зобов\'язується надати послуги: {{service}}, а Замовник — прийняти й оплатити їх.', '2. Порядок розрахунків: {{payment}}.', '3. Порядок приймання послуг: {{acceptance}}', '4. Сторони відповідають за порушення умов договору згідно з чинним законодавством.'],
        },
        {
            type: 'POWER-OF-ATTORNEY',
            name: 'Довіреність на представництво',
            title: 'ДОВІРЕНІСТЬ № {{number}}',
            paragraphs: ['{{date_long}}', '{{organization}} уповноважує {{representative}} представляти її інтереси.', 'Повноваження: {{powers}}', 'Довіреність діє до {{valid_until}}.', '{{signer1_position}} {{signer1_name}}'],
        },
        {
            type: 'ACCEPTANCE-ACT',
            name: 'Акт приймання-передачі майна',
            title: 'АКТ ПРИЙМАННЯ-ПЕРЕДАЧІ № {{number}}',
            paragraphs: ['{{handover_date}}', 'Передається: {{object}}, кількість: {{quantity}}, вартість: {{cost}} грн.', 'Стан: {{condition}}.', 'Передав: {{signer1_position}} {{signer1_name}}', 'Прийняв: {{signer2_position}} {{signer2_name}}'],
        },
        {
            type: 'HR-LEAVE-REQUEST',
            name: 'Заява про відпустку',
            title: 'ЗАЯВА',
            paragraphs: ['Прошу надати мені, {{employee}}, відпустку ({{leave_kind}}) з {{from}} до {{to}}.', '{{date_long}}', '{{author_position}} {{author_name}}'],
        },
        {
            type: 'HR-TRIP',
            name: 'Наказ про відрядження',
            title: 'НАКАЗ № {{number}}',
            paragraphs: ['{{date_long}}', 'НАКАЗУЮ:', '1. Відрядити {{employee}} до: {{destination}} з {{from}} до {{to}}.', '2. Мета відрядження: {{purpose}}', '3. Бухгалтерії відшкодувати витрати за підтвердними документами.', '{{signer1_position}} {{signer1_name}}'],
        },
        {
            type: 'ACCEPTANCE-ACT',
            name: 'Акт приймання-передачі (стара редакція)',
            title: 'АКТ',
            paragraphs: ['{{object}} передано {{handover_date}}.', '{{author_name}}'],
            isActive: false,
        },
    ],
    FUND: [
        {
            type: 'GRANT-APPLICATION',
            name: 'Заявка на грант',
            title: 'ПРОЄКТНА ПРОПОЗИЦІЯ «{{project}}»',
            paragraphs: ['Заявник: {{organization}}', 'Донор: {{donor}}', 'Напрям: {{direction}}', 'Запитувана сума: {{amount}} грн', 'Стислий опис: {{summary}}', 'Контактна особа: {{author_name}}, {{author_position}}'],
        },
        {
            type: 'DONATION-AGREEMENT',
            name: 'Договір пожертви',
            title: 'ДОГОВІР ПОЖЕРТВИ',
            paragraphs: ['{{date_long}}', '{{organization}}, далі — Фонд, приймає від Благодійника пожертву ({{kind}}).', 'Цільове призначення: {{purpose}}', 'Фонд звітує про використання пожертви на вимогу Благодійника.', '{{signer1_position}} {{signer1_name}}'],
        },
        {
            type: 'VOLUNTEER-AGREEMENT',
            name: 'Угода з волонтером',
            title: 'УГОДА ПРО ВОЛОНТЕРСЬКУ ДІЯЛЬНІСТЬ № {{number}}',
            paragraphs: ['{{organization}} та волонтер {{volunteer}} домовилися про безоплатну волонтерську діяльність.', 'Угода діє до {{valid_until}}.', '{{date_long}}'],
        },
    ],
    NORD: [
        {
            type: 'SHIPMENT-REQUEST',
            name: 'Заявка на відвантаження',
            title: 'ЗАЯВКА НА ВІДВАНТАЖЕННЯ № {{number}}',
            paragraphs: ['Покупець: {{customer}}', 'Сума: {{amount}} грн', 'Дата відвантаження: {{ship_on}}', 'Транспорт: {{transport}}', 'Менеджер: {{author_name}}'],
        },
        {
            type: 'SALE-CONTRACT',
            name: 'Договір поставки',
            title: 'ДОГОВІР ПОСТАВКИ',
            paragraphs: ['{{date_long}}', '{{organization}} та Контрагент уклали договір про поставку товару.', 'Умови поставки: {{delivery_terms}}', 'Відтермінування оплати: {{credit_days}} днів.', '{{signer1_position}} {{signer1_name}}'],
        },
        {
            type: 'RECONCILIATION-ACT',
            name: 'Акт звіряння',
            title: 'АКТ ЗВІРЯННЯ РОЗРАХУНКІВ № {{number}}',
            paragraphs: ['Сторони звірили взаємні розрахунки станом на {{as_of}}.', 'Контрагент: {{counterparty}}', 'Сальдо: {{balance}} грн.', '{{signer1_position}} {{signer1_name}}'],
        },
    ],
};
