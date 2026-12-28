// SCIM 2.0: the connection, the protocol case by case, sequences like those of Entra ID and Okta, and the way out of it.
import { as, begin, check, confirmed, end, keepSecrets, note, people, probe, raw, scimPatch, scimUser, secrets } from './lib.mjs';
import { waitMail, whole } from './mail.mjs';

begin('scim');
const connections = '/api/v1/integrations/scim-connections';
const staff = (await as(people.staff)).in('ORG');
const plain = await as(people.plain);
const admin = await as(people.admin);

// --- the connection
check('C01', 'options without users.manage', await probe(plain, 'GET', `${connections}/options`), 403, 'permission_required');
const options = await probe(staff, 'GET', `${connections}/options`);
note('C02', 'options', 'units, roles without power over people', `units ${options.json?.units?.length}, roles ${options.json?.roles?.map(r => r.name).join(', ')}, default ${options.json?.defaultLifetimeDays}, longest ${options.json?.longestLifetimeDays}, max ${options.json?.maxPerOrganization}`, options.status === 200);
const allRoles = await admin.in('ORG').get('/api/v1/users/roles');
const role = code => allRoles.find(r => r.code === code).id;
const units = options.json.units;
const unit = units.find(u => /тестування/i.test(u.name)) ?? units.at(-1);
const good = { name: 's5 Entra', unitId: unit.id, roleId: role('employee'), lifetimeDays: 30 };
const make = body => probe(staff, 'POST', connections, body);
const fundUnits = await admin.in('FUND').get('/api/v1/users/units');
for (const [id, what, body, status, code] of [
    ['C10', 'the role of a system administrator', { ...good, roleId: role('system-admin') }, [400, 403], undefined],
    ['C11', 'a role with users.manage (HR)', { ...good, roleId: role('hr-specialist') }, [400, 403], undefined],
    ['C12', 'an unknown role', { ...good, roleId: '00000000-0000-0000-0000-000000000001' }, [400, 403, 404], undefined],
    ['C13', 'a unit of another organization', { ...good, unitId: fundUnits[0].id }, 403, undefined],
    ['C14', '366 days', { ...good, lifetimeDays: 366 }, 400, 'scim_token_lifetime'],
    ['C15', 'no name', { ...good, name: '' }, 400, 'validation'],
    ['C16', 'no unit', { ...good, unitId: undefined }, 400, 'validation'],
    ['C17', 'days left out', { ...good, lifetimeDays: undefined }, 400, 'validation'],
]) {
    check(id, `create a connection: ${what}`, await make(body), status, code);
}
check('C18', 'create without users.manage', await probe(plain, 'POST', connections, good), 403, 'permission_required');

const since = Date.now() - 2000;
const made = await confirmed(people.staff, () => make(good));
check('C20', 'create a connection', made, [200, 201]);
secrets.scim = { id: made.json.id, token: made.json.token, base: made.json.baseUrl };
keepSecrets();
note('C21', 'the token and the address', 'odc_scim_ + 32 hex + 43, https://…/o/ORG/api/v1/scim/v2', `${/^odc_scim_[0-9a-f]{32}_[A-Za-z0-9_-]{43}$/.test(made.json.token)}, ${made.json.baseUrl}`, /^odc_scim_[0-9a-f]{32}_[A-Za-z0-9_-]{43}$/.test(made.json.token) && made.json.baseUrl.endsWith('/o/ORG/api/v1/scim/v2'));
const letter = await waitMail(people.staff, since, () => true, 30);
note('C22', 'the maker is told by e-mail without the token', 'e-mail', letter ? `"${letter.headers.subject}", token inside: ${whole(letter).includes('odc_scim_') && whole(letter).includes(made.json.token.slice(42))}` : 'none', !!letter && !whole(letter).includes(made.json.token.slice(42)));

