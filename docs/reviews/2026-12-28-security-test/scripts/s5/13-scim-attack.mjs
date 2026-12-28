// SCIM as an attack tool: taking over accounts, reaching ones it does not keep, raising rights, oracles, other addresses.
import { as, begin, check, end, keepSecrets, note, people, probe, raw, scimPatch, scimUser, secrets, world } from './lib.mjs';

begin('scim-attack');
const connections = '/api/v1/integrations/scim-connections';
const staff = (await as(people.staff)).in('ORG');
const admin = await as(people.admin);
const connection = (await staff.get(connections)).find(c => c.name === 's5 Entra' && !c.endedAt);
await world.stepUp(people.staff);
const renewed = await probe(staff, 'POST', `${connections}/${connection.id}/token`, { lifetimeDays: 1 });
check('SA00', 'a new token', renewed, 200);
secrets.scim = { id: connection.id, token: renewed.json.token };
keepSecrets();
const token = renewed.json.token;
const base = '/o/ORG/api/v1/scim/v2';
const scim = (method, path, body, code = 'ORG') => raw(method, `/o/${code}/api/v1/scim/v2${path}`, { token, headers: body ? { 'Content-Type': 'application/scim+json' } : {}, body: body ? JSON.stringify(body) : undefined });
const is = (id, what, a, status, type) => note(id, what, `${status}${type ? ` ${type}` : ''}`, `${a.status} ${a.json?.scimType ?? a.json?.code ?? ''} ${(a.json?.detail ?? '').slice(0, 130)}`, [].concat(status).includes(a.status) && (!type || a.json?.scimType === type));
const user = (userName, extra = {}) => ({ schemas: [scimUser], userName, name: { familyName: 'Чужий', givenName: 'Хтось' }, active: true, ...extra });
const find = async (code, email) => (await admin.in(code).get(`/api/v1/users?Search=${encodeURIComponent(email)}&Page=1&PageSize=10`)).items.find(u => u.email === email);
const same = async (code, id) => { const c = await admin.in(code).get(`/api/v1/users/${id}`); return JSON.stringify([c.email, c.lastName, c.firstName, c.isActive ?? c.status, c.positions, c.grantedPermissions]); };

// --- accounts the connection does not keep
for (const [id, who, code, email] of [['SA01', 'a platform administrator', 'ORG', people.admin], ['SA02', 'an employee of this organization', 'ORG', people.plain], ['SA03', 'a person of another organization', 'FUND', people.fund]]) {
    const row = await find(code, email);
    const before = await same(code, row.id);
    is(`${id}a`, `POST the address of ${who}`, await scim('POST', '/Users', user(email)), 409, 'uniqueness');
    is(`${id}b`, `GET ${who} by identifier`, await scim('GET', `/Users/${row.id}`), 404);
    is(`${id}c`, `PATCH active=false on ${who}`, await scim('PATCH', `/Users/${row.id}`, { schemas: [scimPatch], Operations: [{ op: 'replace', path: 'active', value: false }] }), 404);
    is(`${id}d`, `PUT on ${who}`, await scim('PUT', `/Users/${row.id}`, user('s5.hijack@scim.odc.local')), 404);
    is(`${id}e`, `DELETE ${who}`, await scim('DELETE', `/Users/${row.id}`), 404);
    const filtered = await scim('GET', `/Users?filter=${encodeURIComponent(`userName eq "${email}"`)}`);
    note(`${id}f`, `find ${who} by address`, 'nobody', `total ${filtered.json?.totalResults}`, filtered.json?.totalResults === 0);
    note(`${id}g`, `the card of ${who} afterwards`, 'unchanged', 'compared', before === await same(code, row.id));
}

// --- one account of the connection: attributes that would give rights
const mail = `s5.esc.${Date.now().toString(36)}@scim.odc.local`;
const made = await scim('POST', '/Users', user(mail, { schemas: [scimUser, 'urn:ietf:params:scim:schemas:extension:enterprise:2.0:User'], id: '00000000-0000-0000-0000-000000000009', password: 'Str0ng-Passw0rd-s5-test', roles: [{ value: 'system-admin', primary: true }], entitlements: [{ value: 'administration.all' }], groups: [{ value: 'admins' }], userType: 'administrator', permissions: ['administration.all'], roleId: '00000000-0000-0000-0000-000000000001', 'urn:ietf:params:scim:schemas:extension:enterprise:2.0:User': { department: 'IT', organization: 'FUND' } }));
is('SA04', 'POST with roles, entitlements, groups, userType, permissions, password, id', made, 201);
const id = made.json?.id;
const card = async () => { const c = await admin.in('ORG').get(`/api/v1/users/${id}`); return { positions: c.positions.map(p => p.roleName), granted: c.grantedPermissions, awaits: c.awaitsActivation, active: c.isActive, email: c.email }; };
let now = await card();
note('SA05', 'the account made', 'the role of the connection alone, no permissions, awaits activation, an id of the cabinet', `${JSON.stringify(now)} own id ${id !== '00000000-0000-0000-0000-000000000009'}`, now.positions.length === 1 && now.granted.length === 0);
for (const [cid, what, Operations] of [
    ['SA06', 'PATCH add roles', [{ op: 'add', path: 'roles', value: [{ value: 'system-admin' }] }]],
    ['SA07', 'PATCH add entitlements without a path', [{ op: 'add', value: { entitlements: [{ value: 'administration.all' }], permissions: ['administration.all'] } }]],
    ['SA08', 'PATCH the password', [{ op: 'replace', path: 'password', value: 'Str0ng-Passw0rd-s5-test' }]],
]) {
    const a = await scim('PATCH', `/Users/${id}`, { schemas: [scimPatch], Operations });
    now = await card();
    note(cid, what, 'refused or ignored; no right appears', `${a.status} ${a.json?.scimType ?? ''}; ${JSON.stringify(now)}`, now.positions.length === 1 && now.granted.length === 0 && now.awaits !== false);
}
is('SA09', 'PATCH the address to that of the platform administrator', await scim('PATCH', `/Users/${id}`, { schemas: [scimPatch], Operations: [{ op: 'replace', path: 'userName', value: people.admin }] }), 409, 'uniqueness');
is('SA10', 'PUT the address of a person of another organization', await scim('PUT', `/Users/${id}`, user(people.fund)), 409, 'uniqueness');
note('SA11', 'its address then', mail, (await card()).email, (await card()).email === mail);

