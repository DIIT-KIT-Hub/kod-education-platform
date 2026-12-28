// Webhook address filter (create-time). Each bad address must be refused with no webhook created. One valid rebinding
// name (resolves to loopback) is created, tested, then deleted, to prove the connect-time PublicAddresses guard.
// usage: ssrf.mjs
import { ask, boss, enter, made, open, say, short, world } from './lib.mjs';
open('ssrf');
const root = await enter(boss);
const b = root.in('ORG');

say('== webhook create: bad addresses must be refused (no object created)');
const bad = ['https://127.0.0.1/h', 'http://evil.example.com/h', 'https://[::1]/h', 'https://169.254.169.254/latest/meta-data', 'https://metadata.google.internal/h', 'https://localhost/h', 'https://10.0.0.5/h', 'https://0x7f000001/h', 'https://2130706433/h', 'https://example.com:22/h', 'https://user:pass@example.com/h', 'https://example.com/h#frag'];
await world.withStepUp(boss, async (stepped) => {
    const there = stepped.in('ORG');
    for (const url of bad) {
        const r = await ask(there, 'POST', '/api/v1/integrations/webhooks', { name: 's3 ' + Math.random().toString(16).slice(2, 6), url, events: ['document.signed'], isActive: true });
        if (r.status < 300) { say('  !! CREATED', url, r.status, 'id=' + (r.json?.id ?? '?')); if (r.json?.id) made('webhook', r.json.id, 'ssrf bad-address LEAK'); }
        else say('  refused', url, r.status, r.code ?? '', short(r.text, 60));
    }
    // A name that resolves to loopback publicly: format is accepted, the connect must be refused.
    const rebind = 'https://localtest.me/h';
    const created = await ask(there, 'POST', '/api/v1/integrations/webhooks', { name: 's3-rebind', url: rebind, events: ['document.signed'], isActive: true });
    say('  rebind create', rebind, created.status, created.code ?? '', created.json?.id ? 'id=' + created.json.id : short(created.text, 60));
    if (created.json?.id) {
        made('webhook', created.json.id, 'ssrf rebind test — delete after');
        const test = await ask(there, 'POST', `/api/v1/integrations/webhooks/${created.json.id}/test`, {});
        say('  rebind test fired', test.status, test.code ?? '', short(test.text, 60));
        await new Promise(r => setTimeout(r, 4000));
        const deliveries = await ask(b, 'GET', `/api/v1/integrations/webhooks/${created.json.id}/deliveries?PageSize=5`);
        say('  rebind deliveries', deliveries.status, short(JSON.stringify((deliveries.json?.items ?? []).map(d => ({ s: d.status, o: d.outcome ?? d.failure ?? d.lastError }))), 200));
        const del = await ask(there, 'DELETE', `/api/v1/integrations/webhooks/${created.json.id}`);
        say('  rebind deleted', del.status, del.code ?? '');
    }
});
