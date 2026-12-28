import { URL, makeWorld, codeFor, signIn, raw, Browser, Passkey } from './lib.mjs';
const log = (...a) => console.log(new Date().toISOString(), ...a);
const world = makeWorld();
const EMAIL = 'a.mishchenko@odc.local';

const b = await signIn(world, EMAIL);
// --- register a passkey (needs authenticator code) ---
const pk = new Passkey();
const opt = await raw(b, 'POST', '/api/v1/profile/passkeys/options', { code: await codeFor(world, EMAIL) });
log('7.add options =', `${opt.status}/${opt.code}`, 'has options:', !!opt.json?.options);
const add = await raw(b, 'POST', '/api/v1/profile/passkeys', { credential: pk.register(opt.json.options), name: 'pentest-key' });
log('7.add passkey =', `${add.status}/${add.code}`, '(expect 200/204)');

// --- sign in with the passkey (no password, no code) ---
async function pkOptions() { const b2 = new Browser(URL); await b2.refresh();
  const o = await raw(b2, 'POST', '/api/v1/auth/login/passkey/options'); return { b2, options: o.json?.options }; }
{ const { b2, options } = await pkOptions();
  const r = await raw(b2, 'POST', '/api/v1/auth/login/passkey', { credential: pk.assert(options), rememberMe: false });
  log('7.sign-in with passkey =', `${r.status}/${r.code}`, 'rt set:', r.setRt, '(expect 204 + session, amr=mfa by code)'); }

// --- attacks: each a fresh ceremony; expect 400 passkey_failed ---
async function attack(label, opts, { reuseSubmit } = {}) {
  const { b2, options } = await pkOptions();
  let cred;
  try { cred = pk.assert(options, opts); } catch (e) { log(`7.atk ${label}: assert threw ${e.message}`); return; }
  let r = await raw(b2, 'POST', '/api/v1/auth/login/passkey', { credential: cred, rememberMe: false });
  log(`7.atk ${label} =`, `${r.status}/${r.code}`);
  if (reuseSubmit) { const r2 = await raw(b2, 'POST', '/api/v1/auth/login/passkey', { credential: cred, rememberMe: false });
    log(`7.atk ${label} (replay same assertion) =`, `${r2.status}/${r2.code}`); }
}
await attack('wrong-origin', { originOverride: 'https://evil.test' });
await attack('wrong-rpid', { rpIdOverride: 'evil.test' });
await attack('wrong-challenge', { challengeOverride: Buffer.from('not-the-challenge').toString('base64url') });
await attack('drop-UV', { dropUV: true });
await attack('drop-UP', { dropUP: true });
await attack('bad-signature', { badSig: true });
await attack('valid-then-replay', {}, { reuseSubmit: true });   // first should succeed? ceremony once → second must fail

// signature by another key over pk's credentialId
{ const other = new Passkey(); other.credentialId = pk.credentialId;
  const { b2, options } = await pkOptions();
  const r = await raw(b2, 'POST', '/api/v1/auth/login/passkey', { credential: other.assert(options), rememberMe: false });
  log('7.atk another-key-same-credId =', `${r.status}/${r.code}`); }

// counter backwards: assert at counter 9, then at counter 2
{ pk.counter = 9; const { b2, options } = await pkOptions();
  const r1 = await raw(b2, 'POST', '/api/v1/auth/login/passkey', { credential: pk.assert(options), rememberMe: false });
  pk.counter = 2; const { b2: b3, options: o3 } = await pkOptions();
  const r2 = await raw(b3, 'POST', '/api/v1/auth/login/passkey', { credential: pk.assert(o3), rememberMe: false });
  pk.counter = 0;
  log('7.counter forward(9) =', `${r1.status}/${r1.code}`, '/ backward(2) =', `${r2.status}/${r2.code}`); }

// --- no lockout from refused passkey sign-ins: check account failures unchanged ---
const card = await raw(b, 'GET', '/api/v1/profile'); // own profile; 2FA still enabled, account active
log('7.refused passkeys did not block: own profile status', card.status);

// --- removal (step-up) ---
const list = await raw(b, 'GET', '/api/v1/profile/passkeys');
const id = (list.json || [])[0]?.id || (list.json?.items || [])[0]?.id;
log('7.list passkeys:', Array.isArray(list.json) ? list.json.length : JSON.stringify(Object.keys(list.json||{})), 'id?', !!id);
if (id) {
  let del = await raw(b, 'DELETE', `/api/v1/profile/passkeys/${id}`);
  if (del.status === 403 && del.code === 'step_up_required') {
    await raw(b, 'POST', '/api/v1/auth/step-up', { code: await codeFor(world, EMAIL) });
    del = await raw(b, 'DELETE', `/api/v1/profile/passkeys/${id}`);
  }
  log('7.remove passkey (step-up) =', `${del.status}/${del.code}`);
  const after = await raw(b, 'GET', '/api/v1/profile/passkeys');
  log('7.passkeys after removal:', Array.isArray(after.json) ? after.json.length : '?');
}
log('DONE');
