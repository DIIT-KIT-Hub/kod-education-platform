// Mass assignment / hidden fields: send privileged extras on create/update bodies as a role that must not reach them,
// then read back. Shows whether unknown properties are refused or ignored, and whether a mapped privileged field (IsShared,
// GrantedPermissions, Positions) can be set beyond what the role may do. Only JSON-body contracts: the document create is a
// multipart form and is covered by the escalation script and the matrix.
import { enter, who, ask, say, read, made } from './lib.mjs';
const fx = read('/state/fixtures.json');
const emp = (await enter(who.employee)).in('ORG');       // base staff: no counterparties.manage, no documents.routes
const acc = (await enter(who.accountant)).in('ORG');     // counterparties.manage, documents.view.unit
const admin = (await enter(who.admin)).in('ORG');
const empId = fx.empId, adminId = fx.adminId, foreignUnit = fx.unit, adminRole = fx.role;
const extras = { id: '00000000-0000-7000-8000-0000000000aa', createdAt: '2000-01-01T00:00:00Z', ownerId: adminId, authorId: adminId, organizationId: fx.orgs.FUND, revision: 99 };

// 1) unknown fields on a counterparty (accountant may create them): do id/createdAt/ownerId take, or are they ignored?
{
    const body = { ...extras, kind: 'LegalEntity', name: 'mass-' + Date.now(), code: '12345678', contacts: [] };
    const a = await ask(acc, 'POST', '/api/v1/counterparties', body);
    const id = a.json?.id;
    if (id) { made('cp-mass', id); const g = await ask(acc, 'GET', `/api/v1/counterparties/${id}`); say('counterparty unknown-fields', a.status, 'server id==my injected id?', id === extras.id ? 'TOOK!' : 'ignored(server id)', 'createdAt', g.json?.createdAt?.slice(0, 10)); }
    else say('counterparty unknown-fields', a.status, a.code, a.json?.detail);
}
// 2) saved route with IsShared=true as base staff (needs documents.routes to share)
{
    const body = { ...extras, name: 'mass-route-' + Date.now(), isShared: true, stages: [{ participants: [{ userId: empId, role: 'Sign' }] }] };
    const a = await ask(emp, 'POST', '/api/v1/saved-routes', body);
    let shared = '?';
    if (a.json?.id) { made('route-mass', a.json.id); const list = (await ask(emp, 'GET', '/api/v1/saved-routes')).json.items ?? []; shared = String(list.find(r => r.id === a.json.id)?.isShared); }
    say('saved-route isShared as base staff', a.status, a.code ?? '', 'created isShared=', shared, shared === 'true' ? 'SHARED!' : '');
}
// 3) saved route with IsShared=true as admin (has documents.routes): the control case — it may
{
    const body = { name: 'mass-route-admin-' + Date.now(), isShared: true, stages: [{ participants: [{ userId: adminId, role: 'Sign' }] }] };
    const a = await ask(admin, 'POST', '/api/v1/saved-routes', body);
    if (a.json?.id) { made('route-admin', a.json.id); const list = (await ask(admin, 'GET', '/api/v1/saved-routes')).json.items ?? []; say('saved-route isShared as admin (control)', a.status, 'isShared=', list.find(r => r.id === a.json.id)?.isShared); }
    else say('saved-route isShared as admin (control)', a.status, a.code);
}
// 4) profile update injecting permissions / emailConfirmed / taxNumberConfirmedAt / id / email without code
{
    const before = (await ask(emp, 'GET', '/api/v1/profile')).json;
    const body = { lastName: before.lastName, firstName: before.firstName, middleName: before.middleName, phoneNumber: before.phoneNumber,
        id: adminId, email: 'hijack@odc.local', emailConfirmed: true, taxNumberConfirmedAt: '2000-01-01T00:00:00Z', grantedPermissions: ['administration.all'], permissions: ['administration.all'], isActive: false };
    const a = await ask(emp, 'PATCH', '/api/v1/profile', body);
    const ctx = (await ask(emp, 'GET', '/api/v1/auth/context')).json;
    say('profile inject', a.status, a.code ?? '', 'admin.all now?', (ctx.user?.permissions ?? []).includes('administration.all') ? 'ESCALATED!' : 'no', 'email changed?', ctx.user?.email !== before.email ? 'to ' + (ctx.user?.email === 'hijack@odc.local' ? 'injected(no code!)' : ctx.user?.email) : 'unchanged');
}
