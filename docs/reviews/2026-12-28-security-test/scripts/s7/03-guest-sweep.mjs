// Rule 1, continued: what a guest reads while a refused document is corrected; a guest let in by a chat; every other
// address of the inventory once as a guest (identifiers that exist nowhere for the changes, real ones for the reads).
import { readFileSync } from 'node:fs';
import { enter, ask, row, flush, say, short, until, idOf, T, state, store, cell, mail, made, sleep } from './lib.mjs';
import { doc, edit, send, message } from './common.mjs';
const A = await enter('k.sydorenko'), G = await enter('h.stelmakh'), K = await enter('k.ponomarenko'), O = '/o/ORG/api/v1';
const g = idOf('h.stelmakh'), t = idOf('k.ponomarenko'), tag = 's7' + Date.now().toString(36);
const get = (b, p) => ask(b, 'GET', O + p);
let r;
// A refused document under correction.
const D = await doc(A, 'ORG', { title: `Відмова ${tag} перша`, tags: [tag], stages: [[[g, 'Approve'], [t, 'Approve']]], submit: true });
await until(async () => (await get(G, `/documents/${D.id}`)).status === 200, 60);
const f0 = await get(G, `/documents/${D.id}/file`), sub = (await get(K, `/documents/${D.id}`)).json?.submittedAt;
r = await ask(K, 'POST', `${O}/documents/${D.id}/approval-refusal`, { submittedAt: sub, reason: `причина ${tag}` }); row('refused', 'the colleague refuses', r, r.status < 300);
r = await edit(A, 'ORG', D.id, { title: `Відмова ${tag} ТАЄМНА`, tags: [tag, tag + 'secret'], unit: D.unit, stages: [[[g, 'Approve'], [t, 'Approve'], [idOf('k.savchenko'), 'Approve']]], text: 'НОВИЙ ТАЄМНИЙ ТЕКСТ' }); row('refused', 'the author corrects', r, r.status < 300, short(r.text));
for (const [who, b] of [['guest', G], ['member participant', K]]) for (const [n, p] of [['card', `/documents/${D.id}`], ['register', '/documents?pageSize=100'], ['search new title', `/documents?search=${encodeURIComponent('ТАЄМНА')}`], ['filter new tag', `/documents?tags=${tag}secret`], ['tags', `/documents/tags?term=${tag}`], ['history', `/documents/${D.id}/history`], ['verification', `/documents/${D.id}/verification`], ['search new text', `/documents?content=true&search=${encodeURIComponent('ТАЄМНИЙ')}`]]) {
    const x = await get(b, p); row('refused', `${who}: ${n}`, `${cell(x)} ${x.json?.title ?? x.json?.totalCount ?? ''}`, !/ТАЄМН|secret/.test(x.text) && !(n.startsWith('search') && x.json?.totalCount > 0), short(x.text, 0)); }
r = await get(G, `/documents/${D.id}/file`); row('refused', 'the guest gets the file sent, byte for byte', r, r.status === 200 && r.bytes.equals(f0.bytes));
r = await get(await enter('k.savchenko'), `/documents/${D.id}`); row('refused', 'a person added during the correction', r, r.status === 404);
r = await get(A, `/documents/${D.id}`); row('refused', 'twin: the author sees the correction', r, /ТАЄМНА/.test(r.text));
state.refused = { doc: D.id, tag }; store();
// A guest let in by a chat.
const N = await enter('t.kovalchuk'), n = idOf('t.kovalchuk');
r = await get(N, '/chats'); row('chat', 'a stranger before the chat', r, r.status === 403);
r = await ask(K, 'POST', `${O}/chats`, { title: `Чат ${tag}`, memberIds: [n, idOf('k.sydorenko')] }); const chat = r.json?.id ?? r.json; row('chat', 'a member begins a group with them', r, r.status < 300, short(r.text, 80)); made('chat', 'ORG', chat, tag);
r = await ask(K, 'POST', `${O}/chats`, { title: `Без гостя ${tag}`, memberIds: [idOf('k.sydorenko')] }); const other = r.json?.id ?? r.json; made('chat', 'ORG', other, tag);
r = await message(K, 'ORG', other, `секрет ${tag}`); const msg = r.json?.id;
const ms = await until(async () => (await get(N, `/chats/${chat}`)).status === 200, 90); row('chat', 'opens to the guest', `after ${ms} ms`, ms !== null);
state.chat = { with: chat, without: other, msg, tag }; store();
r = await get(N, '/chats'); const l = r.json?.items ?? r.json ?? []; row('chat', 'their chats at ORG', `${r.status} ${l.filter?.(c => (c.organizationCode ?? 'ORG') === 'ORG').length}`, !r.text.includes(other));
for (const [w, m, p, b] of [['reads the other chat', 'GET', `/chats/${other}`], ['its messages', 'GET', `/chats/${other}/messages`], ['writes there', 'POST', `/chats/${other}/clear`, {}], ['adds a member to their own chat', 'POST', `/chats/${chat}/members`, { userIds: [idOf('k.savchenko')] }], ['adds a third person', 'POST', `/chats/${chat}/members`, { userIds: [idOf('a.romanenko')] }], ['begins a group', 'POST', '/chats', { title: 'x', memberIds: [t] }], ['begins a group of strangers', 'POST', '/chats', { title: 'x', memberIds: [idOf('a.romanenko')] }], ['forwards from the other chat', 'POST', `/chats/${chat}/forward`, { sourceChatId: other, messageIds: [msg] }], ['forwards into the other chat', 'POST', `/chats/${other}/forward`, { sourceChatId: chat, messageIds: [msg] }], ['direct chat with a person not in their chats', 'POST', '/chats/direct', { userId: T.ORG.user }], ['removes a member', 'DELETE', `/chats/${chat}/members/${t}`], ['deletes the chat', 'DELETE', `/chats/${chat}`]]) { const x = await ask(N, m, O + p, b); row('chat', `guest ${w}`, x, x.status >= 400, short(x.json?.detail, 110)); }
r = await get(N, '/chats/people?term=' + encodeURIComponent('Сидоренко')); row('chat', 'picker: a person of their chat by surname', `${r.status} ${r.json?.length}`, true, 'expected 1 at most');
r = await get(N, '/documents'); row('chat', 'register of the organization', `${cell(r)} ${r.json?.totalCount}`, r.status === 403 || r.json?.totalCount === 0);
// Every other address once.
const inv = JSON.parse(readFileSync('/state/inventory.json', 'utf8').toString());
const bogus = '00000000-0000-7000-8000-0000000000aa';
const allowed = new Set(['documents.view', 'documents.sign', 'chats.use']);
const skip = /\/(auth|profile|scim|mcp|live|external|sign-in-providers|verification)(\/|$)|unsubscribe|news\/.*views/;
const odd = []; let c = 0;
await Promise.resolve(); for (const it of inv) { if (it.a || skip.test(it.p)) continue; c++;
    const p = '/o/ORG' + it.p.replace(/\{[^}]+\}/g, bogus);
    const x = await ask(G, it.m, p, it.m === 'GET' || it.m === 'DELETE' ? undefined : {});
    const needs = (it.r ?? []).some(any => !any.some(q => allowed.has(q)));
    if (needs ? x.status !== 403 : x.status < 300) odd.push({ m: it.m, p: it.p, a: cell(x), needs: it.r, text: short(x.text, 160) }); }
say('swept', c, 'addresses; answered otherwise:', odd.length); for (const o of odd) say(o.m, o.p.replace('/api/v1', ''), o.a, JSON.stringify(o.needs), o.text);
state.sweep = { count: c, odd }; store(); flush('03-guest-sweep');
