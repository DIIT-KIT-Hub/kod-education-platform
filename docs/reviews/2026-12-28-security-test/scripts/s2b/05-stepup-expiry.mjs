// S2b point 5 (long wait): the step-up window is ~10 minutes. Sign in, confirm step-up, then poll a step-up-gated
// action until it is refused again, and report how long the confirmation lasted. The gated action uses a deliberately
// invalid new password, so nothing is ever committed. Account a.kushnir. Run in the background.
import { makeWorld, signIn, raw, codeFor, PW, sleep } from '/scripts/lib.mjs';

const world = makeWorld();
const EMAIL = 'a.kushnir@odc.local';

/** A step-up-gated change (own password) with an invalid new value: 403=needs step-up, 400=passed step-up then validator. */
async function gated(b) {
    const r = await raw(b, 'POST', '/api/v1/auth/password', { currentPassword: PW, newPassword: 'short' });
    return `${r.status}/${r.code}`;
}

const A = await signIn(world, EMAIL);
console.log('gated before step-up ->', await gated(A), '(expect 403/step_up_required)');
await A.json('POST', '/api/v1/auth/step-up', { code: await codeFor(world, EMAIL) });
const confirmedAt = Date.now();
console.log('gated right after step-up ->', await gated(A), '(expect 400/identity)');

// Poll every 45 s until the gate refuses again.
for (let i = 0; i < 20; i++) {
    await sleep(45000);
    const r = await gated(A);
    const mins = ((Date.now() - confirmedAt) / 60000).toFixed(2);
    console.log(`t+${mins} min: gated -> ${r}`);
    if (r.startsWith('403')) { console.log(`STEP-UP EXPIRED after ~${mins} min (expect ~10)`); break; }
}
console.log('done');
