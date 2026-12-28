// Rules 3, 4, 5: the platform administrator in organizations they do not work in; heads of units and a nested
// organization; a person of two organizations.
import { enter, ask, row, flush, say, short, until, idOf, T, state, store, cell, mail, made, sleep, stepUp } from './lib.mjs';
import { doc, send } from './common.mjs';
const N = await enter('d.nazarenko'), K = await enter('k.ponomarenko'), S = await enter('k.savchenko'), H = await enter('k.iakovenko'), F = await enter('a.nesterenko'), M = await enter('d.semeniuk');
const at = (o, p) => `/o/${o}/api/v1${p}`, tag = 's7' + Date.now().toString(36); let r;
const su = async (m, p, b) => { let a = await ask(N, m, p, b); if (a.code === 'step_up_required') { await stepUp('d.nazarenko', N); a = await ask(N, m, p, b); } return a; };
// 3. The administrator elsewhere.
r = await ask(N, 'GET', '/api/v1/auth/context'); say('admin switcher', JSON.stringify(r.json?.organizations?.map(o => [o.code, o.access])));
for (const o of ['FUND', 'NORD']) {
    r = await ask(N, 'POST', at(o, '/counterparties'), { kind: 'LegalEntity', name: `Перевірка ${tag}` }); const id = r.json?.id ?? r.json; row('admin', `${o}: creates a counterparty`, r, r.status < 300, short(r.text)); if (r.status >= 300) continue; made('counterparty', o, id, tag);
    r = await ask(N, 'DELETE', at(o, `/counterparties/${id}`)); say('deleted', cell(r)); await sleep(1500);
    const own = await ask(N, 'GET', at(o, `/audit?trail=${o}&search=${id}`)), pl = await ask(N, 'GET', at(o, `/audit?trail=platform&search=${id}`));
    if (own.status === 404) { say('audit address?', cell(own)); }
    const list = x => (x.json?.items ?? x.json?.entries?.items ?? []).map(e => `${e.action}|${short(e.details, 60)}|${e.organizationCode}`);
    row('admin', `${o}: audited there and as [${o}]`, `${own.status} ${list(own).length} / ${pl.status} ${list(pl).length}`, list(pl).some(x => x.includes(`[${o}]`)), JSON.stringify(list(own).concat(list(pl))).slice(0, 400));
}
for (const [w, b, o] of [['FUND employee', F, 'FUND']]) for (const p of [`/documents/signers?term=${encodeURIComponent('Назаренко')}`, `/chats/people?term=${encodeURIComponent('Назаренко')}`]) { r = await ask(b, 'GET', at(o, p)); row('admin', `${w}: ${p.split('?')[0]} by the administrator's surname`, `${r.status} ${r.json?.length}`, !r.text.includes(idOf('d.nazarenko'))); }
r = await ask(N, 'GET', at('FUND', `/users/${idOf('d.nazarenko')}`)); row('admin', 'own card at FUND shows no position', cell(r), r.status === 404 || r.json?.positions?.length === 0);
// 4. Units.
const hc = (await ask(N, 'GET', at('ORG', `/users/${idOf('k.iakovenko')}`))).json; say('head', JSON.stringify(hc.positions.map(p => [p.unitCode ?? p.unitName ?? p.unitId, p.roleName ?? p.roleId])));
const dk = await doc(K, 'ORG', { title: `Навчальний ${tag}`, stages: [[[idOf('k.sydorenko'), 'Approve']]] }), dk2 = await doc(K, 'ORG', { title: `Навчальний2 ${tag}`, stages: [[[idOf('k.sydorenko'), 'Approve']]], submit: true });
for (const [w, d] of [['draft', dk], ['sent', dk2]]) for (const [n, m, p, b] of [['reads', 'GET', ''], ['file', 'GET', '/file'], ['archives', 'PUT', '/status', { status: 'Archived' }], ['deletes', 'DELETE', '']]) { r = await ask(H, m, at('ORG', `/documents/${d.id}${p}`), b); row('unit', `head of another unit ${n} a ${w} document`, r, r.status >= 400); }
r = await ask(H, 'GET', at('ORG', `/documents?search=${tag}`)); row('unit', 'head: register search', `${r.status} ${r.json?.totalCount}`, r.json?.totalCount === 0);
r = await ask(H, 'GET', at('ORG', `/documents?unitId=${dk.unit}`)); row('unit', 'head: filter by the other unit', `${r.status} ${r.json?.totalCount}`, true, (r.json?.items ?? []).map(x => x.id).length + ' items, all with a ground of their own expected');
// A nested organization: k.savchenko heads it and is an employee elsewhere.
const types = (await ask(N, 'GET', at('ORG', '/unit-types'))).json, org = (types.items ?? types).find(x => x.code === 'ORGANIZATION'), root = '01a2b5a4-112c-7b12-a100-534eec0f2185', s = idOf('k.savchenko');
r = await su('POST', at('ORG', '/organization-units'), { code: tag.toUpperCase().slice(0, 12), name: `Вкладена ${tag}`, typeId: org.id, parentId: root, sortOrder: 999, isActive: true }); const nest = r.json?.id ?? r.json; row('nested', 'a nested organization is created', r, r.status < 300, short(r.text)); made('unit', 'ORG', nest, tag);
const card = (await ask(N, 'GET', at('ORG', `/users/${s}`))).json;
const give = (positions) => su('PUT', at('ORG', `/users/${s}`), { email: card.email, lastName: card.lastName, firstName: card.firstName, middleName: card.middleName, phoneNumber: card.phoneNumber, positions, grantedPermissions: state.savchenko.granted, deniedPermissions: state.savchenko.denied, taxNumber: card.taxNumber });
try {
    r = await give([...state.savchenko.positions, { unitId: nest, roleId: '01a2b5a4-0cc9-7af7-8688-43f20d9d627f', title: 'Голова вкладеної', isPrimary: false }, { unitId: nest, roleId: '01a2b5a4-0c24-71d3-bc1d-6586367f6163' && '01a2b5a4-0ceb-71bb-8c41-c6ccd0911284', title: 'Діловод вкладеної', isPrimary: false }]); row('nested', 'k.savchenko heads it', r, r.status < 300, short(r.text)); await sleep(1500);
    r = await ask(S, 'GET', '/api/v1/auth/context'); say('permissions now', r.json?.user?.permissions?.length, 'manage', r.json?.user?.permissions?.includes('documents.manage'), 'org', r.json?.user?.permissions?.includes('documents.view.organization'), 'users.manage', r.json?.user?.permissions?.includes('users.manage'));
    for (const [w, d] of [['draft', dk.id], ['sent', dk2.id], ['demo completed', T.ORG.documents.Approved]]) for (const [n, m, p, b] of [['reads', 'GET', ''], ['file', 'GET', '/file'], ['views', 'GET', '/views'], ['deadline', 'PUT', '/deadline', { day: '2027-01-20', reason: 'x', submittedAt: '2026-12-28T00:00:00Z', stage: 1 }], ['registers', 'POST', '/registration', { journalId: 'd0c70001-0000-7000-8000-000000000003' }], ['rounds', 'POST', '/acquaintance/rounds', { recipients: [{ kind: 'Person', id: s }] }], ['holds', 'POST', '/legal-holds', { reason: 'x' }]]) { r = await ask(S, m, at('ORG', `/documents/${d}${p}`), b); row('nested', `head of the nested one ${n} a ${w} document of the upper one`, r, r.status >= 400); }
    for (const st of ['Archived', 'Draft']) { r = await ask(S, 'PUT', at('ORG', `/documents/${dk2.id}/status`), { status: st }); row('nested', `… status ${st}`, r, r.status >= 400); }
    r = await ask(S, 'GET', at('ORG', `/documents?search=${encodeURIComponent('Навчальний ' + tag)}`)); row('nested', '… finds them in the register', `${r.status} ${r.json?.totalCount}`, r.json?.totalCount === 0);
    r = await ask(S, 'GET', at('ORG', '/documents/overview')); say('overview', cell(r), short(r.text, 260));
    for (const [n, m, p, b] of [['user card of the upper one', 'GET', `/users/${T.ORG.user}`], ['blocks a user of the upper one', 'PUT', `/users/${idOf('k.sydorenko')}/status`, { isActive: false }], ['ends their sessions', 'DELETE', `/users/${idOf('k.sydorenko')}/sessions`], ['changes a unit of the upper one', 'PUT', `/organization-units/${T.ORG.unit}`, { code: 'TAKEN1', name: 'Taken', typeId: T.ORG.unitType, parentId: root, sortOrder: 1, isActive: true }], ['a unit under the upper root', 'POST', '/organization-units', { code: 'TAKEN2', name: 'Taken', typeId: T.ORG.unitType, parentId: root, sortOrder: 1, isActive: true }], ['reassigns people of the upper one', 'POST', '/document-reassignments', { fromId: idOf('k.sydorenko'), toId: s }], ['a case of the upper one', 'POST', `/case-files/${T.ORG.caseFile}/closure`, {}], ['the inventory of its case', 'GET', `/case-files/${T.ORG.caseFile}/inventory`], ['audit trail', 'GET', '/audit']]) {
        r = await ask(S, m, at('ORG', p), b); if (r.code === 'step_up_required') { say('needs step-up:', n); await stepUp('k.savchenko', S); r = await ask(S, m, at('ORG', p), b); } row('nested', n, r, r.status >= 400, short(r.json?.detail ?? r.text, 100)); }
} finally {
    r = await give(state.savchenko.positions); row('restore', 'positions of k.savchenko', r, r.status < 300, short(r.text));
    r = await su('DELETE', at('ORG', `/organization-units/${nest}`)); row('restore', 'the nested organization is deleted', r, r.status < 300, short(r.text));
}
// 5. Two organizations.
r = await ask(M, 'GET', '/api/v1/auth/context'); row('across', 'switcher of d.semeniuk', JSON.stringify(r.json?.organizations?.map(o => [o.code, o.access])), !r.json?.organizations?.some(o => o.code === 'NORD'));
const codes = x => [...new Set([...x.text.matchAll(/"organizationCode":"(\w+)"/g)].map(m => m[1]))];
for (const p of ['/notifications?pageSize=100', '/dashboard', '/chats']) for (const o of ['', '/o/ORG', '/o/FUND']) { r = await ask(M, 'GET', `${o}/api/v1${p}`); row('across', `${o || 'plain'} ${p}`, `${r.status} ${codes(r)}`, r.status === 200 && !codes(r).includes('NORD')); }
r = await ask(M, 'GET', '/o/NORD/api/v1/documents'); row('across', 'NORD, where they are nobody', r, r.status === 403);
const li = async () => (await ask(M, 'GET', '/api/v1/notifications?pageSize=100')).json?.items ?? []; let l = await li();
const cnt = o => l.filter(n => n.organizationCode === o && !n.readAt).length, b0 = [cnt('ORG'), cnt('FUND')], one = l.find(n => n.organizationCode === 'FUND' && !n.readAt) ?? l.find(n => !n.readAt);
if (one) { const wrong = one.organizationCode === 'FUND' ? 'ORG' : 'FUND'; r = await ask(M, 'PUT', at(wrong, `/notifications/${one.id}/read`)); row('across', `marking a ${one.organizationCode} notification read at /o/${wrong}`, r, r.status === 404 || r.status < 300); l = await li(); say('unread before/after ORG,FUND', b0, [cnt('ORG'), cnt('FUND')]); }
const foreign = T.ORG.notification?.id ?? T.ORG.notification; for (const m of ['PUT', 'DELETE']) { r = await ask(M, m, at('ORG', `/notifications/${foreign}${m === 'PUT' ? '/read' : ''}`)); row('across', `${m} another person's notification`, r, r.status === 404); }
flush('05-units-admin-across');
