// Rules 3 (audit), 6, 7: both trails; who hears what over the live channel; how fast lost rights are lost; 304 after a loss.
import { enter, ask, row, flush, say, short, until, idOf, T, state, store, cell, mail, made, sleep, stepUp } from './lib.mjs';
import { doc, message, Live, PNG } from './common.mjs';
const N = await enter('d.nazarenko'), K = await enter('k.ponomarenko'), S = await enter('k.savchenko'), A = await enter('k.sydorenko'), F = await enter('a.nesterenko'), G = await enter('h.stelmakh'), R = await enter('t.kovalchuk');
const at = (o, p) => `/o/${o}/api/v1${p}`, O = '/o/ORG/api/v1', tag = 's7' + Date.now().toString(36), s = idOf('k.savchenko'); let r;
const su = async (m, p, b) => { let a = await ask(N, m, p, b); if (a.code === 'step_up_required') { await stepUp('d.nazarenko', N); a = await ask(N, m, p, b); } return a; };
for (const o of ['FUND', 'NORD']) {
    r = await ask(N, 'POST', at(o, '/counterparties'), { kind: 'LegalEntity', name: `Перевірка ${tag}`, code: '00032129' }); if (r.status >= 300) r = await ask(N, 'POST', at(o, '/counterparties'), { kind: 'LegalEntity', name: `Перевірка ${tag}`, code: '14360570' });
    const id = r.json?.id ?? r.json; row('admin', `${o}: creates a counterparty`, r, r.status < 300, short(r.json?.detail)); if (r.status >= 300) continue; made('counterparty', o, id, tag);
    r = await ask(N, 'DELETE', at(o, `/counterparties/${id}`)); say('deleted', cell(r));
    for (const [w, q] of [['own trail', `trail=${o}`], ['platform trail', 'trail=platform']]) { const x = await ask(N, 'GET', at(o, `/audit-entries?${q}&pageSize=30`)); const e = (x.json?.items ?? []).filter(i => i.entityId === id); row('admin', `${o}: ${w}`, `${x.status} ${e.map(i => i.action + ' ' + short(i.details, 30))}`, e.length > 0 && (w === 'own trail' || e.every(i => i.details.startsWith(`[${o}]`)))); }
}
{ const l = (await ask(N, 'GET', O + '/organization-units/list?search=' + encodeURIComponent('Вкладена') + '&pageSize=100')).json; for (const u of (l?.items ?? l ?? []).filter(u => /^Вкладена s7/.test(u.name) && u.isActive !== false)) { const d = (await ask(N, 'GET', `${O}/organization-units/${u.id}`)).json; const x = await su('PUT', `${O}/organization-units/${u.id}`, { code: d.code, name: d.name, typeId: d.type?.id ?? d.typeId, parentId: d.parent?.id ?? d.parentId, sortOrder: 999, isActive: false }); say('nested unit deactivated', cell(x), short(x.json?.detail)); } }
// 6. The live channel. K owns a group with S and A; F and G are elsewhere.
r = await ask(K, 'POST', `${O}/chats`, { title: `Живий ${tag}`, memberIds: [s, idOf('k.sydorenko')] }); const chat = r.json?.id; made('chat', 'ORG', chat, tag);
const L = {}; for (const [n, b, o] of [['S', S, 'ORG'], ['A', A, 'ORG'], ['K', K, 'ORG'], ['guestG', G, 'ORG'], ['F', F, 'FUND'], ['R at FUND', R, 'FUND'], ['R at NOPE', R, 'NOPE']]) { L[n] = await new Live(b, o).start(); say('live', n, L[n].status, L[n].code); }
row('live', 'connecting at an unknown organization', `${L['R at NOPE'].status}:${L['R at NOPE'].code}`, L['R at NOPE'].status === 404);
const post = async (t, files = []) => { const at0 = Date.now(); const x = await message(K, 'ORG', chat, t, files); await sleep(2500); return [at0, x]; };
const who = (w, t0) => Object.entries(L).filter(([, l]) => l.seen(w, t0)).map(([n]) => n).join();
let [t0, m] = await post(`перше${tag}`, [[PNG, 'image/png', 'p.png']]); const att = m.json?.attachments?.[0]?.id; row('live', 'a message reaches', who(`перше${tag}`, t0), who(`перше${tag}`, t0) === 'S,A,K');
t0 = Date.now(); for (const n of ['guestG', 'F', 'R at FUND']) say('Typing by', n, L[n].open ? await L[n].invoke('Typing', chat) : 'closed'); await sleep(2500); row('live', 'Typing of people not in the chat reaches', JSON.stringify(Object.entries(L).filter(([, l]) => l.got.some(g => g.at >= t0 && /typing/i.test(g.target))).map(([n]) => n)), !Object.values(L).some(l => l.got.some(g => g.at >= t0 && /typing/i.test(g.target))));
t0 = Date.now(); await L.A.invoke('Typing', chat); await sleep(2500); row('live', 'twin: Typing of a member reaches', JSON.stringify(Object.entries(L).filter(([, l]) => l.got.some(g => g.at >= t0 && /typing/i.test(g.target))).map(([n]) => n)), L.K.got.some(g => g.at >= t0 && /typing/i.test(g.target)));
for (const target of ['Join', 'JoinChat', 'Subscribe', 'SendMessage', 'MessagePosted']) if (L.F.open) await L.F.invoke(target, chat); await sleep(1500); say('F still open after unknown hub methods', L.F.open, L.F.closed ?? '');
// 7. chats.use is taken from S.
const pic = await ask(S, 'GET', `${O}/chats/${chat}/attachments/${att}`), et = pic.headers.get('etag'); r = await ask(S, 'GET', `${O}/chats/${chat}/attachments/${att}`, undefined, { 'if-none-match': et }); row('cache', 'twin: the photo again with its tag', r, r.status === 304);
const card = (await ask(N, 'GET', `${O}/users/${s}`)).json; const deny = d => su('PUT', `${O}/users/${s}`, { email: card.email, lastName: card.lastName, firstName: card.firstName, middleName: card.middleName, phoneNumber: card.phoneNumber, positions: state.savchenko.positions, grantedPermissions: state.savchenko.granted, deniedPermissions: d, taxNumber: card.taxNumber });
const st = async (m, p, b, h) => { const x = await S.once(m, p, b, h); await x.arrayBuffer(); return x.status; };
try {
    await st('GET', `${O}/chats`); r = await deny([...state.savchenko.denied, 'chats.use']); row('cache', 'chats.use is denied', r, r.status < 300); const from = Date.now();
    const a = await until(async () => (await st('PUT', `${O}/chats/${chat}/read`, { sequence: 1 })) === 403, 70, 100), b = await until(async () => (await st('GET', `${O}/chats`)) === 403, 70, 100); row('cache', 'refused after: change / read', `${a} / ${b} ms (${Date.now() - from} in all)`, a !== null && b !== null);
    r = await ask(S, 'GET', `${O}/chats/${chat}/attachments/${att}`, undefined, { 'if-none-match': et }); row('cache', 'the photo with its tag', r, r.status === 403);
    [t0] = await post(`друге${tag}`); row('live', 'after chats.use was taken a message reaches', who(`друге${tag}`, t0), who(`друге${tag}`, t0) === 'A,K', `S connection ${L.S.open ? 'open' : L.S.closed}`);
    t0 = Date.now(); if (L.S.open) await L.S.invoke('Typing', chat); await sleep(2000); row('live', 'their Typing reaches', String(L.K.got.filter(g => g.at >= t0 && /typing/i.test(g.target)).length), !L.K.got.some(g => g.at >= t0 && /typing/i.test(g.target)));
} finally { r = await deny(state.savchenko.denied); row('restore', 'chats.use is back', r, r.status < 300); }
await until(async () => (await st('GET', `${O}/chats`)) === 200, 70, 500);
r = await ask(K, 'DELETE', `${O}/chats/${chat}/members/${s}`); row('live', 'the owner removes S', r, r.status < 300); [t0] = await post(`третє${tag}`); row('live', 'after the removal a message reaches', who(`третє${tag}`, t0), who(`третє${tag}`, t0) === 'A,K');
r = await ask(S, 'GET', `${O}/chats/${chat}/attachments/${att}`, undefined, { 'if-none-match': et }); row('cache', 'the photo with its tag after the removal', r, r.status === 404);
r = await ask(S, 'GET', '/api/v1/notifications?pageSize=50'); row('live', 'a removed member keeps the quoted message in a notification', String(r.text.includes(tag)), !r.text.includes(`третє${tag}`) && !r.text.includes(`друге${tag}`), short((r.json?.items ?? []).filter(n => (n.subject + n.preview).includes(tag)).map(n => `${n.kind}: ${n.subject} / ${n.preview}`).join('; ')));
for (const l of Object.values(L)) await l.stop();
// Images of the news and unattached ones.
for (const [n, b] of [['k.ponomarenko', K], ['a.nesterenko', F]]) for (const p of [`/media/${T.master.looseImage?.id ?? T.master.looseImage}`, `/media/${T.master.looseImage?.id ?? T.master.looseImage}/thumb`, `/api/v1/news/${T.master.newsDraft.slug}`, `/api/v1/news/${T.master.newsDraft.id}/edit`]) { r = await ask(b, 'GET', p); row('media', `${n} ${p.replace(/[0-9a-f-]{36}/, '{id}').replace(T.master.newsDraft.slug, '{draft slug}')}`, r, [403, 404].includes(r.status)); }
flush('06-live-caches');
