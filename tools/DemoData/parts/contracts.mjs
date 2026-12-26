// Counterparties (typed in one by one and imported from a workbook), contracts with their cards in every state,
// supplements, acts and protocols of disagreements linked to them, other documents that name a counterparty.
import { at, inTurn } from '../lib/documents-core.mjs';
import { act, createDraft, finish, submit } from '../lib/documents.mjs';
import { form } from '../lib/files.mjs';
import {
    addDays, companyCode, day, draftWithCounterparties, keepersOf, madeUpAddress, madeUpPerson, madeUpPhone, peopleOf, plan, spread, taxNumber, written, xlsx,
} from '../lib/records-data.mjs';

/** @typedef {import('../lib/world.mjs').World} World */

/** What each organization gets at scale 1. */
const volumes = {
    ORG: { counterparties: 70, contracts: 60, others: 18, firstCode: 0 },
    FUND: { counterparties: 22, contracts: 12, others: 5, firstCode: 200 },
    NORD: { counterparties: 26, contracts: 16, others: 5, firstCode: 400 },
};

/** The units whose people prepare contracts. */
const authorUnits = ['PROC', 'LEGAL', 'ADMIN', 'IT', 'FLEET', 'SALES', 'KYIV-SALES', 'ODESA-SALES', 'FUND-PROJ', 'FUND-FIN', 'NORD-LEGAL', 'NORD-SALES', 'NORD-WH'];

/** The units whose heads look a contract through before the management does. */
const reviewUnits = ['LEGAL', 'FIN', 'ACC', 'PROC', 'FUND-FIN', 'FUND-PROJ', 'NORD-LEGAL', 'NORD-ACC'];

const companyNames = [
    'Світанкова долина', 'Дубовий міст', 'Сьоме вітрило', 'Кленова пристань', 'Бурштиновий шлях', 'Три джерела', 'Срібний ковш', 'Північна брама',
    'Папірусний двір', 'Мережа Плюс Зразок', 'Чистий берег', 'Теплий контур', 'Вузол зв\'язку', 'Зелена хвиля', 'Легкий старт', 'Крок і лінія',
    'Гончарне коло', 'Калинова мрія', 'Рівний кут', 'Ясна справа', 'Синій лелека', 'Два береги', 'Млинове колесо', 'Горіховий гай',
    'Точний розмір', 'Весняний ярмарок', 'Кам\'яна ніша', 'Швидкий віз', 'Біла вежа', 'Полум\'яний клен', 'Відкритий простір', 'Надійний дах',
    'Осіння рілля', 'Лісова майстерня', 'Скляний ліхтар', 'Добрий сусід', 'Веселкова нитка', 'Глибокий колодязь', 'Мідний дзвін', 'Перший трамвай',
];
const companyForms = [
    ['Товариство з обмеженою відповідальністю', 'ТОВ'],
    ['Товариство з обмеженою відповідальністю', 'ТОВ'],
    ['Приватне підприємство', 'ПП'],
    ['Приватне акціонерне товариство', 'ПрАТ'],
    ['Товариство з додатковою відповідальністю', 'ТДВ'],
];
const publicBodies = [
    ['Зразкова міська рада', 'Зразкова МР'],
    ['Вишнедолинська селищна рада', 'Вишнедолинська СР'],
    ['Комунальне підприємство «Зразковводоканал»', 'КП «Зразковводоканал»'],
    ['Комунальний заклад «Озерногайський ліцей»', 'Озерногайський ліцей'],
    ['Комунальне некомерційне підприємство «Старолипська лікарня»', 'Старолипська лікарня'],
    ['Новоясенівська центральна бібліотека', 'Новоясенівська ЦБ'],
    ['Комунальний заклад «Калиноворосянський будинок культури»', 'Калиноворосянський БК'],
    ['Медунівський територіальний центр обслуговування', 'Медунівський ТЦ'],
    ['Комунальне підприємство «Зразкове тепло»', 'КП «Зразкове тепло»'],
    ['Верхньокриницький краєзнавчий музей', 'Верхньокриницький музей'],
];
const contactPosts = ['Директор', 'Менеджер з продажу', 'Головний бухгалтер', 'Юрисконсульт', 'Керівник відділу обслуговування', 'Координатор договорів'];
const counterpartyNotes = [
    'Працюємо з 2022 року, рахунки надсилають на початку місяця.',
    'Оригінали актів передає кур\'єром до 10 числа.',
    'Просить погоджувати час доставки за два дні.',
    'Уповноважена особа діє на підставі довіреності, строк якої слід перевіряти.',
    'Знижка 5 % при оплаті протягом 10 днів.',
];

