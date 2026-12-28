// Shared by the probes: one sign-in kept in a jar file whose cookies are always written back, single requests without retries.
// Prints statuses, codes and times only.
import fs from 'node:fs';
export const SITE = 'https://cabinet.test';
const file = n => `/state/out/jar-${n}.json`;
export async function login(email, name, org = 'ORG') {
  const { World } = await import('/tool/lib/world.mjs');
  const w = new World({ url: SITE, state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
  const br = await w.as(email); await br.refresh();
  const s = { name, email, org, cookies: Object.fromEntries(br.root.cookies), token: br.root.token };
  fs.writeFileSync(file(name), JSON.stringify(s), { mode: 0o600 }); return s;
}
export const load = n => JSON.parse(fs.readFileSync(file(n), 'utf8'));
export const save = s => fs.writeFileSync(file(s.name), JSON.stringify(s), { mode: 0o600 });
export async function call(s, method, path, { body, drop = [], keep = true, headers = {}, timeout = 125000, full = false } = {}) {
  const h = { Origin: SITE, ...headers };
  if (s) { h.Cookie = Object.entries(s.cookies).filter(([k]) => !drop.some(d => k.endsWith(d))).map(([k, v]) => `${k}=${v}`).join('; '); if (method !== 'GET') h['X-CSRF-TOKEN'] = s.token; }
  let b = body; if (body && !(body instanceof FormData) && !Buffer.isBuffer(body) && typeof body === 'object') { b = JSON.stringify(body); h['Content-Type'] = 'application/json'; }
  const t = performance.now();
  try {
    const r = await fetch(SITE + path, { method, headers: h, body: b, redirect: 'manual', signal: AbortSignal.timeout(timeout) });
    const text = await r.text(); let json = null; try { json = JSON.parse(text); } catch { /* no JSON */ }
    const set = r.headers.getSetCookie();
    // Always kept and written: a rotated token thrown away would be a reuse next time and end the sign-in.
    if (s && set.length) { for (const c of set) { const i = c.indexOf("="), v = c.slice(i + 1).split(";")[0]; if (v) s.cookies[c.slice(0, i)] = v; else delete s.cookies[c.slice(0, i)]; } if (r.status !== 401) save(s); }
    return { status: r.status, code: json?.code ?? '', ra: r.headers.get('retry-after'), ms: Math.round(performance.now() - t), set: set.length, type: (r.headers.get('content-type') ?? '').split(';')[0],
      hsts: r.headers.has('strict-transport-security'), nosniff: r.headers.has('x-content-type-options'), size: text.length, ...(full ? { json } : {}) };
  } catch (e) { return { status: 0, code: e.name === 'TimeoutError' ? 'NO ANSWER' : (e.cause?.code ?? e.name), ms: Math.round(performance.now() - t), set: 0 }; }
}
export const show = (l, r) => console.log(`${l.padEnd(38)} ${r.status} ${r.code || '-'} retry-after=${r.ra ?? '-'} ${r.ms}ms set-cookie=${r.set} ${r.type ?? ''}`);
export const tally = rs => { const m = {}; for (const r of rs) { const k = `${r.status} ${r.code}`.trim(); (m[k] ??= []).push(r.ms); } return Object.entries(m).map(([k, v]) => `${k}: ${v.length} (${Math.min(...v)}-${Math.max(...v)} ms)`).join('; '); };
