// Rounds of acquaintance: orders, policies and instructions sent to units, positions and people, most of whom confirm.
// Some rounds are closed, one is complete, the others are open.
import { at } from '../lib/documents-core.mjs';
import { makeCompleted, read } from '../lib/documents.mjs';
import { approversOf, dayOf, diceOf, headOf, tell } from '../lib/flow-common.mjs';

/** @typedef {import('../lib/world.mjs').World} World */
/** @typedef {import('../lib/world.mjs').Person} Person */
/**
 * @typedef {{ title: string, type: string, body: string[], author: string, units?: string[], roles?: string[], people?: number,
 *     confirmed: number, days: number | null, note: string | null, isClosed?: boolean, isReminded?: boolean }} Round
 * A round: the document, the unit of its author, whom it goes to (units with those under them, the holders of roles in
 * the whole organization, some people by name), the share that confirms, the days it has and how it is left.
 */

/** The rounds of each organization, the ones a small run needs most first. @type {Record<string, Round[]>} */
const rounds = {
    ORG: [
        {
            title: 'Правила внутрішнього трудового розпорядку', type: 'Regulation', author: 'HR', units: ['ORG'], confirmed: 0.78, days: 21,
            note: 'Просимо уважно прочитати розділи про режим роботи та дистанційну роботу.', isReminded: true,
            body: ['Правила визначають режим роботи, порядок прийняття та звільнення, обов’язки працівників і керівників.', '<ol><li>Робочий день починається о 9:00 і завершується о 18:00.</li><li>Дистанційну роботу погоджує керівник підрозділу.</li><li>Про відсутність працівник повідомляє до початку робочого дня.</li></ol>'],
        },
        {
            title: 'Політика інформаційної безпеки', type: 'Regulation', author: 'SEC', units: ['IT', 'FIN', 'SEC'], confirmed: 0.85, days: 10,
            note: 'Обов’язково для всіх, хто працює з внутрішніми системами.',
            body: ['Політика встановлює вимоги до паролів, носіїв інформації та віддаленого доступу.', 'Про підозрілі листи та втрату пристроїв працівник негайно повідомляє службу безпеки.'],
        },
        {
            title: 'Наказ про графік відпусток на наступний рік', type: 'Order', author: 'HR', units: ['MGMT', 'OFFICE', 'HR', 'LEGAL', 'COMM', 'ADMIN'], confirmed: 0.9, days: null, note: null, isClosed: true,
            body: ['Затвердити графік щорічних відпусток працівників.', 'Керівникам підрозділів врахувати графік під час планування робіт.'],
        },
        {
            title: 'Інструкція з охорони праці під час роботи за комп’ютером', type: 'Regulation', author: 'ADMIN', units: ['DEV', 'QA', 'SUPPORT', 'ACC'], confirmed: 0.7, days: 14, note: 'Ознайомлення проводиться щороку.',
            body: ['Робоче місце облаштовують так, щоб екран не відбивав світло.', 'Після двох годин безперервної роботи роблять перерву на 15 хвилин.'],
        },
        {
            title: 'Порядок відшкодування витрат на відрядження', type: 'Regulation', author: 'FIN', units: ['LVIV', 'KYIV', 'ODESA'], confirmed: 0.65, days: 7, note: 'Нові норми діють з наступного місяця.',
            body: ['Авансовий звіт подають упродовж п’яти робочих днів після повернення.', 'До звіту додають документи, що підтверджують витрати.'],
        },
        {
            title: 'Наказ про контроль виконання доручень', type: 'Order', author: 'OFFICE', roles: ['head-of-unit', 'deputy-head', 'deputy-head-of-unit'], confirmed: 1, days: 5, note: 'Для керівників усіх підрозділів.',
            body: ['Керівникам підрозділів щотижня перевіряти стан виконання доручень.', 'Канцелярії щомісяця готувати узагальнену довідку.'],
        },
        {
            title: 'Розпорядження про евакуаційне тренування', type: 'Directive', author: 'SEC', units: ['MGMT', 'FIN', 'LEGAL', 'COMM'], confirmed: 0.55, days: 0, note: 'Тренування відбудеться за сигналом оповіщення.',
            body: ['Провести тренування з евакуації з усіх приміщень будівлі.', 'Відповідальним на поверхах перевірити шляхи евакуації.'],
        },
        {
            title: 'Порядок роботи з персональними даними клієнтів', type: 'Regulation', author: 'LEGAL', units: ['SALES', 'KYIV-SALES', 'ODESA-SALES', 'SUPPORT'], people: 6, confirmed: 0.75, days: 30, note: null, isClosed: true,
            body: ['Дані клієнтів використовують лише для виконання договору.', 'Доступ до даних надають працівникам, яким він потрібен для роботи.'],
        },
    ],
    FUND: [
        {
            title: 'Кодекс етики волонтера', type: 'Regulation', author: 'FUND-VOL', units: ['FUND'], confirmed: 0.8, days: 14, note: 'Просимо ознайомитися до початку весняних програм.',
            body: ['Волонтер поводиться з повагою до кожної людини, якій допомагає.', 'Подарунки та кошти від набувачів допомоги не приймаються.'],
        },
        {
            title: 'Порядок звітування за благодійними проєктами', type: 'Regulation', author: 'FUND-PROJ', units: ['FUND-PROJ', 'FUND-FIN', 'FUND-BOARD'], confirmed: 0.7, days: null, note: null, isClosed: true,
            body: ['Звіт про проєкт подають щокварталу за встановленою формою.', 'До звіту додають фотоматеріали та копії підтвердних документів.'],
        },
    ],
    NORD: [
        {
            title: 'Інструкція з безпечного виконання вантажних робіт', type: 'Regulation', author: 'NORD-WH', units: ['NORD-WH', 'NORD-SALES'], confirmed: 0.8, days: 7, note: 'Без ознайомлення до робіт не допускають.',
            body: ['Перед початком роботи перевіряють справність обладнання.', 'Перебувати під піднятим вантажем заборонено.'],
        },
        {
            title: 'Наказ про режим роботи товариства', type: 'Order', author: 'NORD-MGMT', units: ['NORD'], confirmed: 0.72, days: 10, note: null,
            body: ['Встановити п’ятиденний робочий тиждень з двома вихідними днями.', 'Склад працює за окремим графіком.'],
        },
    ],
};

