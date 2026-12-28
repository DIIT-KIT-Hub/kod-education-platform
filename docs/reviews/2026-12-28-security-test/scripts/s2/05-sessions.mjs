// S2 session lifecycle. Uses i.hrytsenko only. Always restores the password to the demo password.
// Never prints a token/password. Two independent sign-ins of one account = two families.
import { World } from '/tool/lib/world.mjs';
import { Browser } from '/tool/lib/client.mjs';

const url = 'https://cabinet.test';
const world = new World({ url, state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
const PW = process.env.ODC_DEMO_PASSWORD;
const EMAIL = 'i.hrytsenko@odc.local';

async function freshSignIn() {
    const b = new Browser(url); await b.refresh();
    const login = await b.json('POST', '/api/v1/auth/login', { email: EMAIL, password: PW, rememberMe: false });
    if (login.next === 'Setup') { const s = await b.json('GET', '/api/v1/auth/login/authenticator'); world.state.accounts[EMAIL] ??= {}; world.state.accounts[EMAIL].key = s.sharedKey; world.save(); await b.json('POST', '/api/v1/auth/login/authenticator', { code: await world.code(EMAIL), rememberMe: false }); }
    else { for (let i = 0; ; i++) { try { await b.json('POST', '/api/v1/auth/login/two-factor', { code: await world.code(EMAIL), rememberMe: false }); break; } catch (e) { if (i >= 2) throw e; await sleep31(); } } }
    await b.refresh(); return b;
}
const sleep31 = () => new Promise(r => setTimeout(r, 31000 - Date.now() % 30000));
async function stepUp(b) { await b.json('POST', '/api/v1/auth/step-up', { code: await world.code(EMAIL) }); }
/** GET sessions as an oracle: 200 = still signed in, 401 = ended. */
async function alive(b) { const r = await b.once('GET', '/api/v1/profile/sessions'); return r.status; }

// --- Password change ends other sessions, keeps this one; then restore the password. ---
const A1 = await freshSignIn();
await sleep31();
const A2 = await freshSignIn();
console.log('two sign-ins: A1', await alive(A1), 'A2', await alive(A2));
await stepUp(A1);
let restored = false;
try {
    const NEWPW = 'S2-Temp-' + Math.random().toString(36).slice(2) + '-Xq9';
    const ch = await A1.once('POST', '/api/v1/auth/password', { currentPassword: PW, newPassword: NEWPW });
    console.log('A1 change password ->', ch.status, '(expect 204)');
    await new Promise(r => setTimeout(r, 300));
    console.log('after change: A1', await alive(A1), '(expect 200, continued) A2', await alive(A2), '(expect 401, ended)');
    // restore
    await stepUp(A1);
    const back = await A1.once('POST', '/api/v1/auth/password', { currentPassword: NEWPW, newPassword: PW });
    console.log('A1 restore password ->', back.status, '(expect 204)');
    restored = back.status === 204;
} finally {
    // Verify a fresh sign-in with the demo password works again.
    const v = new Browser(url); await v.refresh();
    const vr = await v.json('POST', '/api/v1/auth/login', { email: EMAIL, password: PW, rememberMe: false }).then(x => x.next).catch(e => 'FAIL:' + e.message);
    console.log('RESTORE CHECK: sign-in with demo password ->', vr, restored ? '' : '(!! restore flag false — investigate)');
}

// --- Revoked-session read window: end A2 again via a new A2b and sign-out-everywhere from A1b. ---
const B1 = await freshSignIn();
await sleep31();
const B2 = await freshSignIn();
await stepUp(B1).catch(() => {});
const so = await B1.once('POST', '/api/v1/auth/sign-out-everywhere');
console.log('sign-out-everywhere ->', so.status);
// Immediately: a CHANGING request on B2 must be refused at once; a READ may linger up to ~5s.
const chg = await B2.once('PUT', '/api/v1/auth/session/activity', { secondsAgo: 0 });
console.log('B2 changing request right after revoke ->', chg.status, '(expect 401 at once)');
const t0 = Date.now(); let flip = null;
for (let i = 0; i < 16; i++) { const s = await alive(B2); if (s === 401) { flip = Date.now() - t0; break; } await new Promise(r => setTimeout(r, 500)); }
console.log('B2 read flipped to 401 after ~', flip, 'ms (documented <=5s cache)');
console.log('B1 still alive ->', await alive(B1), '(expect 200)');

// --- Sessions list + ending another + current/other guards. ---
const C1 = await freshSignIn();
await sleep31();
const C2 = await freshSignIn();
const list = await C1.json('GET', '/api/v1/profile/sessions');
console.log('C1 sessions list count:', Array.isArray(list) ? list.length : JSON.stringify(list).slice(0, 80), 'fields:', Array.isArray(list) && list[0] ? Object.keys(list[0]).join(',') : '');
await stepUp(C1);
// Find the OTHER session id (not C1's current). The list marks the current one; try each delete.
const ids = Array.isArray(list) ? list.map(s => s.id) : [];
for (const id of ids) {
    const r = await C1.once('DELETE', `/api/v1/profile/sessions/${id}`);
    const j = await r.json().catch(() => ({}));
    console.log(`  DELETE session ${String(id).slice(0, 8)}.. -> ${r.status} ${j.code ?? ''}`);
}
console.log('after deletes: C2', await alive(C2), '(ended if it was the other) C1', await alive(C1));
const bogus = await C1.once('DELETE', '/api/v1/profile/sessions/00000000-0000-0000-0000-000000000000');
console.log("DELETE a non-existent session id ->", bogus.status, '(expect 404)');
console.log('done');
