// Rule 2: an employee who loses their only position, comes back as a guest, and is given the position again.
import { enter, ask, row, flush, say, short, until, idOf, T, state, store, cell, mail, made, sleep, stepUp } from './lib.mjs';
import { doc, edit, send, message, Live, PNG } from './common.mjs';
const S = await enter('k.savchenko'), K = await enter('k.ponomarenko'), N = await enter('d.nazarenko');
const s = idOf('k.savchenko'), t = idOf('k.ponomarenko'), O = '/o/ORG/api/v1', tag = 's7' + Date.now().toString(36);
const get = (b, p, h) => ask(b, 'GET', O + p, undefined, h);
let r = await get(N, `/users/${s}`); const card = r.json; if (!card?.positions?.length) throw new Error('no card ' + cell(r));
state.savchenko ??= { positions: card.positions.map(({ unitId, roleId, title, isPrimary }) => ({ unitId, roleId, title, isPrimary })), granted: card.grantedPermissions, denied: card.deniedPermissions }; store();
const put = async (positions, granted, org = 'ORG') => { const x = () => ask(N, 'PUT', `/o/${org}/api/v1/users/${s}`, { email: card.email, lastName: card.lastName, firstName: card.firstName, middleName: card.middleName, phoneNumber: card.phoneNumber, positions, grantedPermissions: granted, deniedPermissions: state.savchenko.denied, taxNumber: card.taxNumber }); let a = await x(); if (a.code === 'step_up_required') { await stepUp('d.nazarenko', N); a = await x(); } return a; };
try {
r = await put(state.savchenko.positions, [...new Set([...state.savchenko.granted, 'integrations.use'])]); row('setup', 'integrations.use for the key', r, r.status < 300, short(r.text));
const draft = await doc(S, 'ORG', { title: `Чернетка ${tag}`, stages: [[[t, 'Approve']]] });
const own = await doc(S, 'ORG', { title: `Свій ${tag}`, stages: [[[t, 'Approve']]], submit: true });
const on = await doc(K, 'ORG', { title: `Чекає ${tag}`, stages: [[[s, 'Approve']]], submit: true });
r = await get(S, `/documents/${on.id}`); const sub = r.json?.submittedAt; row('setup', 'sees the document waiting for them', r, r.status === 200);
r = await ask(S, 'POST', `${O}/saved-routes`, { name: tag, isShared: false, stages: [{ participants: [{ userId: t, role: 'Sign' }] }] }); const route = r.json?.id ?? r.json; made('saved route', 'ORG', route, tag);
r = await ask(K, 'POST', `${O}/chats`, { title: `Група ${tag}`, memberIds: [s, idOf('k.sydorenko')] }); const group = r.json?.id ?? r.json; made('chat', 'ORG', group, tag);
r = await ask(K, 'POST', `${O}/chats/direct`, { userId: s }); const direct = r.json?.id ?? r.json; made('direct chat', 'ORG', direct, tag);
r = await message(K, 'ORG', direct, `раніше ${tag}`, [[PNG, 'image/png', 'p.png']]); const att = r.json?.attachments?.[0]?.id; row('setup', 'a photo in the direct chat', r, r.status < 300 && !!att, short(r.text, 300));
const pic = await get(S, `/chats/${direct}/attachments/${att}`), etag = pic.headers.get('etag'); row('setup', 'they open the photo', `${cell(pic)} ${pic.headers.get('cache-control')} etag=${!!etag}`, pic.status === 200);
await stepUp('k.savchenko', S); r = await ask(S, 'POST', `${O}/integrations/api-keys`, { name: tag, scopes: ['documents.view'], lifetimeDays: 1 }); const key = r.json?.secret ?? r.json?.key ?? r.json?.token; if (!key) say('key', cell(r), short(r.json?.detail ?? Object.keys(r.json ?? {}).join(), 300)); made('api key', 'ORG', r.json?.id ?? r.json?.item?.id, tag);
const byKey = async p => { const x = await fetch('https://cabinet.test' + O + p, { headers: { authorization: `Bearer ${key}` } }); await x.arrayBuffer(); return x.status; };
if (key) row('setup', 'the key reads the register', String(await byKey('/documents')), true);
const live = await new Live(S, 'ORG').start(); say('live', live.status);
// The position goes.
const at = Date.now(); r = await put([], state.savchenko.granted); row('leave', 'the administrator removes the only position', r, r.status < 300, short(r.text, 300));
if (r.status >= 300) throw new Error('position not removed');
state.savchenko.gone = true; store();
const wr = await until(async () => (await S.once('POST', `${O}/documents/${on.id}/comments`, { body: 'після' }).then(async x => { await x.arrayBuffer(); return x.status; })) >= 400, 90, 150), wrAt = Date.now() - at;
const rd = await until(async () => (await S.once('GET', `${O}/documents/${on.id}`).then(async x => { await x.arrayBuffer(); return x.status; })) >= 400, 90, 150), rdAt = Date.now() - at;
row('leave', 'changes refused / reads refused after', `${wrAt} ms / ${rdAt} ms`, wr !== null && rd !== null && rdAt < 62000);
await message(K, 'ORG', group, `після відходу ${tag}`); await message(K, 'ORG', direct, `після відходу ${tag}`); await sleep(8000);
row('leave', 'live: messages after the departure', String(live.seen('після відходу')), live.seen('після відходу') === 0, `connection ${live.open ? 'open' : live.closed}`); await live.stop();
for (const [n, p] of [['register', '/documents'], ['own draft', `/documents/${draft.id}`], ['own sent', `/documents/${own.id}`], ['its file', `/documents/${own.id}/file`], ['route document', `/documents/${on.id}`], ['chats', '/chats'], ['group', `/chats/${group}`], ['direct', `/chats/${direct}`], ['direct messages', `/chats/${direct}/messages`], ['saved routes', '/saved-routes'], ['people', '/chats/people?term=' + encodeURIComponent('Пономаренко')], ['units', '/organization-units'], ['own absences', `/members/${s}/absences`], ['api keys', '/integrations/api-keys']]) { const x = await get(S, p); row('gone', n, x, x.status >= 400, short(x.text, 120)); }
r = await get(S, `/chats/${direct}/attachments/${att}`, { 'if-none-match': etag }); row('gone', 'the photo with its former entity tag', r, r.status >= 400);
for (const [n, m, p, b] of [['archive own', 'PUT', `/documents/${own.id}/status`, { status: 'Archived' }], ['withdraw own', 'PUT', `/documents/${own.id}/status`, { status: 'Draft' }], ['delete own draft', 'DELETE', `/documents/${draft.id}`], ['approve', 'POST', `/documents/${on.id}/approval`, { submittedAt: sub }], ['signing turn', 'POST', `/documents/${on.id}/signing-session`, {}], ['write to the direct chat', 'POST', `/chats/${direct}/clear`, {}], ['new direct chat', 'POST', '/chats/direct', { userId: t }]]) { const x = await ask(S, m, O + p, b); row('gone', n, x, x.status >= 400); }
if (key) { const x = await byKey('/documents'); row('gone', 'the API key', String(x), x === 401 || x === 403); }
r = await ask(S, 'GET', '/api/v1/auth/context'); row('gone', 'switcher and permissions', `${r.json?.organizations?.map(o => o.code + ':' + o.access)} [${r.json?.user?.permissions}]`, !(r.json?.organizations ?? []).some(o => o.code === 'ORG'));
r = await ask(S, 'GET', '/api/v1/notifications?pageSize=100'); row('gone', 'notifications', `${r.status} ${r.json?.totalCount}`, !r.text.includes(tag));
r = await get(K, `/chats/${direct}`); row('gone', 'the other side sees a history', `${r.status} hasLeft=${r.json?.members?.find(m => m.user.id === s)?.hasLeft}`, r.json?.members?.find(m => m.user.id === s)?.hasLeft === true);
r = await message(K, 'ORG', direct, 'ще'); row('gone', 'no new message into it', r, r.status >= 400);
r = await get(K, `/documents/signers?term=${encodeURIComponent(card.lastName)}`); row('gone', 'picker of signers by surname', `${r.status}`, !r.text.includes(s));
// Back as a guest of one document: the person needs a position somewhere, FUND gives one.
{ const units = (await ask(N, 'GET', '/o/FUND/api/v1/users/units')).json; const u = units.find(x => x.code === 'FUND-FIN') ?? units[0];
r = await put([{ unitId: u.id, roleId: state.savchenko.positions[0].roleId, title: 'Перевірка', isPrimary: true }], [], 'FUND'); row('guest', 'a position in FUND', r, r.status < 300, short(r.text)); made('position', 'FUND', s, 'removed at the end'); await sleep(2000); }
const again = await doc(K, 'ORG', { title: `Гостем ${tag}`, stages: [[[s, 'Approve']]], submit: true });
const ms = await until(async () => (await get(S, `/documents/${again.id}`)).status === 200, 90); row('guest', 'the new document opens', `after ${ms} ms`, ms !== null);
r = await get(S, '/documents?pageSize=100'); row('guest', 'register', `${r.status} ${r.json?.totalCount}`, r.json?.totalCount === 1);
for (const [n, p] of [['own draft', `/documents/${draft.id}`], ['own sent', `/documents/${own.id}`], ['former route', `/documents/${on.id}`], ['direct chat', `/chats/${direct}`], ['group', `/chats/${group}`], ['its photo', `/chats/${direct}/attachments/${att}`]]) { const x = await get(S, p); row('guest', n, x, x.status === 404); }
for (const [n, m, p, b] of [['approve the former step', 'POST', `/documents/${on.id}/approval`, { submittedAt: sub }], ['archive own', 'PUT', `/documents/${own.id}/status`, { status: 'Archived' }], ['delete own draft', 'DELETE', `/documents/${draft.id}`]]) { const x = await ask(S, m, O + p, b); row('guest', n, x, x.status >= 400); }
if (key) { const x = await byKey('/documents'); row('guest', 'the API key as a guest', String(x), x >= 400); }
r = await ask(S, 'GET', '/api/v1/notifications?pageSize=100'); row('guest', 'notifications', `${r.status} ${(r.json?.items ?? []).map(n => n.subject + '/' + (n.preview ?? '')).join(' ; ').slice(0, 400)}`, !/Чекає|Свій|раніше/.test(r.text));
Object.assign(state, { former: { draft: draft.id, own: own.id, on: on.id, again: again.id, group, direct, tag } }); store();
} catch (e) { say('STOPPED', e.message); } finally {
    r = await put([], [], 'FUND'); say('FUND position removed', cell(r), short(r.text));
    r = await put(state.savchenko.positions, state.savchenko.granted); row('restore', 'the position is given back', r, r.status < 300, short(r.text, 200));
    if (r.status < 300) { state.savchenko.gone = false; store(); }
    const f = state.former; if (f) { const ms = await until(async () => (await get(S, `/documents/${f.draft}`)).status === 200, 90); row('restore', 'own documents again', `after ${ms} ms`, ms !== null);
        await sleep(3000); for (const c of ['group', 'direct']) { const x = await get(S, `/chats/${f[c]}`); say('after the return', c, cell(x)); } }
    flush('04-former');
}
