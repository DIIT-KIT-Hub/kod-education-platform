// Item 1 remainder: b.kuzmenko reads i.hrytsenko's card (locked), unlocks (step-up), re-reads.
import { makeWorld, codeFor, signIn, raw } from './lib.mjs';
const log = (...a) => console.log(new Date().toISOString(), ...a);
const world = makeWorld();
const ADMIN = 'b.kuzmenko@odc.local', VICTIM = 'i.hrytsenko@odc.local';

const b = await signIn(world, ADMIN);
const list = await raw(b, 'GET', '/api/v1/users?Search=i.hrytsenko&PageSize=5');
const row = (list.json?.items || []).find(u => u.email === VICTIM);
if (!row) { log('victim not found in list; status', list.status); process.exit(1); }
const id = row.id;
log('victim id prefix', id.slice(0,8), 'isLockedOut(list)=', row.isLockedOut);

const before = await raw(b, 'GET', `/api/v1/users/${id}`);
const c0 = before.json;
log('card BEFORE: lockedOutUntil=', c0.lockedOutUntil, 'secondFactorFailures=', c0.secondFactorFailures,
    'newDevicesLockedUntil=', c0.newDevicesLockedUntil, 'isLockedOut=', c0.isLockedOut);

// Unlock (step-up gated). Fresh sign-in counts as confirmation; if not, confirm and retry.
let un = await raw(b, 'DELETE', `/api/v1/users/${id}/lockout`);
log('unlock attempt 1 =', `${un.status}/${un.code}`);
if (un.status === 403 && un.code === 'step_up_required') {
  const su = await raw(b, 'POST', '/api/v1/auth/step-up', { code: await codeFor(world, ADMIN) });
  log('step-up =', `${su.status}/${su.code}`);
  un = await raw(b, 'DELETE', `/api/v1/users/${id}/lockout`);
  log('unlock attempt 2 =', `${un.status}/${un.code}`);
}

const after = await raw(b, 'GET', `/api/v1/users/${id}`);
const c1 = after.json;
log('card AFTER: lockedOutUntil=', c1.lockedOutUntil, 'secondFactorFailures=', c1.secondFactorFailures,
    'newDevicesLockedUntil=', c1.newDevicesLockedUntil, 'isLockedOut=', c1.isLockedOut);
log('DONE');
