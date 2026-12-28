// s1 — activation enumeration (anonymous). POST /api/v1/auth/activation {email} should answer alike for every
// account state (only an active account awaiting activation actually gets a code e-mailed). Budget: <=1 real code.
const SITE = 'https://cabinet.test';
const sleep = ms => new Promise(r => setTimeout(r, ms));

async function start(email) {
    const jar = new Map();
    // bootstrap af
    const c = await fetch(SITE + '/api/v1/auth/context', { redirect: 'manual' });
    for (const l of c.headers.getSetCookie?.() ?? []) { const [p] = l.split(';'); const i = p.indexOf('='); jar.set(p.slice(0, i).trim(), p.slice(i + 1)); }
    const token = (await c.json()).antiforgeryToken;
    const t0 = process.hrtime.bigint();
    const r = await fetch(SITE + '/api/v1/auth/activation', {
        method: 'POST', redirect: 'manual',
        headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': token, Cookie: [...jar].map(([k, v]) => `${k}=${v}`).join('; '), Origin: SITE },
        body: JSON.stringify({ email }),
    });
    const text = await r.text();
    const ms = Number(process.hrtime.bigint() - t0) / 1e6;
    const setc = (r.headers.getSetCookie?.() ?? []).map(s => s.split('=')[0]).join(',');
    let code = ''; try { const j = JSON.parse(text); code = j.code ?? ''; } catch { /* */ }
    return { status: r.status, code, ms, len: text.length, retry: r.headers.get('retry-after'), setCookie: setc, body: text.slice(0, 140).replace(/\n/g, ' ') };
}

const unknown = () => `nobody-${Math.random().toString(36).slice(2, 10)}@odc.local`;
const targets = [
    ['unknown', unknown()],
    ['knownActive', 'a.fedorenko@odc.local'],
    ['blocked', 'h.romanenko@odc.local'],
    ['awaitsActivation', 'h.didenko@odc.local'],  // the only one that should e-mail a code (consumes 1)
];

console.log('==== ACTIVATION START IDENTITY (status/len/timing/cookie must match across states) ====');
for (const [name, addr] of targets) {
    const r = await start(addr);
    console.log(`${name.padEnd(18)} -> ${r.status} ${r.code} len=${r.len} ms=${r.ms.toFixed(0)} retry=${r.retry} set=${r.setCookie} body=${r.body}`);
    await sleep(2000);
}
console.log('\nNote: h.didenko should have an .eml now; S1 reads it separately (code not printed).');
