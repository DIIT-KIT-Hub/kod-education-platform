// S2 revoked-session read window: after sign-out-everywhere, a changing request on the revoked session is refused
// at once, while a read may linger up to ~5s (documented SignInStandings cache). Account i.humeniuk.
import { World } from '/tool/lib/world.mjs';
import { Browser } from '/tool/lib/client.mjs';
const url = 'https://cabinet.test';
const world = new World({ url, state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
const PW = process.env.ODC_DEMO_PASSWORD; const EMAIL = 'i.humeniuk@odc.local';
const sleep31 = () => new Promise(r => setTimeout(r, 31000 - Date.now() % 30000));
async function freshSignIn() {
    const b = new Browser(url); await b.refresh();
    const login = await b.json('POST', '/api/v1/auth/login', { email: EMAIL, password: PW, rememberMe: false });
    if (login.next === 'Setup') { const s = await b.json('GET', '/api/v1/auth/login/authenticator'); world.state.accounts[EMAIL] ??= {}; world.state.accounts[EMAIL].key = s.sharedKey; world.save(); await b.json('POST', '/api/v1/auth/login/authenticator', { code: await world.code(EMAIL), rememberMe: false }); }
    else { for (let i = 0; ; i++) { try { await b.json('POST', '/api/v1/auth/login/two-factor', { code: await world.code(EMAIL), rememberMe: false }); break; } catch (e) { if (i >= 2) throw e; await sleep31(); } } }
    await b.refresh(); return b;
}
const alive = async b => (await b.once('GET', '/api/v1/profile/sessions')).status;
const B1 = await freshSignIn(); await sleep31(); const B2 = await freshSignIn();
console.log('B1', await alive(B1), 'B2', await alive(B2));
const so = await B1.once('POST', '/api/v1/profile/sign-out-everywhere');
console.log('sign-out-everywhere ->', so.status);
const chg = await B2.once('PUT', '/api/v1/auth/session/activity', { secondsAgo: 0 });
console.log('B2 CHANGING request right after revoke ->', chg.status, '(expect 401 at once)');
const t0 = Date.now(); let flip = null;
for (let i = 0; i < 16; i++) { const s = await alive(B2); if (s === 401) { flip = Date.now() - t0; break; } await new Promise(r => setTimeout(r, 400)); }
console.log('B2 READ flipped to 401 after ~', flip, 'ms (documented <=5s cache)');
console.log('B1 still alive ->', await alive(B1), '(expect 200)');
console.log('done');
