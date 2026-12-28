// usage: session.mjs login NAME EMAIL | read NAME | renew NAME (drops the access cookie, keeps what comes back)
//        | hang NAME OTHER N (N renewals of NAME at once; OTHER and NAME read with a valid token meanwhile)
import { login, load, save, call, show, tally } from './w4lib.mjs';
const [cmd, a, b, c] = process.argv.slice(2); const docs = s => `/o/${s.org}/api/v1/documents?Page=1&PageSize=5`;
if (cmd === 'login') { await login(b, a); console.log('signed in', a); }
if (cmd === 'read') show(`${a} reads`, await call(load(a), 'GET', docs(load(a)), { keep: false }));
if (cmd === 'renew') { const s = load(a); const r = await call(s, 'GET', docs(s), { drop: ['.at'] }); if (r.status === 200) save(s); show(`${a} renews`, r); }
if (cmd === 'hang') {
  const s = load(a), o = load(b), n = Number(c); let open = true; const others = [], own = [];
  const hung = Promise.all(Array.from({ length: n }, () => call(s, 'GET', docs(s), { drop: ['.at'], keep: false }))).then(r => { open = false; return r; });
  await new Promise(r => setTimeout(r, 400));
  while (open) { const [x, y] = await Promise.all([call(o, 'GET', docs(o), { keep: false }), call(s, 'GET', docs(s), { keep: false })]); if (open) { others.push(x); own.push(y); } await new Promise(r => setTimeout(r, 200)); }
  console.log(`${n} renewals of ${a}: ${tally(await hung)}`);
  console.log(`  meanwhile ${b} (another person): ${tally(others)}\n  meanwhile ${a} with a valid token:  ${tally(own)}`);
}
