import { URL, raw, Browser } from './lib.mjs';
import { performance } from 'node:perf_hooks';
const log = (...a) => console.log(new Date().toISOString(), ...a);
const existing = ['i.hrytsenko','a.kushnir','p.marchenko','b.kuzmenko'].map(u => u + '@odc.local');
const PER = 5;
// Build interleaved plan: 5 wrong-password attempts per existing account; equal number of distinct missing addresses.
const plan = [];
for (let i = 0; i < PER; i++) for (const e of existing) {
  plan.push({ kind: 'exist', email: e });
  plan.push({ kind: 'miss', email: `nobody-${i}-${Math.random().toString(36).slice(2,8)}@odc.local` });
}
// One refreshed browser per distinct email (so the token is valid; token fetch excluded from timing).
const browsers = new Map();
async function br(email) { if (!browsers.has(email)) { const b = new Browser(URL); await b.refresh(); browsers.set(email, b); } return browsers.get(email); }
const t = { exist: [], miss: [] }, delayed = { exist: 0, miss: 0 };
for (const { kind, email } of plan) {
  const b = await br(email);
  const t0 = performance.now();
  const r = await raw(b, 'POST', '/api/v1/auth/login', { email, password: 'wrong-' + Math.random().toString(36).slice(2,10), rememberMe: false });
  const dt = performance.now() - t0;
  if (r.status === 429) { delayed[kind]++; continue; }   // throttle kicked in: not a password comparison
  t[kind].push(dt);
}
function stats(a) { const s = [...a].sort((x,y)=>x-y); const n = s.length;
  const med = n%2 ? s[(n-1)/2] : (s[n/2-1]+s[n/2])/2;
  return { n, min: s[0]?.toFixed(1), med: med?.toFixed(1), p90: s[Math.floor(n*0.9)]?.toFixed(1), max: s[n-1]?.toFixed(1) }; }
log('existing (valid address, wrong pw):', JSON.stringify(stats(t.exist)), 'delayed(429):', delayed.exist);
log('missing  (no such address, wrong pw):', JSON.stringify(stats(t.miss)), 'delayed(429):', delayed.miss);
const me = Number(stats(t.exist).med), mm = Number(stats(t.miss).med);
log(`median diff = ${(me-mm).toFixed(1)} ms (existing - missing)`);
log('DONE');
