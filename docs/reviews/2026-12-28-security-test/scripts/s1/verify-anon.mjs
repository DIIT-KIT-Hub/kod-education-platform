// s1 — anonymous /api/v1/verification/{code} behaviour without a valid code (minting needs a real QES signature,
// absent in demo data). Confirms: garbage/unknown-org/revoked-shaped all answer the same 404; headers/caching; path tricks.
const SITE = 'https://cabinet.test';
const sleep = ms => new Promise(r => setTimeout(r, ms));
async function anon(path, headers = {}) {
    const r = await fetch(SITE + path, { headers, redirect: 'manual' });
    const t = await r.text(); let code = ''; try { code = JSON.parse(t).code ?? ''; } catch { /* */ }
    return { status: r.status, code, cc: r.headers.get('cache-control'), ct: (r.headers.get('content-type') || '').slice(0, 30), retry: r.headers.get('retry-after'), len: t.length, body: t.slice(0, 160).replace(/\n/g, ' ') };
}
const cases = [
    ['valid-looking (ORG- 160bit base32)', '/api/v1/verification/ORG-ABCDEFGH-JKMNPQRS-TVWXYZ23-456789AB'],
    ['unknown org prefix', '/api/v1/verification/NOPE-ABCDEFGH-JKMNPQRS'],
    ['short garbage', '/api/v1/verification/ZZZZ'],
    ['empty-ish', '/api/v1/verification/-'],
    ['lowercase', '/api/v1/verification/org-abcdefgh-jkmnpqrs'],
    ['with query', '/api/v1/verification/ORG-ABCDEFGH?x=1'],
    ['via /o/ORG prefix', '/o/ORG/api/v1/verification/ORG-ABCDEFGH-JKMNPQRS'],
    ['via /o/NOPE prefix', '/o/NOPE/api/v1/verification/ORG-ABCDEFGH-JKMNPQRS'],
    ['path dot-dot', '/api/v1/verification/..%2f..%2fprofile'],
    ['slash in code', '/api/v1/verification/ORG%2fABCD'],
    ['public /verify page (SPA)', '/verify/ORG-ABCDEFGH-JKMNPQRS'],
];
for (const [name, p] of cases) { console.log(`${name.padEnd(36)} -> ${JSON.stringify(await anon(p))}`); await sleep(600); }
// Referer echo check: does an error reflect the code anywhere?
const r = await anon('/api/v1/verification/SECRETCODE-TEST-1234');
console.log('\nreflect-check body contains code? ', r.body.includes('SECRETCODE'));
