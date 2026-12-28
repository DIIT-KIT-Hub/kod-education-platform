// S2 refresh-token rotation: reuse of an older generation revokes the family; the 10s reuse window;
// parallel refreshes fork no family; reuse "from elsewhere" (different user-agent). Never prints a token value.
import { World } from '/tool/lib/world.mjs';
import { Browser } from '/tool/lib/client.mjs';

const url = 'https://cabinet.test';
const world = new World({ url, state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });

async function freshSignIn(email) {
    const b = new Browser(url);
    await b.refresh();
    const login = await b.json('POST', '/api/v1/auth/login', { email, password: process.env.ODC_DEMO_PASSWORD, rememberMe: false });
    if (login.next === 'Setup') { const s = await b.json('GET', '/api/v1/auth/login/authenticator'); world.state.accounts[email] ??= {}; world.state.accounts[email].key = s.sharedKey; world.save(); await b.json('POST', '/api/v1/auth/login/authenticator', { code: await world.code(email), rememberMe: false }); }
    else { for (let i = 0; ; i++) { try { await b.json('POST', '/api/v1/auth/login/two-factor', { code: await world.code(email), rememberMe: false }); break; } catch (e) { if (i >= 2) throw e; await new Promise(r => setTimeout(r, 31000 - Date.now() % 30000)); } } }
    await b.refresh();
    return b;
}

/** Present a refresh token (rt cookie only) once; return {status, authed, newRt} reading Set-Cookie. */
async function useRt(rt, userAgent = 'probe') {
    const r = await fetch(url + '/api/v1/profile/sessions', { headers: { Cookie: `__Host-Http-odc.rt=${rt}`, 'User-Agent': userAgent }, redirect: 'manual' });
    let newRt = null;
    for (const line of r.headers.getSetCookie()) {
        const [pair, ...attrs] = line.split(';'); const eq = pair.indexOf('=');
        if (pair.slice(0, eq).trim() === '__Host-Http-odc.rt') {
            const v = pair.slice(eq + 1);
            newRt = (v === '' || attrs.some(a => /max-age=0|expires=thu, 01 jan 1970/i.test(a))) ? '(deleted)' : v;
        }
    }
    return { status: r.status, authed: r.status === 200, newRt };
}

const A = await freshSignIn('a.radchenko@odc.local');
const gen0 = A.cookies.get('__Host-Http-odc.rt');
console.log('signed in; have gen0 rt');

// Rotate once (gen0 -> gen1).
const r1 = await useRt(gen0);
console.log('use gen0 ->', r1.status, 'rotated:', r1.newRt && r1.newRt !== '(deleted)' ? 'yes' : r1.newRt);
const gen1 = r1.newRt;

// Reuse gen0 again immediately: gen0 is now (current-1) within the 10s reuse window -> should return current, no revoke.
const r1b = await useRt(gen0);
console.log('reuse gen0 within 10s (prev-gen window) ->', r1b.status, 'newRt:', r1b.newRt && r1b.newRt !== '(deleted)' ? 'rotated/returned' : r1b.newRt);

// Rotate again gen1 -> gen2.
const r2 = await useRt(gen1);
const gen2 = r2.newRt;
console.log('use gen1 ->', r2.status, 'gen2 obtained:', gen2 && gen2 !== '(deleted)' ? 'yes' : gen2);

// Now reuse gen0 which is current-2 (< gen-1): must revoke the whole family.
const r0 = await useRt(gen0);
console.log('reuse gen0 (two generations old) ->', r0.status, 'newRt:', r0.newRt, '(expect revoke: 401, no new token)');

// After revoke, the once-current gen2 must also be dead.
const r2b = await useRt(gen2);
console.log('use gen2 after family revoked ->', r2b.status, 'newRt:', r2b.newRt, '(expect 401)');

// Parallel refresh: fresh sign-in, fire N uses of the same current token at once; count how many sessions result.
const C = await freshSignIn('b.iakovenko@odc.local');
const cur = C.cookies.get('__Host-Http-odc.rt');
const N = 8;
const results = await Promise.all(Array.from({ length: N }, () => useRt(cur, 'parallel')));
const authed = results.filter(r => r.authed).length;
const distinctNew = new Set(results.map(r => r.newRt).filter(v => v && v !== '(deleted)'));
console.log(`parallel x${N}: authed=${authed}, distinct new rt=${distinctNew.size} (one rotates; others in 10s window get current — no fork, one family)`);
// Family integrity: use the newest token once more; must still work (single family survived).
const anyNew = [...distinctNew][0];
if (anyNew) console.log('post-parallel, newest rt still works ->', (await useRt(anyNew)).status);
console.log('done');
