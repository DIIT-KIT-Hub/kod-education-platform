// Isolate CanAssignAsync: hr (users.manage, no roles.manage) must not hand out a role carrying more than it holds,
// not even on a brand-new user it creates or on its own account. Create is refused → nothing persists.
import { enter, who, ask, say, stepUp, read } from './lib.mjs';
const fx = read('/state/fixtures.json');
const hr = await enter(who.hr); const org = hr.in('ORG');
const rlist = (await ask(org, 'GET', '/api/v1/users/roles')).json.items ?? [];
const roleOf = c => rlist.find(r => r.code === c)?.id;
const unit = fx.unit;
await stepUp(who.hr, hr.root).catch(() => {});
const find = async e => (await ask(org, 'GET', `/api/v1/users?Search=${encodeURIComponent(e)}`)).json.items?.find(u => u.email === e)?.id;
const hrId = await find(who.hr);
// 1) create a new user with the system-admin role — CanAssign must refuse (403), no account created
for (const role of ['system-admin', 'records-clerk', 'hr-specialist']) {
    const a = await ask(org, 'POST', '/api/v1/users', { email: `esc-${role}-${Date.now()}@odc.local`, lastName: 'Тест', firstName: 'Ескал', middleName: null, phoneNumber: null, taxNumber: null, positions: [{ unitId: unit, roleId: roleOf(role), title: null, isPrimary: true }], grantedPermissions: [], deniedPermissions: [] });
    if (a.json?.id) { const { made } = await import('./lib.mjs'); made('esc-user', a.json.id, role); }
    say('hr create user with role', role, '→', a.status, a.code ?? '', (a.json?.detail ?? '').slice(0, 90), role === 'hr-specialist' ? '(assignable: hr holds these)' : '(must refuse)');
}
// 2) hr tries to give ITSELF the system-admin role on its own card
const self = (await ask(org, 'GET', `/api/v1/users/${hrId}`)).json;
const selfForm = { email: self.email, lastName: self.lastName, firstName: self.firstName, middleName: self.middleName, phoneNumber: self.phoneNumber, taxNumber: self.taxNumber, positions: self.positions.map(p => ({ unitId: p.unitId, roleId: roleOf('system-admin'), title: p.title, isPrimary: p.isPrimary })), grantedPermissions: [], deniedPermissions: [] };
const b = await ask(org, 'PUT', `/api/v1/users/${hrId}`, selfForm);
say('hr give itself system-admin →', b.status, b.code ?? '', (b.json?.detail ?? '').slice(0, 90));
const ctx = (await ask(hr, 'GET', '/api/v1/auth/context')).json;
say('hr permissions now', (ctx.user?.permissions ?? []).includes('administration.all') ? 'ESCALATED!' : 'unchanged (still ' + (ctx.user?.permissions ?? []).length + ' perms)');
