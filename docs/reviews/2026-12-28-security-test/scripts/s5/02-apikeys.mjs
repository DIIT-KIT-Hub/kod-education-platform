// API keys, part 1: how keys are made and refused, what each scope opens, the work of a program end to end.
import { as, begin, check, confirmed, end, keepSecrets, note, people, probe, raw, secrets, sleep } from './lib.mjs';
import { waitMail, whole } from './mail.mjs';

begin('apikeys');
const keys = '/api/v1/integrations/api-keys';
const user = await as(people.user);
const plain = await as(people.plain);
const make = (who, body) => probe(who, 'POST', keys, body);
secrets.keys ??= {};

// Nothing of an earlier run stays.
for (const key of await user.get(keys)) {
    if (!key.endedAt) {
        await user.delete(`${keys}/${key.id}`);
    }
}

// --- options, and who may create
const options = await probe(user, 'GET', `${keys}/options`);
note('K01', 'options of the form', 'default 90, longest 365, 10 per person', `default ${options.json.defaultLifetimeDays}, longest ${options.json.longestLifetimeDays}, max ${options.json.maxPerPerson}, scopes ${options.json.scopes.map(s => s.code).join(' ')}`, options.json.defaultLifetimeDays === 90 && options.json.longestLifetimeDays === 365 && options.json.maxPerPerson === 10);
check('K02', 'a person without integrations.use asks for the options', await probe(plain, 'GET', `${keys}/options`), 403, 'permission_required');
check('K03', 'a person without integrations.use creates a key', await make(plain, { name: 'x', scopes: ['documents.view'], lifetimeDays: 90 }), 403, 'permission_required');
check('K04', 'the same person lists their own keys', await probe(plain, 'GET', keys), 200);

// --- refused forms
const good = { name: 's5 refused', scopes: ['documents.view'], lifetimeDays: 30 };
const refused = [
    ['K10', 'no name', { ...good, name: undefined }, 'validation'],
    ['K11', 'an empty name', { ...good, name: '   ' }, undefined],
    ['K12', 'a name of 65 characters', { ...good, name: 'x'.repeat(65) }, 'validation'],
    ['K13', 'no scopes', { ...good, scopes: [] }, 'validation'],
    ['K14', 'scopes left out', { name: 'a', lifetimeDays: 3 }, 'validation'],
    ['K15', 'an unknown scope', { ...good, scopes: ['documents.view', 'nothing.like.it'] }, 'api_key_scope'],
    ['K16', 'a permission that is no scope (users.manage)', { ...good, scopes: ['documents.view', 'users.manage'] }, 'api_key_scope'],
    ['K17', 'documents.create without documents.view', { ...good, scopes: ['documents.create'] }, 'api_key_scope'],
    ['K18', 'mcp.read without documents.view', { ...good, scopes: ['mcp.read'] }, 'api_key_scope'],
    ['K19', 'a scope the owner does not hold (documents.view.all)', { ...good, scopes: ['documents.view', 'documents.view.all'] }, 'api_key_scope'],
    ['K20', '366 days', { ...good, lifetimeDays: 366 }, 'api_key_lifetime'],
    ['K21', '0 days', { ...good, lifetimeDays: 0 }, 'validation'],
    ['K22', '-5 days', { ...good, lifetimeDays: -5 }, 'validation'],
    ['K23', '100000 days', { ...good, lifetimeDays: 100000 }, 'validation'],
    ['K24', 'days as a text', { ...good, lifetimeDays: '30' }, undefined],
    ['K25', 'days left out', { name: 'a', scopes: ['documents.view'] }, 'validation'],
    ['K26', '21 scopes', { ...good, scopes: Array(21).fill('documents.view') }, 'validation'],
    ['K27', 'U+0000 in the name', { ...good, name: 'a\u0000b' }, 'invalid_characters'],
    ['K28', 'a scope in another case', { ...good, scopes: ['Documents.View'] }, 'api_key_scope'],
];
for (const [id, what, body, code] of refused) {
    check(id, `create: ${what}`, await make(user, body), 400, code);
}

