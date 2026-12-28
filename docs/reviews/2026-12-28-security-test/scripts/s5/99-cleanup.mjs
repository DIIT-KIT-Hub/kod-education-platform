// Removes what this stream created: API keys, webhooks, the SCIM connection (its accounts blocked first), providers, its
// documents, and the individual permissions 01-setup granted (m.romaniuk@ keeps news.manage, which it held before).
import { as, begin, confirmed, end, keepSecrets, note, people, probe, raw, secrets, world } from './lib.mjs';

begin('cleanup');
const good = (id, what, a) => note(id, what, '2xx', `${a.status} ${a.code ?? ''}`, a.status < 300);
const admin = await as(people.admin);
await world.stepUp(people.admin);

// --- documents: what may be deleted is deleted, the rest archived
const user = (await as(people.user)).in('ORG');
const found = await user.get(`/api/v1/documents?Scope=Authored&Search=${encodeURIComponent('s5')}&Page=1&PageSize=50`);
for (const d of found.items.filter(d => /^s5 /.test(d.title))) {
    let a = await probe(user, 'DELETE', `/api/v1/documents/${d.id}`);
    let how = 'deleted';
    if (a.status >= 300) {
        const card = (await probe(user, 'GET', `/api/v1/documents/${d.id}`)).json;
        a = await probe(user, 'PUT', `/api/v1/documents/${d.id}/status`, { status: 'Archived', revision: card?.revision });
        how = 'archived';
    }
    good('CU-doc', `${d.registrationNumber ?? d.number ?? d.id} (${d.status}) ${how}`, a);
}

// --- API keys
for (const [who, code] of [[people.user, null], [people.admin, null], [people.fund, 'FUND']]) {
    const b = code ? (await as(who)).in(code) : await as(who);
    for (const k of (await probe(b, 'GET', '/api/v1/integrations/api-keys')).json ?? []) {
        if (!k.endedAt && k.name.startsWith('s5 ')) {
            good('CU-key', `key ${k.name} of ${who}`, await probe(b, 'DELETE', `/api/v1/integrations/api-keys/${k.id}`));
        }
    }
}

// --- webhooks of ORG
const manager = (await as(people.manager)).in('ORG');
for (const w of (await probe(manager, 'GET', '/api/v1/integrations/webhooks')).json ?? []) {
    if (/^s5x? /.test(w.name)) {
        good('CU-wh', `webhook ${w.name}`, await probe(manager, 'DELETE', `/api/v1/integrations/webhooks/${w.id}`));
    }
}

// --- SCIM
if (secrets.scim?.token) {
    const base = '/o/ORG/api/v1/scim/v2';
    for (const u of (await raw('GET', `${base}/Users?count=200`, { token: secrets.scim.token })).json?.Resources ?? []) {
        good('CU-acc', `account ${u.userName}`, await raw('DELETE', `${base}/Users/${u.id}`, { token: secrets.scim.token }));
    }
    const staff = (await as(people.staff)).in('ORG');
    good('CU-scim', 'the SCIM connection', await probe(staff, 'DELETE', `/api/v1/integrations/scim-connections/${secrets.scim.id}`));
}

// --- providers
const providers = (await probe(admin, 'GET', '/api/v1/sign-in-providers')).json;
note('CU-prov', 'sign-in providers left', 'none of mine', String((providers?.items ?? []).filter(p => p.name.startsWith('s5')).length), !(providers?.items ?? []).some(p => p.name.startsWith('s5')));

// --- the permissions, last
for (const [code, email, taken] of [['ORG', people.manager, ['integrations.use', 'integrations.manage']], ['ORG', people.user, ['integrations.use']], ['ORG', people.staff, ['users.manage', 'integrations.use']], ['FUND', people.fund, ['integrations.use', 'integrations.manage']]]) {
    const there = admin.in(code);
    const row = (await there.get(`/api/v1/users?Search=${encodeURIComponent(email)}&Page=1&PageSize=10`)).items.find(u => u.email === email);
    const c = await there.get(`/api/v1/users/${row.id}`);
    await confirmed(people.admin, b => b.in(code).put(`/api/v1/users/${row.id}`, { email: c.email, lastName: c.lastName, firstName: c.firstName, middleName: c.middleName, phoneNumber: c.phoneNumber, positions: c.positions.map(p => ({ unitId: p.unitId, roleId: p.roleId, title: p.title, isPrimary: p.isPrimary })), grantedPermissions: c.grantedPermissions.filter(p => !taken.includes(p)), deniedPermissions: c.deniedPermissions ?? [], taxNumber: c.taxNumber }));
    const after = await there.get(`/api/v1/users/${row.id}`);
    note('CU-perm', email, 'without the granted ones', `granted now: ${after.grantedPermissions.join(', ') || 'none'}; active ${after.isActive}`, !after.grantedPermissions.some(p => taken.includes(p)));
}
for (const k of Object.keys(secrets)) {
    delete secrets[k];
}
keepSecrets();
end();
