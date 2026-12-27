// What the functions of documents.mjs and documents-extra.mjs share: the form of a document, its types, who wrote it.
import { hash } from './files.mjs';

/** The types of documents of each organization, read once (and again for a code that is not there yet). */
const catalogs = new WeakMap();

/** The authors of the documents made in this run by the documents' identifiers. */
export const authors = new Map();

/** The last decision under way of each person: the cabinet takes one decision of a person at a time. */
const lanes = new Map();

/** The values of a type's text fields nobody filled in, by a word of the field's label. */
const samples = [
    [/порядок денний|обсяг/i, ['1. Стан виконання плану. 2. Розподіл завдань. 3. Різне.', '1. Підсумки періоду. 2. План на наступний місяць.']],
    [/порядок/i, ['За актом протягом п’яти робочих днів', 'Щомісяця за підсумками виконаних робіт']],
    [/мета/i, ['Робоча зустріч із партнерами', 'Огляд об’єкта та узгодження плану робіт']],
    [/повноваження/i, ['Отримання товарно-матеріальних цінностей і підписання накладних']],
    [/обґрунтування|опис/i, ['Потребу визначено за результатами роботи підрозділу за квартал', 'Попередні запаси використано, потреба підтверджена розрахунком']],
    [/на №/i, ['14/02-118', '01-27/356', '208/В', '03-11/74']],
    [/телефон/i, ['внутрішній 114', 'внутрішній 207', 'внутрішній 318']],
    [/піб|працівник|здобувач|волонтер|відвідувач|головував|голова|секретар|керівник|представник|відповідальн|хто |кому/i, ['Калиновська Мирослава Остапівна', 'Дубравний Лев Орестович', 'Ясенко Злата Миронівна', 'Вербицький Назар Юхимович']],
    [/посада/i, ['Провідний фахівець', 'Фахівець I категорії', 'Менеджер', 'Інженер']],
    [/підрозділ/i, ['Відділ продажу', 'Канцелярія', 'Бухгалтерія', 'Служба підтримки']],
    [/клас|груп/i, ['9-А', '10-Б', 'Група ІТ-21']],
    [/спеціальн/i, ['Комп’ютерні науки', 'Менеджмент']],
    [/дисциплін/i, ['Інформатика', 'Математика']],
    [/місце|куди/i, ['Львів', 'Одеса', 'Вінниця', 'Полтава']],
    [/донор/i, ['Програма «Громада поруч»', 'Програма «Простір для дітей»']],
    [/про[єе]кт/i, ['Тепла зима', 'Книга кожній дитині', 'Відновлені класи', 'Сад громади']],
    [/покупець|контрагент|постачальник|кореспондент|адресат|виконавець/i, ['ТОВ «Світанкова долина»', 'ТОВ «Кленовий лист»', 'ПП «Майстерня рішень»', 'ТОВ «Дубовий гай»']],
    [/послуг/i, ['Технічне обслуговування', 'Прибирання приміщень', 'Перевезення вантажів']],
    [/умови/i, ['Доставка на склад покупця', 'Самовивіз зі складу']],
    [/версія/i, ['1.0', '1.1', '2.0']],
    [/предмет|передається/i, ['Офісна техніка', 'Канцелярське приладдя', 'Меблі для робочих місць', 'Мережеве обладнання']],
    [/призначення/i, ['Господарські витрати', 'Придбання матеріалів', 'Витрати на відрядження']],
    [/причина|підстав/i, ['Виробнича потреба', 'Службова записка керівника підрозділу', 'Заява працівника']],
];

/**
 * Runs the work of a person after what the same person already began.
 * @template T
 * @param {string} key The person.
 * @param {() => Promise<T>} work The work.
 * @returns {Promise<T>} Its result.
 */
export function inTurn(key, work) {
    const next = (lanes.get(key) ?? Promise.resolve()).then(work, work);
    lanes.set(key, next.catch(() => null));
    return next;
}

/**
 * The browser of a person at the addresses of an organization.
 * @param {import('./world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string} email The person.
 * @returns {Promise<import('./client.mjs').Browser>} The browser.
 */
export async function at(world, organization, email) {
    // Whoever does not work there takes part as a guest, once the route that names them admitted them.
    return (await world.as(email)).in(organization, world.people.find(p => p.email === email)?.worksIn(organization) === false);
}

