// S2b point 2 — recovery codes, live. Account b.iakovenko (recoverable). Generate a set; sign in with one; reuse it
// (refused); two parallel redemptions of one code (exactly one session); a code offered to ANOTHER account (refused);
// the notice e-mail on use; a new set invalidates the old. No recovery code value is ever printed (only counts/status).
import { makeWorld, signIn, pending, raw, freshCode, codeFor, sleep, Browser, findMail } from '/scripts/lib.mjs';

const world = makeWorld();
const EMAIL = 'b.iakovenko@odc.local';
const OTHER = 'i.humeniuk@odc.local';

async function recovery(b, code) {
    const r = await b.once('POST', '/api/v1/auth/login/recovery', { code });
    const t = await r.text(); let j = null; try { j = JSON.parse(t); } catch {}
    return { s: `${r.status}/${j?.code ?? (r.status === 204 ? 'OK' : '')}`, setRt: r.headers.getSetCookie().some(l => l.startsWith('__Host-Http-odc.rt=') && !/max-age=0/i.test(l)) };
}

const A = await signIn(world, EMAIL);
const since = Date.now();
const gen1 = await raw(A, 'POST', '/api/v1/profile/recovery-codes', { code: await freshCode(world, EMAIL) });
const C1 = gen1.json?.codes ?? [];
console.log('generate set 1 ->', gen1.status, 'codes:', C1.length);
if (C1.length < 6) { console.log('could not generate; abort'); process.exit(0); }

// Sign in with one code.
const B = new Browser('https://cabinet.test'); await B.refresh();
await B.json('POST', '/api/v1/auth/login', { email: EMAIL, password: process.env.ODC_DEMO_PASSWORD, rememberMe: false });
const use0 = await recovery(B, C1[0]);
console.log('sign in with code #0 ->', use0.s, 'session:', use0.setRt, '(expect 204 + session)');

// Reuse the same code.
const R = new Browser('https://cabinet.test'); await R.refresh();
await R.json('POST', '/api/v1/auth/login', { email: EMAIL, password: process.env.ODC_DEMO_PASSWORD, rememberMe: false });
console.log('reuse code #0 ->', (await recovery(R, C1[0])).s, '(expect failure: already redeemed)');

// Two parallel redemptions of ONE fresh code -> exactly one session.
const P1 = await pending(EMAIL), P2 = await pending(EMAIL);
const [x, y] = await Promise.all([recovery(P1, C1[1]), recovery(P2, C1[1])]);
const ok = [x, y].filter(z => z.setRt).length;
console.log('parallel redemption of code #1 -> results', x.s, y.s, '| sessions =', ok, '(expect exactly 1)');

// A code of this account offered to ANOTHER account's pending sign-in.
const O = await pending(OTHER);
console.log('b.iakovenko code #2 on', OTHER, '->', (await recovery(O, C1[2])).s, '(expect failure: account-scoped)');

// Notice e-mail on use.
await sleep(2500);
const mail = findMail(EMAIL, since, /резервн|recovery|код/i);
console.log('recovery-code-used notice e-mail present:', !!mail);

// New set invalidates the old: generate set 2, then try an UNUSED old code.
const gen2 = await raw(A, 'POST', '/api/v1/profile/recovery-codes', { code: await freshCode(world, EMAIL) });
console.log('generate set 2 ->', gen2.status, 'codes:', gen2.json?.codes?.length ?? 0);
const N = new Browser('https://cabinet.test'); await N.refresh();
await N.json('POST', '/api/v1/auth/login', { email: EMAIL, password: process.env.ODC_DEMO_PASSWORD, rememberMe: false });
console.log('old unused code #5 after regenerate ->', (await recovery(N, C1[5])).s, '(expect failure: old set invalidated)');
console.log('done');
