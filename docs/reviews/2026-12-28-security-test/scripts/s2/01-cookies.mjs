// S2 token-cookie attacks. Never prints a cookie value. Uses two stream accounts.
// Oracle for "is this request authenticated as somebody" is /api/v1/profile/sessions (401 when anonymous)
// and /api/v1/auth/context's user.email (null when anonymous).
import { World } from '/tool/lib/world.mjs';
import { Browser } from '/tool/lib/client.mjs';

const url = 'https://cabinet.test';
const world = new World({ url, state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });

async function freshSignIn(email) {
    const b = new Browser(url);
    await b.refresh();
    const login = await b.json('POST', '/api/v1/auth/login', { email, password: process.env.ODC_DEMO_PASSWORD, rememberMe: false });
    if (login.next === 'Setup') {
        const setup = await b.json('GET', '/api/v1/auth/login/authenticator');
        world.state.accounts[email] ??= {}; world.state.accounts[email].key = setup.sharedKey; world.save();
        await b.json('POST', '/api/v1/auth/login/authenticator', { code: await world.code(email), rememberMe: false });
    } else {
        for (let i = 0; ; i++) {
            try { await b.json('POST', '/api/v1/auth/login/two-factor', { code: await world.code(email), rememberMe: false }); break; }
            catch (e) { if (i >= 2) throw e; await new Promise(r => setTimeout(r, 31000 - Date.now() % 30000)); }
        }
    }
    await b.refresh();
    return b;
}

/** A raw request with an explicit cookie map; returns status, code, and who (from context) if any. */
async function probe(cookies, method, path, token, body) {
    const headers = { Origin: url, Cookie: [...cookies].map(([n, v]) => `${n}=${v}`).join('; ') };
    if (method !== 'GET' && token) headers['X-CSRF-TOKEN'] = token;
    if (body !== undefined) headers['Content-Type'] = 'application/json';
    const r = await fetch(url + path, { method, headers, body: body !== undefined ? JSON.stringify(body) : undefined, redirect: 'manual' });
    const t = await r.text(); let code = ''; try { code = JSON.parse(t).code ?? ''; } catch {}
    return { status: r.status, code };
}
async function whoAmI(cookies) {
    const r = await fetch(url + '/api/v1/auth/context', { headers: { Cookie: [...cookies].map(([n, v]) => `${n}=${v}`).join('; ') } });
    const j = await r.json().catch(() => null);
    return j?.user?.email ?? '(anonymous)';
}

const A = await freshSignIn('a.kushnir@odc.local');
console.log('A =', A.context.user.email);
const jar = () => new Map(A.cookies);
const SESS = '/api/v1/profile/sessions';

{ const c = jar(); c.delete('__Host-Http-odc.rt'); const at = c.get('__Host-Http-odc.at'); c.set('__Host-Http-odc.at', at.slice(0, -3) + (at.at(-3) === 'A' ? 'B' : 'A') + at.slice(-2));
  console.log('A) tampered at, no rt   ->', JSON.stringify(await probe(c, 'GET', SESS)), 'who:', await whoAmI(c)); }
{ const c = jar(); c.delete('__Host-Http-odc.rt'); c.set('__Host-Http-odc.at', c.get('__Host-Http-odc.at').slice(0, 40));
  console.log('B) truncated at, no rt  ->', JSON.stringify(await probe(c, 'GET', SESS)), 'who:', await whoAmI(c)); }
{ const c = jar(); c.set('__Host-Http-odc.at', c.get('__Host-Http-odc.rt')); c.delete('__Host-Http-odc.rt');
  console.log('C) rt-bytes-as-at,no rt ->', JSON.stringify(await probe(c, 'GET', SESS)), 'who:', await whoAmI(c)); }

const Bacc = await freshSignIn('a.mishchenko@odc.local');
console.log('B =', Bacc.context.user.email);
{ const c = new Map(A.cookies); c.set('__Host-Http-odc.at', Bacc.cookies.get('__Host-Http-odc.at')); c.delete('__Host-Http-odc.rt');
  console.log("D) B's at in A's jar    ->", JSON.stringify(await probe(c, 'GET', SESS)), 'who:', await whoAmI(c), '(own valid token, expected B)'); }
// E) B's session cookies + A's antiforgery header on a real state change with a valid body.
{ const c = new Map(Bacc.cookies);
  console.log("E) B session + A csrf   ->", JSON.stringify(await probe(c, 'PUT', '/api/v1/auth/session/activity', A.context.antiforgeryToken, { secondsAgo: 0 })), '(expect 400 antiforgery)');
  console.log("E') B session + B csrf  ->", JSON.stringify(await probe(c, 'PUT', '/api/v1/auth/session/activity', Bacc.context.antiforgeryToken, { secondsAgo: 0 })), '(expect 204)'); }
// F) replay after sign-out.
{ const captured = new Map(A.cookies);
  await A.json('POST', '/api/v1/auth/logout');
  console.log('F1) signed out, replay at+rt ->', JSON.stringify(await probe(captured, 'GET', SESS)), 'who:', await whoAmI(captured));
  const c2 = new Map(captured); c2.delete('__Host-Http-odc.at');
  console.log('F2) signed out, replay rt-only ->', JSON.stringify(await probe(c2, 'GET', SESS)), 'who:', await whoAmI(c2)); }
console.log('done');
