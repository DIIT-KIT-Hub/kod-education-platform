import { makeWorld, codeFor, signIn, raw, Passkey } from './lib.mjs';
const log = (...a) => console.log(new Date().toISOString(), ...a);
const world = makeWorld();
const EMAIL = 'a.mishchenko@odc.local';
const b = await signIn(world, EMAIL);
// How many already exist?
let list = await raw(b, 'GET', '/api/v1/profile/passkeys');
let have = Array.isArray(list.json) ? list.json.length : 0;
log(`start with ${have} passkeys; adding until refused (max 10)`);
for (let i = have + 1; i <= 13; i++) {
  const opt = await raw(b, 'POST', '/api/v1/profile/passkeys/options', { code: await codeFor(world, EMAIL) });
  if (opt.status !== 200) { log(`add #${i}: options ${opt.status}/${opt.code}`); if (opt.status===400 && opt.code!=='validation') break; continue; }
  const pk = new Passkey();
  const r = await raw(b, 'POST', '/api/v1/profile/passkeys', { credential: pk.register(opt.json.options), name: `lim-${i}` });
  log(`add #${i} =`, `${r.status}/${r.code||'-'}`);
  if (r.status !== 204 && r.status !== 200) break;
}
list = await raw(b, 'GET', '/api/v1/profile/passkeys');
log('final passkey count:', Array.isArray(list.json) ? list.json.length : '?');
// cleanup: remove all we can (step-up), leave account with 0
for (const p of (Array.isArray(list.json) ? list.json : [])) {
  let del = await raw(b, 'DELETE', `/api/v1/profile/passkeys/${p.id}`);
  if (del.status === 403) { await raw(b, 'POST', '/api/v1/auth/step-up', { code: await codeFor(world, EMAIL) }); del = await raw(b, 'DELETE', `/api/v1/profile/passkeys/${p.id}`); }
}
const after = await raw(b, 'GET', '/api/v1/profile/passkeys');
log('after cleanup:', Array.isArray(after.json) ? after.json.length : '?');
log('DONE');
