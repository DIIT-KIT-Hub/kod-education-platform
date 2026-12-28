// The registration of documents: the organizations' own journals, letters that came in (registered by the clerks and
// handed to their readers), letters sent, internal documents, documents a journal numbers by itself, and some that
// still wait for the clerk.
import { ApiError } from '../lib/client.mjs';
import { at, authors, fieldsOf, multipart, stagesOf, typeOf, typesOf } from '../lib/documents-core.mjs';
import { act, finish, makeCompleted } from '../lib/documents.mjs';
import { docx, types as mediaTypes } from '../lib/files.mjs';
import { approversOf, branchOf, count, diceOf, headOf, positionOf, staffOf, tell, weekdayBefore, written } from '../lib/flow-common.mjs';
import * as texts from '../lib/flow-registration.mjs';

/** @typedef {import('../lib/world.mjs').World} World */
/** @typedef {import('../lib/world.mjs').Person} Person */

/** How many documents of each kind an organization gets at scale 1. */
const volumes = {
    ORG: { incoming: 108, outgoing: 26, internal: 32, numbered: 16, awaiting: 10 },
    FUND: { incoming: 24, outgoing: 7, internal: 7, numbered: 4, awaiting: 2 },
    NORD: { incoming: 22, outgoing: 7, internal: 7, numbered: 4, awaiting: 2 },
};

/** The ways a letter comes in or goes out. */
const ways = ['Email', 'Email', 'Email', 'Post', 'Post', 'Courier', 'InPerson', 'ElectronicSystem', 'Other'];

/**
 * Fills the journals of every organization.
 * @param {World} world The cabinet.
 * @returns {Promise<void>}
 */
export async function run(world) {
    for (const { code } of world.organizations.filter(o => volumes[o.code])) {
        await fill(world, code);
    }
}

/**
 * Fills the journals of one organization.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @returns {Promise<void>}
 */
async function fill(world, organization) {
    const volume = volumes[organization];
    const clerks = world.who(organization, 'records-clerk');
    const journals = await makeJournals(world, organization, clerks[0]);
    await makeTypes(world, organization, clerks[0], journals);

    const directory = await (await at(world, organization, clerks[0].email)).get('/api/v1/counterparties/options');
    const known = (Array.isArray(directory) ? directory : directory?.items ?? []).filter(c => c.kind !== 'Individual');
    const letters = await receiveLetters(world, organization, journals, known, world.count(volume.incoming));
    await sendLetters(world, organization, journals, known, letters, world.count(volume.outgoing));
    await registerInternal(world, organization, journals, world.count(volume.internal));
    await numberByJournal(world, organization, world.count(volume.numbered));
    await leaveWaiting(world, organization, world.count(volume.awaiting));
}

/**
 * Creates the organization's own journals that are not there yet.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {Person} clerk Who keeps the journals.
 * @returns {Promise<Map<string, any>>} Every journal by its code.
 */
async function makeJournals(world, organization, clerk) {
    const browser = await at(world, organization, clerk.email);
    const read = async () => new Map((await browser.get('/api/v1/registration-journals')).map(j => [j.code, j]));
    const present = await read();
    let made = 0;
    for (const [index, journal] of texts.journals[organization].entries()) {
        if (present.has(journal.code)) {
            continue;
        }

        const { units = [], ...rest } = journal;
        const body = { isActive: true, ...rest, sortOrder: 100 + index * 10, unitIds: units.map(code => world.unit(organization, code).id) };
        const created = await world.attempt(`journal ${journal.code}`, async () => {
            try {
                return await browser.post('/api/v1/registration-journals', body);
            } catch (error) {
                // A type of documents or another journal numbers the same way: the journal's code tells them apart.
                if (error instanceof ApiError && error.code === 'registration_journal_template_taken') {
                    return browser.post('/api/v1/registration-journals', { ...body, indexTemplate: '{j}-{yyyy}/{n}' });
                }

                throw error;
            }
        });
        made += created ? 1 : 0;
    }

    world.log(`  ${organization} journals: ${made} made`);
    return read();
}

/**
 * Creates the types numbered at the registration that are not there yet.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {Person} clerk Who keeps the types.
 * @param {Map<string, any>} journals The journals by their codes.
 * @returns {Promise<void>}
 */
