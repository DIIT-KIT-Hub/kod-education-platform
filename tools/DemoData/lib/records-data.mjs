// What contracts.mjs, appeals.mjs and casefiles.mjs share: days, made up people, codes and addresses, a workbook, a
// draft that names counterparties.
import { at, authors, fieldsOf, htmlOf, multipart, stagesOf, typeOf, unitOf } from './documents-core.mjs';
import { zip } from './files.mjs';

/** @typedef {import('./world.mjs').World} World */

const dayFormat = new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/Kyiv' });

/**
 * A day counted from today by the calendar of Kyiv.
 * @param {number} [offset] How many days later (earlier when negative).
 * @returns {string} The day (`yyyy-MM-dd`).
 */
export function day(offset = 0) {
    return addDays(dayFormat.format(new Date()), offset);
}

/**
 * A day some days after another one.
 * @param {string} from The day.
 * @param {number} days How many days later.
 * @returns {string} The day.
 */
export function addDays(from, days) {
    return new Date(Date.parse(`${from}T00:00:00Z`) + days * 86_400_000).toISOString().slice(0, 10);
}

/**
 * A day as people write it.
 * @param {string} value The day (`yyyy-MM-dd`).
 * @returns {string} The day (`dd.MM.yyyy`).
 */
export function written(value) {
    return value.split('-').reverse().join('.');
}

/**
 * Takes the items of a plan evenly, so that a small volume has something of every kind.
 * @template T
 * @param {T[]} plan The plan.
 * @param {number} count How many items are wanted.
 * @returns {T[]} The items.
 */
export function spread(plan, count) {
    return Array.from({ length: count }, (_, index) => plan[Math.floor((index * plan.length) / count)]);
}

/**
 * A list with each item repeated.
 * @template {string} T
 * @param {Record<T, number>} shares How many times each item stands in it.
 * @returns {T[]} The list.
 */
export function plan(shares) {
    return Object.entries(shares).flatMap(([item, times]) => Array.from({ length: times }, () => item));
}

/**
 * A made up code of a legal entity with a right check digit, from numbers no register has reached.
 * @param {number} index Which one.
 * @returns {string} Eight digits.
 */
export function companyCode(index) {
    const digits = String(5_910_000 + index * 37);
    const weights = [7, 1, 2, 3, 4, 5, 6];
    const sum = shift => [...digits].reduce((total, digit, place) => total + Number(digit) * (weights[place] + shift), 0) % 11;
    const first = sum(0);
    return digits + (first === 10 ? sum(2) % 10 : first);
}

/**
 * A made up taxpayer number with a right check digit, of a day of birth in the far future, so it is nobody's.
 * @param {number} index Which one.
 * @returns {string} Ten digits.
 */
export function taxNumber(index) {
    const digits = String(991_000_000 + index * 1_237);
    const weights = [-1, 5, 7, 9, 4, 6, 10, 5, 7];
    const sum = [...digits].reduce((total, digit, place) => total + Number(digit) * weights[place], 0);
    return digits + ((((sum % 11) + 11) % 11) % 10);
}

const women = {
    first: ['Олена', 'Ірина', 'Наталія', 'Оксана', 'Марія', 'Людмила', 'Галина', 'Світлана', 'Віра', 'Леся', 'Дарина', 'Юлія'],
    middle: ['Іванівна', 'Петрівна', 'Василівна', 'Миколаївна', 'Андріївна', 'Степанівна', 'Богданівна', 'Олегівна'],
};
const men = {
    first: ['Андрій', 'Сергій', 'Василь', 'Микола', 'Петро', 'Богдан', 'Олег', 'Тарас', 'Юрій', 'Роман', 'Дмитро', 'Павло'],
    middle: ['Іванович', 'Петрович', 'Васильович', 'Миколайович', 'Андрійович', 'Степанович', 'Богданович', 'Олегович'],
};
const surnames = [
    'Вербовенко', 'Грушевенко', 'Дубравенко', 'Житниченко', 'Калиненко', 'Лозовенко', 'Медунченко', 'Ожиненко', 'Польовенко',
    'Росяненко', 'Смеречук', 'Тополенко', 'Чебрецюк', 'Яблунчук', 'Барвінчук', 'Волошкевич', 'Джерельчук', 'Криничук', 'Липовчук',
    'Маківчук', 'Нивченко', 'Озеренко', 'Перевесло', 'Ромашкевич', 'Сонячник', 'Терновенко', 'Хмеленко', 'Ясенчук', 'Горицвіт', 'Любисток',
];
const towns = ['м. Зразкове', 'м. Вишнедолинськ', 'с. Калинові Роси', 'смт Озерний Гай', 'м. Старолипськ', 'с. Верхні Криниці', 'м. Новоясенівськ', 'с. Медунове'];
const streets = ['вул. Садова', 'вул. Лугова', 'вул. Соняшникова', 'просп. Зоряний', 'вул. Джерельна', 'пров. Тихий', 'вул. Яблунева', 'бульв. Каштановий', 'вул. Польова'];

