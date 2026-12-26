// The nomenclature of cases over several years, completed documents filed into them, closed and transferred cases, legal
// holds and the acts of destruction the rules allow on the day the tool runs.
import { ApiError } from '../lib/client.mjs';
import { at, typesOf } from '../lib/documents-core.mjs';
import { makeCompleted } from '../lib/documents.mjs';
import { day, keepersOf } from '../lib/records-data.mjs';

/** @typedef {import('../lib/world.mjs').World} World */

/** How much each organization gets at scale 1: titles of the nomenclature, years, own documents, filings in all. */
const volumes = {
    ORG: { titles: 15, years: 3, documents: 40, filings: 300 },
    FUND: { titles: 6, years: 2, documents: 8, filings: 40 },
    NORD: { titles: 8, years: 2, documents: 8, filings: 40 },
};

/**
 * The titles: index, title, units that may keep it (the first one the organization has), retention in years (`null` for
 * ever, 0 until no longer needed), the types of documents filed there. The order puts every kind among the first ones.
 */
const nomenclature = [
    ['01-01', 'Накази з основної діяльності', ['MGMT', 'FUND-BOARD', 'NORD-MGMT'], null, ['Order']],
    ['01-02', 'Розпорядження керівника з адміністративних питань', ['MGMT', 'FUND-BOARD', 'NORD-MGMT'], 5, ['Directive']],
    ['02-01', 'Листування з установами та організаціями', ['OFFICE', 'FUND-BOARD', 'NORD-MGMT'], 5, ['Letter']],
    ['02-02', 'Реєстраційні картки та чернетки поточного діловодства', ['OFFICE', 'FUND-BOARD', 'NORD-MGMT'], 0, ['Other']],
    ['03-01', 'Договори та додаткові угоди до них', ['LEGAL', 'FUND-FIN', 'NORD-LEGAL'], 3, ['Contract']],
    ['04-01', 'Акти приймання робіт, послуг і товарів', ['ACC', 'FUND-FIN', 'NORD-ACC'], 3, ['Act']],
    ['05-01', 'Службові записки структурних підрозділів', ['OFFICE', 'FUND-PROJ', 'NORD-MGMT'], 1, ['Memo']],
    ['06-01', 'Протоколи нарад', ['MGMT', 'FUND-BOARD', 'NORD-MGMT'], 10, ['Minutes']],
    ['07-01', 'Заяви працівників', ['HR', 'FUND-BOARD', 'NORD-MGMT'], 5, ['Application']],
    ['07-02', 'Накази з кадрових питань', ['HR', 'FUND-BOARD', 'NORD-MGMT'], 75, ['Order']],
    ['08-01', 'Річні звіти підрозділів', ['PLAN', 'FUND-FIN', 'NORD-ACC'], null, ['Report']],
    ['08-02', 'Місячні та квартальні звіти', ['PLAN', 'FUND-FIN', 'NORD-ACC'], 1, ['Report']],
    ['09-01', 'Положення та посадові інструкції', ['LEGAL', 'FUND-BOARD', 'NORD-LEGAL'], null, ['Regulation']],
    ['10-01', 'Довідки, видані працівникам', ['HR', 'FUND-BOARD', 'NORD-MGMT'], 3, ['Certificate']],
    ['11-01', 'Робочі матеріали нарад і семінарів', ['TRAINING', 'FUND-PROJ', 'NORD-SALES'], 0, ['Minutes', 'Other']],
];