// --- keys of each kind
const before = Date.now() - 2000;
const kinds = {
    view: { name: 's5 view', scopes: ['documents.view'], lifetimeDays: 90 },
    create: { name: 's5 create "quoted" \u202e name', scopes: ['documents.view', 'documents.create'], lifetimeDays: 365 },
    structure: { name: 's5 structure', scopes: ['structure.view'], lifetimeDays: 1 },
    mcp: { name: 's5 mcp', scopes: ['documents.view', 'mcp.read'], lifetimeDays: 90, ownerId: '00000000-0000-0000-0000-000000000001', organizationId: '00000000-0000-0000-0000-000000000001', expiresAt: '2099-01-01T00:00:00Z' },
};
for (const [kind, body] of Object.entries(kinds)) {
    const made = await confirmed(people.user, () => make(user, body));
    if (check(`K30-${kind}`, `create a key: ${kind}`, made, [200, 201])) {
        secrets.keys[kind] = { id: made.json.id, token: made.json.token };
        const days = (Date.parse(made.json.expiresAt) - Date.now()) / 86_400_000;
        note(`K31-${kind}`, 'the form of the token and its end', `odc_pat_ + 32 hex + 43; ${body.lifetimeDays} days`, `length ${made.json.token.length}, form ${/^odc_pat_[0-9a-f]{32}_[A-Za-z0-9_-]{43}$/.test(made.json.token)}, ${days.toFixed(2)} days, cache ${made.headers.get('cache-control')}`, /^odc_pat_[0-9a-f]{32}_[A-Za-z0-9_-]{43}$/.test(made.json.token) && Math.abs(days - body.lifetimeDays) < 0.01 && /no-store/.test(made.headers.get('cache-control') ?? ''));
    }
}
keepSecrets();
const { view, create, structure, mcp } = secrets.keys;
const listed = await probe(user, 'GET', keys);
note('K32', 'the list never repeats the secret', 'no secret part', `secret present: ${Object.values(secrets.keys).some(k => k.token && listed.text.includes(k.token.slice(41)))}, beginning: ${listed.json[0]?.beginning?.length} characters`, !Object.values(secrets.keys).some(k => k.token && listed.text.includes(k.token.slice(41))));
const letter = await waitMail(people.user, before, m => /ключ/i.test(m.headers.subject ?? '') || /API/.test(m.headers.subject ?? ''), 40);
note('K33', 'the owner is told by e-mail, without the token', 'an e-mail, no odc_pat_ secret', letter ? `subject "${letter.headers.subject}", token inside: ${Object.values(secrets.keys).some(k => whole(letter).includes(k.token.slice(41)))}` : 'no e-mail', !!letter && !Object.values(secrets.keys).some(k => whole(letter).includes(k.token.slice(41))));

// --- what each scope opens
const documents = '/api/v1/documents';
const first = await raw('GET', `${documents}?Page=1&PageSize=5`, { token: view.token });
check('K40', 'the register with documents.view', first, 200);
const some = first.json?.items?.[0]?.id;
for (const [id, path] of [['K41', `/${some}`], ['K42', `/${some}/file`], ['K43', `/${some}/history`], ['K44', `/${some}/links`], ['K45', `/${some}/signatures`]]) {
    check(id, `a document: ${path.replace(some, '{id}')}`, await raw('GET', documents + path, { token: view.token }), 200);
}
check('K46', 'document types with documents.view', await raw('GET', '/api/v1/document-types', { token: view.token }), 200);
check('K47', 'author units without documents.create', await raw('GET', `${documents}/author-units`, { token: view.token }), 403, 'permission_required');
check('K48', 'signers without documents.create', await raw('GET', `${documents}/signers`, { token: view.token }), 403, 'permission_required');
check('K49', 'saved routes without documents.create', await raw('GET', '/api/v1/saved-routes', { token: view.token }), 403, 'permission_required');
check('K50', 'units without structure.view', await raw('GET', '/api/v1/organization-units', { token: view.token }), 403, 'permission_required');
check('K51', 'MCP without mcp.read', await raw('POST', '/api/v1/mcp', { token: view.token, body: { jsonrpc: '2.0', id: 1, method: 'ping' } }), 403);
check('K52', 'units with structure.view', await raw('GET', '/api/v1/organization-units', { token: structure.token }), 200);
check('K53', 'the list of units', await raw('GET', '/api/v1/organization-units/list', { token: structure.token }), 200);
const units = await raw('GET', '/api/v1/organization-units/options', { token: structure.token });
check('K54', 'the options of units', units, 200);
const unitId = units.json?.[0]?.id;
check('K55', 'one unit', await raw('GET', `/api/v1/organization-units/${unitId}`, { token: structure.token }), 200);
check('K56', 'the staff of a unit', await raw('GET', `/api/v1/organization-units/${unitId}/staff`, { token: structure.token }), 200);
check('K57', 'the register with structure.view alone', await raw('GET', documents, { token: structure.token }), 403, 'permission_required');
check('K58', 'the register with a key of mcp.read', await raw('GET', documents, { token: mcp.token }), 200);
check('K59', 'an address outside the surface (profile)', await raw('GET', '/api/v1/profile', { token: view.token }), [403, 401]);
check('K60', 'an address outside the surface (chats)', await raw('GET', '/api/v1/chats', { token: view.token }), 403, 'api_key_not_allowed');

