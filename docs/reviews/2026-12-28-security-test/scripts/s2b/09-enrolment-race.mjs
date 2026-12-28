import { makeWorld, raw, pending, totp, stepNow, sleep } from './lib.mjs';
const log = (...a) => console.log(new Date().toISOString(), ...a);
const world = makeWorld();
const EMAIL = 'p.marchenko@odc.local';

const getKey = async (b) => { await b.refresh(); const r = await raw(b, 'GET', '/api/v1/auth/login/authenticator'); return r.json?.sharedKey; };

// (a) wrong first code is counted, account stays in Setup
{ const p = await pending(EMAIL); log('login next =', p.next);
  const k = await getKey(p);
  const wrong = await raw(p, 'POST', '/api/v1/auth/login/authenticator', { code: '000000', rememberMe: false });
  log('9a.wrong first code =', `${wrong.status}/${wrong.code}`, '(expect refusal, counted)'); }

// (c) parallel enrolment from two pending sign-ins with DIFFERENT draft keys
const p1 = await pending(EMAIL), p2 = await pending(EMAIL);
const k1 = await getKey(p1), k2 = await getKey(p2);
log('9c.two draft keys differ:', !!k1 && !!k2 && k1 !== k2);
await sleep(Math.max(0, 31000 - Date.now() % 30000)); // fresh step so both codes are valid
const step = stepNow();
const [r1, r2] = await Promise.all([
  raw(p1, 'POST', '/api/v1/auth/login/authenticator', { code: totp(k1, step), rememberMe: false }),
  raw(p2, 'POST', '/api/v1/auth/login/authenticator', { code: totp(k2, step), rememberMe: false }),
]);
log('9c.race results: p1(k1) =', `${r1.status}/${r1.code||'recoveryCodes'}`, '| p2(k2) =', `${r2.status}/${r2.code||'recoveryCodes'}`);
const winKey = r1.status === 200 ? k1 : (r2.status === 200 ? k2 : null);
const loseKey = r1.status === 200 ? k2 : k1;
log('9c.exactly one won:', (r1.status===200) !== (r2.status===200), '; winner got recovery codes:',
    !!(r1.json?.recoveryCodes || r2.json?.recoveryCodes));

// Verify the SAVED key is the winner's, not the loser's: sign in with each.
if (winKey) {
  await sleep(Math.max(0, 31000 - Date.now() % 30000));
  const st = stepNow();
  const sWin = await pending(EMAIL);
  const w = await raw(sWin, 'POST', '/api/v1/auth/login/two-factor', { code: totp(winKey, st), rememberMe: false });
  log('9c.sign-in with WINNER key =', `${w.status}/${w.code||'ok'}`, '(expect 204)');
  if (loseKey && loseKey !== winKey) {
    await sleep(Math.max(0, 31000 - Date.now() % 30000));
    const st2 = stepNow();
    const sLose = await pending(EMAIL);
    const l = await raw(sLose, 'POST', '/api/v1/auth/login/two-factor', { code: totp(loseKey, st2), rememberMe: false });
    log('9c.sign-in with LOSER key =', `${l.status}/${l.code||'ok'}`, '(expect 400: loser key not saved)');
  }
  // Persist the winning key so later streams can use p.marchenko.
  world.state.accounts[EMAIL] = { key: winKey, lastStep: stepNow() };
  world.save();
  log('9c.saved p.marchenko authenticator key to state (len', winKey.length, ')');
}
log('DONE');