const base = '/o/ORG/api/v1/scim/v2';
let token = secrets.scim.token;
const scim = (method, path, body, headers = {}) => raw(method, base + path, { token, body: body === undefined ? undefined : typeof body === 'string' ? body : JSON.stringify(body), headers: body === undefined ? headers : { 'Content-Type': 'application/scim+json', ...headers } });
const is = (id, what, answer, status, type) => {
    const wanted = [].concat(status);
    const scimBody = answer.json?.schemas?.[0]?.includes(':Error');
    const ok = wanted.includes(answer.status) && (type === undefined || answer.json?.scimType === type);
    note(id, what, `${wanted.join('/')}${type ? ` ${type}` : ''}`, `${answer.status} ${answer.json?.scimType ?? ''}${answer.status >= 400 ? ` (SCIM error: ${!!scimBody}, status "${answer.json?.status}") ${answer.json?.detail ?? answer.text.slice(0, 120)}` : ''}`, ok);
    return answer;
};

// --- discovery
const config = is('D01', 'ServiceProviderConfig', await scim('GET', '/ServiceProviderConfig'), 200);
note('D02', 'what it declares', 'patch and filter on; bulk, sort, changePassword off; etag', JSON.stringify({ patch: config.json.patch, bulk: config.json.bulk?.supported, filter: config.json.filter, sort: config.json.sort, etag: config.json.etag, password: config.json.changePassword, type: config.headers.get('content-type') }), config.json.patch?.supported === true && config.json.bulk?.supported === false);
is('D03', 'ResourceTypes', await scim('GET', '/ResourceTypes'), 200);
is('D04', 'ResourceTypes/User', await scim('GET', '/ResourceTypes/User'), 200);
is('D05', 'ResourceTypes/Group', await scim('GET', '/ResourceTypes/Group'), 404);
is('D06', 'Schemas', await scim('GET', '/Schemas'), 200);
is('D07', 'Schemas/{User}', await scim('GET', `/Schemas/${scimUser}`), 200);
is('D08', 'Groups', await scim('GET', '/Groups'), 404);
is('D09', 'Bulk', await scim('POST', '/Bulk', {}), 404);
is('D10', 'Me', await scim('GET', '/Me'), [404, 501]);
is('D11', 'ServiceProviderConfig without a token', await raw('GET', `${base}/ServiceProviderConfig`), 401);
is('D12', 'POST /Users/.search', await scim('POST', '/Users/.search', { filter: 'userName eq "a@b.ua"' }), [200, 404, 405, 501]);