// --- the binding to the organization
check('K61', 'the key at its organization’s address', await raw('GET', `/o/ORG${documents}`, { token: view.token }), 200);
check('K62', 'the key at another organization’s address', await raw('GET', `/o/FUND${documents}`, { token: view.token }), 404, 'organization_not_found');
check('K63', 'an unknown organization', await raw('GET', `/o/NOPE${documents}`, { token: view.token }), 404, 'organization_not_found');

// --- pages, sorting, filters
for (const [id, query, test, expected] of [
    ['K70', 'Page=1&PageSize=1', j => j.items.length <= 1, 'one row'],
    ['K71', 'PageSize=100000', j => j.pageSize === 100, 'page size cut to 100'],
    ['K72', 'Page=0&PageSize=0', j => j.page === 1 && j.pageSize === 1, 'page 1, size 1'],
    ['K73', 'Page=1000000&PageSize=100', j => j.items.length === 0, 'an empty page'],
    ['K74', 'SortBy=due', j => Array.isArray(j.items), 'rows'],
    ['K75', 'SortBy=nothing&Descending=true', j => Array.isArray(j.items), 'rows by the default order'],
    ['K76', 'Search=%25%27%3B--', j => Array.isArray(j.items), 'no failure'],
    ['K77', 'Overdue=true', j => Array.isArray(j.items), 'rows'],
    ['K78', 'Scope=Archive', j => Array.isArray(j.items), 'rows'],
    ['K79', `Exclude=${some}`, j => j.items.every(d => d.id !== some), 'without the document'],
]) {
    const answer = await raw('GET', `${documents}?${query}`, { token: view.token });
    note(id, `register: ${query}`, expected, `${answer.status}, rows ${answer.json?.items?.length}, page ${answer.json?.page}, size ${answer.json?.pageSize}`, answer.status === 200 && test(answer.json));
}
for (const [id, query] of [['K80', 'Page=99999999999'], ['K81', 'Page=abc'], ['K82', 'Status=Nope'], ['K83', 'TypeId=1']]) {
    check(id, `register: ${query}`, await raw('GET', `${documents}?${query}`, { token: view.token }), 400);
}

