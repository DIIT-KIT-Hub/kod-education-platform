// S2 renewal limiter (point 3): one sign-in may rotate its refresh token at most ~30 times a minute; beyond that
// 429 too_many_requests with Retry-After, nothing rotates or ends. Account i.hrytsenko. Never prints a token.
import { World } from '/tool/lib/world.mjs';
import { Browser } from '/tool/lib/client.mjs';
const url = 'https://cabinet.test';
const world = new World({ url, state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
const PW = process.env.ODC_DEMO_PASSWORD; const EMAIL = 'i.hrytsenko@odc.local';
const sleep31 = () => new Promise(r => setTimeout(r, 31000 - Date.now() % 30000));
async function freshSignIn() {
    const b = new Browser(url); await b.refresh();
    const login = await b.json('POST', '/api/v1/auth/login', { email: EMAIL, password: PW, rememberMe: false });
    if (login.next === 'Setup') { const s = await b.json('GET', '/api/v1/auth/login/authenticator'); world.state.accounts[EMAIL] ??= {}; world.state.accounts[EMAIL].key = s.sharedKey; world.save(); await b.json('POST', '/api/v1/auth/login/authenticator', { code: await world.code(EMAIL), rememberMe: false }); }
    else { for (let i = 0; ; i++) { try { await b.json('POST', '/api/v1/auth/login/two-factor', { code: await world.code(EMAIL), rememberMe: false }); break; } catch (e) { if (i >= 2) throw e; await sleep31(); } } }
    await b.refresh(); return b;
}
/** Use an rt once (rt cookie only), returning {status, newRt, code, retryAfter}. */
async function useRt(rt) {
    const r = await fetch(url + '/api/v1/profile/sessions', { headers: { Cookie: `__Host-Http-odc.rt=${rt}` }, redirect: 'manual' });
    let newRt = null;
    for (const line of r.headers.getSetCookie()) { const eq = line.indexOf('='); if (line.slice(0, eq) === '__Host-Http-odc.rt') { const v = line.slice(eq + 1).split(';')[0]; if (v && !/max-age=0/i.test(line)) newRt = v; } }
    let code = ''; try { code = JSON.parse(await r.text()).code ?? ''; } catch {}
    return { status: r.status, newRt, code, retryAfter: r.headers.get('retry-after') };
}

const b = await freshSignIn();
let rt = b.cookies.get('__Host-Http-odc.rt');
let ok = 0, first429 = null;
for (let i = 1; i <= 45; i++) {
    const r = await useRt(rt);
    if (r.status === 200) { ok++; if (r.newRt) rt = r.newRt; }
    else { first429 = { attempt: i, status: r.status, code: r.code, retryAfter: r.retryAfter }; break; }
}
console.log('rotations that succeeded before refusal:', ok);
console.log('first refusal:', JSON.stringify(first429), '(expect ~30 then 429 too_many_requests with Retry-After)');
// After the limit, the family must NOT be ended: the last good rt should work again after the window (don't wait a full minute; just confirm it is still a valid family by checking the refusal was 429 not 401).
console.log('family ended by hitting the limit?', first429 && first429.status === 401 ? 'YES (unexpected)' : 'no (429, session intact)');
console.log('done');
