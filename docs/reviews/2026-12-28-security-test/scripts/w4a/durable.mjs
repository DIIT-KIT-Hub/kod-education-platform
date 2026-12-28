// Writes for SECONDS as three people and remembers what was acknowledged and what got no clear answer.
// usage: durable.mjs SECONDS OUT ; c creates and sends documents, a acknowledges them, a and b write in their chat.
import fs from 'node:fs'; import { randomUUID } from 'node:crypto'; import { load, save, call, tally } from './w4lib.mjs'; import { pdf } from './files.mjs';
const [sec, out] = process.argv.slice(2); const [a, b, c] = ['a', 'b', 'c'].map(load); const p = '/o/ORG/api/v1', end = Date.now() + sec * 1000;
const id = async s => (await call(s, 'GET', '/api/v1/auth/context', { full: true })).json.user.id; const [ida, idb] = [await id(a), await id(b)];
const units = (await call(c, 'GET', `${p}/documents/author-units`, { full: true })).json, types = (await call(c, 'GET', `${p}/document-types`, { full: true })).json;
const u = (units.items ?? units)[0], t = (types.items ?? types).find(x => x.isActive !== false && !(x.fields ?? []).some(f => f.isRequired));
const chat = (await call(a, 'POST', `${p}/chats/direct`, { body: { userId: idb }, full: true })).json.id;
const log = { chat, docs: [], docsUnknown: [], acks: [], acksUnknown: [], msgs: [], msgsUnknown: [], leaks: 0 }; const all = { doc: [], ack: [], msg: [] }; const todo = [];
const leak = r => { const s = JSON.stringify(r.json ?? ''); if (/Npgsql|Host=|Password|   at ODC|StackTrace|SELECT |172\.\d+\./.test(s)) log.leaks++; };
const nap = ms => new Promise(r => setTimeout(r, ms));
async function docs() { while (Date.now() < end) { const title = `W4A durable ${randomUUID()}`, f = new FormData(); for (const [k, v] of Object.entries({ Title: title, TypeId: t.id, OrganizationUnitId: u.id, Submit: 'true', 'Stages[0].Participants[0].UserId': ida, 'Stages[0].Participants[0].Role': 'Acknowledge' })) f.append(k, v);
  f.append('file', new Blob([pdf(title, 20000)], { type: 'application/pdf' }), 'd.pdf'); const r = await call(c, 'POST', `${p}/documents`, { body: f, full: true }); all.doc.push(r); leak(r);
  if (r.status >= 200 && r.status < 300) { log.docs.push(title); todo.push(r.json.id); await nap(900); } else { log.docsUnknown.push([title, r.status, r.code]); await nap(1500); } } }
async function acks() { while (Date.now() < end || todo.length) { const d = todo.shift(); if (!d) { await nap(100); continue; } if (Date.now() > end + 20000) break;
  const g = await call(a, 'GET', `${p}/documents/${d}`, { full: true }); if (g.status !== 200) { leak(g); todo.push(d); await nap(500); continue; }
  const r = await call(a, 'POST', `${p}/documents/${d}/acknowledgement`, { body: { submittedAt: g.json.submittedAt }, full: true }); all.ack.push(r); leak(r);
  if (r.status >= 200 && r.status < 300) log.acks.push(d); else log.acksUnknown.push([d, r.status, r.code]); } }
async function msgs(s) { while (Date.now() < end) { const cid = randomUUID(); const send = async () => { const f = new FormData(); f.append('ClientId', cid); f.append('Body', 'w4a durable'); return call(s, 'POST', `${p}/chats/${chat}/messages`, { body: f, full: true }); };
  const r = await send(); all.msg.push(r); leak(r); if (r.status >= 200 && r.status < 300) log.msgs.push(cid); else log.msgsUnknown.push(cid); await nap(r.status >= 200 && r.status < 300 ? 700 : 700); } }
fs.writeFileSync('/state/out/started', '1');
await Promise.all([docs(), acks(), msgs(a), msgs(b)]);
// The same messages once more, as a page does after an unclear answer: the client's identifier must keep each single.
await nap(65000); let again = []; for (const cid of [...log.msgsUnknown, ...log.msgs.slice(-3)]) { const f = new FormData(); f.append('ClientId', cid); f.append('Body', 'w4a durable'); again.push(await call(a, 'POST', `${p}/chats/${chat}/messages`, { body: f })); }
[a, b, c].forEach(save); fs.writeFileSync(`/state/out/${out}`, JSON.stringify(log));
for (const k in all) console.log(`${k}: ${tally(all[k])}`); console.log(`answers with internals: ${log.leaks}; unclear: ${log.docsUnknown.length} documents, ${log.acksUnknown.length} decisions, ${log.msgsUnknown.length} messages; resent: ${tally(again)}`);
