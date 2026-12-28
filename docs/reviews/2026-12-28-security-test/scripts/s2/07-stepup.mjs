// S2 step-up (point 2). Binding to this sign-in (another session's confirmation does not count); a TOTP code used
// for step-up cannot then complete a sign-in (replay). Account a.radchenko. No password is actually changed
// (the new password is deliberately invalid, so even a binding break commits nothing).
import { World } from '/tool/lib/world.mjs';
import { Browser } from '/tool/lib/client.mjs';
import { totp, stepNow } from '/tool/lib/totp.mjs';
const url = 'https://cabinet.test';
const world = new World({ url, state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
const PW = process.env.ODC_DEMO_PASSWORD; const EMAIL = 'a.radchenko@odc.local';
const sleep31 = () => new Promise(r => setTimeout(r, 31000 - Date.now() % 30000));
async function freshSignIn() {
    const b = new Browser(url); await b.refresh();
    const login = await b.json('POST', '/api/v1/auth/login', { email: EMAIL, password: PW, rememberMe: false });
    if (login.next === 'Setup') { const s = await b.json('GET', '/api/v1/auth/login/authenticator'); world.state.accounts[EMAIL] ??= {}; world.state.accounts[EMAIL].key = s.sharedKey; world.save(); await b.json('POST', '/api/v1/auth/login/authenticator', { code: await world.code(EMAIL), rememberMe: false }); }
    else { for (let i = 0; ; i++) { try { await b.json('POST', '/api/v1/auth/login/two-factor', { code: await world.code(EMAIL), rememberMe: false }); break; } catch (e) { if (i >= 2) throw e; await sleep31(); } } }
    await b.refresh(); return b;
}
/** A step-up-gated change (password) with a deliberately invalid new value: 403=needs step-up, 400=passed step-up then validator. */
async function gated(b) {
    const r = await b.once('POST', '/api/v1/auth/password', { currentPassword: PW, newPassword: 'short' });
    const t = await r.text(); let j = null; try { j = JSON.parse(t); } catch {}
    return `${r.status}/${j?.code ?? ''}`;
}

const A1 = await freshSignIn(); await sleep31(); const A2 = await freshSignIn();
console.log('before any step-up: A1 gated ->', await gated(A1), 'A2 gated ->', await gated(A2), '(both expect 403/step_up_required)');
// A1 confirms step-up.
await A1.json('POST', '/api/v1/auth/step-up', { code: await world.code(EMAIL) });
console.log('A1 stepped up. A1 gated ->', await gated(A1), '(expect 400/identity: step-up satisfied, validator rejects)');
console.log('A2 gated (NOT stepped up) ->', await gated(A2), '(expect 403/step_up_required: binding is per sign-in)');

// Code single-use across step-up and sign-in.
await sleep31();
const step = stepNow(); const code = totp(world.state.accounts[EMAIL].key, step);
const su = await A1.once('POST', '/api/v1/auth/step-up', { code });
console.log('A1 step-up with fresh code ->', su.status, '(expect 204)');
const C = new Browser(url); await C.refresh();
await C.json('POST', '/api/v1/auth/login', { email: EMAIL, password: PW, rememberMe: false });
const tf = await C.once('POST', '/api/v1/auth/login/two-factor', { code, rememberMe: false });
const tj = await tf.text(); let tc = ''; try { tc = JSON.parse(tj).code ?? ''; } catch {}
console.log('new sign-in two-factor with the SAME code ->', tf.status + '/' + tc, '(expect failure: step consumed by step-up)');
console.log('done');
