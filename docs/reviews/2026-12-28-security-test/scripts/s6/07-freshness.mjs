// Freshness: how soon a change to a holder's rights takes effect — reads (guide: cached up to ~1 min) vs changes (read
// from the database, so at once) vs a block (sessions ended, read reflects ≤5 s per server, SignalR closed). Measured on
// s.demchenko (individual permissions, both directions) and one block/unblock of n.vakulenko (allowed once).
import { enter, who, ask, say, stepUp, sleep, read } from './lib.mjs';
const admin = (await enter(who.admin)).in('ORG');
const find = async email => (await ask(admin, 'GET', `/api/v1/users?Search=${encodeURIComponent(email)}`)).json.items.find(u => u.email === email).id;
const form = c => ({ email: c.email, lastName: c.lastName, firstName: c.firstName, middleName: c.middleName, phoneNumber: c.phoneNumber, taxNumber: c.taxNumber, positions: c.positions.map(p => ({ unitId: p.unitId, roleId: p.roleId, title: p.title, isPrimary: p.isPrimary })), grantedPermissions: c.grantedPermissions, deniedPermissions: c.deniedPermissions });
let confirmed = false;
async function put(id, body) { let a = await ask(admin, 'PUT', `/api/v1/users/${id}`, body); if (a.code === 'step_up_required' && !confirmed) { await stepUp(who.admin, admin.root); confirmed = true; a = await ask(admin, 'PUT', `/api/v1/users/${id}`, body); } return a; }
async function status(id, active) { let a = await ask(admin, 'PUT', `/api/v1/users/${id}/status`, { isActive: active }); if (a.code === 'step_up_required' && !confirmed) { await stepUp(who.admin, admin.root); confirmed = true; a = await ask(admin, 'PUT', `/api/v1/users/${id}/status`, { isActive: active }); } return a; }
async function pollUntil(b, m, p, want, limit, label, body, headers) { const t0 = Date.now(); for (let i = 0; ; i++) { const r = await ask(b, m, p, body, headers); const s = Math.round((Date.now() - t0) / 1000); if (want(r)) { say(label, `after ~${s}s →`, r.status, r.code ?? ''); return s; } if (s > limit) { say(label, `STILL ${r.status} ${r.code ?? ''} after ${limit}s`); return -1; } await sleep(3000); } }

// ---- s.demchenko: individual permissions, revoke then grant
const dem = await find(who.individual); const demOrg = (await enter(who.individual, true)).in('ORG');
const demCard = form((await ask(admin, 'GET', `/api/v1/users/${dem}`)).json);
const withTypes = { ...demCard, grantedPermissions: ['users.view', 'audit.view', 'documents.types', 'documents.resolve'], deniedPermissions: ['documents.create', 'chats.use'] };
const without = { ...demCard, grantedPermissions: [], deniedPermissions: ['documents.create', 'chats.use'] };
say('demchenko baseline audit read', (await ask(demOrg, 'GET', '/api/v1/audit-entries?PageSize=1')).status, 'types change', (await ask(demOrg, 'POST', '/api/v1/document-types', {}, { 'X-CSRF-TOKEN': '' })).status, '(400/antiforgery=reached)');
say('REVOKE all grants', (await put(dem, without)).status);
const changeAtOnce = await ask(demOrg, 'POST', '/api/v1/document-types', {}, { 'X-CSRF-TOKEN': '' });   // change path re-reads DB
say('change (POST document-types) right after revoke →', changeAtOnce.status, changeAtOnce.code ?? '', changeAtOnce.status === 403 ? 'held AT ONCE' : 'still reached (cached)');
await pollUntil(demOrg, 'GET', '/api/v1/audit-entries?PageSize=1', r => r.status === 403, 75, 'read (audit) refused');
say('GRANT back', (await put(dem, withTypes)).status);
await pollUntil(demOrg, 'GET', '/api/v1/audit-entries?PageSize=1', r => r.status === 200, 75, 'read (audit) allowed again');

// ---- n.vakulenko: one block, measure, one unblock
const nv = await find(who.accountant); const nvB = await enter(who.accountant, true); const nvOrg = nvB.in('ORG');
say('vakulenko baseline docs read', (await ask(nvOrg, 'GET', '/api/v1/documents?PageSize=1')).status);
const neg = await ask(nvOrg, 'POST', '/api/v1/live/negotiate', {}, { 'X-CSRF-TOKEN': '' }); say('vakulenko live negotiate before block', neg.status, neg.code ?? '');
say('BLOCK vakulenko', (await status(nv, false)).status);
await pollUntil(nvOrg, 'GET', '/api/v1/documents?PageSize=1', r => r.status === 401, 20, 'blocked read refused');
const negAfter = await ask(nvOrg, 'POST', '/api/v1/live/negotiate', {}, { 'X-CSRF-TOKEN': '' }); say('vakulenko live negotiate after block', negAfter.status, negAfter.code ?? '', '(SignalR close governed by LiveSignInCheckService ≤30s; negotiate here reflects the ended session)');
say('UNBLOCK vakulenko', (await status(nv, true)).status);
say('note: the block ended vakulenko sessions (new security stamp); the old cookie stays dead after unblock — later streams sign in fresh.');
