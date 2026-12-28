// S2 password sign-in semantics (generic errors, normalization, long/odd passwords, dummy-hash timing)
// and weak/breached password rejection on an own password change (rejections only — nothing committed).
// Never prints a password. Wrong-password probes avoid locking accounts (<=1 bad attempt per account).
import { World } from '/tool/lib/world.mjs';
import { Browser } from '/tool/lib/client.mjs';

const url = 'https://cabinet.test';
const world = new World({ url, state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
const PW = process.env.ODC_DEMO_PASSWORD;

/** POST /login with a proper antiforgery token; returns {status, code, next, ms}. */
async function login(email, password) {
    const b = new Browser(url); await b.refresh();
    const t0 = performance.now();
    const r = await b.once('POST', '/api/v1/auth/login', { email, password, rememberMe: false });
    const ms = performance.now() - t0;
    const txt = await r.text(); let j = null; try { j = JSON.parse(txt); } catch {}
    return { status: r.status, code: j?.code ?? '', next: j?.next ?? '', ms: Math.round(ms) };
}

console.log('--- generic errors (code+message must not distinguish the cases) ---');
console.log('unknown account      ->', JSON.stringify(await login('no-such-xyz@odc.local', 'whatever-wrong-pw')));
console.log('blocked account      ->', JSON.stringify(await login('h.romanenko@odc.local', 'whatever-wrong-pw')));
console.log('awaits activation    ->', JSON.stringify(await login('p.marchenko@odc.local', 'whatever-wrong-pw')));
console.log('known, WRONG password->', JSON.stringify(await login('a.kushnir@odc.local', 'definitely-the-wrong-password-1')));

console.log('--- address normalization (same account, different spellings; correct password) ---');
console.log('exact                ->', JSON.stringify(await login('a.mishchenko@odc.local', PW)));
console.log('UPPERCASE            ->', JSON.stringify(await login('A.MISHCHENKO@ODC.LOCAL', PW)));
console.log('Mixed + lead/trail ws->', JSON.stringify(await login('  A.Mishchenko@Odc.Local  ', PW)));
console.log('trailing dot domain  ->', JSON.stringify(await login('a.mishchenko@odc.local.', PW)));

console.log('--- odd passwords on sign-in (must be generic, never 500) ---');
console.log('200-char wrong pw    ->', JSON.stringify(await login('a.radchenko@odc.local', 'x'.repeat(200))));
console.log('unicode/NFC wrong pw ->', JSON.stringify(await login('a.radchenko@odc.local', 'café\u0301-wrong')));
console.log('empty password       ->', JSON.stringify(await login('a.radchenko@odc.local', '')));

console.log('--- dummy-hash timing (unknown vs known-wrong should be comparable) ---');
const uk = []; const kn = [];
for (let i = 0; i < 4; i++) { uk.push((await login(`ghost-${i}-zzz@odc.local`, 'wrong-pw-sample')).ms); }
console.log('unknown-account ms samples:', uk.join(','), 'median~', uk.sort((a, b) => a - b)[2]);
console.log('(known-wrong avoided to not lock a.kushnir further; one sample above:', '≈ see "known, WRONG password" ms)');

console.log('--- weak/breached rejection on own password change (step-up; rejections only) ---');
const b = await world.as('a.kushnir@odc.local');
await world.stepUp('a.kushnir@odc.local', b).catch(e => console.log('stepUp note:', e.message));
/** Try to change to a candidate new password; expect rejection, nothing committed. */
async function tryChange(label, newPassword) {
    const r = await b.once('POST', '/api/v1/auth/password', { currentPassword: PW, newPassword });
    const txt = await r.text(); let j = null; try { j = JSON.parse(txt); } catch {}
    console.log(`  ${label.padEnd(22)} -> ${r.status} ${j?.code ?? ''} ${(j?.errors ? JSON.stringify(j.errors).slice(0, 80) : '')}`);
}
await tryChange('too short (11)', 'Short1!pwAb');
await tryChange('too long (129)', 'A1!' + 'a'.repeat(126));
await tryChange('breached common', 'passwordpassword');
await tryChange('guessable runs', 'aaaaaaaaaaaa');
await tryChange('all digits', '123456789012');
console.log('done (if any change above returned 2xx, the password WAS changed — check and report)');