/** What contracts are about: the subject, the least and the most amount in hryvnias, the word for the title. */
const subjects = [
    ['Постачання канцелярського приладдя та паперу', 18_000, 240_000, 'поставки'],
    ['Прибирання службових приміщень', 90_000, 620_000, 'про надання послуг'],
    ['Технічне обслуговування ліфтів', 45_000, 210_000, 'про надання послуг'],
    ['Доступ до мережі Інтернет та послуги зв\'язку', 36_000, 180_000, 'про надання послуг'],
    ['Оренда нежитлового приміщення під архів', 240_000, 1_450_000, 'оренди'],
    ['Поставка комп\'ютерної техніки', 320_000, 2_900_000, 'поставки'],
    ['Супровід бухгалтерської програми', 60_000, 300_000, 'про надання послуг'],
    ['Ремонт системи опалення', 150_000, 1_100_000, 'підряду'],
    ['Обслуговування службових автомобілів', 80_000, 480_000, 'про надання послуг'],
    ['Поставка пального за талонами', 200_000, 1_600_000, 'поставки'],
    ['Охорона приміщень та реагування на сигнал тривоги', 120_000, 760_000, 'про надання послуг'],
    ['Навчання працівників з охорони праці', 12_000, 95_000, 'про надання послуг'],
    ['Розроблення проєктної документації на ремонт покрівлі', 75_000, 390_000, 'підряду'],
    ['Поставка меблів для робочих місць', 110_000, 870_000, 'поставки'],
    ['Послуги з перекладу документів', 9_000, 70_000, 'про надання послуг'],
    ['Утилізація відпрацьованого обладнання', 7_000, 64_000, 'про надання послуг'],
    ['Організація виїзного семінару', 55_000, 340_000, 'про надання послуг'],
    ['Поставка питної води', 14_000, 88_000, 'поставки'],
    ['Повірка засобів вимірювання', 11_000, 77_000, 'про надання послуг'],
    ['Спільне проведення просвітницьких заходів', 20_000, 260_000, 'про співпрацю'],
];
const currencies = ['UAH', 'UAH', 'UAH', 'UAH', 'UAH', 'EUR', 'USD', 'PLN'];
const rates = { UAH: 1, EUR: 50, USD: 43, PLN: 11 };
const contractNotes = [
    'Оплата щомісяця за актом, протягом 10 робочих днів.',
    'Аванс 30 %, решта після приймання.',
    'Ціна незмінна протягом усього строку договору.',
    'Перед продовженням порівняти умови щонайменше трьох постачальників.',
    'Штраф за прострочення поставки – 0,1 % вартості за кожен день.',
];

/** The states the contracts are brought to and how many of 60 get each. */
const fates = plan({ active: 17, week: 4, month: 6, quarter: 6, automatic: 8, expired: 5, completed: 5, terminated: 3, pending: 4, draft: 2 });

