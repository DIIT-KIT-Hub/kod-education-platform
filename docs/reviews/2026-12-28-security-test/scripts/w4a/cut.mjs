// One upload whose sending or answer is cut. usage: cut.mjs JAR KIND MODE IDFILE [SIZE_MB]
//   KIND doc | chat ; MODE client (the client leaves at half of the body) | wait (slow second half, marks "half" and "sent") | again (the same request once more)
import fs from 'node:fs'; import https from 'node:https'; import { randomUUID } from 'node:crypto'; import { load, call, show } from './w4lib.mjs'; import { pdf } from './files.mjs';
const [jar, kind, mode, idf, mb = '4'] = process.argv.slice(2); const s = load(jar), p = '/o/ORG/api/v1', O = '/state/out/';
let path, fields, id = mode === 'again' ? fs.readFileSync(O + idf, 'utf8') : randomUUID(); fs.writeFileSync(O + idf, id); for (const f of ['half', 'sent']) fs.rmSync(O + f, { force: true });
if (kind === 'doc') { const units = (await call(s, 'GET', `${p}/documents/author-units`, { full: true })).json, types = (await call(s, 'GET', `${p}/document-types`, { full: true })).json;
  path = `${p}/documents`; fields = { Title: `W4A cut ${id}`, TypeId: (types.items ?? types).find(x => x.isActive !== false && !(x.fields ?? []).some(f => f.isRequired)).id, OrganizationUnitId: (units.items ?? units)[0].id, Submit: 'false' }; }
else { const o = (await call(load('b'), 'GET', '/api/v1/auth/context', { full: true })).json.user.id; path = `${p}/chats/${(await call(s, 'POST', `${p}/chats/direct`, { body: { userId: o }, full: true })).json.id}/messages`; fields = { ClientId: id, Body: `w4a cut ${id}` }; }
const B = 'w4a' + randomUUID(), file = pdf(id, mb * 1e6);
const body = Buffer.concat([Buffer.from(Object.entries(fields).map(([k, v]) => `--${B}\r\nContent-Disposition: form-data; name="${k}"\r\n\r\n${v}\r\n`).join('') + `--${B}\r\nContent-Disposition: form-data; name="${kind === 'doc' ? 'file' : 'files'}"; filename="cut.pdf"\r\nContent-Type: application/pdf\r\n\r\n`), file, Buffer.from(`\r\n--${B}--\r\n`)]);
const t = Date.now(); const done = r => { console.log(`${kind} ${mode}: ${r} after ${Date.now() - t}ms`); process.exit(0); };
const rq = https.request('https://cabinet.test' + path, { method: 'POST', headers: { Origin: 'https://cabinet.test', Cookie: Object.entries(s.cookies).map(([k, v]) => `${k}=${v}`).join('; '), 'X-CSRF-TOKEN': s.token, 'Content-Type': `multipart/form-data; boundary=${B}`, 'Content-Length': body.length } },
  r => { let x = ''; r.on('data', d => x += d); r.on('end', () => { let c = ''; try { c = JSON.parse(x).code ?? ''; } catch { c = 'no JSON'; } done(`${r.statusCode} ${r.statusCode < 300 ? 'saved' : c}`); }); });
rq.on('error', e => done(`connection ended (${e.code})`)); const h = body.length >> 1;
if (mode === 'again') rq.end(body); else rq.write(body.subarray(0, h), async () => { fs.writeFileSync(O + 'half', '1'); if (mode === 'client') { await new Promise(r => setTimeout(r, 500)); rq.destroy(); return; }
  const n = 12, z = Math.ceil((body.length - h) / n); if (mode === 'wait') for (let i = 0; i < n; i++) { await new Promise(r => rq.write(body.subarray(h + i * z, h + (i + 1) * z), r)); await new Promise(r => setTimeout(r, 250)); } rq.end(() => fs.writeFileSync(O + 'sent', '1')); });