/**
 * The types of documents of an organization with their codes and own fields.
 * @param {import('./world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {boolean} [again] Reads them again.
 * @returns {Promise<any[]>} The active types.
 */
export async function typesOf(world, organization, again = false) {
    const known = catalogs.get(world) ?? {};
    catalogs.set(world, known);
    if (again || !known[organization]) {
        known[organization] = (async () => (await (await world.admin()).in(organization).get('/api/v1/document-types/all')).filter(t => t.isActive))();
        known[organization].catch(() => delete known[organization]);
    }

    return known[organization];
}

/**
 * Finds a type by its code.
 * @param {import('./world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string} code The type's code (`Order`, `Memo`, `Letter`…).
 * @returns {Promise<any>} The type.
 */
export async function typeOf(world, organization, code) {
    const same = type => type.code.toLowerCase() === code.toLowerCase();
    const found = (await typesOf(world, organization)).find(same) ?? (await typesOf(world, organization, true)).find(same);
    if (!found) {
        throw new Error(`The organization ${organization} has no active type of documents ${code}.`);
    }

    return found;
}

/**
 * A fitting value of a type's own field.
 * @param {any} field The definition of the field.
 * @param {string} seed What the value follows.
 * @returns {string} The value.
 */
function sampleOf(field, seed) {
    const number = hash(`${seed}/${field.key}`);
    switch (field.kind) {
        case 'Number':
            // What was spent stays below what was received.
            if (/витрачено|використано/i.test(field.label)) {
                return String(1000 + (number % 60) * 250);
            }

            return String(/сум|варт|ціна|бюджет|грн/i.test(field.label) ? 16_000 + (number % 480) * 250 : 1 + (number % 30));
        case 'Date': {
            // A period ends after it begins, whatever the days of its two fields come to.
            const ahead = /кінець|кінцевий|останній|(^|\s)до$|термін|строк/i.test(field.label) ? 15 + (number % 45) : (number % 30) - 18;
            return new Date(Date.now() + ahead * 86_400_000).toISOString().slice(0, 10);
        }
        case 'Choice':
            return field.options[number % field.options.length];
        case 'Flag':
            return 'true';
        default: {
            const texts = samples.find(([word]) => word.test(field.label))?.[1] ?? ['Відповідно до затвердженого плану роботи'];
            return texts[number % texts.length].slice(0, field.maxLength ?? 500);
        }
    }
}

/**
 * The values of a type's own fields: those given, a fitting one for every required field left out, and with `all` for
 * the optional ones too.
 * @param {any} type The type.
 * @param {Record<string, unknown>} given The values by the fields' keys.
 * @param {string} seed What the made up values follow.
 * @param {boolean} [all] Whether to fill in the optional fields.
 * @returns {{ key: string, value: string }[]} The values.
 */
export function fieldsOf(type, given, seed, all = false) {
    return type.fields.flatMap(field => {
        const value = given[field.key];
        if (value !== undefined && value !== null) {
            return [{ key: field.key, value: String(value) }];
        }

        return field.isRequired || all ? [{ key: field.key, value: sampleOf(field, seed) }] : [];
    });
}

/**
 * Adds fields to a form as the cabinet's client names them (`stages[0].participants[1].userId`).
 * @param {FormData} body The form.
 * @param {Record<string, any>} fields The fields.
 * @param {string} [prefix] What stands before their names.
 */
function append(body, fields, prefix = '') {
    for (const [name, value] of Object.entries(fields)) {
        (Array.isArray(value) ? value : [value]).forEach((item, index) => {
            if (item === null || item === undefined) {
                return;
            }

            if (item.data) {
                body.append(prefix + name, new Blob([item.data], { type: item.type }), item.name);
            } else if (typeof item === 'object') {
                append(body, item, `${prefix}${name}[${index}].`);
            } else {
                body.append(prefix + name, String(item));
            }
        });
    }
}

/**
 * A multipart form with nested lists and files.
 * @param {Record<string, any>} fields The fields; a file is `{ name, data, type }`.
 * @returns {() => FormData} A function that builds the form (a request may be sent again).
 */
export function multipart(fields) {
    return () => {
        const body = new FormData();
        append(body, fields);
        return body;
    };
}

/** Escapes a text for HTML. */
const escape = text => text.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');