/**
 * A made up person.
 * @param {World} world The cabinet.
 * @returns {{ last: string, name: string, formal: string }} The surname, the full name, the name for a greeting.
 */
export function madeUpPerson(world) {
    const names = world.chance(0.5) ? women : men;
    const last = world.pick(surnames);
    const formal = `${world.pick(names.first)} ${world.pick(names.middle)}`;
    return { last, name: `${last} ${formal}`, formal };
}

/**
 * A made up address of a town that does not exist.
 * @param {World} world The cabinet.
 * @param {boolean} [home] Whether it is a home (with a flat now and then).
 * @returns {string} The address.
 */
export function madeUpAddress(world, home = false) {
    const flat = home && world.chance(0.6) ? `, кв. ${world.between(1, 140)}` : '';
    return `${world.pick(towns)}, ${world.pick(streets)}, буд. ${world.between(1, 120)}${flat}`;
}

/**
 * A telephone number nobody has.
 * @param {World} world The cabinet.
 * @returns {string} The number.
 */
export function madeUpPhone(world) {
    return `+380 44 000 ${String(world.between(0, 99)).padStart(2, '0')} ${String(world.between(0, 99)).padStart(2, '0')}`;
}

/** Escapes a text for XML. */
const xml = text => text.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');

/**
 * An Excel workbook of one sheet of texts.
 * @param {string[][]} rows The rows; an empty text is an empty cell.
 * @returns {Buffer} The .xlsx file.
 */
export function xlsx(rows) {
    const head = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>';
    const main = 'http://schemas.openxmlformats.org/spreadsheetml/2006/main';
    const office = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships';
    const packaged = 'http://schemas.openxmlformats.org/package/2006';
    const sheet = rows.map((cells, row) => {
        const filled = cells.map((text, column) => (text
            ? `<c r="${String.fromCharCode(65 + column)}${row + 1}" t="inlineStr"><is><t xml:space="preserve">${xml(text)}</t></is></c>`
            : ''));
        return `<row r="${row + 1}">${filled.join('')}</row>`;
    });
    const files = {
        '[Content_Types].xml': `<Types xmlns="${packaged}/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>`,
        '_rels/.rels': `<Relationships xmlns="${packaged}/relationships"><Relationship Id="rId1" Type="${office}/officeDocument" Target="xl/workbook.xml"/></Relationships>`,
        'xl/workbook.xml': `<workbook xmlns="${main}" xmlns:r="${office}"><sheets><sheet name="Контрагенти" sheetId="1" r:id="rId1"/></sheets></workbook>`,
        'xl/_rels/workbook.xml.rels': `<Relationships xmlns="${packaged}/relationships"><Relationship Id="rId1" Type="${office}/worksheet" Target="worksheets/sheet1.xml"/></Relationships>`,
        'xl/worksheets/sheet1.xml': `<worksheet xmlns="${main}"><sheetData>${sheet.join('')}</sheetData></worksheet>`,
    };
    return zip(Object.entries(files).map(([name, text]) => ({ name, data: Buffer.from(head + text, 'utf8') })));
}

/**
 * Makes a draft that names counterparties, which `createDraft` of documents.mjs does not take.
 * @param {World} world The cabinet.
 * @param {import('./documents.mjs').Draft & { counterpartyIds: string[] }} draft The document.
 * @returns {Promise<string>} The document's identifier.
 */
export async function draftWithCounterparties(world, draft) {
    const browser = await at(world, draft.organization, draft.author);
    const type = await typeOf(world, draft.organization, draft.typeCode);
    const { id } = await browser.json('POST', '/api/v1/documents', multipart({
        title: draft.title,
        description: draft.description,
        typeId: type.id,
        fields: fieldsOf(type, draft.fields ?? {}, draft.title),
        tags: draft.tags,
        counterpartyIds: draft.counterpartyIds,
        organizationUnitId: unitOf(world, draft.organization, draft.author, draft.unitCode),
        stages: stagesOf(world, draft.stages, draft.stageDays),
        submit: false,
        bodyHtml: htmlOf(draft.title, draft.paragraphs),
    }));
    authors.set(id, draft.author);
    await browser.post(`/api/v1/documents/${id}/composition`);
    return id;
}

/**
 * The people of some units of an organization, by the unit of any position they hold there.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string[]} codes The units' codes.
 * @param {string[]} [roles] The roles' codes; none means any.
 * @returns {import('./world.mjs').Person[]} The people; everybody of the organization when nobody works in those units.
 */
export function peopleOf(world, organization, codes, roles = []) {
    const units = new Set((world.units[organization] ?? []).filter(u => codes.includes(u.code)).map(u => u.id));
    const everybody = world.who(organization, ...roles);
    const found = everybody.filter(p => p.positions.some(q => q.organization === organization && units.has(q.unitId)));
    return found.length > 0 ? found : everybody;
}

/**
 * Who keeps the records of an organization: the clerks first, then the head.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @returns {import('./world.mjs').Person[]} The people.
 */
export function keepersOf(world, organization) {
    const clerks = world.who(organization, 'records-clerk');
    return [...clerks, ...world.who(organization, 'head').filter(p => !clerks.includes(p))];
}
