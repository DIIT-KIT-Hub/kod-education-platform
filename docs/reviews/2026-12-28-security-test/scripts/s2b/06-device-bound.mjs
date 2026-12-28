import { URL, makeWorld, codeFor, pending, raw, Browser, Device, registrationChallenge, refreshChallenge } from './lib.mjs';
const log = (...a) => console.log(new Date().toISOString(), ...a);
const world = makeWorld();

async function signInCapturing(email) {
  const b = await pending(email);
  const code = await codeFor(world, email);
  const r = await raw(b, 'POST', '/api/v1/auth/login/two-factor', { code, rememberMe: false });
  if (r.status !== 204) throw new Error(`${email} 2fa ${r.status}/${r.code}`);
  await b.refresh();
  return { b, reg: registrationChallenge(r.headers.get('secure-session-registration')) };
}
const bind = (b, proof) => raw(b, 'POST', '/api/v1/auth/session/binding', null, { 'Secure-Session-Response': proof });
function parseChal(r) {
  const h = r.headers.get('secure-session-challenge');
  const id = /id="([^"]+)"/.exec(h || '')?.[1];
  return { chal: refreshChallenge(h), id };
}
const renew = (b, id, proof) => raw(b, 'POST', '/api/v1/auth/session/renewal', null,
  proof === undefined ? { 'Sec-Secure-Session-Id': id } : { 'Sec-Secure-Session-Id': id, 'Secure-Session-Response': proof });

// ---- Session S: P-256 register + confirm ----
const dev = new Device('P-256');
const { b: S, reg } = await signInCapturing('i.hrytsenko@odc.local');
log('6.reg challenge present:', !!reg);
const rb = await bind(S, dev.prove(reg, true));
log('6.register (P-256, jwk) =', `${rb.status}/${rb.code}`, 'session_identifier:', rb.json?.session_identifier ? 'yes' : 'no');

// First renewal: no-proof → 403 + challenge; then proof → 200 (confirms binding)
let r0 = await renew(S, rb.json?.session_identifier);
const c0 = parseChal(r0);
log('6.renew no-proof (before confirm) =', `${r0.status}/${r0.code}`, 'challenge:', !!c0.chal, 'id:', !!c0.id);
let r1 = await renew(S, c0.id, dev.prove(c0.chal, false));
log('6.renew with proof =', `${r1.status}/${r1.code}`, '(expect 200 renewed)');
const c1 = parseChal(r1);

// Confirmed: a no-proof renewal must now be ProofRequired (403) with cookies kept
let r2 = await renew(S, c1.id);
log('6.renew no-proof AFTER confirm =', `${r2.status}/${r2.code}`, '(expect 403 ProofRequired)');
const c2 = parseChal(r2);

// Stolen rt cookie WITHOUT the key, after confirm: cannot renew
const thief = new Browser(URL); thief.cookies.set('__Host-Http-odc.rt', S.root.cookies.get('__Host-Http-odc.rt'));
const tr = await renew(thief, c2.id);
log('6.stolen rt, no key, no-proof renew =', `${tr.status}/${tr.code}`, '(cannot renew without a proof)');

// ---- Forgeries on S: expect ~5 device_binding_invalid then 429 ----
async function freshChal() { const r = await renew(S, c2.id); return parseChal(r).chal; }
const other = new Device('P-256');
const seq = [];
// 1 replay a used proof (reuse c1 proof input)
{ const p = dev.prove(c0.chal, false); const r = await renew(S, c2.id, p); seq.push('replay:'+r.status+'/'+r.code); }
// 2 old/stale challenge (c0.chal again)
{ const r = await renew(S, c2.id, dev.prove(c0.chal, false)); seq.push('oldchal:'+r.status+'/'+r.code); }
// 3 wrong key, fresh challenge
{ const ch = await freshChal(); const r = await renew(S, c2.id, other.prove(ch, false)); seq.push('wrongkey:'+r.status+'/'+r.code); }
// 4 alg none
{ const ch = await freshChal(); const r = await renew(S, c2.id, dev.prove(ch, false, { algOverride: 'none', raw: '' })); seq.push('algnone:'+r.status+'/'+r.code); }
// 5 HS256 confusion (pub key as secret)
{ const ch = await freshChal(); const r = await renew(S, c2.id, dev.proveHs256(ch)); seq.push('hs256:'+r.status+'/'+r.code); }
// 6 another valid-looking refusal to trip 429
{ const ch = await freshChal(); const r = await renew(S, c2.id, other.prove(ch, false)); seq.push('wrongkey2:'+r.status+'/'+r.code); }
{ const ch = await freshChal(); const r = await renew(S, c2.id, other.prove(ch, false)); seq.push('wrongkey3:'+r.status+'/'+r.code); }
log('6.forgeries:', seq.join(' '));

// ---- Registration with RSA (by design) and P-384 (must refuse): fresh families ----
try {
  const rsa = new Device('2048');
  const { b: R, reg: rr } = await signInCapturing('b.kuzmenko@odc.local');
  const x = await bind(R, rsa.prove(rr, true));
  log('6.register RSA-2048 =', `${x.status}/${x.code}`, '(RS256 allowed by design → expect 200)');
} catch (e) { log('6.RSA reg threw', e.message); }
try {
  const p384 = new Device('P-384');
  const { b: P, reg: pr } = await signInCapturing('i.hrytsenko@odc.local');
  const x = await bind(P, p384.prove(pr, true));
  log('6.register P-384 =', `${x.status}/${x.code}`, '(must be refused: key not on P-256)');
} catch (e) { log('6.P-384 reg threw', e.message); }
log('DONE');