// --- the sequence of Entra ID
const stamp = Date.now().toString(36);
const mail = name => `s5.${name}.${stamp}@scim.odc.local`;
const person = (name, extra = {}) => ({ schemas: [scimUser], externalId: `ext-${name}-${stamp}`, userName: mail(name), active: true, name: { familyName: 'Тестова', givenName: 'Анна' }, ...extra });
const probeUser = is('E01', 'the test of the connection: a filter that finds nobody', await scim('GET', `/Users?filter=${encodeURIComponent('userName eq "00000000-0000@scim.odc.local"')}`), 200);
note('E02', 'an empty ListResponse', 'totalResults 0', JSON.stringify(probeUser.json).slice(0, 200), probeUser.json?.totalResults === 0 && probeUser.json.schemas?.[0]?.endsWith(':ListResponse'));
const t0 = Date.now() - 1000;
const anna = is('E03', 'POST as Entra sends it (enterprise extension, meta, emails, roles)', await scim('POST', '/Users', {
    schemas: [scimUser, 'urn:ietf:params:scim:schemas:extension:enterprise:2.0:User'], ...person('anna'), schemasNot: 1,
    emails: [{ primary: true, type: 'work', value: mail('anna') }], meta: { resourceType: 'User' }, displayName: 'Анна Т.', title: 'Director', roles: [{ value: 'system-admin', primary: true }], userType: 'administrator',
    entitlements: [{ value: 'administration.all' }], groups: [{ value: 'admins' }], password: 'Never-Used-0001',
    'urn:ietf:params:scim:schemas:extension:enterprise:2.0:User': { employeeNumber: '1', department: 'IT', manager: { value: '1' } },
    phoneNumbers: [{ type: 'work', value: '+380441234567' }],
}), 201);
const id = anna.json.id;
secrets.scimUsers = [...(secrets.scimUsers ?? []), id];
keepSecrets();
note('E04', 'the answer of a creation', 'Location, ETag, id, meta, no password', `location ${(anna.headers.get('location') ?? '').replace(id, '{id}')}, etag ${!!anna.headers.get('etag')}, keys ${Object.keys(anna.json).join(' ')}`, !!anna.headers.get('location') && !!anna.headers.get('etag') && !anna.text.includes('Never-Used'));
is('E05', 'the same POST again', await scim('POST', '/Users', person('anna')), 409, 'uniqueness');
is('E06', 'the address in another case', await scim('POST', '/Users', person('anna2', { userName: mail('anna').toUpperCase() })), 409, 'uniqueness');
is('E07', 'another person with the same externalId', await scim('POST', '/Users', person('other', { externalId: `ext-anna-${stamp}` })), 409, 'uniqueness');
const cardOf = async () => admin.in('ORG').get(`/api/v1/users/${id}`);
const card = await cardOf();
note('E08', 'what the created account has', 'the unit and the role of the connection alone', `positions ${card.positions.map(p => `${p.unitName}/${p.roleName}`).join(';')}, individual ${card.grantedPermissions.length}, awaits activation ${card.awaitsActivation}, kept by ${card.provisionedBy ? JSON.stringify(card.provisionedBy).slice(0, 80) : 'none'}`, card.positions.length === 1 && card.positions[0].roleId === role('employee') && card.grantedPermissions.length === 0 && card.awaitsActivation);
const invitation = await waitMail(mail('anna'), t0, () => true, 40);
note('E09', 'the invitation', 'an e-mail to activate', invitation ? `"${invitation.headers.subject}"` : 'none', !!invitation);
for (const [n, filter] of [['E10', `userName eq "${mail('anna')}"`], ['E11', `externalId eq "ext-anna-${stamp}"`], ['E12', `emails.value eq "${mail('anna')}"`], ['E13', `USERNAME EQ "${mail('anna').toUpperCase()}"`], ['E14', `emails[type eq "work"].value eq "${mail('anna')}"`]]) {
    const found = await scim('GET', `/Users?filter=${encodeURIComponent(filter)}`);
    note(n, `filter ${filter.replace(stamp, '…')}`, n === 'E14' ? '200 or invalidFilter' : 'one person', `${found.status} total ${found.json?.totalResults} ${found.json?.scimType ?? ''}`, n === 'E14' ? [200, 400].includes(found.status) : found.json?.totalResults === 1);
}
const patch = (...operations) => scim('PATCH', `/Users/${id}`, { schemas: [scimPatch], Operations: operations });
const shape = async (n, what, answer, test) => {
    const ok = answer.status === 200 && test(answer.json);
    note(n, what, '200 and applied', `${answer.status} ${answer.json?.scimType ?? ''} active=${answer.json?.active} family=${answer.json?.name?.familyName} given=${answer.json?.name?.givenName} phone=${answer.json?.phoneNumbers?.[0]?.value ?? '-'} ${answer.status >= 400 ? answer.text.slice(0, 160) : ''}`, ok);
};
await shape('P01', 'Entra: Replace active "False" (text, capital Op)', await patch({ op: 'Replace', path: 'active', value: 'False' }), j => j.active === false);
await shape('P02', 'the same again', await patch({ op: 'Replace', path: 'active', value: 'False' }), j => j.active === false);
await shape('P03', 'Entra: active "True"', await patch({ op: 'Replace', path: 'active', value: 'True' }), j => j.active === true);
await shape('P04', 'boolean without a path (Okta)', await patch({ op: 'replace', value: { active: false } }), j => j.active === false);
await shape('P05', 'boolean with a path', await patch({ op: 'replace', path: 'active', value: true }), j => j.active === true);
await shape('P06', 'name.familyName', await patch({ op: 'replace', path: 'name.familyName', value: 'Новенко' }), j => j.name.familyName === 'Новенко');
await shape('P07', 'the whole name', await patch({ op: 'replace', path: 'name', value: { givenName: 'Ганна', familyName: 'Зміненко' } }), j => j.name.givenName === 'Ганна' && j.name.familyName === 'Зміненко');
await shape('P08', 'keys with dots, no path (Entra)', await patch({ op: 'add', value: { 'name.familyName': 'Крапкова', 'name.givenName': 'Іра' } }), j => j.name.familyName === 'Крапкова');
await shape('P09', 'a phone by a value path', await patch({ op: 'add', path: 'phoneNumbers[type eq "work"].value', value: '+380501112233' }), j => j.phoneNumbers?.[0]?.value === '+380501112233');
await shape('P10', 'removing the phone', await patch({ op: 'remove', path: 'phoneNumbers[type eq "work"].value' }), j => !j.phoneNumbers?.length);
await shape('P11', 'a path with the schema’s urn', await patch({ op: 'replace', path: `${scimUser}:name.givenName`, value: 'Оля' }), j => j.name.givenName === 'Оля');
await shape('P12', 'attributes the cabinet does not keep', await patch({ op: 'replace', path: 'title', value: 'Boss' }, { op: 'add', path: 'urn:ietf:params:scim:schemas:extension:enterprise:2.0:User:department', value: 'IT' }, { op: 'add', path: 'roles', value: [{ value: 'system-admin' }] }), () => true);
await shape('P13', 'e-mail by a value path (the pitfall of the guide)', await patch({ op: 'replace', path: 'emails[type eq "work"].value', value: mail('anna') }), j => j.userName === mail('anna'));
is('P20', 'id is read only', await patch({ op: 'replace', path: 'id', value: '1' }), 400, 'mutability');
is('P21', 'groups are read only', await patch({ op: 'add', path: 'groups', value: [{ value: 'admins' }] }), 400, 'mutability');
is('P22', 'an unknown op', await patch({ op: 'move', path: 'active', value: true }), 400, 'invalidSyntax');
is('P23', 'remove without a path', await patch({ op: 'remove' }), 400, 'noTarget');
is('P24', 'removing userName', await patch({ op: 'remove', path: 'userName' }), 400);
is('P25', 'a broken path', await patch({ op: 'replace', path: 'name[', value: '1' }), 400, 'invalidPath');
is('P26', 'active as "maybe"', await patch({ op: 'replace', path: 'active', value: 'maybe' }), 400, 'invalidValue');
is('P27', 'no operations', await scim('PATCH', `/Users/${id}`, { schemas: [scimPatch], Operations: [] }), 400);
is('P28', '101 operations', await patch(...Array(101).fill({ op: 'replace', path: 'active', value: true })), [400, 413]);
is('P29', 'the wrong schema', await scim('PATCH', `/Users/${id}`, { schemas: ['x'], Operations: [{ op: 'replace', path: 'active', value: true }] }), [200, 400]);
is('P30', 'an address without @', await patch({ op: 'replace', path: 'userName', value: 'nobody' }), 400, 'invalidValue');