async function makeTypes(world, organization, clerk, journals) {
    const browser = await at(world, organization, clerk.email);
    const present = await browser.get('/api/v1/document-types/all');
    let made = 0;
    for (const [index, { journal, ...type }] of texts.types[organization].entries()) {
        if (present.some(t => t.code === type.code)) {
            continue;
        }

        // Another part may have given the name to a type of its own.
        const name = present.some(t => t.name.toLowerCase() === type.name.toLowerCase()) ? `${type.name} (журнал)` : type.name;
        const created = await world.attempt(`type ${type.code}`, () => browser.post('/api/v1/document-types', {
            isContract: false,
            requiresSignedResolutions: false,
            ...type,
            name,
            sortOrder: 300 + index * 10,
            isActive: true,
            numberTemplate: '{code}-{yyyy}/{n}',
            hasOwnNumbers: false,
            defaultRouteId: null,
            fields: [],
            numberedAt: 'OnRegistration',
            journalId: journal ? journals.get(journal)?.id ?? null : null,
        }));
        made += created ? 1 : 0;
    }

    await typesOf(world, organization, true);
    world.log(`  ${organization} types numbered at the registration: ${made} made`);
}

/**
 * The clerk who registers the documents of a unit: a branch's own one when it has one, else one of the office.
 * @param {World} world The cabinet.
 * @param {World} dice The choices.
 * @param {string} organization The organization's code.
 * @param {string} unitId The unit.
 * @returns {Person} The clerk.
 */
function clerkOf(world, dice, organization, unitId) {
    const clerks = world.who(organization, 'records-clerk');
    const branches = ['LVIV', 'KYIV'].filter(code => world.units[organization].some(u => u.code === code)).map(code => world.unit(organization, code).id);
    const placeOf = clerk => branches.find(id => id === positionOf(clerk, organization).unitId) ?? null;
    const branch = branches.find(id => branchOf(world, organization, id).has(unitId)) ?? null;
    const own = clerks.filter(c => placeOf(c) === branch);
    return dice.pick(own.length > 0 ? own : clerks);
}

/**
 * The correspondent of a letter: one of the directory when there is one, else a name.
 * @param {World} dice The choices.
 * @param {any[]} known The counterparties of the directory.
 * @param {string} date The day of the letter.
 * @returns {{ name: string, facts: object }} The name and what the journal keeps.
 */
function correspondentOf(dice, known, date) {
    const [name, template] = dice.pick(texts.correspondents);
    // The choice is made whatever the directory holds, so the choices after it stay the same when it grows.
    const fromDirectory = dice.chance(0.35);
    const listed = dice.pick(known.length > 0 ? known : [null]);
    const chosen = fromDirectory ? listed : null;
    return {
        name: chosen?.name ?? name,
        facts: {
            correspondentId: chosen?.id,
            correspondentName: chosen?.name ?? name,
            correspondentNumber: template.replace('#', String(dice.between(12, 2480))),
            correspondentDate: date,
            way: dice.pick(ways),
        },
    };
}

/**
 * Registers letters that came in and hands most of them to their readers.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {Map<string, any>} journals The journals by their codes.
 * @param {any[]} known The counterparties of the directory.
 * @param {number} total How many.
 * @returns {Promise<{ id: string, unitId: string, facts: any }[]>} The letters registered now.
 */
