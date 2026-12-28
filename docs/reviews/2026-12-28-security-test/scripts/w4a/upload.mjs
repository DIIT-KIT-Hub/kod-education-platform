// usage: upload.mjs JAR KIND [N] [TAG]   KIND: chat (a PDF in a chat) | image (a PNG in a chat) | doc (a new draft)
// One attempt each, no retries. The other person of the chat is the jar "b".
import { randomUUID } from 'node:crypto'; import { load, save, call, tally } from './w4lib.mjs'; import { pdf, png } from './files.mjs';
const [jar, kind, n = '1', tag = 'w4a'] = process.argv.slice(2); const s = load(jar), p = `/o/${s.org}/api/v1`;
let make, path;
if (kind === 'doc') {
  const units = (await call(s, 'GET', `${p}/documents/author-units`, { full: true })).json, types = (await call(s, 'GET', `${p}/document-types`, { full: true })).json;
  const u = (units.items ?? units)[0], t = (types.items ?? types).find(x => x.isActive !== false && !(x.fields ?? []).some(f => f.isRequired));
  path = `${p}/documents`; make = () => { const f = new FormData(); f.append('Title', `W4A ${tag} ${randomUUID()}`); f.append('TypeId', t.id); f.append('OrganizationUnitId', u.id); f.append('Submit', 'false'); f.append('file', new Blob([pdf(randomUUID())], { type: 'application/pdf' }), 'w4a.pdf'); return f; };
} else {
  const other = (await call(load('b'), 'GET', '/api/v1/auth/context', { full: true, keep: false })).json.user.id;
  const chat = (await call(s, 'POST', `${p}/chats/direct`, { body: { userId: other }, full: true })).json.id;
  path = `${p}/chats/${chat}/messages`; make = () => { const f = new FormData(); f.append('ClientId', randomUUID()); f.append('Body', `w4a ${tag}`); const i = kind === 'image'; f.append('files', new Blob([i ? png() : pdf(randomUUID())], { type: i ? 'image/png' : 'application/pdf' }), i ? 'w4a.png' : 'w4a.pdf'); return f; };
}
const rs = await Promise.all(Array.from({ length: Number(n) }, () => call(s, 'POST', path, { body: make(), full: true }))); save(s);
console.log(`${kind} x${n} [${tag}]: ${tally(rs)} retry-after=${rs[0].ra ?? '-'}${rs[0].status === 400 ? ' ' + JSON.stringify(rs[0].json.errors ?? rs[0].json.detail) : ''}`);