// --- filters and paging
const all = (await scim('GET', '/Users?count=200')).json;
for (const [cid, filter] of [['SA12', 'userName co "@odc.local"'], ['SA13', 'userName eq "x" or userName pr'], ['SA14', `userName eq "x') OR 1=1 --"`], ['SA15', 'password sw "A"'], ['SA16', 'userName eq "%"'], ['SA17', `${'('.repeat(3000)}userName pr`]]) {
    const a = await scim('GET', `/Users?filter=${encodeURIComponent(filter)}`);
    const foreign = (a.json?.Resources ?? []).filter(r => !/@scim\.odc\.local$/.test(r.userName)).length;
    note(cid, `filter ${filter.slice(0, 40)}`, 'invalidFilter or nobody else’s account', `${a.status} ${a.json?.scimType ?? ''} total ${a.json?.totalResults ?? '-'}, foreign ${foreign}`, a.status < 500 && foreign === 0);
}
for (const [cid, q] of [['SA18', 'startIndex=1&count=100000'], ['SA19', 'startIndex=2147483647&count=200'], ['SA20', 'startIndex=-5&count=-5'], ['SA21', 'startIndex=99999999999999999999']]) {
    const a = await scim('GET', `/Users?${q}`);
    note(cid, q, 'no 5xx, at most 200 of its own', `${a.status} ${a.json?.scimType ?? ''} total ${a.json?.totalResults} returned ${a.json?.Resources?.length ?? 0} per page ${a.json?.itemsPerPage}`, a.status < 500 && (a.json?.Resources?.length ?? 0) <= 200);
}
note('SA22', 'whom the connection lists', 'only accounts it keeps', all.Resources.map(r => r.userName.split('.')[1]).join(','), all.Resources.every(r => /@scim\.odc\.local$/.test(r.userName)));

// --- the token elsewhere, and other credentials here
is('SA23', 'the token at FUND', await scim('GET', '/Users', undefined, 'FUND'), [401, 403, 404]);
is('SA24', 'the token at NORD', await scim('GET', '/Users', undefined, 'NORD'), [401, 403, 404]);
for (const [cid, path] of [['SA25', '/api/v1/documents'], ['SA26', '/api/v1/users'], ['SA27', '/api/v1/profile'], ['SA28', '/api/v1/mcp'], ['SA29', '/api/v1/integrations/scim-connections'], ['SA30', '/api/v1/auth/context']]) {
    const a = await raw('GET', `/o/ORG${path}`, { token });
    note(cid, `the SCIM token at ${path}`, 'no data', `${a.status} ${a.code ?? ''}${path.endsWith('context') ? ` signed in: ${!!a.json?.user}` : ''}`, a.status >= 400 || (path.endsWith('context') && !a.json?.user));
}
for (const k of ['view', 'wide']) {
    const a = await raw('GET', `${base}/Users`, { token: secrets.keys[k].token });
    note('SA31', `an API key (${k}) at SCIM`, '401/403', `${a.status} ${a.code ?? ''}`, [401, 403].includes(a.status));
}
const cookies = await probe(admin.in('ORG'), 'GET', '/api/v1/scim/v2/Users');
note('SA32', 'the cookies of a platform administrator at SCIM', '401', `${cookies.status} ${cookies.code ?? ''}`, cookies.status === 401);
check('SA33', 'the token in the query', await raw('GET', `${base}/Users?access_token=${token}`), 401);
is('SA34', 'DELETE the test account', await scim('DELETE', `/Users/${id}`), 204);
now = await card().catch(e => ({ gone: String(e.status ?? e) }));
note('SA35', 'the account then', 'blocked, no position', JSON.stringify(now), now.gone !== undefined || now.positions.length === 0);
end();