async function receiveLetters(world, organization, journals, known, total) {
    const letters = [];
    const counts = { registered: 0 };
    await world.parallel(Array.from({ length: total }), 5, async (_, index) => {
        const dice = diceOf(world, `incoming/${organization}/${index}`);
        const [title, summary, typeCode, places] = texts.incoming[organization][index % texts.incoming[organization].length];

        // Every ninth letter of the first organization comes to a branch.
        const branch = organization === 'ORG' && index % 9 === 4 ? dice.pick(['LVIV', 'KYIV', 'KYIV-SERVICE', 'SALES']) : null;
        const unit = world.unit(organization, branch ?? dice.pick(places));
        const clerk = clerkOf(world, dice, organization, unit.id);
        const date = weekdayBefore(dice.chance(0.3) ? dice.between(1, 14) : dice.between(15, 360));
        const { name, facts } = correspondentOf(dice, known, date);
        const month = texts.months[(Number(date.slice(5, 7)) + 10) % 12];
        const filled = text => text.replace('{no}', `${dice.between(11, 340)}/${date.slice(2, 4)}`).replace('{date}', written(`${date.slice(0, 8)}01`)).replace('{month}', month);
        const journal = journalOfLetter(world, dice, organization, journals, unit.id);
        const heading = filled(title);
        const essence = filled(summary);
        const type = await typeOf(world, organization, typeCode);
        const browser = await at(world, organization, clerk.email);
        const form = {
            title: heading,
            typeId: type.id,
            organizationUnitId: unit.id,
            tags: dice.some(['контроль', 'терміново', 'постачання', 'співпраця', 'запит'], dice.pick([0, 0, 1, 1, 2])),
            fields: fieldsOf(type, {}, heading),
        };
        let id;
        try {
            ({ id } = await browser.json('POST', '/api/v1/incoming-documents', multipart({
                ...form,
                journalId: journal.id,
                ...facts,
                summary: essence,
                sheetCount: dice.between(1, 12),
                annexCount: dice.pick([0, 0, 0, 1, 1, 2, 3]),
                file: { name: `Лист від ${written(date)}.docx`, data: letterOf(name, facts, heading, essence), type: mediaTypes.docx },
            })));
        } catch (error) {
            // A rerun meets the letters of the run before.
            if (error instanceof ApiError && error.code === 'registration_duplicate') {
                count(counts, 'there before');
                return;
            }

            throw error;
        }

        counts.registered++;
        authors.set(id, clerk.email);
        letters.push({ id, unitId: unit.id, facts });
        if (dice.chance(0.72)) {
            count(counts, await handToReaders(world, dice, organization, clerk, unit.id, id, form));
        } else {
            count(counts, 'only registered');
        }
    }, `${organization} incoming letters`);
    tell(world, `${organization} incoming`, counts);
    return letters;
}

/**
 * The journal a letter goes into: the branch's own, that of the donors, or the built-in one.
 * @param {World} world The cabinet.
 * @param {World} dice The choices.
 * @param {string} organization The organization's code.
 * @param {Map<string, any>} journals The journals by their codes.
 * @param {string} unitId The unit the letter is for.
 * @returns {any} The journal.
 */
function journalOfLetter(world, dice, organization, journals, unitId) {
    const own = organization === 'ORG'
        ? ['LVIV', 'KYIV'].find(code => branchOf(world, organization, world.unit(organization, code).id).has(unitId))
        : organization === 'FUND' && dice.chance(0.4) ? 'DONORS' : null;
    return journals.get(`IN-${own}`) ?? journals.get('IN');
}

/**
 * The file of a letter that came in.
 * @param {string} name Who wrote it.
 * @param {any} facts Its number and day.
 * @param {string} title Its title.
 * @param {string} summary What it says.
 * @returns {Buffer} The .docx file.
 */
function letterOf(name, facts, title, summary) {
    return docx(title, [
        `${name}`,
        `№ ${facts.correspondentNumber} від ${written(facts.correspondentDate)}`,
        'Шановні колеги!',
        summary,
        'Просимо розглянути цей лист і повідомити про ухвалене рішення в узгоджений строк. За потреби готові надати додаткові матеріали та пояснення.',
        'Сподіваємося на подальшу плідну співпрацю.',
        'З повагою, уповноважений представник',
    ]);
}

/**
 * Sends a registered letter to its readers: the leadership, then whoever works with it.
 * @param {World} world The cabinet.
 * @param {World} dice The choices.
 * @param {string} organization The organization's code.
 * @param {Person} clerk The clerk who registered it.
 * @param {string} unitId The unit it is for.
 * @param {string} id The document.
 * @param {object} form What the form of the document holds.
 * @returns {Promise<string>} How far it went.
 */
