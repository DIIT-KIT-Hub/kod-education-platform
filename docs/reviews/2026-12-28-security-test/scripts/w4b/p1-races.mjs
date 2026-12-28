// S5-01: parallel requests must never pass an "at most N" limit. Webhooks (10/org) and API keys (10/person).
import { as, world, people, probe, line, sleep } from './lib.mjs';

const email = people.admin; // engineer: integrations.manage + integrations.use in ORG
const b = await as(email);
const org = b.in('ORG');

async function raceWebhooks() {
    // clear
    const existing = await org.get('/api/v1/integrations/webhooks');
    for (const w of existing ?? []) await org.delete(`/api/v1/integrations/webhooks/${w.id}`);
    await world.stepUp(email); // one confirmation covers the window
    // pre-fill to 9 of 10
    for (let i = 0; i < 9; i++) {
        const r = await probe(org, 'POST', '/api/v1/integrations/webhooks', { name: `w4b-pre-${i}`, url: `https://partner${i}.example.com/hook`, events: ['document.signed'], isActive: false });
        if (r.status !== 200 && r.status !== 201) { line('prefill webhook fail', { i, status: r.status, code: r.code }); return; }
    }
    // race 20 creations at once
    const results = await Promise.all([...Array(20)].map((_, i) =>
        probe(org, 'POST', '/api/v1/integrations/webhooks', { name: `w4b-race-${i}`, url: `https://race${i}.example.com/hook`, events: ['document.signed'], isActive: false })));
    const ok = results.filter(r => r.status === 200 || r.status === 201).length;
    const refused = results.filter(r => r.status >= 400).length;
    const final = (await org.get('/api/v1/integrations/webhooks')).length;
    line('S5-01 webhooks', { prefilled: 9, raced: 20, created: ok, refused, final, limit: 10, held: final <= 10 });
    // cleanup
    for (const w of await org.get('/api/v1/integrations/webhooks')) await org.delete(`/api/v1/integrations/webhooks/${w.id}`);
}

async function raceApiKeys() {
    const existing = await org.get('/api/v1/integrations/api-keys');
    for (const k of existing ?? []) await org.delete(`/api/v1/integrations/api-keys/${k.id}`);
    await world.stepUp(email);
    for (let i = 0; i < 9; i++) {
        const r = await probe(org, 'POST', '/api/v1/integrations/api-keys', { name: `w4b-key-pre-${i}`, scopes: ['documents.view'], lifetimeDays: 90 });
        if (r.status !== 200 && r.status !== 201) { line('prefill key fail', { i, status: r.status, code: r.code, text: r.text.slice(0, 120) }); return; }
    }
    const results = await Promise.all([...Array(20)].map((_, i) =>
        probe(org, 'POST', '/api/v1/integrations/api-keys', { name: `w4b-key-race-${i}`, scopes: ['documents.view'], lifetimeDays: 90 })));
    const ok = results.filter(r => r.status === 200 || r.status === 201).length;
    const refused = results.filter(r => r.status >= 400).length;
    const final = (await org.get('/api/v1/integrations/api-keys')).length;
    line('S5-01 api-keys', { prefilled: 9, raced: 20, created: ok, refused, final, limit: 10, held: final <= 10 });
    for (const k of await org.get('/api/v1/integrations/api-keys')) await org.delete(`/api/v1/integrations/api-keys/${k.id}`);
}

await raceWebhooks();
await sleep(500);
await raceApiKeys();
