// S2 recon: confirm sign-in works for a stream account, dump cookie attributes (names, flags — never values),
// auth context shape, and the anonymous answers of a few auth endpoints. No secrets printed.
import { World } from '/tool/lib/world.mjs';
import { Browser } from '/tool/lib/client.mjs';

const url = 'https://cabinet.test';
const world = new World({ url, state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });

/** Mask a Set-Cookie line to name + attributes only (never the value). */
function maskCookie(line) {
    const eq = line.indexOf('=');
    const name = line.slice(0, eq);
    const attrs = line.slice(eq + 1).split(';').slice(1).map(s => s.trim()).join('; ');
    const val = line.slice(eq + 1).split(';')[0];
    return `${name} [len=${val.length}] ${attrs}`;
}

// 1) Anonymous probes with a fresh browser.
const anon = new Browser(url);
for (const [m, p, body] of [
    ['GET', '/api/v1/auth/context'],
    ['GET', '/api/v1/auth/login/authenticator'],
    ['POST', '/api/v1/auth/login', { email: 'nobody-xyz@odc.local', password: 'x' }],
    ['POST', '/api/v1/auth/step-up', { authenticatorCode: '000000' }],
    ['PUT', '/api/v1/auth/session/activity', { secondsAgo: 0 }],
    ['GET', '/api/v1/profile/sessions'],
]) {
    const r = await anon.once(m, p, body, { 'X-CSRF-TOKEN': 'x' });
    const sc = r.headers.getSetCookie().map(maskCookie);
    const text = await r.text();
    let code = '';
    try { code = JSON.parse(text).code ?? ''; } catch {}
    console.log(`ANON ${m} ${p} -> ${r.status} ${code}${sc.length ? ' setcookie=' + JSON.stringify(sc) : ''}`);
}

// 2) Sign in as a stream account and dump the cookies the jar holds (names + lengths only).
const browser = await world.as('a.kushnir@odc.local');
console.log('signed in a.kushnir; cookie names:', [...browser.cookies.keys()].map(n => `${n}[${browser.cookies.get(n).length}]`).join(', '));
const ctx = browser.context;
console.log('context keys:', Object.keys(ctx).join(', '));
console.log('user keys:', Object.keys(ctx.user ?? {}).join(', '));
console.log('antiforgeryToken present:', typeof ctx.antiforgeryToken === 'string', 'len', (ctx.antiforgeryToken ?? '').length);

// 3) The Set-Cookie attributes actually written at sign-in: do a harmless authenticated GET and inspect headers.
const r2 = await browser.once('GET', '/api/v1/auth/context');
console.log('authenticated GET cache-control:', r2.headers.get('cache-control'));
console.log('done');