/** The documents made here: what past years usually leave behind. */
const own = [
    ['Order', 'Про призначення відповідальних за протипожежну безпеку', 'З метою належного утримання приміщень призначити відповідальних осіб згідно з переліком.'],
    ['Memo', 'Щодо заміни меблів у кабінеті', 'Меблі відпрацювали строк служби. Пропонуємо включити заміну до плану закупівель.'],
    ['Report', 'Звіт про використання робочого часу за квартал', 'Показники виконано, відхилень від графіка не виявлено.'],
    ['Minutes', 'Протокол наради керівників підрозділів', 'Слухали: про стан виконання плану роботи. Вирішили: узяти інформацію до відома.'],
    ['Directive', 'Про порядок користування службовими автомобілями', 'Установити, що заявки на автомобіль подаються не пізніше ніж за добу.'],
    ['Letter', 'Лист про уточнення реквізитів для листування', 'Повідомляємо оновлену адресу для листування та контактний телефон.'],
    ['Certificate', 'Довідка про роботу в організації', 'Довідку видано для подання за місцем вимоги.'],
    ['Act', 'Акт про передавання матеріальних цінностей', 'Комісія передала, а відповідальна особа прийняла перелічені матеріальні цінності.'],
    ['Regulation', 'Інструкція з користування переговорною кімнатою', 'Інструкція визначає порядок бронювання та прибирання кімнати.'],
    ['Application', 'Заява про зміну графіка роботи', 'Прошу дозволити розпочинати роботу о 10:00 у зв\'язку із сімейними обставинами.'],
];
const periods = ['за перше півріччя', 'за третій квартал', 'на наступний рік', 'для центрального офісу', 'за підсумками перевірки', 'з 1-го числа місяця'];
const holdReasons = [
    'Триває внутрішня перевірка, документи потрібні комісії.',
    'Справу долучено до матеріалів спору з контрагентом.',
    'Отримано запит про надання копій, до завершення розгляду зберігати.',
];

/**
 * The cases of an organization's nomenclature.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {{ titles: number, years: number }} volume The volume of the organization.
 * @returns {any[]} The bodies of the requests with what the seeding does with each case.
 */
function describeCases(world, organization, volume) {
    const thisYear = Number(day().slice(0, 4));
    const titles = nomenclature.slice(0, Math.max(5, Math.min(nomenclature.length, world.count(volume.titles))));
    return Array.from({ length: volume.years }, (_, age) => thisYear - age).flatMap(year => titles.map(([index, title, units, years, types], place) => ({
        types,
        age: thisYear - year,
        place,
        body: {
            year,
            index,
            title,
            organizationUnitId: units.map(code => world.units[organization].find(u => u.code === code)).find(Boolean).id,
            retentionKind: years === null ? 'Permanent' : years === 0 ? 'UntilNoLongerNeeded' : 'Years',
            retentionYears: years || null,
            scheduleReference: years ? `ст. ${20 + place * 7}` : null,
            notes: place % 4 === 1 ? 'Документи підшивати в хронологічному порядку.' : null,
        },
    })));
}

/**
 * Makes the cases that are not there yet.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {any[]} cases The cases; each gets its `id`, `state` and `isHeld`.
 * @returns {Promise<void>}
 */
async function makeCases(world, organization, cases) {
    const keepers = keepersOf(world, organization);
    const first = await at(world, organization, keepers[0].email);
    const nameOf = item => `${item.year}/${item.index}`;
    const missing = async () => {
        const known = new Map((await first.all('/api/v1/case-files')).map(c => [nameOf(c), c]));
        cases.forEach(item => Object.assign(item, { id: known.get(nameOf(item.body))?.id, state: known.get(nameOf(item.body))?.state, isHeld: known.get(nameOf(item.body))?.isHeld }));
        return cases.filter(item => !item.id);
    };
    await world.parallel(await missing(), 3, async (item, index) => {
        await (await at(world, organization, keepers[index % keepers.length].email)).post('/api/v1/case-files', item.body);
    }, `${organization} cases`);
    await missing();
}

/**
 * Makes completed documents of the kinds an archive holds.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {number} count How many.
 * @returns {Promise<void>}
 */
async function makeDocuments(world, organization, count) {
    const drafts = Array.from({ length: count }, (_, index) => {
        const [typeCode, title, text] = own[index % own.length];
        const author = world.pick(world.who(organization));
        const approver = world.pick(world.who(organization, 'head', 'deputy-head', 'head-of-unit').filter(p => p !== author));
        return {
            organization, author: author.email, typeCode, title: `${title} ${world.pick(periods)}`, paragraphs: [text, 'Документ підлягає зберіганню у справі згідно з номенклатурою.'],
            stages: [[{ email: approver.email, role: 'Approve' }]],
        };
    });
    await world.parallel(drafts, 4, async draft => {
        await makeCompleted(world, draft);
    }, `${organization} documents for the cases`);
}