const supplementReasons = ['продовження строку дії', 'зміну ціни', 'уточнення обсягу послуг', 'зміну банківських реквізитів', 'додаткову адресу постачання'];
const terminationReasons = [
    'Контрагент систематично порушував строки надання послуг, три письмові претензії залишилися без відповіді.',
    'Сторони домовилися припинити договір у зв\'язку з переїздом підрозділу.',
    'Потреба в послугах відпала після введення в дію власного обладнання.',
];
const completionNotes = ['Зобов\'язання виконано в повному обсязі, акти складено.', 'Поставку завершено, розрахунки проведено.', null];
const disagreements = [
    'Пункт 4.2: строк оплати 30 календарних днів замість 10 робочих.',
    'Пункт 6.1: зменшити розмір пені до 0,05 % за кожен день прострочення.',
    'Пункт 3.4: доставка силами постачальника, без окремої оплати.',
    'Пункт 8.3: спори спершу вирішувати переговорами протягом 30 днів.',
];
const refusals = [
    'Запропонований строк оплати не відповідає бюджету. Підготуйте узгоджену редакцію пункту 4.2.',
    'Розмір пені погодити не можемо, потрібні переговори з контрагентом.',
    'До протоколу не додано обґрунтування зміни ціни.',
];
const otherDocuments = [
    ['Letter', 'Лист щодо уточнення графіка постачання', 'Просимо підтвердити оновлений графік постачання на наступний квартал та повідомити контактну особу.'],
    ['Letter', 'Претензія щодо якості наданих послуг', 'Під час приймання виявлено недоліки, перелік яких наведено нижче. Просимо усунути їх протягом десяти днів.'],
    ['Memo', 'Службова записка про вибір постачальника', 'За результатами порівняння пропозицій пропонуємо укласти договір із зазначеним контрагентом.'],
    ['Letter', 'Запит комерційної пропозиції', 'Просимо надіслати комерційну пропозицію із зазначенням строків, гарантійних умов та вартості.'],
    ['Minutes', 'Протокол зустрічі з представниками контрагента', 'Сторони обговорили хід виконання зобов\'язань і домовилися про щомісячні звірки.'],
    ['Letter', 'Лист про зміну відповідальної особи', 'Повідомляємо, що з наступного місяця питання договору супроводжує інший працівник.'],
];

/**
 * The counterparties of an organization, the same ones on every run.
 * @param {World} world The cabinet.
 * @param {{ counterparties: number, firstCode: number }} volume The volume of the organization.
 * @returns {any[]} The bodies of the requests.
 */
function describeCounterparties(world, volume) {
    const kinds = spread(plan({ company: 40, public: 10, entrepreneur: 14, individual: 6 }), world.count(volume.counterparties));
    const places = { company: 0, public: 0 };
    return kinds.map((kind, index) => {
        const number = volume.firstCode + index;
        const person = madeUpPerson(world);
        const contact = {
            fullName: person.name,
            position: world.pick(contactPosts),
            email: `office@partner-${number + 1}.example`,
            phone: madeUpPhone(world),
            note: world.chance(0.3) ? 'Зручно телефонувати до обіду.' : null,
        };
        const common = { address: madeUpAddress(world), note: world.chance(0.4) ? world.pick(counterpartyNotes) : null };
        if (kind === 'entrepreneur') {
            return { kind: 'Entrepreneur', name: `ФОП ${person.name}`, shortName: `ФОП ${person.last}`, code: taxNumber(number), contacts: [{ ...contact, position: 'Підприємець' }], ...common };
        }

        if (kind === 'individual') {
            return { kind: 'Individual', name: person.name, shortName: null, code: null, contacts: [{ ...contact, position: null }], ...common };
        }

        // The organizations share the names' pool, each beginning at another place of it.
        const place = places[kind]++;
        const second = madeUpPerson(world);
        const contacts = world.chance(0.35) ? [contact, { fullName: second.name, position: 'Бухгалтер', email: `buh@partner-${number + 1}.example`, phone: madeUpPhone(world), note: null }] : [contact];
        if (kind === 'public') {
            const [name, shortName] = publicBodies[(place + volume.firstCode / 40) % publicBodies.length];
            return { kind: 'LegalEntity', name, shortName, code: companyCode(number), contacts, ...common };
        }

        const title = companyNames[(place + volume.firstCode / 10) % companyNames.length];
        const [long, short] = world.pick(companyForms);
        return { kind: 'LegalEntity', name: `${long} «${title}»`, shortName: `${short} «${title}»`, code: companyCode(number), contacts, ...common };
    });
}

/**
 * Makes the counterparties: a third of those with codes from a workbook, the others one by one.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {{ counterparties: number, firstCode: number }} volume The volume of the organization.
 * @returns {Promise<any[]>} The active counterparties.
 */