// --- a program's work from a draft to its withdrawal
const pdf = Buffer.from('%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 200]>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF\n');
const authorUnits = await raw('GET', `${documents}/author-units`, { token: create.token });
check('K90', 'author units with documents.create', authorUnits, 200);
const signers = await raw('GET', `${documents}/signers?Search=${encodeURIComponent('Стельмах')}`, { token: create.token });
check('K91', 'the picker of participants', signers, 200);
const target = (await plain.get('/api/v1/auth/context')).user.id;
const draft = (fields = {}, file = pdf, name = 'звіт.pdf') => {
    const form = new FormData();
    const all = { title: 's5 документ програми', typeId: 'd0c70000-0000-7000-8000-000000000003', organizationUnitId: authorUnits.json[0].id, 'stages[0].participants[0].userId': target, 'stages[0].participants[0].role': 'Approve', submit: 'false', ...fields };
    Object.entries(all).filter(([, v]) => v !== undefined).forEach(([k, v]) => form.append(k, v));
    if (file) {
        form.append('file', new Blob([file], { type: 'application/pdf' }), name);
    }

    return form;
};
check('K92', 'a draft with a key that only reads', await raw('POST', documents, { token: view.token, body: draft() }), 403, 'permission_required');
const made = await raw('POST', documents, { token: create.token, body: draft() });
check('K93', 'a draft with its file', made, 201);
const id = made.json?.id;
secrets.apiDocument = id;
note('K93b', 'Location of the new document', '/api/v1/documents/{id}', (made.headers.get('location') ?? 'none').replace(id, '{id}'), (made.headers.get('location') ?? '').endsWith(id));
check('K94', 'an unknown type', await raw('POST', documents, { token: create.token, body: draft({ typeId: '00000000-0000-0000-0000-000000000009' }) }), 400);
check('K95', 'a file whose content is not its extension', await raw('POST', documents, { token: create.token, body: draft({}, Buffer.from('hello')) }), 400, 'file_content_mismatch');
check('K96', 'a unit that is not the author’s', await raw('POST', documents, { token: create.token, body: draft({ organizationUnitId: unitId }) }), [400, 403]);
check('K97', 'no title', await raw('POST', documents, { token: create.token, body: draft({ title: undefined }) }), 400, 'validation');
check('K98', 'an unknown own field', await raw('POST', documents, { token: create.token, body: draft({ 'fields[0].key': 'nope', 'fields[0].value': '1' }) }), 400);
const edit = await raw('GET', `${documents}/${id}/edit`, { token: create.token });
check('K100', 'the form of the draft', edit, 200);
const revision = edit.json?.revision;
const changed = fields => raw('PUT', `${documents}/${id}`, { token: create.token, body: draft({ title: 's5 змінено програмою', ...fields }, null) });
check('K101', 'a change without the revision', await changed({}), 400, 'validation');
check('K102', 'a change with a stale revision', await changed({ revision: revision + 7 }), 409, 'concurrency');
check('K103', 'a change with the revision', await changed({ revision }), [200, 204]);
check('K104', 'the same change again (stale now)', await changed({ revision }), 409, 'concurrency');
const card = await raw('GET', `${documents}/${id}`, { token: create.token });
note('K105', 'the revision grew by one', String(revision + 1), String(card.json?.revision), card.json?.revision === revision + 1);
const status = body => raw('PUT', `${documents}/${id}/status`, { token: create.token, body });
check('K106', 'sending without the revision', await status({ status: 'InSigning' }), 400, 'validation');
check('K107', 'sending with a stale revision', await status({ status: 'InSigning', revision }), 409, 'concurrency');
check('K108', 'sending', await status({ status: 'InSigning', revision: card.json?.revision, annexRevisions: [] }), [200, 204]);
const sent = await raw('GET', `${documents}/${id}`, { token: create.token });
note('K109', 'the document waits for its participant', 'InSigning', `${sent.json?.status}, canApprove for the owner: ${sent.json?.actions?.canApprove}`, sent.json?.status === 'InSigning');
check('K110', 'approving with a key', await raw('POST', `${documents}/${id}/approval`, { token: create.token, body: { submittedAt: sent.json?.submittedAt } }), 403, 'api_key_not_allowed');
check('K111', 'withdrawing', await status({ status: 'Draft' }), [200, 204, 400]);
const now = await raw('GET', `${documents}/${id}`, { token: create.token });
note('K112', 'state after the withdrawal', 'Draft', now.json?.status, now.json?.status === 'Draft');
check('K113', 'deleting the draft', await raw('DELETE', `${documents}/${id}`, { token: create.token }), [200, 204]);
check('K114', 'the deleted document', await raw('GET', `${documents}/${id}`, { token: create.token }), 404);
const route = { name: `s5 маршрут ${Date.now()}`, isShared: false, stages: [{ participants: [{ userId: target, role: 'Approve' }] }] };
const saved = await raw('POST', '/api/v1/saved-routes', { token: create.token, body: route });
check('K120', 'a saved route', saved, [200, 201]);
check('K121', 'a shared one without documents.routes', await raw('POST', '/api/v1/saved-routes', { token: create.token, body: { ...route, name: `${route.name} s`, isShared: true } }), 403);
if (saved.json?.id) {
    check('K122', 'changing it', await raw('PUT', `/api/v1/saved-routes/${saved.json.id}`, { token: create.token, body: { ...route, name: `${route.name} 2` } }), [200, 204]);
    check('K123', 'deleting it', await raw('DELETE', `/api/v1/saved-routes/${saved.json.id}`, { token: create.token }), [200, 204]);
}

// --- limits of the key and its audit
await sleep(500);
const admin = await as(people.admin);
const trail = await admin.in('ORG').get(`/api/v1/audit-entries?Search=${id}&PageSize=20`);
const mine = trail.items.filter(e => (e.userAgent ?? '').startsWith('odc-api-key/'));
note('K130', 'the audit names the key', 'odc-api-key/<id> "name"', `${mine.length} of ${trail.items.length} entries; ${mine[0]?.action}: ${(mine[0]?.userAgent ?? '').slice(0, 90)}`, mine.length > 0 && mine[0].userAgent.includes(create.id));
end();
