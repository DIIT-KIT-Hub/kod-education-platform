import { makeWorld, codeFor, signIn, pending, raw, sleep } from './lib.mjs';
const log = (...a) => console.log(new Date().toISOString(), ...a);
const world = makeWorld();
const ADMIN = 'b.kuzmenko@odc.local';

const admin = await signIn(world, ADMIN); // fresh sign-in confirms step-up for 10 min
async function idOf(email) {
  const u = email.split('@')[0];
  const r = await raw(admin, 'GET', `/api/v1/users?Search=${u}&PageSize=5`);
  return (r.json?.items || []).find(x => x.email === email)?.id;
}
async function stepUp() { const r = await raw(admin, 'POST', '/api/v1/auth/step-up', { code: await codeFor(world, ADMIN) }); return `${r.status}`; }
async function act(method, path, body) {
  let r = await raw(admin, method, path, body);
  if (r.status === 403 && r.code === 'step_up_required') { await stepUp(); r = await raw(admin, method, path, body); }
  return r;
}
// read a victim session until it flips to 401 (SignInStandings ~5s), up to ~7s
async function readFlip(b) {
  const start = Date.now();
  for (;;) {
    const r = await raw(b, 'GET', '/api/v1/auth/context');
    if (r.status === 401) return `401 after ~${((Date.now()-start)/1000).toFixed(1)}s`;
    if (Date.now() - start > 7000) return `still ${r.status} after 7s`;
    await sleep(1000);
  }
}

async function victim(email, label, doAction) {
  const id = await idOf(email);
  const S = await signIn(world, email);                 // open session
  const P = await pending(email);                        // pending 2fa opened BEFORE the action
  // immediate changing request works before the action:
  const pre = await raw(S, 'PUT', '/api/v1/auth/language', { language: 'uk' });
  const r = await doAction(id);
  log(`4.${label}: action =`, `${r.status}/${r.code||'ok'}`, '| pre-action change =', `${pre.status}`);
  // immediate changing request after the action (must be blocked at once):
  const chg = await raw(S, 'PUT', '/api/v1/auth/language', { language: 'en' });
  log(`4.${label}: change AFTER action =`, `${chg.status}/${chg.code||'ok'}`, '(expect 401 unauthenticated)');
  // read flips to 401 within ~5s:
  log(`4.${label}: read flip =`, await readFlip(S));
  // complete the pending 2fa begun before the action:
  let done;
  try { done = await raw(P, 'POST', '/api/v1/auth/login/two-factor', { code: await codeFor(world, email), rememberMe: false }); }
  catch (e) { done = { status: 'threw', code: e.message }; }
  log(`4.${label}: pending completed after action =`, `${done.status}/${done.code||'ok'}`, '(expect 401 no_pending_sign_in)');
}

await victim('a.radchenko@odc.local', 'end-all',  id => act('DELETE', `/api/v1/users/${id}/sessions`));
await victim('a.mishchenko@odc.local','block',    id => act('PUT',    `/api/v1/users/${id}/status`, { isActive: false }));
log('DONE-CORE');