async function makeCounterparties(world, organization, volume) {
    const keepers = keepersOf(world, organization);
    const first = await at(world, organization, keepers[0].email);
    const known = await first.all('/api/v1/counterparties');
    const isKnown = item => known.some(k => (item.code ? k.code === item.code : k.name === item.name));
    const missing = describeCounterparties(world, volume).filter(item => !isKnown(item));
    const imported = missing.filter((item, index) => item.code && index % 3 === 1);
    const typed = missing.filter(item => !imported.includes(item));
    if (imported.length > 0) {
        await world.attempt(`${organization}: the import of counterparties`, async () => {
            const rows = imported.map(item => [
                item.kind === 'Entrepreneur' ? 'ФОП' : 'Юридична особа', item.name, item.shortName ?? '', item.code, item.address,
                item.contacts[0].fullName, item.contacts[0].position ?? '', item.contacts[0].email, item.contacts[0].phone,
            ]);
            const head = ['Вид', 'Назва', 'Коротка назва', 'Код', 'Адреса', 'Контактна особа', 'Посада', 'E-mail', 'Телефон'];
            const type = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet';
            const report = await first.json('POST', '/api/v1/counterparties/import?dryRun=false', form('file', xlsx([head, ...rows]), 'Контрагенти.xlsx', type));
            if (!report.applied) {
                throw new Error(`refused: ${JSON.stringify(report.errors.slice(0, 3))}`);
            }

            world.log(`  ${organization} counterparties from a workbook: ${report.toCreate}`);
        });
    }

    await world.parallel(typed, 4, async (item, index) => {
        await (await at(world, organization, keepers[index % keepers.length].email)).post('/api/v1/counterparties', item);
    }, `${organization} counterparties typed in`);
    return first.all('/api/v1/counterparties?IsActive=true');
}

/**
 * Makes the last counterparties of the list inactive (those the contracts use too: their documents keep them).
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {any[]} active The active counterparties.
 * @returns {Promise<void>}
 */
async function retireCounterparties(world, organization, active) {
    const keepers = keepersOf(world, organization);
    await world.parallel(world.some(active, Math.max(1, Math.round(active.length * 0.09))), 3, async (item, index) => {
        await (await at(world, organization, keepers[index % keepers.length].email)).put(`/api/v1/counterparties/${item.id}/status`, { isActive: false });
    }, `${organization} counterparties made inactive`);
}

/**
 * The days of a contract that make its state.
 * @param {World} world The cabinet.
 * @param {string} fate The state wanted.
 * @returns {{ startsOn: string, endsOn: string | null }} The days.
 */
function daysOf(world, fate) {
    const between = (from, to) => day(world.between(from, to));
    switch (fate) {
        case 'week':
            return { startsOn: between(-380, -200), endsOn: between(2, 7) };
        case 'month':
            return { startsOn: between(-390, -120), endsOn: between(10, 30) };
        case 'quarter':
            return { startsOn: between(-390, -90), endsOn: between(35, 60) };
        case 'automatic':
            return { startsOn: between(-340, -60), endsOn: between(40, 150) };
        case 'expired':
        case 'completed':
            return { startsOn: between(-500, -200), endsOn: between(-90, -5) };
        case 'terminated':
            return { startsOn: between(-300, -120), endsOn: between(60, 240) };
        case 'pending':
        case 'draft':
            return { startsOn: between(7, 20), endsOn: between(200, 380) };
        default:
            return { startsOn: between(-400, -15), endsOn: world.chance(0.15) ? null : between(90, 540) };
    }
}

/**
 * Draws everything about a contract beforehand: what runs at once must not draw, or the runs would differ.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string} fate The state wanted.
 * @param {number} index Its place in the list.
 * @param {any[]} counterparties The active counterparties.
 * @returns {any} The contract.
 */