async function handToReaders(world, dice, organization, clerk, unitId, id, form) {
    const leader = dice.pick(world.who(organization, 'head', 'deputy-head'));
    const workers = staffOf(world, organization, unitId).filter(p => p !== leader && p !== clerk);
    const heads = workers.filter(p => positionOf(p, organization).role === 'head-of-unit');
    const responsible = dice.pick(heads.length > 0 ? heads : workers.length > 0 ? workers : world.who(organization, 'head-of-unit').filter(p => p !== leader));
    const informed = dice.some(workers.filter(p => p !== responsible), dice.between(0, 2));
    const stages = [
        [{ email: leader.email, role: 'Acknowledge' }],
        [{ email: responsible.email, role: dice.chance(0.3) ? 'Approve' : 'Acknowledge' }, ...informed.map(p => ({ email: p.email, role: 'Inform' }))],
    ];
    const browser = await at(world, organization, clerk.email);
    const { revision, counterparties } = await browser.get(`/api/v1/documents/${id}/edit`);
    await browser.json('PUT', `/api/v1/documents/${id}`, multipart({
        ...form,
        revision,
        counterpartyIds: counterparties.map(c => c.id),
        stages: stagesOf(world, stages, [dice.pick([null, 1, 2, 3]), dice.pick([null, 5, 10, 14])]),
        submit: true,
    }));
    const way = dice.random();
    if (way < 0.62) {
        await finish(world, organization, id);
        return 'read by everybody';
    }

    if (way < 0.82) {
        await act(world, organization, id, leader.email);
        return 'waiting for the unit';
    }

    return 'waiting for the leadership';
}

/**
 * Makes letters of the organization and registers them as outgoing, a part as answers to letters that came in.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {Map<string, any>} journals The journals by their codes.
 * @param {any[]} known The counterparties of the directory.
 * @param {{ id: string, unitId: string, facts: any }[]} letters The letters that came in.
 * @param {number} total How many.
 * @returns {Promise<void>}
 */
async function sendLetters(world, organization, journals, known, letters, total) {
    let answers = 0;
    await world.parallel(Array.from({ length: total }), 4, async (_, index) => {
        const dice = diceOf(world, `outgoing/${organization}/${index}`);
        const [title, essence] = texts.outgoing[index % texts.outgoing.length];
        const answered = index % 5 < 3 ? letters[index] : null;
        const author = authorOf(world, dice, organization, answered?.unitId);
        const { name, facts } = correspondentOf(dice, known, weekdayBefore(0));
        const to = answered ? answered.facts.correspondentName : name;
        const { id } = await makeCompleted(world, {
            organization,
            author: author.email,
            title: `${title} (${to})`.slice(0, 200),
            typeCode: 'LETTER_OUT',
            paragraphs: [
                `Кому: ${to}`,
                ...(answered ? [`На № ${answered.facts.correspondentNumber} від ${written(answered.facts.correspondentDate)}`] : []),
                essence,
                'Висловлюємо сподівання на подальшу взаємовигідну співпрацю. Для уточнення деталей просимо звертатися до виконавця листа.',
            ],
            stages: approversOf(world, dice, organization, author),
        });
        const { unitId } = positionOf(author, organization);
        const clerk = clerkOf(world, dice, organization, unitId);
        const own = organization === 'ORG' && branchOf(world, organization, world.unit(organization, 'LVIV').id).has(unitId) ? 'OUT-LVIV' : 'OUT';
        await (await at(world, organization, clerk.email)).post(`/api/v1/documents/${id}/registration`, {
            journalId: (journals.get(own) ?? journals.get('OUT')).id,
            facts: {
                correspondentId: (answered ? answered.facts.correspondentId : facts.correspondentId) ?? null,
                correspondentName: to,
                way: facts.way,
                summary: essence,
                sheetCount: dice.between(1, 3),
                annexCount: dice.between(0, 2),
            },
            answersDocumentId: answered?.id ?? null,
        });
        answers += answered ? 1 : 0;
    }, `${organization} outgoing letters`);
    world.log(`  ${organization} outgoing letters that answer an incoming one: ${answers}`);
}

/**
 * Picks an author among the staff who are no heads of the organization.
 * @param {World} world The cabinet.
 * @param {World} dice The choices.
 * @param {string} organization The organization's code.
 * @param {string} [unitId] The unit the author works in, when somebody there may write.
 * @returns {Person} The author.
 */