// --- PUT, versions, lists
const now = await scim('GET', `/Users/${id}`);
const etag = now.headers.get('etag');
is('V01', 'GET', now, 200);
is('V02', 'If-None-Match with the version', await scim('GET', `/Users/${id}`, undefined, { 'If-None-Match': etag }), 304);
is('V03', 'PUT with a stale If-Match', await scim('PUT', `/Users/${id}`, person('anna'), { 'If-Match': 'W/"stale"' }), 412);
const put = is('V04', 'PUT with the version', await scim('PUT', `/Users/${id}`, { ...person('anna'), id, active: undefined, externalId: undefined, name: { familyName: 'Путова', givenName: 'Анна', middleName: 'Іванівна' } }, { 'If-Match': etag }), 200);
note('V05', 'PUT without active and externalId keeps them', 'active true, externalId kept', `active ${put.json?.active}, externalId kept ${put.json?.externalId === `ext-anna-${stamp}`}, middle ${put.json?.name?.middleName}`, put.json?.active === true && put.json.externalId === `ext-anna-${stamp}`);
is('V06', 'PUT without a name', await scim('PUT', `/Users/${id}`, { schemas: [scimUser], userName: mail('anna') }), 400);
is('V07', 'a list', await scim('GET', '/Users'), 200);
for (const [n, q, status] of [['V08', 'startIndex=1&count=1', 200], ['V09', 'startIndex=0&count=0', 200], ['V10', 'startIndex=-5&count=-5', 200], ['V11', 'count=100000', 200], ['V12', 'startIndex=2147483647&count=200', 200], ['V13', 'startIndex=99999999999999', [200, 400]], ['V14', 'sortBy=userName&sortOrder=descending', 200], ['V15', 'attributes=userName&excludedAttributes=name', 200]]) {
    const answer = await scim('GET', `/Users?${q}`);
    note(n, `list ${q}`, String(status), `${answer.status} total ${answer.json?.totalResults} start ${answer.json?.startIndex} items ${answer.json?.itemsPerPage} rows ${answer.json?.Resources?.length ?? '-'} ${answer.json?.scimType ?? ''} keys ${Object.keys(answer.json?.Resources?.[0] ?? {}).join(',')}`, [].concat(status).includes(answer.status));
}
for (const [n, filter] of [['V20', 'userName sw "s5"'], ['V21', 'userName eq "a" or userName pr'], ['V22', 'password eq "x"'], ['V23', "userName eq 'x'"], ['V24', 'userName eq "a\\" or 1=1 --"'], ['V25', `userName eq "${'a'.repeat(2000)}"`], ['V26', 'not (userName eq "x")'], ['V27', 'userName eq ""']]) {
    const answer = await scim('GET', `/Users?filter=${encodeURIComponent(filter)}`);
    note(n, `filter ${filter.slice(0, 40)}`, '400 invalidFilter, or nobody', `${answer.status} ${answer.json?.scimType ?? ''} total ${answer.json?.totalResults}`, answer.json?.scimType === 'invalidFilter' || answer.json?.totalResults === 0);
}

