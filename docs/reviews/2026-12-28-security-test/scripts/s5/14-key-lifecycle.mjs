// The end of an API key in every way there is, and a key where it does not belong. The changes of permissions are made to
// m.ponomarenko@ and m.savchenko@ (accounts of this stream) and put back.
import { as, begin, check, confirmed, end, forget, note, people, probe, raw, secrets, sleep, world } from './lib.mjs';

begin('key-lifecycle');
const keys = '/api/v1/integrations/api-keys';
const docs = '/api/v1/documents';
const owner = await as(people.user);
const admin = await as(people.admin);
const staff = (await as(people.staff)).in('ORG');
await world.stepUp(people.user);
const make = async (name, scopes = ['documents.view'], extra = {}) => probe(owner, 'POST', keys, { name: `s5 ${name}`, scopes, lifetimeDays: 1, ...extra });
const works = async token => raw('GET', docs, { token });

// --- where a key does not belong
const one = (await make('life')).json;
check('L01', 'a fresh key', await works(one.token), 200);
check('L02', 'the key in the query', await raw('GET', `${docs}?access_token=${one.token}&api_key=${one.token}`), 401);
check('L03', 'the key in a cookie', await raw('GET', docs, { headers: { Cookie: `__Host-Http-odc.at=${one.token}` } }), 401);
check('L04', 'the key as Basic', await raw('GET', docs, { headers: { Authorization: `Basic ${Buffer.from(`x:${one.token}`).toString('base64')}` } }), 401);
const lower = await raw('GET', docs, { headers: { Authorization: `bearer ${one.token}` } });
note('L05', 'the scheme in lower case (RFC 9110: case-insensitive)', '200', `${lower.status}`, lower.status === 200);
const twice = await raw('GET', docs, { headers: { Authorization: `Bearer ${one.token}, Bearer ${one.token}` } });
note('L06', 'two keys in one header', '401/400', `${twice.status}`, [400, 401].includes(twice.status));
const bad = await works('odc_pat_x');
note('L07', 'WWW-Authenticate of a refusal (RFC 6750)', 'Bearer, error="invalid_token"', `${bad.status} ${bad.headers.get('www-authenticate')}`, bad.status === 401 && /Bearer/.test(bad.headers.get('www-authenticate') ?? ''));

// --- cookies and a key together; the header alone must not switch the antiforgery check off
const cookie = [...owner.cookies].map(([n, v]) => `${n}=${v}`).join('; ');
const bodyOf = { name: 's5 csrf', stages: [], isShared: false };
for (const [id, what, auth, wanted] of [['C01', 'cookies + a wrong key', 'Bearer odc_pat_x', 401], ['C02', 'cookies + a foreign bearer', 'Bearer abc', 400], ['C03', 'cookies + Basic', 'Basic eDp5', 400], ['C04', 'cookies + a wrong SCIM token', 'Bearer odc_scim_x', [400, 401]]]) {
    const a = await raw('POST', '/api/v1/saved-routes', { headers: { Cookie: cookie, Authorization: auth }, body: bodyOf });
    note(id, `a change without X-CSRF-TOKEN: ${what}`, `${wanted}, nothing done with the cookies`, `${a.status} ${a.code ?? ''}`, [].concat(wanted).includes(a.status));
}
const both = await raw('GET', docs, { token: one.token, headers: { Cookie: cookie } });
note('C05', 'cookies + a good key', '200, no cookie set', `${both.status}, Set-Cookie: ${both.headers.getSetCookie().length}`, both.status === 200 && both.headers.getSetCookie().length === 0);
const wide = await raw('GET', '/api/v1/profile', { token: one.token, headers: { Cookie: cookie } });
note('C06', 'cookies + a good key at an address closed to keys', '403: the cookies are not used', `${wide.status} ${wide.code}`, wide.status === 403 && wide.code === 'api_key_not_allowed');

// --- a spoofed name in the audit trail (read with SQL afterwards by this marker)
const marker = `s5-spoof-${Date.now().toString(36)}`;
const made = await probe(owner, 'POST', keys, { name: 's5 spoof', scopes: ['documents.view'], lifetimeDays: 1 }, { 'User-Agent': `odc-api-key/00000000-0000-0000-0000-000000000000 "${marker}"` });
check('S01', 'a change by a client that calls itself a key (its audit entry is read with SQL)', made, [200, 201]);
console.log('marker', marker);

// --- revoked by its owner while requests are under way
const racing = Array.from({ length: 20 }, () => works(one.token));
const gone = await probe(owner, 'DELETE', `${keys}/${one.id}`);
const outcome = (await Promise.all(racing)).map(a => a.status);
check('R01', 'the owner revokes', gone, [200, 204]);
note('R02', '20 requests beside the revocation', 'only 200 or 401', [...new Set(outcome)].join(','), outcome.every(s => [200, 401].includes(s)));
check('R03', 'the revoked key at once', await works(one.token), 401);
check('R04', 'revoking it again', await probe(owner, 'DELETE', `${keys}/${one.id}`), [204, 404, 409]);

