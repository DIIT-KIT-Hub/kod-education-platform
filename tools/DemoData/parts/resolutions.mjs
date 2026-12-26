// Resolutions on documents: given by the heads, handed on by the responsible people down to the fourth level, reported,
// accepted, returned, moved, cancelled and taken off the control. None of them is signed.
import { at } from '../lib/documents-core.mjs';
import { act, createDraft, finish, submit } from '../lib/documents.mjs';
import { approversOf, branchOf, count, dayOf, diceOf, headOf, positionOf, staffOf, tell, unitCodeOf } from '../lib/flow-common.mjs';
import * as texts from '../lib/flow-resolutions.mjs';

/** @typedef {import('../lib/world.mjs').World} World */
/** @typedef {import('../lib/world.mjs').Person} Person */
/** @typedef {{ id: string, unitId: string, participants: string[] }} Target A document that takes resolutions. */
/**
 * @typedef {{ author: Person, responsible: Person, helpers: Person[], informed: Person[], text: string, isControlled: boolean,
 *     due: { workingDays?: number, dueOn?: string }, below: Node[], id?: string }} Node
 * A resolution of a tree.
 */

/** How many resolutions and documents of its own an organization gets at scale 1. */
const volumes = {
    ORG: { resolutions: 68, documents: 16, found: 16 },
    FUND: { resolutions: 12, documents: 4, found: 3 },
    NORD: { resolutions: 12, documents: 4, found: 3 },
};

/** How a tree ends, by its place in the row: the open ones prevail, as on a real control board. */
const outcomes = ['fresh', 'done', 'working', 'reported', 'returned', 'done', 'moved', 'working', 'uncontrolled', 'fresh', 'done', 'reported', 'cancelled'];

/**
 * Gives resolutions in every organization.
 * @param {World} world The cabinet.
 * @returns {Promise<void>}
 */
export async function run(world) {
    for (const { code } of world.organizations.filter(o => volumes[o.code])) {
        const volume = volumes[code];
        const own = await makeDocuments(world, code, world.count(volume.documents));
        const found = await findLetters(world, code, world.count(volume.found));
        await giveResolutions(world, code, mix(own, found), world.count(volume.resolutions));
    }
}

/**
 * Puts two lists into one, an item of each in turn.
 * @template T
 * @param {T[]} first The first list.
 * @param {T[]} second The second one.
 * @returns {T[]} One list.
 */
function mix(first, second) {
    return Array.from({ length: Math.max(first.length, second.length) }).flatMap((_, i) => [first[i], second[i]]).filter(Boolean);
}

/**
 * Makes the documents: two thirds approved, the others still on their way or waiting for a signature.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {number} total How many.
 * @returns {Promise<Target[]>} The documents.
 */
async function makeDocuments(world, organization, total) {
    const made = [];
    await world.parallel(Array.from({ length: total }), 4, async (_, index) => {
        const dice = diceOf(world, `resolutions/document/${organization}/${index}`);
        const pool = texts.documents[organization];
        const [title, typeCode, essence] = pool[index % pool.length];
        const heads = world.who(organization, 'head-of-unit').filter(p => p.organization === organization);

        // The authors come from units with a head, who may then give a resolution of their own.
        const unitHead = heads[(index * 3) % heads.length];
        const { unitId } = positionOf(unitHead, organization);
        const near = staffOf(world, organization, unitId).filter(p => p !== unitHead && p.organization === organization);
        const author = near.length > 0 ? dice.pick(near) : unitHead;
        const stages = approversOf(world, dice, organization, author);
        const state = ['approved', 'approved', 'signature', 'approved', 'approved', 'approving'][index % 6];
        if (state === 'signature') {
            stages.pop();
            stages.push([{ email: headOf(world, organization).email, role: 'Sign' }]);
        }

        // Nobody stands on a route twice.
        const seen = new Set();
        const route = stages.map(s => s.filter(p => !seen.has(p.email) && seen.add(p.email))).filter(s => s.length > 0);
        const { id } = await createDraft(world, {
            organization,
            author: author.email,
            title,
            typeCode,
            unitCode: unitCodeOf(world, author, organization),
            paragraphs: [essence, 'Пропозиції та зауваження просимо надавати відповідальному виконавцеві.', 'Документ підготовлено на підставі даних підрозділів станом на початок місяця.'],
            stages: route,
        });
        await submit(world, organization, author.email, id);
        if (state === 'approving') {
            if (route.length > 1) {
                await act(world, organization, id, route[0][0].email);
            }
        } else {
            await finish(world, organization, id);
        }

        made.push({ index, id, unitId: positionOf(author, organization).unitId });
    }, `${organization} documents for resolutions`);
    return made.sort((a, b) => a.index - b.index);
}

/**
 * Finds letters that came in and were handed to their readers.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {number} most The most letters to take.
 * @returns {Promise<Target[]>} The letters.
 */
