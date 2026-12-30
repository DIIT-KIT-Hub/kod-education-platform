// The documents' catalogs: packs of types, letterheads, the organizations' own types, shared and personal routes,
// .docx templates.
import { docx, form, types as media } from '../lib/files.mjs';
import { defaultRoutes, documentTypes, letterheads, templates } from '../lib/catalogs-data.mjs';
import { personalRoutes, sharedRoutes } from '../lib/catalogs-routes.mjs';
import { unlessTaken } from '../lib/catalogs-staff.mjs';
import { keeperOf } from './structure.mjs';

/** The packs each organization installs. */
const packs = { ORG: ['hr', 'education'], FUND: ['hr'], NORD: [] };

/** Types of a pack left out: this name is the one the documents' part gives to an ordinary type of its own. */
const leftOut = new Set(['EDUCATION-ORDER']);

/**
 * Reads the types of an organization, the inactive ones too.
 * @param {import('../lib/client.mjs').Browser} keeper The person who keeps the types.
 * @returns {Promise<Map<string, any>>} The types by their codes in capitals.
 */
async function readTypes(keeper) {
    return new Map((await keeper.get('/api/v1/document-types/all')).map(type => [type.code.toUpperCase(), type]));
}

/**
 * Installs a pack: every type of it that is not there yet, and its route when the organization has its positions.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {import('../lib/client.mjs').Browser} keeper The person who keeps the types.
 * @param {string} id The pack.
 * @returns {Promise<void>}
 */
async function installPack(world, organization, keeper, id) {
    const pack = await keeper.get(`/api/v1/document-packs/${id}`);
    const codes = pack.types.filter(type => type.state === 'New' && !leftOut.has(type.code.toUpperCase())).map(type => type.code);
    const includeRoute = pack.route.state === 'New';
    if (codes.length === 0 && !includeRoute) {
        return;
    }

    const made = await keeper.post(`/api/v1/document-packs/${id}/installation`, { codes, includeRoute });
    world.log(`  ${organization}: pack ${id}: ${made.types.length} types${made.routeName ? `, route «${made.routeName}»` : `, no route (${pack.route.state})`}`);
}

/**
 * Creates the letterheads an organization lacks.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {import('../lib/client.mjs').Browser} keeper The person who keeps them.
 * @returns {Promise<Map<string, string>>} The identifiers by the names.
 */
async function writeLetterheads(world, organization, keeper) {
    const read = async () => new Map((await keeper.get('/api/v1/letterheads')).map(l => [l.name, l.id]));
    const known = await read();
    await world.parallel(letterheads[organization].filter(l => !known.has(l.name)), 2, async letterhead => {
        const body = { isActive: true, usesDocumentUnit: false, ...letterhead };
        await unlessTaken(world, letterhead.name, async () => {
            const { id } = await keeper.post('/api/v1/letterheads', body);
            // A new letterhead is always active: an old one is put aside by a change.
            if (!body.isActive) {
                const { revision } = (await keeper.get('/api/v1/letterheads')).find(l => l.id === id);
                await keeper.put(`/api/v1/letterheads/${id}`, { ...body, revision });
            }
        });
    }, `${organization}: letterheads`);
    return read();
}

/**
 * Creates the organization's own types it lacks, without their default routes: those are written for the types.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {import('../lib/client.mjs').Browser} keeper The person who keeps them.
 * @param {Map<string, string>} heads The letterheads' identifiers by their names.
 * @returns {Promise<void>}
 */
async function writeTypes(world, organization, keeper, heads) {
    const known = await readTypes(keeper);
    await world.parallel(documentTypes[organization].filter(t => !known.has(t.code)), 1, async type => {
        const { route, print, ...own } = type;
        const { letterhead, ...requisites } = print ?? {};
        await unlessTaken(world, type.name, () => keeper.post('/api/v1/document-types', {
            isActive: true,
            numberTemplate: null,
            hasOwnNumbers: false,
            defaultRouteId: null,
            isContract: false,
            requiresSignedResolutions: false,
            ...own,
            letterhead: heads.has(letterhead) ? { letterheadId: heads.get(letterhead), ...requisites } : null,
        }));
    }, `${organization}: document types`);
}

/**
 * Creates the shared routes an organization lacks.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {import('../lib/client.mjs').Browser} keeper The person who keeps them.
 * @returns {Promise<Map<string, string>>} The shared routes' identifiers by their names.
 */
