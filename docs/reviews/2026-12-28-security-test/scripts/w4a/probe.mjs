// W4-A probe. Subcommands:
//   login EMAIL [ORG]      sign in, save cookie jar + token to /state/out/session.json
//   checks LABEL           load session, run anonymous + signed-in checks, print labelled
//   anon LABEL             anonymous-only checks (no session needed)
import { readFileSync, writeFileSync } from 'node:fs';
import { World } from '/tool/lib/world.mjs';
import { Browser } from '/tool/lib/client.mjs';

const SITE = 'https://cabinet.test';
const SESSION = '/state/out/session.json';
const [cmd, a, b] = process.argv.slice(2);

function world() {
  return new World({ url: SITE, state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
}
async function raw(method, path, { cookie, token, body, headers = {} } = {}) {
  const h = { Origin: SITE, ...headers };
  if (cookie) h.Cookie = cookie;
  if (token && method !== 'GET') h['X-CSRF-TOKEN'] = token;
  let payload = body;
  if (body && typeof body === 'object' && !(body instanceof FormData)) { payload = JSON.stringify(body); h['Content-Type'] = 'application/json'; }
  const t0 = Date.now();
  const r = await fetch(SITE + path, { method, headers: h, body: payload, redirect: 'manual' });
  const txt = /json|problem|text|html/.test(r.headers.get('content-type') || '') ? (await r.text()).slice(0, 300) : '';
  let code = null; try { code = txt.startsWith('{') ? JSON.parse(txt).code : null; } catch {}
  return { status: r.status, code, ra: r.headers.get('retry-after'), ms: Date.now() - t0, setc: r.headers.getSetCookie().map(c => c.split('=')[0]), body: txt.replace(/\s+/g, ' ').slice(0, 160) };
}

if (cmd === 'login') {
  const w = world();
  const br = await w.as(a);
  const there = b ? br.in(b) : br;
  await br.refresh();
  const jar = [...br.root.cookies].map(([n, v]) => `${n}=${v}`).join('; ');
  writeFileSync(SESSION, JSON.stringify({ email: a, org: b || null, jar, token: br.root.token, user: br.root.context?.user?.id || null }));
  console.log(`logged in ${a}; cookies: ${[...br.root.cookies.keys()].join(',')}`);
} else if (cmd === 'checks' || cmd === 'anon') {
  const label = a || cmd;
  const out = [];
  // anonymous
  out.push(['anon GET /', await raw('GET', '/')]);
  out.push(['anon auth/context', await raw('GET', '/api/v1/auth/context')]);
  out.push(['anon verify/BADCODE', await raw('GET', '/api/v1/verification/ZZZZ-ZZZZ-ZZZZ')]);
  out.push(['anon GET /o/ORG/', await raw('GET', '/o/ORG/')]);
  if (cmd === 'checks') {
    const s = JSON.parse(readFileSync(SESSION, 'utf8'));
    const p = s.org ? `/o/${s.org}` : '';
    // valid access token present
    out.push(['auth profile (token present)', await raw('GET', `${p}/api/v1/profile`, { cookie: s.jar, token: s.token })]);
    out.push(['auth documents list', await raw('GET', `${p}/api/v1/documents?Page=1&PageSize=5`, { cookie: s.jar, token: s.token })]);
    out.push(['auth notifications across', await raw('GET', `/api/v1/notifications?Page=1&PageSize=5`, { cookie: s.jar, token: s.token })]);
    // renewal path: drop the access cookie, keep refresh — forces web->auth renewal
    const noAt = s.jar.split('; ').filter(c => !c.startsWith('__Host-Http-odc.at=')).join('; ');
    const hadAt = s.jar.includes('__Host-Http-odc.at=');
    out.push([`renewal (drop at; hadAt=${hadAt}) profile`, await raw('GET', `${p}/api/v1/profile`, { cookie: noAt, token: s.token })]);
    // live negotiate (needs valkey)
    out.push(['live negotiate', await raw('POST', `${p}/api/v1/live/negotiate?negotiateVersion=1`, { cookie: s.jar, token: s.token, body: '' })]);
  }
  console.log(`### ${label}`);
  for (const [name, r] of out) console.log(`${name.padEnd(34)} ${r.status} ${r.code ?? ''} ra=${r.ra ?? '-'} ${r.ms}ms setc=[${r.setc.join(',')}]`);
}