/**
 * The text of a document as the editor writes it. A paragraph that begins with a tag is taken as HTML (`<ol>…`,
 * `<table>…`).
 * @param {string} _title The title, which is left out: the cabinet prints it above the text itself.
 * @param {string[]} paragraphs The paragraphs.
 * @returns {string} The HTML.
 */
export function htmlOf(_title, paragraphs) {
    return paragraphs.map(text => (/^<[a-z]/.test(text) ? text : `<p style="text-align: justify">${escape(text)}</p>`)).join('');
}

/**
 * The stages of a route as the API takes them.
 * @param {import('./world.mjs').World} world The cabinet.
 * @param {any[][]} stages The participants of each stage: `{ email, role }`, or an address `{ groupId, role }` or `{ unitId, roleId, role }`.
 * @param {(number | null)[]} [days] The days each stage has.
 * @returns {any[]} The stages.
 */
export function stagesOf(world, stages, days = []) {
    return stages.map((participants, index) => ({
        participants: participants.map(p => {
            if (p.groupId) {
                return { sourceKind: 'Group', sourceId: p.groupId, role: p.role };
            }

            return p.unitId
                ? { sourceKind: 'Position', sourceId: p.unitId, roleId: p.roleId, role: p.role }
                : { userId: world.person(p.email).id, role: p.role };
        }),
        daysLimit: days[index] ?? null,
    }));
}

/**
 * The unit a person writes documents of by default: their main position in the organization.
 * @param {import('./world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string} email The author.
 * @param {string} [code] The unit's code, when it is another one.
 * @returns {string} The unit's identifier.
 */
export function unitOf(world, organization, email, code) {
    if (code) {
        return world.unit(organization, code).id;
    }

    const positions = world.person(email).positions.filter(p => p.organization === organization);
    if (positions.length === 0) {
        throw new Error(`${email} has no position in ${organization}, so may not write documents there.`);
    }

    return (positions.find(p => p.isPrimary) ?? positions[0]).unitId;
}

/**
 * Decides on a document that waits for a person.
 * @param {import('./world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string} id The document.
 * @param {string} email Who decides.
 * @param {string | null} [comment] What they write when they approve.
 * @returns {Promise<'approved' | 'acknowledged' | 'none'>} What was done.
 */
export function decide(world, organization, id, email, comment = null) {
    return inTurn(email, async () => {
        const browser = await at(world, organization, email);
        const { actions, submittedAt } = await browser.get(`/api/v1/documents/${id}`);
        if (actions.canApprove) {
            await browser.post(`/api/v1/documents/${id}/approval`, { submittedAt, comment });
            return 'approved';
        }

        if (actions.canAcknowledge) {
            await browser.post(`/api/v1/documents/${id}/acknowledgement`, { submittedAt });
            return 'acknowledged';
        }

        return 'none';
    });
}

/**
 * Has the people a document waits for approve or acknowledge it, stage after stage.
 * @param {import('./world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string} id The document.
 * @param {{ most?: number, comments?: (string | null)[] }} [options] The most decisions (all of them by default) and what those who approve write.
 * @returns {Promise<any>} The card after the last decision, as its author sees it.
 */
export async function advance(world, organization, id, { most = Infinity, comments = [] } = {}) {
    // The author's own sign-in, when this run made the document: one administrator would soon meet the limit of requests.
    const browser = authors.has(id) ? await at(world, organization, authors.get(id)) : (await world.admin()).in(organization);
    let made = 0;
    for (;;) {
        const card = await browser.get(`/api/v1/documents/${id}`);
        const before = made;
        for (const participant of awaitedOf(card, 'Approve', 'Acknowledge')) {
            const person = world.people.find(p => p.id === participant.userId && p.canSignIn);
            if (made < most && person && (await decide(world, organization, id, person.email, comments[made] ?? null)) !== 'none') {
                made++;
            }
        }

        if (card.status !== 'InSigning' || made === before) {
            return card;
        }
    }
}

/**
 * The participants a document waits for now.
 * @param {any} card The card.
 * @param {...string} roles Their roles.
 * @returns {any[]} The participants.
 */
export function awaitedOf(card, ...roles) {
    return (card.stages.find(s => s.isCurrent)?.participants ?? []).filter(p => p.status === 'Pending' && roles.includes(p.role));
}