// --- by whoever manages people, and by nobody else
const two = (await make('managed')).json;
const plain = await as(people.plain);
check('R10', 'another employee revokes it as one’s own', await probe(staff, 'DELETE', `${keys}/${two.id}`), 404);
check('R11', 'an employee without users.manage at /all', await probe(plain, 'DELETE', `${keys}/all/${two.id}`), 403);
check('R12', 'the manager of FUND’s integrations at /all', await probe((await as(people.fund)).in('FUND'), 'DELETE', `${keys}/all/${two.id}`), [403, 404]);
const listed = await probe(staff, 'GET', `${keys}/all`);
note('R13', 'the list of the organization', 'the key, without a token or a hash', `${listed.status}, rows ${listed.json?.length}, has mine ${listed.json?.some(k => k.id === two.id)}`, listed.status === 200 && listed.json.some(k => k.id === two.id) && !/odc_pat_[0-9a-f]{32}_/.test(listed.text) && !/hash/i.test(listed.text));
check('R14', 'users.manage revokes it', await probe(staff, 'DELETE', `${keys}/all/${two.id}`), [200, 204]);
check('R15', 'the key then', await works(two.token), 401);

// --- the owner loses a permission
const find = async email => (await admin.in('ORG').get(`/api/v1/users?Search=${encodeURIComponent(email)}&Page=1&PageSize=10`)).items.find(u => u.email === email).id;
const id = await find(people.user);
const setRights = async (granted, denied) => {
    const c = await admin.in('ORG').get(`/api/v1/users/${id}`);
    return confirmed(people.admin, b => b.in('ORG').put(`/api/v1/users/${id}`, { email: c.email, lastName: c.lastName, firstName: c.firstName, middleName: c.middleName, phoneNumber: c.phoneNumber, positions: c.positions.map(p => ({ unitId: p.unitId, roleId: p.roleId, title: p.title, isPrimary: p.isPrimary })), grantedPermissions: granted, deniedPermissions: denied, taxNumber: c.taxNumber }));
};
const card = await admin.in('ORG').get(`/api/v1/users/${id}`);
const first = [card.grantedPermissions, card.deniedPermissions ?? []];
const three = (await make('rights', ['documents.view', 'structure.view'])).json;
const seen = async () => `${(await works(three.token)).status}/${(await raw('GET', '/api/v1/organization-units', { token: three.token })).status}`;
note('P01', 'register / units with both scopes', '200/200', await seen(), (await seen()) === '200/200');
try {
    await setRights(first[0], [...first[1], 'structure.view']);
    let after = await seen();
    note('P02', 'the owner loses structure.view: at once', '200/403', after, after === '200/403');
    await setRights(first[0].filter(p => p !== 'integrations.use'), first[1]);
    after = await seen();
    note('P03', 'the owner loses integrations.use: at once', '403/403', after, after === '403/403');
} finally {
    await setRights(...first);
}
note('P04', 'both given back: the same key', '200/200', await seen(), (await seen()) === '200/200');

// --- all sessions of the owner ended
await probe(owner, 'DELETE', `${keys}/${three.id}`);
const four = (await make('sessions')).json;
const ended = await probe(owner, 'POST', '/api/v1/profile/sign-out-everywhere', {});
note('E01', 'the owner’s "sign out on other devices"', 'see E02', `${ended.status}`, true);
const after = await works(four.token);
note('E02', 'the key after it', '401 when it changed the security stamp', `${after.status}`, ended.status >= 400 ? after.status === 200 : after.status === 401);

// --- timing of refusals: an unknown key, a known identifier with a wrong secret
const real = secrets.keys.view.token;
const wrong = real.slice(0, -6) + (real.endsWith('AAAAAA') ? 'BBBBBB' : 'AAAAAA');
const unknown = `odc_pat_${'0'.repeat(32)}_${real.slice(-43)}`;
const took = { wrong: [], unknown: [] };
for (let i = 0; i < 12; i++) {
    for (const [k, t] of [['wrong', wrong], ['unknown', unknown]]) {
        const a = await raw('GET', docs, { token: t, patient: false });
        if (a.status === 401) {
            took[k].push(a.took);
        }
        await sleep(60);
    }
}
const median = v => v.sort((a, b) => a - b)[v.length >> 1]?.toFixed(1);
note('T01', 'median of 12: wrong secret / unknown identifier', 'no clear difference', `${median(took.wrong)} ms / ${median(took.unknown)} ms (n ${took.wrong.length}/${took.unknown.length})`, true);

// --- the owner blocked by an administrator, then let in again (the last case: it signs the owner out)
await world.stepUp(people.user);
const five = (await make('blocked')).json;
check('B01', 'a key before the block', await works(five.token), 200);
await world.stepUp(people.admin);
const status = isActive => probe(admin.in('ORG'), 'PUT', `/api/v1/users/${id}/status`, { isActive });
try {
    check('B02', 'an administrator blocks the owner', await status(false), [200, 204]);
    check('B03', 'the key of a blocked person', await works(five.token), 401);
} finally {
    check('B04', 'the owner let in again', await status(true), [200, 204]);
}
const back = await works(five.token);
note('B05', 'the key after that', 'stays dead: the stamp changed', String(back.status), back.status === 401);
check('B06', 'the manager of people ends it', await probe(staff, 'DELETE', `${keys}/all/${five.id}`), [200, 204, 404]);
forget(people.user);

// --- clean
await sleep(61_000);
const again = await as(people.user);
for (const k of (await probe(again, 'GET', keys)).json ?? []) {
    if (!k.endedAt && ['s5 life', 's5 managed', 's5 rights', 's5 sessions', 's5 spoof', 's5 csrf'].includes(k.name)) {
        await probe(again, 'DELETE', `${keys}/${k.id}`);
    }
}
end();