async function findLetters(world, organization, most) {
    const browser = await at(world, organization, headOf(world, organization).email);
    const types = await browser.get('/api/v1/document-types/all');
    const signed = new Set(types.filter(t => t.requiresSignedResolutions).map(t => t.id));
    const letters = [];
    const journals = (await browser.get('/api/v1/registration-journals')).filter(j => j.flow === 'Incoming');
    for (const journal of journals) {
        for (const line of (await browser.get(`/api/v1/registration-journals/${journal.id}/entries?PageSize=100`)).items) {
            if (letters.length >= most) {
                return letters;
            }

            if (line.documentId && ['InSigning', 'Signed', 'Approved'].includes(line.status)) {
                const card = await browser.get(`/api/v1/documents/${line.documentId}`);
                if (!signed.has(card.type.id) && !card.mainDocument) {
                    letters.push({ id: line.documentId, unitId: card.unit.id });
                }
            }
        }
    }

    return letters;
}

/**
 * Plans the trees of an organization and carries them out.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {Target[]} documents The documents.
 * @param {number} total How many resolutions there should be.
 * @returns {Promise<void>}
 */
async function giveResolutions(world, organization, documents, total) {
    if (documents.length === 0) {
        world.log(`  ${organization}: no document takes a resolution`);
        return;
    }

    /** @type {{ document: Target, trees: { tree: Node, outcome: string, dice: World }[] }[]} */
    const work = documents.map(document => ({ document, trees: [] }));
    let planned = 0;
    for (let index = 0; planned < total; index++) {
        const dice = diceOf(world, `resolutions/${organization}/${index}`);
        const place = work[index % work.length];
        const author = giverOf(world, dice, organization, place.document.unitId);
        const levels = [1, 2, 1, 3, 2, 1, 4, 2, 1, 3][index % 10];
        const tree = plan(world, dice, organization, author, [author], levels, null);
        place.trees.push({ tree, outcome: outcomes[index % outcomes.length], dice });
        planned += sizeOf(tree);
    }

    // The resolutions of one document go one after another, so nobody meets a change of somebody else.
    const counts = {};
    await world.parallel(work.filter(w => w.trees.length > 0), 5, async ({ document, trees }) => {
        for (const { tree, outcome, dice } of trees) {
            await world.attempt(`${organization} resolution (${outcome})`, async () => {
                await give(world, organization, document.id, tree, null);
                await settle(world, dice, organization, document.id, tree, outcome);
                count(counts, outcome);
                counts.resolutions = (counts.resolutions ?? 0) + sizeOf(tree);
            });
        }
    }, `${organization} documents with resolutions`);
    tell(world, `${organization} resolutions`, counts);
}

/**
 * Who gives a resolution on a document: the head, a deputy over the whole organization, or the head of the document's unit.
 * @param {World} world The cabinet.
 * @param {World} dice The choices.
 * @param {string} organization The organization's code.
 * @param {string} unitId The document's unit.
 * @returns {Person} The author.
 */
function giverOf(world, dice, organization, unitId) {
    // A position opens the documents of its unit and of those under it to resolutions, nothing beside them.
    const above = world.who(organization, 'deputy-head', 'head-of-unit', 'deputy-head-of-unit').filter(p => p.positions.some(at => at.organization === organization
        && ['deputy-head', 'head-of-unit', 'deputy-head-of-unit'].includes(at.role) && branchOf(world, organization, at.unitId).has(unitId))
        && nextOf(world, organization, p, [p]).length > 0);
    return above.length > 0 && dice.chance(0.55) ? dice.pick(above) : headOf(world, organization);
}

/**
 * The people somebody hands work to: those under them, the heads first; of an employee the colleagues.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {Person} person Who hands it on.
 * @param {Person[]} taken Who has a part already.
 * @returns {Person[]} The people.
 */
function nextOf(world, organization, person, taken) {
    const { unitId, role } = positionOf(person, organization);
    const people = (role === 'head' ? world.who(organization, 'deputy-head', 'head-of-unit') : staffOf(world, organization, unitId))
        .filter(p => !taken.includes(p) && positionOf(p, organization).role !== 'head');
    const leading = people.filter(p => ['head-of-unit', 'deputy-head-of-unit'].includes(positionOf(p, organization).role));
    return leading.length > 0 && role !== 'employee' ? leading : people;
}

/**
 * Plans a resolution with what its responsible person hands on.
 * @param {World} world The cabinet.
 * @param {World} dice The choices.
 * @param {string} organization The organization's code.
 * @param {Person} author Who gives it.
 * @param {Person[]} taken Who has a part above.
 * @param {number} levels How many levels there are from here down.
 * @param {number | null} within The most days it may have, null without a day above.
 * @returns {Node} The plan.
 */
