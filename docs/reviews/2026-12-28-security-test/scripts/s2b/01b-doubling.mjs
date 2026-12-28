// S2b point 1 (background): after the 15-min lock expires, prove the lock length DOUBLES (failures 5->6 => 30 min)
// and that a RIGHT code is refused while locked without being compared. Account i.hrytsenko (already at failures=5,
// locked ~15 min). Polls for expiry, then: open two pending sign-ins, one wrong code re-locks (30 min), the right
// code on the other pending token is refused. Read DB afterwards. No code value printed.
import { makeWorld, pending, codeFor, sleep } from '/scripts/lib.mjs';

const world = makeWorld();
const EMAIL = 'i.hrytsenko@odc.local';
const wrong = real => String((Number(real) + 7) % 1000000).padStart(6, '0');
async function complete(b, code) {
    const r = await b.once('POST', '/api/v1/auth/login/two-factor', { code, rememberMe: false });
    const t = await r.text(); let j = null; try { j = JSON.parse(t); } catch {}
    return `${r.status}/${j?.code ?? (r.status === 204 ? 'OK' : '')}`;
}

// Poll for the lock to lift (password step succeeds again).
let Pa = null;
for (let i = 0; i < 20; i++) {
    try { Pa = await pending(EMAIL); console.log(`lock lifted after ~${i} min of polling`); break; }
    catch { console.log(`t+${i} min: still locked`); await sleep(60000); }
}
if (!Pa) { console.log('still locked after 20 min; aborting'); process.exit(0); }

const Pb = await pending(EMAIL);              // a second pending token obtained while NOT locked
const bad = wrong(await codeFor(world, EMAIL));
const r1 = await complete(Pa, bad);           // failures 5 -> 6 => should lock for ~30 min (doubling)
console.log('wrong code (failures 5->6) ->', r1, '(expect 403/locked_out; new lock ~30 min)');
const r2 = await complete(Pb, await codeFor(world, EMAIL)); // right code while locked, on a valid pending token
console.log('RIGHT code while locked ->', r2, '(expect 403/locked_out; NOT compared, count stays 6)');
console.log('done — read DB: access_failed_count=6, lockout_end ~ +30min; lockout notice count must still be 1');
