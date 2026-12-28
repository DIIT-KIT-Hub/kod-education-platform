// Item 5 (step-up 10-min expiry, cross-session) + item 8 (pending-token 10-min expiry).
// Shares one >10-min wait. Logs to stdout (runner tees to /out).
import { URL, PW, makeWorld, codeFor, pending, signIn, raw, sleep } from './lib.mjs';
const log = (...a) => console.log(new Date().toISOString(), ...a);
const world = makeWorld();
const EMAIL = 'a.kushnir@odc.local';

// --- probe: a step-up-gated action that commits nothing ---
async function probe(b) {
  const r = await raw(b, 'POST', '/api/v1/auth/password', { currentPassword: PW, newPassword: 'short' });
  return `${r.status}/${r.code}`; // 403 step_up_required = NOT confirmed; 400 identity = confirmed (allowed)
}

// Session A: fresh sign-in (counts as confirmed).
const a = await signIn(world, EMAIL);
log('5: A signed in; probe right after sign-in =', await probe(a), '(expect 400/identity = allowed)');

// Item 8: open a pending sign-in now, hold its 2fa token, submit the right code after >10 min.
const p = await pending(EMAIL);
log('8: pending sign-in opened');

const WAIT_MS = 10 * 60 * 1000 + 40 * 1000; // 10m40s
log('waiting', WAIT_MS/1000, 's for both lifetimes to lapse...');
await sleep(WAIT_MS);

// Item 5: A is now past its 10-min confirmation window.
log('5: A probe after >10 min =', await probe(a), '(expect 403/step_up_required = expired)');

// Cross-session: confirm step-up in a NEW session B, then A must still be expired.
const b = await signIn(world, EMAIL);
const code = await codeFor(world, EMAIL);
const su = await raw(b, 'POST', '/api/v1/auth/step-up', { code });
log('5: B step-up confirm =', `${su.status}/${su.code}`, '(expect 204)');
log('5: A probe after B confirmed =', await probe(a), '(expect 403/step_up_required: another session must not count)');
log('5: B probe after its own confirm =', await probe(b), '(expect 400/identity = allowed)');

// Item 8: submit the right code on the long-held pending sign-in.
try {
  const code2 = await codeFor(world, EMAIL);
  const r = await raw(p, 'POST', '/api/v1/auth/login/two-factor', { code: code2, rememberMe: false });
  log('8: two-factor on expired pending token =', `${r.status}/${r.code}`, '(expect 401/no_pending_sign_in)');
} catch (e) { log('8: pending submit threw', e.message); }
log('DONE');