function plan(world, dice, organization, author, taken, levels, within) {
    const people = nextOf(world, organization, author, taken);

    // Whoever has nobody to hand it on to is no choice while the tree goes on.
    const able = levels > 1 ? people.filter(p => nextOf(world, organization, p, [...taken, p]).length > 0) : people;
    const responsible = dice.pick(able.length > 0 ? able : people);
    const others = people.filter(p => p !== responsible);
    const helpers = dice.some(others, dice.pick([0, 0, 1, 1, 2, 3]));
    const informed = dice.some(world.who(organization).filter(p => ![author, responsible, ...helpers].includes(p)), dice.pick([0, 0, 1, 2]));
    const isRoot = taken.length === 1;
    const { due, days } = dayFor(dice, isRoot, within);
    const all = [...taken, responsible, ...helpers];
    const below = [];
    // The helpers have a part too, so they may leave nobody to hand it on to.
    if (levels > 1 && nextOf(world, organization, responsible, all).length > 0) {
        below.push(plan(world, dice, organization, responsible, all, levels - 1, days));
        if (levels === 2 && dice.chance(0.3) && nextOf(world, organization, responsible, [...all, below[0].responsible]).length > 0) {
            below.push(plan(world, dice, organization, responsible, [...all, below[0].responsible], 1, days));
        }
    }

    return { author, responsible, helpers, informed, text: dice.pick(isRoot ? texts.orders : texts.parts), isControlled: dice.chance(isRoot ? 0.65 : 0.25), due, below };
}

/**
 * Chooses the day of a resolution.
 * @param {World} dice The choices.
 * @param {boolean} isRoot Whether nothing is above it.
 * @param {number | null} within The most days it may have, null without a day above.
 * @returns {{ due: { workingDays?: number, dueOn?: string }, days: number | null }} What the request says and the days there are at least.
 */
function dayFor(dice, isRoot, within) {
    if (!isRoot) {
        // Left out, the day is that of the resolution above.
        return within === null || dice.chance(0.5) ? { due: {}, days: within } : later(dice.between(0, within));
    }

    const way = dice.random();
    if (way < 0.12) {
        return { due: {}, days: null };
    }

    if (way < 0.3) {
        return later(0);
    }

    if (way < 0.65) {
        const workingDays = dice.pick([1, 2, 3, 5, 10, 15, 30]);
        return { due: { workingDays }, days: workingDays };
    }

    return later(dice.between(1, 60));
}

/**
 * A day some days ahead.
 * @param {number} days How many.
 * @returns {{ due: { dueOn: string }, days: number }} What the request says and the days.
 */
function later(days) {
    return { due: { dueOn: dayOf(days) }, days };
}

/**
 * How many resolutions a tree holds.
 * @param {Node} node The tree.
 * @returns {number} The number.
 */
function sizeOf(node) {
    return 1 + node.below.reduce((sum, child) => sum + sizeOf(child), 0);
}

/**
 * Gives a resolution, then what its responsible person hands on.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string} documentId The document.
 * @param {Node} node The resolution; it gets its identifier.
 * @param {string | null} above The resolution it is handed on from.
 * @returns {Promise<void>}
 */
async function give(world, organization, documentId, node, above) {
    const browser = await at(world, organization, node.author.email);
    const path = above ? `/api/v1/resolutions/${above}/delegations` : `/api/v1/documents/${documentId}/resolutions`;
    const { id } = await browser.post(path, {
        text: node.text,
        dueOn: node.due.dueOn ?? null,
        workingDays: node.due.workingDays ?? null,
        isControlled: node.isControlled,
        assignees: [
            { userId: node.responsible.id, part: 'Responsible' },
            ...node.helpers.map(p => ({ userId: p.id, part: 'CoExecutor' })),
            ...node.informed.map(p => ({ userId: p.id, part: 'ForInformation' })),
        ],
    });
    node.id = id;
    for (const child of node.below) {
        await give(world, organization, documentId, child, id);
    }
}

/**
 * Changes a resolution as somebody who reads it now: every change names the revision shown.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string} documentId The document.
 * @param {Node} node The resolution.
 * @param {Person} person Who changes it.
 * @param {'POST' | 'PUT'} method The method.
 * @param {string} path What stands after the resolution's address.
 * @param {object} [body] The rest of the body.
 * @returns {Promise<void>}
 */
async function change(world, organization, documentId, node, person, method, path, body = {}) {
    const browser = await at(world, organization, person.email);
    const { items } = await browser.get(`/api/v1/documents/${documentId}/resolutions`);
    const { revision } = items.find(r => r.id === node.id);
    await browser.json(method, `/api/v1/resolutions/${node.id}/${path}`, { ...body, revision });
}