/**
 * Files completed documents of the register into the open cases by their types, most of them into this year's.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {any[]} cases The cases.
 * @param {number} count How many documents.
 * @returns {Promise<void>}
 */
async function fileDocuments(world, organization, cases, count) {
    const keepers = keepersOf(world, organization);
    const first = await at(world, organization, keepers[0].email);
    const codes = new Map((await typesOf(world, organization)).map(t => [t.id, t.code]));
    const filed = new Set();
    for (const { id } of cases) {
        (await first.all(`/api/v1/documents?CaseFileId=${id}`)).forEach(d => filed.add(d.id));
    }

    const completed = [...await first.all('/api/v1/documents?Status=Approved'), ...await first.all('/api/v1/documents?Status=Signed')];
    const loose = completed.filter(d => !filed.has(d.id)).sort((a, b) => a.id.localeCompare(b.id));
    const open = cases.filter(c => c.state === 'Open' && c.id);
    // One case takes its documents one after another: each filing changes the case.
    const byCase = new Map();
    for (const document of world.some(loose, count)) {
        const code = codes.get(document.type.id) ?? 'Other';
        const fitting = open.filter(c => c.types.includes(code));
        const usual = fitting.length > 0 ? fitting : open.filter(c => c.types.includes('Other'));
        const recent = usual.filter(c => c.age === 0);
        const target = world.pick(recent.length > 0 && world.chance(0.6) ? recent : usual.length > 0 ? usual : open);
        byCase.set(target, [...(byCase.get(target) ?? []), document]);
    }

    let done = 0;
    await world.parallel([...byCase], 4, async ([target, documents], index) => {
        const keeper = await at(world, organization, keepers[index % keepers.length].email);
        for (const document of documents) {
            const answer = await world.attempt(`${organization}: filing ${document.registrationNumber}`, async () => {
                await keeper.put(`/api/v1/documents/${document.id}/case-file`, { caseFileId: target.id });
                return true;
            });
            done += answer ? 1 : 0;
        }
    });
    world.log(`  ${organization} documents filed: ${done} of ${completed.length} completed ones into ${byCase.size} cases`);
}

/**
 * Closes the cases of the past years (all but the newest of them, where some work goes on), transfers some of those kept
 * for ever to the archive.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {any[]} cases The cases.
 * @returns {Promise<void>}
 */
async function closeCases(world, organization, cases) {
    const keepers = keepersOf(world, organization);
    const oldest = Math.max(...cases.map(c => c.age));
    const wanted = cases.filter(c => c.state === 'Open' && c.id
        && (c.age > 0 ? c.age === oldest || c.place % 4 !== 2 : c.body.retentionKind === 'UntilNoLongerNeeded'));
    const count = { closed: 0, unfinished: 0, transferred: 0 };
    await world.parallel(wanted, 3, async (item, index) => {
        const keeper = await at(world, organization, keepers[index % keepers.length].email);
        try {
            await keeper.post(`/api/v1/case-files/${item.id}/closure`);
        } catch (error) {
            // Another part's resolution or acquaintance goes on over a document filed there: the case stays open.
            if (error instanceof ApiError && error.code === 'casefile_unfinished') {
                count.unfinished++;
                return;
            }

            throw error;
        }

        item.state = 'Closed';
        count.closed++;
        if (item.age === oldest && item.body.retentionKind === 'Permanent') {
            await keeper.post(`/api/v1/case-files/${item.id}/transfer`);
            item.state = 'Transferred';
            count.transferred++;
        }
    });
    world.log(`  ${organization} cases closed: ${count.closed} (transferred to the archive ${count.transferred}); left open for unfinished work: ${count.unfinished}`);
}

/**
 * Forbids the destruction of some cases and documents, unless a run before did.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {any[]} cases The cases.
 * @returns {Promise<void>}
 */
