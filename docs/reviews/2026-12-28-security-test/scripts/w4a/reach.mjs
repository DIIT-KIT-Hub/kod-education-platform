// From inside a container: one TCP connect per target, nothing sent. usage: reach.mjs TARGET... | reach.mjs loop SECONDS TARGET...
// open = connected; refused = the packet arrived, nobody listens; prohibited = the firewall's refusal; silent = no answer in 3 s.
import net from 'node:net'; import dns from 'node:dns/promises';
const one = t => new Promise(r => { const i = t.lastIndexOf(':'); const s = net.connect({ host: t.slice(0, i), port: +t.slice(i + 1) }); const end = x => { s.destroy(); r(x); };
  s.setTimeout(3000, () => end('silent')); s.on('connect', () => end('open')); s.on('error', e => end({ ECONNREFUSED: 'refused', EHOSTUNREACH: 'prohibited', ENETUNREACH: 'no route' }[e.code] ?? e.code)); });
const a = process.argv.slice(2);
if (a[0] === 'loop') { let end = Date.now() + a[1] * 1000; const n = {}; process.on('SIGTERM', () => { end = 0; }); await Promise.all(a.slice(2).map(async t => { while (Date.now() < end) { const x = await one(t); const k = `${t} ${x}`; n[k] = (n[k] ?? 0) + 1; await new Promise(r => setTimeout(r, 3)); } })); console.log(JSON.stringify(n)); }
else for (const t of a) console.log(`   ${t} ${t.startsWith('dns:') ? await dns.lookup(t.slice(4)).then(() => 'resolved', e => e.code) : await one(t)}`);
