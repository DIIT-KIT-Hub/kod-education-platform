// S2 second factor: redemption race (many parallel completions of ONE pending sign-in with the right code -> count
// resulting sessions), and TOTP step single-use across two pending sign-ins. Never prints a code value.
import { World } from '/tool/lib/world.mjs';
import { Browser } from '/tool/lib/client.mjs';
import { totp, stepNow } from '/tool/lib/totp.mjs';

const url = 'https://cabinet.test';
const world = new World({ url, state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });

/** Password step only: returns a browser parked at the pending 2FA state (authenticator enrolled already). */
async function pending(email) {
    const b = new Browser(url);
    await b.refresh();
    const login = await b.json('POST', '/api/v1/auth/login', { email, password: process.env.ODC_DEMO_PASSWORD, rememberMe: false });
    if (login.next !== 'TwoFactor') throw new Error(`${email}: expected TwoFactor, got ${login.next}`);
    return b;
}
/** The TOTP code for the current step of an already-enrolled account. */
function codeNow(email) {
    const key = world.state.accounts[email]?.key;
    if (!key) throw new Error(`${email} has no stored authenticator key; enrol it in an earlier probe first`);
    return { step: stepNow(), code: totp(key, stepNow()) };
}
/** Complete the pending 2FA with an explicit code, sharing a browser's cookie jar + token. Raw, parallel-safe. */
async function complete(b, code) {
    const r = await b.once('POST', '/api/v1/auth/login/two-factor', { code, rememberMe: false });
    const t = await r.text(); let j = null; try { j = JSON.parse(t); } catch {}
    return { status: r.status, code: j?.code ?? '', setRt: r.headers.getSetCookie().some(l => l.startsWith('__Host-Http-odc.rt=') && !/max-age=0/i.test(l)) };
}

// --- Redemption race: one pending sign-in, N parallel completions with the SAME right code. ---
const email = 'b.iakovenko@odc.local';
const b = await pending(email);
const { code } = codeNow(email);
const N = 10;
const results = await Promise.all(Array.from({ length: N }, () => complete(b, code)));
const ok = results.filter(r => r.status === 200 && r.setRt).length;
const busy = results.filter(r => r.code === 'sign_in_busy').length;
const nopending = results.filter(r => r.code === 'no_pending_sign_in').length;
const other = results.filter(r => r.status !== 200 && !['sign_in_busy', 'no_pending_sign_in'].includes(r.code)).map(r => `${r.status}/${r.code}`);
console.log(`REDEMPTION RACE x${N}: sessions=${ok}, sign_in_busy=${busy}, no_pending_sign_in=${nopending}, other=${JSON.stringify(other)}`);
console.log('  -> exactly one session expected (single-use 2fa token + atomic hold)');

// --- TOTP step single-use across two pending sign-ins of one account (same 30s step). ---
// Park two pending sign-ins, then complete the first with the step's code; the second must not accept the same step.
const e2 = 'a.radchenko@odc.local';
const p1 = await pending(e2);
const p2 = await pending(e2);
// Use a code from a step we have not consumed before. Advance to next step boundary to be safe.
await new Promise(r => setTimeout(r, Math.max(0, 31000 - Date.now() % 30000)));
const step = stepNow();
const c = totp(world.state.accounts[e2].key, step);
const r1 = await complete(p1, c);
const r2 = await complete(p2, c);
console.log(`TOTP step reuse: first=${r1.status}/${r1.code} second=${r2.status}/${r2.code}`);
console.log('  -> first succeeds; second must fail (replay-protected step marker), regardless of pending-token single-use');
console.log('done');