function describeContract(world, organization, fate, index, counterparties) {
    const author = world.pick(peopleOf(world, organization, authorUnits));
    const reviewers = peopleOf(world, organization, reviewUnits, ['head-of-unit', 'deputy-head', 'head']).filter(p => p !== author);
    const heads = world.who(organization, 'head', 'deputy-head').filter(p => p !== author);
    const final = world.pick(heads);
    const [subject, least, most, word] = subjects[index % subjects.length];
    const [partner, another] = world.some(counterparties, 2);
    const currency = world.pick(currencies);
    const { startsOn, endsOn } = daysOf(world, fate);
    const signedOn = ['pending', 'draft'].includes(fate) ? null : addDays(startsOn, -world.between(0, 9));
    const number = `${index + 11}/${startsOn.slice(2, 4)}-${organization === 'ORG' ? 'Д' : organization.slice(0, 1)}`;
    const amount = Math.round((world.between(least, most) / rates[currency]) / 50) * 50;
    const responsible = world.chance(0.6) ? author : world.pick(peopleOf(world, organization, authorUnits));
    return {
        fate,
        index,
        subject,
        number,
        partner,
        author: author.email,
        reviewers: world.some(reviewers.filter(p => p !== final), 2).map(p => p.email),
        final: final.email,
        title: `Договір ${word} № ${number}: ${subject.charAt(0).toLowerCase()}${subject.slice(1)}`,
        counterpartyIds: world.chance(0.1) ? [partner.id, another.id] : [partner.id],
        terms: {
            number,
            signedOn,
            subject,
            amount: world.chance(0.07) ? null : amount,
            currency,
            includesVat: world.chance(0.6),
            startsOn,
            endsOn,
            prolongation: fate === 'automatic' ? 'Automatic' : 'None',
            prolongationMonths: fate === 'automatic' ? world.pick([6, 12, 12, 24]) : null,
            noticeDays: fate === 'automatic' ? world.pick([30, 30, 45]) : world.chance(0.2) ? 14 : null,
            responsibleId: responsible.id,
            notes: world.chance(0.5) ? world.pick(contractNotes) : null,
        },
        acts: ['active', 'automatic', 'expired', 'completed'].includes(fate) && world.chance(0.65) ? world.between(1, 2) : 0,
        supplement: ['active', 'month', 'quarter', 'automatic'].includes(fate) && world.chance(0.5) ? world.pick(supplementReasons) : null,
        // Some agreements are carried over into the card, some wait for it.
        isCarriedOver: world.chance(0.65),
        disagreement: world.pick(disagreements),
        refusal: world.pick(refusals),
        reason: world.pick(terminationReasons),
        note: world.pick(completionNotes),
        endedDaysAgo: world.between(1, 30),
    };
}

/**
 * The text of a contract.
 * @param {any} contract The contract.
 * @returns {string[]} The paragraphs.
 */
function textOf(contract) {
    const { terms, partner } = contract;
    const price = terms.amount === null
        ? 'Ціна визначається окремо для кожного замовлення.'
        : `Ціна договору становить ${terms.amount.toLocaleString('uk-UA')} ${terms.currency}${terms.includesVat ? ' з ПДВ' : ' без ПДВ'}.`;
    return [
        `Замовник і контрагент ${partner.name} уклали цей договір про таке.`,
        `1. Предмет договору: ${contract.subject.charAt(0).toLowerCase()}${contract.subject.slice(1)}.`,
        `2. ${price}`,
        `3. Договір діє з ${written(terms.startsOn)}${terms.endsOn ? ` до ${written(terms.endsOn)}` : ' без обмеження строку'}.`,
        '4. Виконання підтверджується актом, який сторони складають не пізніше п\'ятого числа наступного місяця.',
        '5. Сторони повідомляють одна одну про зміну реквізитів протягом п\'яти робочих днів.',
    ];
}

/**
 * Makes a document linked to a contract and, unless told otherwise, has its route finished.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {any} contract The contract with its `id`.
 * @param {{ kind: string, typeCode?: string, title: string, paragraphs: string[], end?: 'finish' | 'wait' | 'refuse' }} what The document: its
 *     link's kind and what becomes of its route.
 * @returns {Promise<string>} Its identifier.
 */