function authorOf(world, dice, organization, unitId) {
    const roles = ['employee', 'head-of-unit', 'deputy-head-of-unit', 'hr-specialist'];
    // Somebody whose main position is in another organization is left to that one.
    const mainly = p => p.organization === organization;
    const near = unitId ? staffOf(world, organization, unitId, ...roles).filter(mainly) : [];
    return dice.pick(near.length > 0 ? near : world.who(organization, ...roles).filter(mainly));
}

/**
 * Makes internal documents and registers them by hand.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {Map<string, any>} journals The journals by their codes.
 * @param {number} total How many.
 * @returns {Promise<void>}
 */
async function registerInternal(world, organization, journals, total) {
    await world.parallel(Array.from({ length: total }), 4, async (_, index) => {
        const dice = diceOf(world, `internal/${organization}/${index}`);
        const [title, typeCode, journalCode, essence] = texts.internal[organization][index % texts.internal[organization].length];
        const author = authorOf(world, dice, organization);
        const heading = `${title} (${positionOf(author, organization).unit})`;
        // A file of the author's own: one the cabinet made prints its number, so it could not get another one now.
        const data = docx(heading, [essence, `Підготував: ${author.name}, ${positionOf(author, organization).title ?? 'працівник'}.`]);
        const { id } = await makeCompleted(world, {
            organization,
            author: author.email,
            title: heading,
            typeCode,
            file: { name: `${title}.docx`, data, type: mediaTypes.docx },
            stages: approversOf(world, dice, organization, author),
        });
        const clerk = clerkOf(world, dice, organization, positionOf(author, organization).unitId);
        await (await at(world, organization, clerk.email)).post(`/api/v1/documents/${id}/registration`, {
            journalId: (journals.get(journalCode) ?? journals.get('INT')).id,
            facts: { summary: essence, sheetCount: dice.between(1, 6), annexCount: dice.between(0, 2) },
        });
    }, `${organization} internal documents`);
}

/**
 * Makes documents whose journal numbers them as soon as their route is over.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {number} total How many.
 * @returns {Promise<void>}
 */
async function numberByJournal(world, organization, total) {
    const codes = texts.types[organization].filter(t => t.journal).map(t => t.code);
    let numbered = 0;
    await world.parallel(Array.from({ length: total }), 4, async (_, index) => {
        const dice = diceOf(world, `numbered/${organization}/${index}`);
        const typeCode = codes[index % codes.length];
        const pool = texts.numbered[typeCode];
        const [title, essence] = pool[Math.floor(index / codes.length) % pool.length];
        const author = typeCode === 'ORDER_STAFF'
            ? dice.pick(world.who(organization, 'hr-specialist'))
            : dice.pick(world.who(organization, 'records-clerk', 'head-of-unit').filter(p => p.organization === organization));
        const { number } = await makeCompleted(world, {
            organization,
            author: author.email,
            title,
            typeCode,
            paragraphs: [essence, 'Керівникам підрозділів довести зміст документа до відома працівників.', 'Контроль за виконанням залишаю за собою.'],
            stages: approversOf(world, dice, organization, author),
        });
        numbered += number ? 1 : 0;
    }, `${organization} documents numbered by their journal`);
    world.log(`  ${organization} numbered at the end of the route: ${numbered}`);
}

/**
 * Makes completed documents that still wait for the clerk to register them.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {number} total How many.
 * @returns {Promise<void>}
 */
async function leaveWaiting(world, organization, total) {
    const hasMinutes = texts.types[organization].some(t => t.code === 'MINUTES_MEET');
    await world.parallel(Array.from({ length: total }), 4, async (_, index) => {
        const dice = diceOf(world, `awaiting/${organization}/${index}`);
        const asMinutes = hasMinutes && index % 2 === 0;
        const [title, essence] = asMinutes ? texts.minutes[(index / 2) % texts.minutes.length] : texts.outgoing[(index + 7) % texts.outgoing.length];
        const author = authorOf(world, dice, organization);
        await makeCompleted(world, {
            organization,
            author: author.email,
            title,
            typeCode: asMinutes ? 'MINUTES_MEET' : 'LETTER_OUT',
            paragraphs: [essence, `Підготував: ${author.name}. Головував: ${headOf(world, organization).name}.`],
            stages: approversOf(world, dice, organization, author),
        });
    }, `${organization} documents that wait for the registration`);
}