async function writeSharedRoutes(world, organization, keeper) {
    const read = async () => new Map((await keeper.get('/api/v1/saved-routes')).filter(r => r.isShared).map(r => [r.name, r.id]));
    const known = await read();
    const types = await readTypes(keeper);
    const groups = new Map((await keeper.get('/api/v1/signer-groups')).map(g => [g.name, g.id]));
    const wanted = sharedRoutes(world, organization, { types, groups });
    await world.parallel(wanted.filter(r => !known.has(r.name)), 2, async route => {
        await unlessTaken(world, route.name, () => keeper.post('/api/v1/saved-routes', {
            name: route.name,
            isShared: true,
            signatureFormat: null,
            signaturePackaging: null,
            signatureLevel: null,
            signatureInternational: false,
            ...route.signature,
            stages: route.stages(),
            forTypeId: route.forType ? types.get(route.forType).id : null,
        }));
    }, `${organization}: shared routes`);
    return read();
}

/**
 * Offers the shared routes as the default ones of the types that have none.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {import('../lib/client.mjs').Browser} keeper The person who keeps the types.
 * @param {Map<string, string>} routes The shared routes' identifiers by their names.
 * @returns {Promise<void>}
 */
async function offerRoutes(world, organization, keeper, routes) {
    const types = await readTypes(keeper);
    const wanted = [
        ...Object.entries(defaultRoutes[organization]),
        ...documentTypes[organization].filter(t => t.route).map(t => [t.code, t.route]),
    ].filter(([code, route]) => types.has(code) && !types.get(code).defaultRouteId && routes.has(route));
    await world.parallel(wanted, 1, async ([code, route]) => {
        const { id, isBuiltIn, documentsCount, canDelete, ...settings } = types.get(code);
        await keeper.put(`/api/v1/document-types/${id}`, { ...settings, defaultRouteId: routes.get(route) });
    }, `${organization}: default routes of types`);
}

/**
 * Uploads the .docx templates an organization lacks.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {import('../lib/client.mjs').Browser} keeper The person who keeps them.
 * @returns {Promise<void>}
 */
async function writeTemplates(world, organization, keeper) {
    const types = await readTypes(keeper);
    const known = new Set();
    for (const code of new Set(templates[organization].map(t => t.type))) {
        const listed = types.has(code) ? await keeper.get(`/api/v1/document-templates/all?typeId=${types.get(code).id}`) : [];
        listed.forEach(t => known.add(t.name));
    }

    await world.parallel(templates[organization].filter(t => !known.has(t.name)), 2, async template => {
        const typeId = types.get(template.type).id;
        const file = docx(template.title, template.paragraphs);
        const { id } = await keeper.post('/api/v1/document-templates', form('file', file, `${template.name}.docx`, media.docx, { name: template.name, typeId }));
        if (template.isActive === false) {
            await keeper.put(`/api/v1/document-templates/${id}`, () => {
                const body = new FormData();
                body.append('name', template.name);
                body.append('isActive', 'false');
                return body;
            });
        }
    }, `${organization}: templates`);
}

/**
 * Saves the personal routes of some authors.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {number} count How many authors.
 * @returns {Promise<void>}
 */
async function writePersonalRoutes(world, organization, count) {
    let made = 0;
    await world.parallel(personalRoutes(world, organization, count), 4, async ({ author, routes }) => {
        const browser = (await world.as(author.email)).in(organization);
        const known = new Set((await browser.get('/api/v1/saved-routes')).filter(r => !r.isShared).map(r => r.name));
        for (const { name, stages } of routes.filter(r => !known.has(r.name))) {
            made += await unlessTaken(world, name, () => browser.post('/api/v1/saved-routes', { name, isShared: false, signatureInternational: false, stages })) ? 1 : 0;
        }
    });
    world.log(`  ${organization}: ${made} personal routes of ${count} authors`);
}

/**
 * Sets the documents' catalogs of the three organizations up.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @returns {Promise<void>}
 */
export async function run(world) {
    const authors = { ORG: 12, FUND: 4, NORD: 4 };
    for (const { code } of world.organizations.filter(o => o.code in documentTypes)) {
        const keeper = (await world.as(keeperOf(world, code))).in(code);
        for (const id of packs[code]) {
            await world.attempt(`${code}: the pack ${id}`, () => installPack(world, code, keeper, id));
        }

        const heads = await world.attempt(`${code}: the letterheads`, () => writeLetterheads(world, code, keeper)) ?? new Map();
        await world.attempt(`${code}: the types`, () => writeTypes(world, code, keeper, heads));
        const routes = await world.attempt(`${code}: the shared routes`, () => writeSharedRoutes(world, code, keeper)) ?? new Map();
        await world.attempt(`${code}: the default routes`, () => offerRoutes(world, code, keeper, routes));
        await world.attempt(`${code}: the templates`, () => writeTemplates(world, code, keeper));
        await world.attempt(`${code}: the personal routes`, () => writePersonalRoutes(world, code, world.count(authors[code])));
    }
}
