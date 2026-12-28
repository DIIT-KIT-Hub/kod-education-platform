// s1 — re-probe a few anonymous endpoints slowly (one every 4s) to dodge the shared address bucket.
const SITE = 'https://cabinet.test';
const sleep = ms => new Promise(r => setTimeout(r, ms));
async function go(m, p, body) {
    const h = {}; let payload = body;
    if (body) { payload = JSON.stringify(body); h['Content-Type'] = 'application/json'; }
    for (let i = 0; i < 6; i++) {
        const r = await fetch(SITE + p, { method: m, headers: h, body: payload, redirect: 'manual' });
        const t = await r.text();
        const ra = r.headers.get('retry-after');
        if (r.status === 429 && ra && Number(ra) <= 30) { await sleep((Number(ra) + 1) * 1000); continue; }
        let code = ''; try { code = JSON.parse(t).code ?? ''; } catch { /* */ }
        console.log(`${m} ${p} -> ${r.status} ${code} ct=${(r.headers.get('content-type') || '').slice(0, 40)} len=${t.length} body=${t.slice(0, 160).replace(/\n/g, ' ')}`);
        return;
    }
    console.log(`${m} ${p} -> still 429`);
}
const list = [
    ['GET', '/api/v1/maintenance/status'],
    ['GET', '/api/v1/maintenance'],
    ['GET', '/api/v1/news-categories'],
    ['GET', '/api/v1/signing/external/info'],
    ['GET', '/o/ORG/api/v1/documents'],
    ['GET', '/o/NOPE/api/v1/documents'],
    ['POST', '/api/v1/live/negotiate', {}],
    ['GET', '/api/v1/auth/login/authenticator'],
    ['GET', '/api/v1/auth/login/passkey'],
    ['GET', '/api/v1/auth/sso/callback'],
];
for (const [m, p, b] of list) { await go(m, p, b); await sleep(4000); }
