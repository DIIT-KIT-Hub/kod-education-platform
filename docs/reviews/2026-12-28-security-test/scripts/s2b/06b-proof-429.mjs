import { makeWorld, codeFor, pending, raw, Device, registrationChallenge, refreshChallenge } from './lib.mjs';
const log = (...a) => console.log(new Date().toISOString(), ...a);
const world = makeWorld();
const dev = new Device('P-256'), bad = new Device('P-256');
const b = await pending('i.hrytsenko@odc.local');
const code = await codeFor(world, 'i.hrytsenko@odc.local');
const r = await raw(b, 'POST', '/api/v1/auth/login/two-factor', { code, rememberMe: false });
await b.refresh();
const reg = registrationChallenge(r.headers.get('secure-session-registration'));
const rb = await raw(b, 'POST', '/api/v1/auth/session/binding', null, { 'Secure-Session-Response': dev.prove(reg, true) });
let id = rb.json.session_identifier;
// confirm
let rr = await raw(b, 'POST', '/api/v1/auth/session/renewal', null, { 'Sec-Secure-Session-Id': id });
let chal = refreshChallenge(rr.headers.get('secure-session-challenge'));
await raw(b, 'POST', '/api/v1/auth/session/renewal', null, { 'Sec-Secure-Session-Id': id, 'Secure-Session-Response': dev.prove(chal, false) });
// now fire bad-signature proofs over fresh challenges until 429
const seq = [];
for (let i = 1; i <= 8; i++) {
  let cr = await raw(b, 'POST', '/api/v1/auth/session/renewal', null, { 'Sec-Secure-Session-Id': id });
  let ch = refreshChallenge(cr.headers.get('secure-session-challenge'));
  let x = await raw(b, 'POST', '/api/v1/auth/session/renewal', null, { 'Sec-Secure-Session-Id': id, 'Secure-Session-Response': bad.prove(ch, false) });
  seq.push(`${i}:${x.status}/${x.code||'-'}`);
  if (x.status === 429) break;
}
log('bad-signature proofs until 429:', seq.join(' '));
log('DONE');
