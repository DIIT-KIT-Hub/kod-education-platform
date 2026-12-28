// s1 — cookies a visitor can obtain (attributes) and CSRF / cross-origin on state-changing + WithoutAntiforgery endpoints.
const SITE = 'https://cabinet.test';
const sleep = ms => new Promise(r => setTimeout(r, ms));

async function boot() {
    const jar = new Map(); const raw = [];
    const c = await fetch(SITE + '/api/v1/auth/context', { redirect: 'manual' });
    for (const l of c.headers.getSetCookie?.() ?? []) { raw.push(l); const [p] = l.split(';'); const i = p.indexOf('='); jar.set(p.slice(0, i).trim(), p.slice(i + 1)); }
    return { jar, raw, token: (await c.json()).antiforgeryToken };
}
function attrs(setCookieLines) {
    return setCookieLines.map(l => {
        const name = l.split('=')[0];
        const flags = ['Secure', 'HttpOnly'].filter(f => new RegExp(f, 'i').test(l));
        const ss = l.match(/SameSite=(\w+)/i)?.[1] ?? '(none)';
        const path = l.match(/Path=([^;]+)/i)?.[1] ?? '';
        const maxage = l.match(/Max-Age=([^;]+)/i)?.[1] ?? l.match(/Expires=([^;]+)/i)?.[1] ?? 'session';
        return `${name} [SameSite=${ss} ${flags.join('+')} Path=${path} exp=${maxage}]`;
    });
}
async function call(s, method, path, body, hdr = {}) {
    const r = await fetch(SITE + path, {
        method, redirect: 'manual',
        headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': s.token, Cookie: [...s.jar].map(([k, v]) => `${k}=${v}`).join('; '), Origin: SITE, ...hdr },
        body: body ? JSON.stringify(body) : undefined,
    });
    const set = r.headers.getSetCookie?.() ?? [];
    const t = await r.text(); let code = ''; try { code = JSON.parse(t).code ?? ''; } catch { /* */ }
    return { status: r.status, code, set, len: t.length };
}

console.log('==== COOKIES A VISITOR GETS (attributes) ====');
const s = await boot();
console.log('from /auth/context:', attrs(s.raw));
console.log('language (anon POST):', attrs((await call(s, 'POST', '/api/v1/auth/language', { language: 'en' })).set));
console.log('activation start:', attrs((await call(s, 'POST', '/api/v1/auth/activation', { email: `nobody-${Math.random().toString(36).slice(2, 8)}@odc.local` })).set));
const pk = await call(s, 'POST', '/api/v1/auth/login/passkey/options', {});
console.log('passkey options -> status', pk.status, 'cookies:', attrs(pk.set));
const sso = await call(s, 'POST', '/api/v1/auth/sso/start', { provider: 'any' });
console.log('sso start -> status', sso.status, sso.code, 'cookies:', attrs(sso.set));

console.log('\n==== CSRF: state-changing WITHOUT token ====');
async function noToken(method, path, body) {
    const r = await fetch(SITE + path, { method, redirect: 'manual', headers: { 'Content-Type': 'application/json', Cookie: [...s.jar].map(([k, v]) => `${k}=${v}`).join('; ') }, body: body ? JSON.stringify(body) : undefined });
    const t = await r.text(); let code = ''; try { code = JSON.parse(t).code ?? ''; } catch { /* */ }
    return `${method} ${path} -> ${r.status} ${code}`;
}
console.log(await noToken('POST', '/api/v1/auth/login', { email: 'a@b.c', password: 'x', rememberMe: false }));
console.log(await noToken('POST', '/api/v1/auth/language', { language: 'en' }));
console.log(await noToken('POST', '/api/v1/auth/activation', { email: 'a@b.c' }));
console.log(await noToken('PUT', '/api/v1/profile', { }));

console.log('\n==== CSRF: with token but FOREIGN Origin/Referer ====');
console.log('login foreign-origin:', JSON.stringify(await call(s, 'POST', '/api/v1/auth/login', { email: 'a@b.c', password: 'x', rememberMe: false }, { Origin: 'https://evil.test', Referer: 'https://evil.test/' })));

console.log('\n==== WithoutAntiforgery endpoints — reject without their own secret ====');
console.log('unsubscribe no-token bad-token:', await noToken('POST', '/api/v1/notifications/unsubscribe', { token: 'x' }));
console.log('session binding no-proof:', await noToken('POST', '/api/v1/auth/session/binding', { }));
console.log('session renewal no-proof:', await noToken('POST', '/api/v1/auth/session/renewal', { }));
console.log('csp-report no-token:', await noToken('POST', '/csp-reports', { 'csp-report': {} }));

console.log('\n==== token of ANOTHER session refused ====');
const s2 = await boot();
const r = await fetch(SITE + '/api/v1/auth/language', { method: 'POST', redirect: 'manual', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': s2.token, Cookie: [...s.jar].map(([k, v]) => `${k}=${v}`).join('; '), Origin: SITE }, body: JSON.stringify({ language: 'en' }) });
console.log('mismatched token+cookie -> ' + r.status + ' ' + ((await r.text()).match(/"code":"(\w+)"/)?.[1] ?? ''));
