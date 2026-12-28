// s1 — activation /code behaviour for anonymous unknown addresses (no code is e-mailed for these, so 0 budget spent).
// Confirms: wrong code answers generically; a /code without a matching activation; the per-request shape.
const SITE = 'https://cabinet.test';
const sleep = ms => new Promise(r => setTimeout(r, ms));

async function boot() {
    const jar = new Map();
    const c = await fetch(SITE + '/api/v1/auth/context', { redirect: 'manual' });
    for (const l of c.headers.getSetCookie?.() ?? []) { const [p] = l.split(';'); const i = p.indexOf('='); jar.set(p.slice(0, i).trim(), p.slice(i + 1)); }
    return { jar, token: (await c.json()).antiforgeryToken };
}
async function call(s, method, path, body) {
    const r = await fetch(SITE + path, {
        method, redirect: 'manual',
        headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': s.token, Cookie: [...s.jar].map(([k, v]) => `${k}=${v}`).join('; '), Origin: SITE },
        body: body ? JSON.stringify(body) : undefined,
    });
    for (const l of r.headers.getSetCookie?.() ?? []) { const [p] = l.split(';'); const i = p.indexOf('='); if (p.slice(i + 1)) s.jar.set(p.slice(0, i).trim(), p.slice(i + 1)); }
    const t = await r.text(); let code = ''; try { const j = JSON.parse(t); code = j.code ?? ''; } catch { /* */ }
    return { status: r.status, code, len: t.length, retry: r.headers.get('retry-after'), body: t.slice(0, 150).replace(/\n/g, ' ') };
}
const unknown = () => `nobody-${Math.random().toString(36).slice(2, 10)}@odc.local`;

console.log('==== /code without any activation (fresh session) ====');
{ const s = await boot(); console.log(JSON.stringify(await call(s, 'POST', '/api/v1/auth/activation/code', { code: '000000' }))); }
await sleep(1000);

console.log('\n==== start(unknown) then 6 wrong codes (counts + reservation) ====');
{
    const s = await boot();
    console.log('start:', JSON.stringify(await call(s, 'POST', '/api/v1/auth/activation', { email: unknown() })));
    for (let i = 1; i <= 6; i++) {
        const r = await call(s, 'POST', '/api/v1/auth/activation/code', { code: String(100000 + i) });
        console.log(`code#${i}: ${r.status} ${r.code} retry=${r.retry} body=${r.body}`);
        await sleep(500);
    }
}
await sleep(1000);

console.log('\n==== /password without a verified code (should refuse) ====');
{
    const s = await boot();
    await call(s, 'POST', '/api/v1/auth/activation', { email: unknown() });
    console.log(JSON.stringify(await call(s, 'POST', '/api/v1/auth/activation/password', { password: 'Str0ng-Passw0rd-xyz-123', confirmPassword: 'Str0ng-Passw0rd-xyz-123' })));
}