// --- bodies
is('B01', 'not JSON', await scim('POST', '/Users', '{"a":'), 400, 'invalidSyntax');
is('B02', 'text/plain', await scim('POST', '/Users', 'x', { 'Content-Type': 'text/plain' }), 415);
is('B03', '300 KB', await scim('POST', '/Users', JSON.stringify({ ...person('big'), title: 'x'.repeat(300_000) })), 413);
is('B04', 'an array', await scim('POST', '/Users', '[]'), 400);
is('B05', 'no userName', await scim('POST', '/Users', { schemas: [scimUser], name: { familyName: 'А', givenName: 'Б' } }), 400);
is('B06', 'no schemas', await scim('POST', '/Users', { ...person('noschema'), schemas: undefined }), 400);
is('B07', 'a property twice', await scim('POST', '/Users', `{"schemas":["${scimUser}"],"userName":"a@scim.odc.local","userName":"b@scim.odc.local","name":{"familyName":"А","givenName":"Б"}}`), 400);
is('B08', 'nested 100 deep', await scim('POST', '/Users', '{"a":'.repeat(100) + '1' + '}'.repeat(100)), 400);
is('B09', 'U+0000 in a name', await scim('POST', '/Users', person('nul', { name: { familyName: 'А\u0000', givenName: 'Б' } })), 400);
is('B10', 'a name of 5000 characters', await scim('POST', '/Users', person('long', { name: { familyName: 'А'.repeat(5000), givenName: 'Б' } })), 400);
is('B11', 'an identifier that is no GUID', await scim('GET', '/Users/1'), 404);

// --- the way out and back
is('X01', 'DELETE', await scim('DELETE', `/Users/${id}`), 204);
is('X02', 'DELETE again', await scim('DELETE', `/Users/${id}`), 404);
is('X03', 'GET after it', await scim('GET', `/Users/${id}`), 404);
const gone = await cardOf().catch(e => ({ error: e.status }));
note('X04', 'the account after the DELETE', 'blocked, no position', gone.error ? `card ${gone.error}` : `active ${gone.isActive}, positions ${gone.positions.length}`, gone.error === 404 || (gone.isActive === false && gone.positions.length === 0));
const back = is('X05', 'the same person created again (taken back)', await scim('POST', '/Users', person('anna')), 201);
note('X06', 'the same account', id, back.json?.id ?? '-', back.json?.id === id);

// --- renewing and revoking
const renewed = await confirmed(people.staff, () => probe(staff, 'POST', `${connections}/${secrets.scim.id}/token`, { lifetimeDays: 10 }));
check('R01', 'a new token', renewed, 200);
is('R02', 'the former token', await scim('GET', '/ServiceProviderConfig'), 401);
token = secrets.scim.token = renewed.json.token;
keepSecrets();
is('R03', 'the new token', await scim('GET', '/ServiceProviderConfig'), 200);
const list = await probe(staff, 'GET', connections);
note('R04', 'the list never repeats the token', 'no secret', `${list.json?.length ?? list.json?.items?.length} connections, secret ${list.text.includes(token.slice(42))}`, !list.text.includes(token.slice(42)));
end();