/**
 * The report of an executor, sometimes with a document of theirs.
 * @param {World} world The cabinet.
 * @param {World} dice The choices.
 * @param {string} organization The organization's code.
 * @param {string} documentId The document.
 * @param {Node} node The resolution.
 * @param {Person} person The executor.
 * @returns {Promise<void>}
 */
async function report(world, dice, organization, documentId, node, person) {
    let documentIds = [];
    if (dice.chance(0.25)) {
        const mine = await (await at(world, organization, person.email)).get('/api/v1/documents?PageSize=10');
        documentIds = mine.items.map(d => d.id).filter(id => id !== documentId).slice(0, dice.between(1, 2));
    }

    await change(world, organization, documentId, node, person, 'POST', 'reports', { userId: person.id, text: dice.pick(texts.reports), documentIds });
}

/**
 * The decision of the author about a report.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string} documentId The document.
 * @param {Node} node The resolution.
 * @param {Person} person Whose report it is.
 * @param {string | null} reason Why it is returned, null when it is accepted.
 * @returns {Promise<void>}
 */
function decide(world, organization, documentId, node, person, reason = null) {
    return reason === null
        ? change(world, organization, documentId, node, node.author, 'POST', `reports/${person.id}/acceptance`)
        : change(world, organization, documentId, node, node.author, 'POST', `reports/${person.id}/return`, { reason });
}

/**
 * Carries a resolution out whole: what was handed on first, then the reports of everybody and their acceptance.
 * @param {World} world The cabinet.
 * @param {World} dice The choices.
 * @param {string} organization The organization's code.
 * @param {string} documentId The document.
 * @param {Node} node The resolution.
 * @returns {Promise<void>}
 */
async function complete(world, dice, organization, documentId, node) {
    await completeBelow(world, dice, organization, documentId, node);
    for (const person of node.helpers) {
        await report(world, dice, organization, documentId, node, person);
        await decide(world, organization, documentId, node, person);
    }

    await report(world, dice, organization, documentId, node, node.responsible);
    if (dice.chance(0.25)) {
        await decide(world, organization, documentId, node, node.responsible, dice.pick(texts.returns));
        await report(world, dice, organization, documentId, node, node.responsible);
    }

    await decide(world, organization, documentId, node, node.responsible);
}

/**
 * Carries out everything handed on from a resolution.
 * @param {World} world The cabinet.
 * @param {World} dice The choices.
 * @param {string} organization The organization's code.
 * @param {string} documentId The document.
 * @param {Node} node The resolution.
 * @returns {Promise<void>}
 */
async function completeBelow(world, dice, organization, documentId, node) {
    for (const child of node.below) {
        await complete(world, dice, organization, documentId, child);
    }
}

/**
 * Brings a tree to the state it is left in.
 * @param {World} world The cabinet.
 * @param {World} dice The choices.
 * @param {string} organization The organization's code.
 * @param {string} documentId The document.
 * @param {Node} tree The tree.
 * @param {string} outcome The state (one of `outcomes`).
 * @returns {Promise<void>}
 */
async function settle(world, dice, organization, documentId, tree, outcome) {
    const root = (method, path, body) => change(world, organization, documentId, tree, tree.author, method, path, body);
    const says = person => report(world, dice, organization, documentId, tree, person);
    switch (outcome) {
        case 'done':
            await complete(world, dice, organization, documentId, tree);
            break;
        case 'working':
            // The first part handed on is done or a helper has reported; the rest is still under way.
            if (tree.below.length > 0) {
                await complete(world, dice, organization, documentId, tree.below[0]);
            } else if (tree.helpers.length > 0) {
                await says(tree.helpers[0]);
            }

            break;
        case 'reported':
            await completeBelow(world, dice, organization, documentId, tree);
            await says(tree.responsible);
            break;
        case 'returned':
            await completeBelow(world, dice, organization, documentId, tree);
            await says(tree.responsible);
            await decide(world, organization, documentId, tree, tree.responsible, dice.pick(texts.returns));
            break;
        case 'moved':
            await root('PUT', 'due', { day: null, workingDays: dice.between(65, 90), reason: dice.pick(texts.moves) });
            break;
        case 'uncontrolled':
            if (!tree.isControlled) {
                await root('PUT', 'control', { isControlled: true, reason: null });
            }

            await root('PUT', 'control', { isControlled: false, reason: dice.pick(texts.removals) });
            break;
        case 'cancelled':
            // What was handed on is closed first.
            for (const node of openOnes(tree)) {
                await change(world, organization, documentId, node, node.author, 'POST', 'cancellation', { reason: dice.pick(texts.cancellations) });
            }

            break;
        default:
            break;
    }
}

/**
 * The resolutions of a tree from the lowest up.
 * @param {Node} node The tree.
 * @returns {Node[]} The resolutions.
 */
function openOnes(node) {
    return [...node.below.flatMap(openOnes), node];
}
