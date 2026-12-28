// Clean api-key race: end all engineer keys, prefill 9 active, race 20. DB measures active count (queried externally).
import { as, world, people, probe, line } from './lib.mjs';
const email = people.admin;
const b = await as(email);
const org = b.in('ORG');
// end every listed engineer key (GET includes ended; delete is idempotent-ish)
for (const k of (await probe(org, 'GET', '/api/v1/integrations/api-keys')).json ?? []) {
    await probe(org, 'DELETE', `/api/v1/integrations/api-keys/${k.id}`);
}
await world.stepUp(email);
let pre = 0;
for (let i = 0; i < 9; i++) {
    const r = await probe(org, 'POST', '/api/v1/integrations/api-keys', { name: `w4b-k3-pre-${i}`, scopes: ['documents.view'], lifetimeDays: 90 });
    if (r.status < 300) pre++;
}
const results = await Promise.all([...Array(20)].map((_, i) =>
    probe(org, 'POST', '/api/v1/integrations/api-keys', { name: `w4b-k3-race-${i}`, scopes: ['documents.view'], lifetimeDays: 90 })));
const ok = results.filter(r => r.status < 300).length;
const codes = {};
for (const r of results) codes[r.code ?? r.status] = (codes[r.code ?? r.status] ?? 0) + 1;
line('S5-01 api-keys race', { prefilled: pre, raced: 20, created: ok, codes });
console.log('NOW query DB for engineer active api_keys');