async function placeHolds(world, organization, cases) {
    if (cases.some(c => c.isHeld)) {
        return;
    }

    const head = world.who(organization, 'head')[0].email;
    const browser = await at(world, organization, head);
    const kept = cases.filter(c => c.id && c.body.retentionKind === 'Years');
    const chosen = [...world.some(kept.filter(c => c.state === 'Closed'), 2), ...world.some(kept.filter(c => c.state === 'Open'), 1)];
    await world.parallel(chosen, 1, (item, index) => browser.post(`/api/v1/case-files/${item.id}/holds`, { reason: holdReasons[index % holdReasons.length] }), `${organization} holds of cases`);
    const documents = world.some(await browser.all('/api/v1/documents?Status=Approved', 100), organization === 'ORG' ? 4 : 2);
    await world.parallel(documents, 1, (item, index) => browser.post(`/api/v1/documents/${item.id}/legal-holds`, { reason: holdReasons[(index + 1) % holdReasons.length] }), `${organization} holds of documents`);
}

/**
 * Draws up the acts of destruction of the cases whose retention is over and brings them to every stage: waiting,
 * looked through by the expert, approved, carried out, refused, cancelled. Three different people act: two keepers and
 * the head. A case closed today is kept until the end of this year at the earliest, so a new cabinet has none before the
 * first of January; a later run with `--again casefiles` finds them.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @returns {Promise<void>}
 */
async function destroyCases(world, organization) {
    const [preparer, expert] = world.who(organization, 'records-clerk');
    const head = world.who(organization, 'head')[0];
    const clerk = await at(world, organization, preparer.email);
    const expired = (await clerk.all('/api/v1/case-files?Expired=true')).filter(c => !c.isInAct && !c.isHeld && c.canKeep && c.state === 'Closed');
    if (expired.length === 0) {
        world.log(`  ${organization} acts of destruction: none, no case has outlived its retention by ${day()}`);
        return;
    }

    if (!expert || !head) {
        world.log(`  ${organization} acts of destruction: none, three different people are needed`);
        return;
    }

    const stages = ['executed', 'approved', 'expert', 'pending', 'refused', 'cancelled'];
    const approve = (id, person, as) => world.withStepUp(person.email, browser => browser.in(organization).post(`/api/v1/destruction-acts/${id}/approvals`, { as }));
    await world.parallel(expired.slice(0, stages.length), 1, async (item, index) => {
        const stage = stages[index];
        const { id } = await clerk.post('/api/v1/destruction-acts', { caseFileIds: [item.id], note: 'Строк зберігання справи закінчився, підстав для подальшого зберігання немає.' });
        if (['executed', 'approved', 'expert'].includes(stage)) {
            await approve(id, expert, 'Expert');
        }

        if (['executed', 'approved'].includes(stage)) {
            await approve(id, head, 'Head');
        }

        if (stage === 'executed') {
            const { name } = await clerk.get(`/api/v1/destruction-acts/${id}`);
            await world.withStepUp(preparer.email, browser => browser.in(organization).post(`/api/v1/destruction-acts/${id}/execution`, { number: name }));
        } else if (stage === 'refused') {
            await (await at(world, organization, head.email)).post(`/api/v1/destruction-acts/${id}/refusal`, { reason: 'Частина документів потрібна для підготовки річного звіту.' });
        } else if (stage === 'cancelled') {
            await clerk.post(`/api/v1/destruction-acts/${id}/cancellation`);
        }
    }, `${organization} acts of destruction`);
}

/**
 * Fills the cases of every organization.
 * @param {World} world The cabinet.
 * @returns {Promise<void>}
 */
export async function run(world) {
    for (const [organization, volume] of Object.entries(volumes)) {
        const cases = describeCases(world, organization, volume);
        await makeCases(world, organization, cases);
        await makeDocuments(world, organization, world.count(volume.documents));
        await fileDocuments(world, organization, cases, world.count(volume.filings));
        await closeCases(world, organization, cases);
        await placeHolds(world, organization, cases);
        const keeper = await at(world, organization, keepersOf(world, organization)[0].email);
        const next = await world.attempt(`${organization}: the nomenclature of the next year`, () => keeper.post('/api/v1/case-files/roll-over', { fromYear: Number(day().slice(0, 4)) }));
        world.log(`  ${organization} cases copied to the next year: ${next?.copied ?? 0}`);
        await destroyCases(world, organization);
    }
}