/**
 * Runs the rounds of every organization.
 * @param {World} world The cabinet.
 * @returns {Promise<void>}
 */
export async function run(world) {
    for (const { code } of world.organizations.filter(o => rounds[o.code])) {
        const chosen = rounds[code].slice(0, world.count(rounds[code].length));
        const counts = { asked: 0, confirmed: 0, closed: 0, open: 0 };

        // One round after another: a person takes part in several and confirms one at a time.
        for (const [index, round] of chosen.entries()) {
            await world.attempt(`${code} acquaintance «${round.title}»`, () => conduct(world, code, round, index, counts));
        }

        tell(world, `${code} rounds of acquaintance ${chosen.length}`, counts);
    }
}

/**
 * Makes the document of a round, starts the round and lets its people confirm.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {Round} round The round.
 * @param {number} index Its place in the list.
 * @param {{ asked: number, confirmed: number, closed: number, open: number }} counts What is counted.
 * @returns {Promise<void>}
 */
async function conduct(world, organization, round, index, counts) {
    const dice = diceOf(world, `acquaintance/${organization}/${index}`);
    const unit = world.unit(organization, round.author);
    const staff = world.who(organization).filter(p => p.organization === organization && p.positions.some(at => at.organization === organization && at.unitId === unit.id));
    const author = dice.pick(staff.length > 0 ? staff : world.who(organization, 'records-clerk'));
    const { id } = await makeCompleted(world, {
        organization,
        author: author.email,
        title: round.title,
        typeCode: round.type,
        unitCode: round.author,
        paragraphs: [...round.body, 'Контроль за виконанням покладено на керівників підрозділів.'],
        stages: approversOf(world, dice, organization, author),
    });

    // A clerk or the head keeps the documents of the whole organization; an author may send their own one round.
    const keeper = dice.pick([author, headOf(world, organization), ...world.who(organization, 'records-clerk'), ...world.who(organization, 'records-clerk')]);
    const browser = await at(world, organization, keeper.email);
    const { id: roundId } = await browser.post(`/api/v1/documents/${id}/acquaintance/rounds`, {
        recipients: recipientsOf(world, dice, organization, round),
        dueDay: round.days === null ? null : dayOf(round.days),
        note: round.note,
        requiresSignature: false,
    });
    const path = `/api/v1/documents/${id}/acquaintance/rounds/${roundId}`;
    const entries = await entriesOf(browser, path);
    const able = entries.map(e => world.people.find(p => p.id === e.person.id)).filter(p => p?.canSignIn && p.email.endsWith('@odc.local'));
    const confirming = dice.some(able, Math.round(able.length * round.confirmed));
    counts.asked += entries.length;
    counts.confirmed += await world.parallel(confirming, 5, person => confirm(world, organization, id, roundId, person), `${organization} «${round.title}»`);

    if (round.isReminded) {
        await browser.post(`${path}/reminders`);
    }

    if (round.isClosed) {
        await browser.post(`${path}/closure`);
        counts.closed++;
    } else {
        counts.open++;
    }
}

/**
 * Whom a round goes to.
 * @param {World} world The cabinet.
 * @param {World} dice The choices.
 * @param {string} organization The organization's code.
 * @param {Round} round The round.
 * @returns {{ kind: string, id: string, roleId?: string, withSubUnits?: boolean }[]} The recipients as the API takes them.
 */
function recipientsOf(world, dice, organization, round) {
    const whole = world.unit(organization, organization).id;
    return [
        ...(round.units ?? []).map(code => ({ kind: 'Unit', id: world.unit(organization, code).id, withSubUnits: true })),
        ...(round.roles ?? []).map(code => ({ kind: 'Position', id: whole, roleId: world.roles.find(r => r.code === code).id, withSubUnits: true })),
        ...dice.some(world.who(organization), round.people ?? 0).map(p => ({ kind: 'Person', id: p.id })),
    ];
}

/**
 * Reads everybody a round asks.
 * @param {import('../lib/client.mjs').Browser} browser The browser of whoever keeps the round.
 * @param {string} path The address of the round.
 * @returns {Promise<any[]>} The entries.
 */
async function entriesOf(browser, path) {
    const entries = [];
    for (let page = 1; ; page++) {
        const answer = await browser.get(`${path}/entries?page=${page}`);
        entries.push(...answer.items);
        if (!answer.hasNext) {
            return entries;
        }
    }
}

/**
 * Opens the document as a person asked to and confirms having read the file shown.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string} id The document.
 * @param {string} roundId The round.
 * @param {Person} person The person.
 * @returns {Promise<void>}
 */
async function confirm(world, organization, id, roundId, person) {
    const { file } = await read(world, organization, person.email, id);
    await (await at(world, organization, person.email)).post(`/api/v1/documents/${id}/acquaintance`, { roundId, fileSha256: file.sha256 });
}
