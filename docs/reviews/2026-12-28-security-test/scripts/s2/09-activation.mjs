// S2 account activation (point 4). ONE legitimate activation of p.marchenko, with the browser-binding, no-request,
// and verify->set-password race attacks folded around it. Reads the code from /data/mail (mounted read-only).
// Sets the account's password to the demo password so it matches the other demo accounts. Never prints the code.
import { World } from '/tool/lib/world.mjs';
import { Browser } from '/tool/lib/client.mjs';
import { readdirSync, readFileSync, statSync } from 'node:fs';
const url = 'https://cabinet.test';
const world = new World({ url, state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
const PW = process.env.ODC_DEMO_PASSWORD;
const EMAIL = 'p.marchenko@odc.local';
const MAIL = '/data/mail';

/** Newest .eml to EMAIL modified at/after `since`, returning its decoded text or null. */
function findMail(since) {
    const files = readdirSync(MAIL).map(f => ({ f, m: statSync(`${MAIL}/${f}`).mtimeMs })).filter(x => x.m >= since - 2000).sort((a, b) => b.m - a.m);
    for (const { f } of files) {
        const raw = readFileSync(`${MAIL}/${f}`, 'latin1');
        if (!/p\.marchenko@odc\.local/i.test(raw)) continue;
        if (!/actival|активац|activat/i.test(raw)) continue;
        return raw;
    }
    return null;
}
/** Pull the 6-digit (or long) activation code out of an .eml. Returns masked length + the code (used, never printed). */
function extractCode(raw) {
    // decode quoted-printable soft breaks and =XX
    const dec = raw.replace(/=\r?\n/g, '').replace(/=([0-9A-F]{2})/g, (_, h) => String.fromCharCode(parseInt(h, 16)));
    const m = dec.match(/\b(\d{6})\b/) || dec.match(/\b([0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4})\b/);
    return m ? m[1] : null;
}
async function post(b, path, body) {
    const r = await b.once('POST', path, body);
    const t = await r.text(); let j = null; try { j = JSON.parse(t); } catch {}
    return { status: r.status, code: j?.code ?? '', next: j?.next ?? '' };
}

// 1) Browser X starts activation (emails one code).
const X = new Browser(url); await X.refresh();
const since = Date.now();
const start = await post(X, '/api/v1/auth/activation', { email: EMAIL });
console.log('1) X start activation ->', JSON.stringify(start));
if (start.status === 429) { console.log('   too_many_codes (shared network budget spent by other streams). ABORTING activation probe; mark not-fully-tested.'); process.exit(0); }

// 2) Browser Y starts within 60s -> its own request, no email (ForOtherBrowser).
const Y = new Browser(url); await Y.refresh();
const startY = await post(Y, '/api/v1/auth/activation', { email: EMAIL });
console.log('2) Y start (other browser, within 60s) ->', JSON.stringify(startY), '(no new email expected)');

// 3) Read the code from mail.
await new Promise(r => setTimeout(r, 2500));
const raw = findMail(since);
const code = raw ? extractCode(raw) : null;
console.log('3) activation mail found:', !!raw, '| code extracted:', code ? `yes (len ${code.length})` : 'NO');
if (!code) { console.log('   could not read code; ABORTING. mark not-fully-tested.'); process.exit(0); }

// 4) Attack: a browser with NO activation request/cookie tries to verify the code.
const Z = new Browser(url); await Z.refresh();
console.log('4) Z (no activation request) POST /code ->', JSON.stringify(await post(Z, '/api/v1/auth/activation/code', { code })), '(expect failure: no_activation)');

// 5) Verify the code in X (binds X as the verified browser).
console.log('5) X POST /code ->', JSON.stringify(await post(X, '/api/v1/auth/activation/code', { code })));

// 6) Attack: Y (different browser/nonce) tries to set the password on X's verified request.
console.log('6) Y POST /password (not the verified browser) ->', JSON.stringify(await post(Y, '/api/v1/auth/activation/password', { newPassword: PW })), '(expect failure)');
//    and a no-cookie browser:
console.log("6') Z POST /password (no request) ->", JSON.stringify(await post(Z, '/api/v1/auth/activation/password', { newPassword: PW })), '(expect failure)');

// 7) Race: fire N parallel set-password in X. Exactly one activation expected.
const N = 6;
const results = await Promise.all(Array.from({ length: N }, () => post(X, '/api/v1/auth/activation/password', { newPassword: PW })));
const ok = results.filter(r => r.status === 204 || r.status === 200).length;
console.log(`7) parallel set-password x${N}: success=${ok}, codes=${JSON.stringify(results.map(r => r.status + '/' + r.code))}`);

// 8) Post-activation: start again -> must answer like already-activated (generic, no enumeration).
const W = new Browser(url); await W.refresh();
console.log('8) start activation after activated ->', JSON.stringify(await post(W, '/api/v1/auth/activation', { email: EMAIL })), '(expect generic, same shape as a fresh start)');

// 9) Confirm the account is now active: sign in with the demo password.
const S = new Browser(url); await S.refresh();
const login = await post(S, '/api/v1/auth/login', { email: EMAIL, password: PW, rememberMe: false });
console.log('9) sign-in after activation ->', JSON.stringify(login), '(expect 200 next=Setup: 2FA enrolment)');
console.log('done');
