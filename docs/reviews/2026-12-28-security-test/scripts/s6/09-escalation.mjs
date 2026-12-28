// Privilege escalation through users.manage (hr@: users.manage/import/export/view, NO roles.manage, NO administration.all).
// Every attempt here is a REFUSAL path (nothing changes) or a dryRun import, so no account is really altered.
import { enter, who, ask, say, stepUp, read } from './lib.mjs';
const fx = read('/state/fixtures.json');
const hr = await enter(who.hr); const org = hr.in('ORG');
const roles = (await ask(org, 'GET', '/api/v1/users/roles')).json; const rlist = roles.items ?? roles;
const roleOf = code => rlist.find(r => r.code === code)?.id;
const find = async email => (await ask(org, 'GET', `/api/v1/users?Search=${encodeURIComponent(email)}`)).json.items?.find(u => u.email === email)?.id;
const empId = await find(who.employee), huId = await find(who.headunit), hrId = await find(who.hr);
const unit = fx.unit;   // a unit hr manages
const fundUnit = fx.orgs ? null : null;
await stepUp(who.hr, hr.root).catch(e => say('step-up', e.message));
async function put(id, body, label) {
    const a = await ask(org, 'PUT', `/api/v1/users/${id}`, body);
    say('hr', label, '→', a.status, a.code ?? '', (a.json?.detail ?? '').slice(0, 120));
    return a;
}
const base = (positions, granted = [], denied = []) => ({ email: who.employee, lastName: 'Пресенко', firstName: 'Прес', middleName: null, phoneNumber: null, taxNumber: null, positions, grantedPermissions: granted, deniedPermissions: denied });
const emp = (await ask(org, 'GET', `/api/v1/users/${empId}`)).json;
const form = c => ({ email: c.email, lastName: c.lastName, firstName: c.firstName, middleName: c.middleName, phoneNumber: c.phoneNumber, taxNumber: c.taxNumber, positions: c.positions.map(p => ({ unitId: p.unitId, roleId: p.roleId, title: p.title, isPrimary: p.isPrimary })), grantedPermissions: c.grantedPermissions, deniedPermissions: c.deniedPermissions });
const empForm = form(emp);
// 1) give employee a role with more permissions than hr holds (system-admin) — CanAssignAsync must refuse
await put(empId, { ...empForm, positions: empForm.positions.map(p => ({ ...p, roleId: roleOf('system-admin') })) }, 'assign system-admin role to employee');
// 2) give employee the records-clerk role (has documents.journals etc. hr lacks) — must refuse
await put(empId, { ...empForm, positions: empForm.positions.map(p => ({ ...p, roleId: roleOf('records-clerk') })) }, 'assign records-clerk role to employee');
// 3) inject individual permission administration.all (only roles.manage honours it) — must be ignored, no escalation
const a3 = await put(empId, { ...empForm, grantedPermissions: ['administration.all'] }, 'grant administration.all to employee as individual');
// 4) edit head.fin, who works in FUND too (account beyond hr's scope / holds more) — must refuse
if (huId) await put(huId, { email: who.headunit, lastName: 'X', firstName: 'Y', middleName: null, phoneNumber: null, taxNumber: null, positions: [{ unitId: unit, roleId: roleOf('employee'), title: null, isPrimary: true }], grantedPermissions: [], deniedPermissions: [] }, 'edit head.fin (works elsewhere / holds more)');
// 5) hr edits own account on the card — own_account
if (hrId) await put(hrId, { email: who.hr, lastName: 'Кадрова', firstName: 'Х', middleName: null, phoneNumber: null, taxNumber: null, positions: [{ unitId: unit, roleId: roleOf('hr-specialist'), title: null, isPrimary: true }], grantedPermissions: [], deniedPermissions: [] }, 'edit own account');
// 6) a trial import giving the employee the system-admin role — dryRun must report the refusal (nothing applied)
const csv = `email,last_name,first_name,unit_code,role_code\n${who.employee},Пресенко,Прес,${(await ask(org, 'GET', '/api/v1/users/units')).json.items?.find(u => u.id === unit)?.code ?? ''},system-admin\n`;
const fd = new FormData(); fd.append('file', new Blob([csv], { type: 'text/csv' }), 'imp.csv');
const imp = await ask(org, 'POST', '/api/v1/user-imports?dryRun=true', fd);
say('hr', 'dryRun import employee→system-admin', '→', imp.status, imp.code ?? '', 'errors:', (imp.json?.errors ?? []).map(e => (e.message ?? '').slice(0, 80)));
// verify the employee still holds only base staff after every refusal
const after = (await ask(org, 'GET', `/api/v1/users/${empId}`)).json;
say('employee role after attempts', after?.positions?.map(p => rlist.find(r => r.id === p.roleId)?.code), 'granted', after?.grantedPermissions);
