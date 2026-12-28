// Turns the four employees into the roles without holders and gives the member with individual permissions theirs.
// The former cards are kept in /state/cards.json. usage: 01-prepare.mjs [restore-individual]
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { enter, who, say, ask, stepUp } from './lib.mjs';
const boss = (await enter(who.admin)).in('ORG');
const roles = (await ask(boss, 'GET', '/api/v1/users/roles')).json; const list = roles.items ?? roles;
const roleOf = code => list.find(r => r.code === code).id;
const find = async email => { const l = (await ask(boss, 'GET', `/api/v1/users?Search=${encodeURIComponent(email)}`)).json.items; return l.find(u => u.email === email)?.id; };
const file = '/state/cards.json'; const kept = existsSync(file) ? JSON.parse(readFileSync(file, 'utf8')) : {};
const form = c => ({ email: c.email, lastName: c.lastName, firstName: c.firstName, middleName: c.middleName, phoneNumber: c.phoneNumber, taxNumber: c.taxNumber, positions: c.positions.map(p => ({ unitId: p.unitId, roleId: p.roleId, title: p.title, isPrimary: p.isPrimary })), grantedPermissions: c.grantedPermissions, deniedPermissions: c.deniedPermissions });
let confirmed = false;
async function put(email, change) {
    const id = await find(email); const card = (await ask(boss, 'GET', `/api/v1/users/${id}`)).json;
    if (!kept[email]) { kept[email] = { id, form: form(card) }; writeFileSync(file, JSON.stringify(kept), { mode: 0o600 }); say('card keys', Object.keys(card)); }
    const body = change(form(card), kept[email].form); let a = await ask(boss, 'PUT', `/api/v1/users/${id}`, body);
    if (a.code === 'step_up_required' && !confirmed) { await stepUp(who.admin, boss.root); confirmed = true; a = await ask(boss, 'PUT', `/api/v1/users/${id}`, body); }
    say(email, a.status, a.code ?? '', a.json?.detail ?? '', 'was', kept[email].form.positions.map(p => list.find(r => r.id === p.roleId)?.code), 'granted', kept[email].form.grantedPermissions, 'denied', kept[email].form.deniedPermissions);
}
if (process.argv[2] === 'restore-individual') await put(who.individual, (now, was) => was);
else {
    for (const [email, code] of [[who.accountant, 'accountant'], [who.archivist, 'archivist'], [who.auditor, 'auditor'], [who.lawyer, 'lawyer']]) await put(email, f => ({ ...f, positions: f.positions.map(p => ({ ...p, roleId: roleOf(code) })) }));
    await put(who.individual, f => ({ ...f, grantedPermissions: ['users.view', 'audit.view', 'documents.types', 'documents.resolve'], deniedPermissions: ['documents.create', 'chats.use'] }));
}