async function makeLinked(world, organization, contract, what) {
    const { author, final } = contract;
    const { id } = await createDraft(world, {
        organization, author, title: what.title, paragraphs: what.paragraphs, typeCode: what.typeCode ?? 'Other', stages: [[{ email: final, role: 'Approve' }]],
    });
    await (await at(world, organization, author)).post(`/api/v1/documents/${id}/links`, { documentId: contract.id, kind: what.kind });
    await submit(world, organization, author, id);
    if (what.end === 'refuse') {
        await inTurn(final, async () => {
            const browser = await at(world, organization, final);
            const { submittedAt } = await browser.get(`/api/v1/documents/${id}`);
            await browser.post(`/api/v1/documents/${id}/approval-refusal`, { submittedAt, reason: contract.refusal });
        });
    } else if (what.end !== 'wait') {
        await finish(world, organization, id);
    }

    return id;
}

/**
 * Makes the protocol of disagreements of a contract and what followed it.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {any} contract The contract with its `id`.
 * @param {'raised' | 'refused' | 'settled' | 'settlement'} course The course of the disagreements.
 * @returns {Promise<void>}
 */
async function disagree(world, organization, contract, course) {
    await makeLinked(world, organization, contract, {
        kind: 'DisagreementsTo',
        title: `Протокол розбіжностей до договору № ${contract.number}`,
        paragraphs: ['Контрагент пропонує викласти окремі умови договору в такій редакції.', contract.disagreement, 'Решта умов договору заперечень не викликає.'],
        end: { raised: 'wait', settled: 'finish' }[course] ?? 'refuse',
    });
    if (course === 'settlement') {
        await makeLinked(world, organization, contract, {
            kind: 'SettlementTo',
            title: `Протокол узгодження розбіжностей до договору № ${contract.number}`,
            paragraphs: ['Сторони провели переговори й погодили редакцію спірних умов.', contract.disagreement, 'Протокол є невід\'ємною частиною договору.'],
        });
    }

    if (course !== 'settled') {
        const browser = await at(world, organization, contract.author);
        const { changedAt } = await browser.get(`/api/v1/documents/${contract.id}/contract`);
        const isOwn = contract.terms.responsibleId === world.person(contract.author).id || contract.fate === 'pending';
        const keeper = isOwn ? browser : await at(world, organization, contract.keeper);
        await keeper.put(`/api/v1/documents/${contract.id}/contract/disagreement-note`, { shownChangedAt: changedAt, note: contract.disagreement });
    }
}

/**
 * Makes a contract and brings it to its state.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {any} contract The contract.
 * @param {Record<string, number>} made What was made, by kinds.
 * @returns {Promise<void>}
 */
async function makeContract(world, organization, contract, made) {
    const { author, fate, terms } = contract;
    const browser = await at(world, organization, author);
    contract.id = await draftWithCounterparties(world, {
        organization,
        author,
        typeCode: 'Contract',
        title: contract.title,
        paragraphs: textOf(contract),
        counterpartyIds: contract.counterpartyIds,
        tags: ['договір'],
        stages: [contract.reviewers.map(email => ({ email, role: 'Approve' })), [{ email: contract.final, role: 'Approve' }]].filter(s => s.length > 0),
        stageDays: [5, 3].slice(0, contract.reviewers.length > 0 ? 2 : 1),
    });
    const address = `/api/v1/documents/${contract.id}/contract`;
    await browser.put(address, { ...terms, shownChangedAt: null });
    made[fate] = (made[fate] ?? 0) + 1;
    if (fate === 'draft') {
        return;
    }

    await submit(world, organization, author, contract.id);
    if (fate === 'pending') {
        if (contract.place % 2 === 1 && contract.reviewers.length > 0) {
            await act(world, organization, contract.id, contract.reviewers[0]);
        }

        await disagree(world, organization, contract, contract.place % 2 === 0 ? 'raised' : 'refused');
        made.protocols = (made.protocols ?? 0) + 1;
        return;
    }

    const status = await finish(world, organization, contract.id);
    if (status !== 'Approved') {
        throw new Error(`the contract ${contract.number} ended ${status}`);
    }

    for (let act = 1; act <= contract.acts; act++) {
        await makeLinked(world, organization, contract, {
            kind: 'ActTo',
            typeCode: 'Act',
            title: `Акт приймання № ${act} до договору № ${contract.number}`,
            paragraphs: ['Контрагент виконав, а замовник прийняв роботи (послуги, товар) за договором.', 'Претензій щодо обсягу, якості та строків сторони не мають.'],
        });
        made.acts = (made.acts ?? 0) + 1;
    }

    const course = fate === 'active' ? [null, 'settled', null, 'settlement', 'raised'][contract.place % 5] : null;
    if (course) {
        await disagree(world, organization, contract, course);
        made.protocols = (made.protocols ?? 0) + 1;
    }

    const manager = await at(world, organization, contract.keeper);
    if (contract.supplement) {
        const endsOn = terms.endsOn && addDays(terms.endsOn, 180);
        const basisId = await makeLinked(world, organization, contract, {
            kind: 'SupplementTo',
            title: `Додаткова угода № 1 до договору № ${contract.number} про ${contract.supplement}`,
            paragraphs: [`Сторони домовилися про ${contract.supplement}.`, endsOn ? `Строк дії договору встановлено до ${written(endsOn)}.` : 'Строк дії договору не змінюється.', 'Решта умов договору залишається без змін.'],
        });
        made.supplements = (made.supplements ?? 0) + 1;
        if (contract.isCarriedOver) {
            const { changedAt } = await manager.get(address);
            const amount = terms.amount === null ? null : Math.round(terms.amount * 1.12);
            await manager.put(address, { ...terms, endsOn, amount, basisId, shownChangedAt: changedAt });
            made['carried over'] = (made['carried over'] ?? 0) + 1;
        }
    }

    if (fate === 'completed' || fate === 'terminated') {
        const { changedAt } = await manager.get(address);
        if (fate === 'completed') {
            await manager.post(`${address}/completion`, { day: terms.endsOn, note: contract.note, shownChangedAt: changedAt });
        } else {
            await manager.post(`${address}/termination`, { day: day(-contract.endedDaysAgo), reason: contract.reason, shownChangedAt: changedAt });
        }
    }
}

