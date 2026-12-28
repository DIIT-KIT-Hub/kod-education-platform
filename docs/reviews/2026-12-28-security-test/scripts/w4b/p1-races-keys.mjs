import { as, world, people, probe, line } from './lib.mjs';
const email = people.admin;
const b = await as(email);
const org = b.in('ORG');
try {
    const opts = await probe(org, 'GET', '/api/v1/integrations/api-keys/options');
    line('key options', { status: opts.status, scopes: opts.json?.scopes?.map?.(s => s.code ?? s) ?? opts.json });
    const existing = await probe(org, 'GET', '/api/v1/integrations/api-keys');
    line('existing keys', { status: existing.status, n: existing.json?.length });
    for (const k of existing.json ?? []) await org.delete(`/api/v1/integrations/api-keys/${k.id}`);
    await world.stepUp(email);
    const scopes = (await probe(org, 'GET', '/api/v1/integrations/api-keys/options')).json?.scopes?.map?.(s => s.code ?? s) ?? ['documents.view'];
    const scope = [scopes.find(s => /view/.test(s)) ?? scopes[0]];
    line('using scope', scope);
    for (let i = 0; i < 9; i++) {
        const r = await probe(org, 'POST', '/api/v1/integrations/api-keys', { name: `w4b-key-pre-${i}`, scopes: scope, lifetimeDays: 90 });
        if (r.status >= 300) { line('prefill fail', { i, status: r.status, code: r.code, text: r.text.slice(0, 160) }); throw new Error('stop'); }
    }
    const results = await Promise.all([...Array(20)].map((_, i) =>
        probe(org, 'POST', '/api/v1/integrations/api-keys', { name: `w4b-key-race-${i}`, scopes: scope, lifetimeDays: 90 })));
    const ok = results.filter(r => r.status < 300).length;
    const final = (await probe(org, 'GET', '/api/v1/integrations/api-keys')).json.length;
    line('S5-01 api-keys', { created: ok, refused: 20 - ok, final, limit: 10, held: final <= 10 });
    for (const k of (await probe(org, 'GET', '/api/v1/integrations/api-keys')).json) await org.delete(`/api/v1/integrations/api-keys/${k.id}`);
} catch (e) {
    line('ERROR', { msg: String(e).slice(0, 200), code: e.code, status: e.status });
}
