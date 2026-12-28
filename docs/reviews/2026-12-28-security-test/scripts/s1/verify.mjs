// s1 — verification-by-code: mint a code as b.karpenko on a signed doc, attack the anonymous page, then revoke.
// Cleans up (revokes the code). Never prints the code in full (only its length + first4).
import { World } from '/tool/lib/world.mjs';

const world = new World({ url: 'https://cabinet.test', state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
const me = 'b.karpenko@odc.local';
const b = await world.as(me);
await b.refresh();
const ctx = b.context;
console.log('b.karpenko: user=%s orgs=%j perms(sample)=%j', !!ctx.user, (ctx.organizations || []).map(o => o.code), (ctx.user?.permissions || []).slice(0, 8));

const SITE = 'https://cabinet.test';
async function anon(path, extraHeaders = {}) {
    const r = await fetch(SITE + path, { headers: extraHeaders, redirect: 'manual' });
    const t = await r.text(); let code = ''; try { code = JSON.parse(t).code ?? ''; } catch { /* */ }
    return { status: r.status, code, cc: r.headers.get('cache-control'), ct: (r.headers.get('content-type') || '').slice(0, 30), len: t.length, body: t.slice(0, 220).replace(/\n/g, ' ') };
}
const mask = s => s ? `len=${s.length} first4=${s.slice(0, 4)}` : '(none)';

// Find a signed document b.karpenko can see, across their orgs.
let found = null;
for (const org of (ctx.organizations || [{ code: 'ORG' }])) {
    const there = b.in(org.code);
    let items = [];
    try { for (let p = 1; p <= 3; p++) { const l = await there.get(`/api/v1/documents?Page=${p}&PageSize=100`); const r = l.items ?? l ?? []; items.push(...r); if (r.length < 100) break; } } catch (e) { console.log(`list ${org.code}: ${e.message}`); continue; }
    const statuses = [...new Set(items.map(d => d.status))];
    const signed = items.filter(d => (d.signedCount ?? 0) > 0);
    console.log(`org ${org.code}: ${items.length} docs, signedCount>0=${signed.length}, statuses=${statuses}`);
    if (signed.length && !found) found = { org: org.code, doc: signed[0], there };
}
if (!found) { console.log('NO signed document visible to b.karpenko — verification-code minting skipped.'); process.exit(0); }

console.log('using doc %s (%s) in %s status=%s', found.doc.id, found.doc.number, found.org, found.doc.status);
let created;
try {
    created = await found.there.post(`/api/v1/documents/${found.doc.id}/verification-code`, {});
} catch (e) {
    console.log('create verification-code FAILED: ' + e.message); process.exit(0);
}
const code = created.code || created.verificationCode || created.value;
console.log('created code: %s (full object keys: %j)', mask(code), Object.keys(created));

if (code) {
    console.log('\n-- anonymous VALID code --', JSON.stringify(await anon('/api/v1/verification/' + encodeURIComponent(code))));
    console.log('-- VALID via /o/ORG prefix --', JSON.stringify(await anon(`/o/${found.org}/api/v1/verification/` + encodeURIComponent(code))));
    console.log('-- case variant (lower) --', JSON.stringify(await anon('/api/v1/verification/' + encodeURIComponent(code.toLowerCase()))));
}
console.log('-- garbage --', JSON.stringify(await anon('/api/v1/verification/ZZZZ-ZZZZ-ZZZZ-ZZZZ')));
console.log('-- unknown org form --', JSON.stringify(await anon('/api/v1/verification/NOPE-1234-5678-9012')));
console.log('-- path trick .. --', JSON.stringify(await anon('/api/v1/verification/..%2f..%2fprofile')));

// revoke and re-check
if (code) {
    try { await found.there.delete(`/api/v1/documents/${found.doc.id}/verification-code`); console.log('revoked OK'); } catch (e) { console.log('revoke failed: ' + e.message); }
    console.log('-- anonymous REVOKED code --', JSON.stringify(await anon('/api/v1/verification/' + encodeURIComponent(code))));
}