/**
 * Makes letters, memos and minutes that name a counterparty.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {number} count How many.
 * @param {any[]} counterparties The active counterparties.
 * @returns {Promise<void>}
 */
async function makeOthers(world, organization, count, counterparties) {
    const items = Array.from({ length: count }, (_, index) => {
        const author = world.pick(peopleOf(world, organization, authorUnits));
        const [partner, another] = world.some(counterparties, 2);
        const [typeCode, title, text] = otherDocuments[index % otherDocuments.length];
        return {
            isFinished: world.chance(0.75),
            draft: {
                organization,
                author: author.email,
                typeCode,
                title: `${title} (${partner.shortName ?? partner.name})`,
                paragraphs: [text, `Контрагент: ${partner.name}.`],
                counterpartyIds: world.chance(0.25) ? [partner.id, another.id] : [partner.id],
                stages: [[{ email: world.pick(world.who(organization, 'head-of-unit', 'deputy-head', 'head').filter(p => p !== author)).email, role: 'Approve' }]],
            },
        };
    });
    await world.parallel(items, 4, async ({ draft, isFinished }) => {
        const id = await draftWithCounterparties(world, draft);
        await submit(world, organization, draft.author, id);
        if (isFinished) {
            await finish(world, organization, id);
        }
    }, `${organization} other documents with counterparties`);
}

/**
 * Fills the counterparties and the contracts of every organization.
 * @param {World} world The cabinet.
 * @returns {Promise<void>}
 */
export async function run(world) {
    for (const [organization, volume] of Object.entries(volumes)) {
        const counterparties = await makeCounterparties(world, organization, volume);
        const keepers = keepersOf(world, organization);
        const places = {};
        const contracts = spread(fates, world.count(volume.contracts)).map((fate, index) => {
            const place = places[fate] ?? 0;
            places[fate] = place + 1;
            return { ...describeContract(world, organization, fate, index, counterparties), place, keeper: keepers[index % keepers.length].email };
        });
        const made = {};
        await world.parallel(contracts, 5, contract => makeContract(world, organization, contract, made), `${organization} contracts`);
        world.log(`  ${organization} contracts by state and what belongs to them: ${Object.entries(made).map(([kind, number]) => `${kind} ${number}`).join(', ')}`);
        await makeOthers(world, organization, world.count(volume.others), counterparties);
        await retireCounterparties(world, organization, counterparties);
    }
}
