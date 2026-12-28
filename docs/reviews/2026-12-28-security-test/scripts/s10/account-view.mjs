// Blocks 2, 3 and 9 with the stream's one account (an employee): which fields the auth context and the lists give the
// browser, what the addresses behind the administration pages answer, and what the page of a link to ?with= sends.
// Prints field names, statuses and counts only. The chat the last part creates is deleted by the same script.
import { World } from '/tool/lib/world.mjs';
const world = new World({ url: 'https://cabinet.test', state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
const browser = await world.as('i.pavlenko@odc.local');
const org = browser.in('ORG');
const fund = browser.in('FUND');
const shape = (v, depth = 0) => v === null ? 'null' : Array.isArray(v) ? (v.length ? [shape(v[0], depth + 1)] : []) : typeof v === 'object' ? (depth > 3 ? '{…}' : Object.fromEntries(Object.entries(v).map(([k, x]) => [k, shape(x, depth + 1)]))) : typeof v;
const get = async (path, where = org) => {
    const answer = await where.once('GET', path);
    const text = await answer.text();
    let body = null;
    try { body = JSON.parse(text); } catch { /* not JSON */ }
    return { status: answer.status, body, text };
};
const context = await get('/api/v1/auth/context');
const { antiforgeryToken, ...rest } = context.body;
console.log('CONTEXT', JSON.stringify(shape(rest)), 'token length', antiforgeryToken?.length, 'permissions', context.body.user.permissions.join(' '), 'duties', context.body.duties);
const lists = ['/api/v1/documents', '/api/v1/chats', '/api/v1/chats/people?term=', '/api/v1/notifications', '/api/v1/news', '/api/v1/tickets/mine', '/api/v1/profile',
    '/api/v1/profile/sessions', '/api/v1/signing/files', '/api/v1/dashboard', '/api/v1/documents/signers', '/api/v1/organization-units', '/api/v1/contracts', '/api/v1/resolutions'];
for (const path of lists) {
    const { status, body, text } = await get(path);
    const mails = new Set(text.match(/[\w.]+@odc\.local/g) ?? []);
    console.log('\nLIST', path, status, 'addresses of people:', mails.size, JSON.stringify(shape(body)).slice(0, 1500));
}
const admin = ['users', 'users/roles', 'user-exports?format=Csv', 'user-imports/roles', 'roles', 'permissions', 'organization-units/list', 'unit-types', 'organizations', 'audit-entries', 'backups', 'backups/status',
    'maintenance/windows', 'maintenance/limits', 'sign-in-providers', 'integrations/webhooks', 'integrations/api-keys', 'integrations/api-keys/all', 'integrations/scim-connections', 'case-files',
    'destruction-acts', 'document-integrity', 'appeals', 'appeals/report', 'appeal-topics', 'non-working-days', 'counterparties', 'letterheads', 'registration-journals', 'documents/overview', 'documents/seal-uses',
    'signer-groups', 'document-types/all', 'document-packs', 'document-templates/all', 'resolutions/control', 'tickets', 'tickets/handlers', 'documents/search-index', 'saved-routes'].map((p) => '/api/v1/' + p);
console.log('\nADMIN');
for (const path of admin) {
    const { status, body } = await get(path);
    console.log(' ', path, status, body?.code ?? '');
}
if (process.argv[2] === 'chat') {
    const found = await get('/api/v1/chats/people?term=' + encodeURIComponent('Мазур'), fund);
    const people = Array.isArray(found.body) ? found.body : found.body?.items ?? [];
    console.log('\nCHAT people found in FUND', found.status, people.length, JSON.stringify(shape(people[0] ?? null)));
    const before = (await get('/api/v1/chats')).body;
    const known = new Set((Array.isArray(before) ? before : before.items ?? []).map((c) => c.id));
    for (const person of people.slice(0, 3)) {
        const id = person.id ?? person.userId;
        const answer = await org.once('POST', '/api/v1/chats/direct', { userId: id });
        const body = await answer.json().catch(() => null);
        console.log('POST /o/ORG/api/v1/chats/direct', answer.status, body?.code ?? '', body?.id ? (known.has(body.id) ? 'an existing chat' : 'a NEW chat') : '');
        if (body?.id && !known.has(body.id)) {
            const gone = await org.once('DELETE', `/api/v1/chats/${body.id}`);
            console.log('  deleted again:', gone.status);
        }
    }
}
