// Cleans up the webhooks my earlier run left, then: a live document.submitted event → a queued delivery (payload shape,
// sorting, retry), the same unlocked-count race on API keys, and the webhook delivery to a name that never resolves.
import { createHmac } from 'node:crypto';
import { as, begin, check, confirmed, end, keepSecrets, note, people, probe, raw, secrets, sleep } from './lib.mjs';

begin('delivery');
const P = '/api/v1/integrations/webhooks';
const manager = (await as(people.manager)).in('ORG');

// --- clean ORG back to the demo webhooks
let listed = (await probe(manager, 'GET', P)).json ?? [];
for (const w of listed.filter(w => (w.name ?? '').startsWith('s5 '))) {
    await manager.send('DELETE', `${P}/${w.id}`);
}
listed = (await probe(manager, 'GET', P)).json ?? [];
note('D00', 'ORG cleaned to the demo webhooks', '2', `${listed.length}: ${listed.map(w => w.name).join(', ')}`, listed.length <= 2);
secrets.webhooks = [];
keepSecrets();

// --- an active sink at a name that never resolves (.test), subscribed to real events
const sink = await confirmed(people.manager, () => probe(manager, 'POST', P, { name: 's5 sink', url: 'https://s5-sink.test/hook', events: ['document.submitted', 'document.approved', 'document.completed', 'document.withdrawn'], isActive: true }));
check('D01', 'create an active sink', sink, [200, 201]);
const sinkId = sink.json?.id;
secrets.webhooks = [sinkId];
keepSecrets();
const rotated = await confirmed(people.manager, () => probe(manager, 'POST', `${P}/${sinkId}/secret`, {}));
const secret = rotated.json?.secret;

// --- produce document.submitted with the create API key, then read the queued delivery
const documents = '/api/v1/documents';
const token = secrets.keys.create.token;
const units = await raw('GET', `${documents}/author-units`, { token });
const target = (await (await as(people.user)).refresh()).user.id;
const form = new FormData();
const pdf = Buffer.from('%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 200]>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF\n');
Object.entries({ title: 's5 подія для вебхука', typeId: 'd0c70000-0000-7000-8000-000000000003', organizationUnitId: units.json[0].id, 'stages[0].participants[0].userId': target, 'stages[0].participants[0].role': 'Approve', 'stages[0].daysLimit': '5', submit: 'true' }).forEach(([k, v]) => form.append(k, v));
form.append('file', new Blob([pdf], { type: 'application/pdf' }), 's5.pdf');
const doc = await raw('POST', documents, { token, body: form });
check('D02', 'create-and-submit a document (fires document.submitted)', doc, [200, 201]);
const docId = doc.json?.id;
secrets.eventDocument = docId;
keepSecrets();

await sleep(8000); // the worker reacts and tries delivery once (.test fails at DNS)
const deliveries = await probe(manager, 'GET', `${P}/${sinkId}/deliveries`);
check('D03', 'the deliveries list after the event', deliveries, 200);
const rows = deliveries.json?.items ?? deliveries.json ?? [];
const submitted = rows.find(r => (r.eventType ?? r.event) === 'document.submitted') ?? rows[0];
note('D04', 'a document.submitted delivery was queued', 'one row, failing at DNS, with a next attempt', submitted ? `event ${submitted.eventType ?? submitted.event}, status ${submitted.status}, attempts ${submitted.attempts}, next ${!!submitted.nextAttemptAt}, failure ${submitted.lastFailure ?? '-'}, httpCode ${submitted.lastStatusCode ?? '-'}` : `no rows (total ${rows.length})`, !!submitted);
if (submitted?.payload) {
    const body = JSON.parse(submitted.payload);
    const text = JSON.stringify(body);
    const leaks = /подія|вебхук|s5 /i.test(text); // the document's title must not appear
    note('D05', 'the body carries identifiers only, never the title', 'ids, event, number, state; no title', text.slice(0, 260), !leaks);
    if (secret) {
        const sig = 'v1=' + createHmac('sha256', Buffer.from(secret)).update(`1700000000.${submitted.payload}`).digest('hex');
        note('D06', 'HMAC-SHA256 over "timestamp.body" is computable offline', 'v1=<64 hex>', `form ${/^v1=[0-9a-f]{64}$/.test(sig)}`, /^v1=[0-9a-f]{64}$/.test(sig));
    }
}
for (const [id, q] of [['D07', '?sortBy=status'], ['D08', '?sortBy=attempts&descending=true'], ['D09', '?sortBy=event'], ['D10', '?sortBy=code'], ['D11', '?sortBy=time&descending=false'], ['D12', '?status=Pending'], ['D13', '?status=Nope']]) {
    const a = await probe(manager, 'GET', `${P}/${sinkId}/deliveries${q}`);
    note(id, `deliveries ${q}`, q.includes('Nope') ? '400 or ignored' : '200', `${a.status} rows ${(a.json?.items ?? a.json ?? []).length}`, q.includes('Nope') ? [200, 400].includes(a.status) : a.status === 200);
}
if (submitted) {
    const retry1 = await probe(manager, 'POST', `${P}/${sinkId}/deliveries/${submitted.id}/retry`, {});
    note('D14', 'retry a pending (not yet dead) delivery', '400/409 (only dead ones), or 200', `${retry1.status} ${retry1.code ?? ''}`, [200, 204, 400, 409].includes(retry1.status));
}

// --- withdraw and delete the document to leave nothing behind
const card = await raw('GET', `${documents}/${docId}`, { token });
await raw('PUT', `${documents}/${docId}/status`, { token, body: { status: 'Draft', revision: card.json?.revision } });
const del = await raw('DELETE', `${documents}/${docId}`, { token });
note('D15', 'the event document withdrawn and deleted', 'gone', `delete ${del.status}`, [200, 204].includes(del.status));
delete secrets.eventDocument;
keepSecrets();

// --- the same unlocked-count race, now on API keys (CountAsync >= limit without a lock)
const keys = '/api/v1/integrations/api-keys';
const user = (await as(people.user)).in('ORG');
for (const k of (await probe(user, 'GET', keys)).json ?? []) {
    if (!k.endedAt && (k.name ?? '').startsWith('s5 race')) {
        await user.send('DELETE', `${keys}/${k.id}`);
    }
}
const have = ((await probe(user, 'GET', keys)).json ?? []).filter(k => !k.endedAt).length;
note('RK0', 'active API keys of the owner now', '< 10', String(have), have < 10);
await confirmed(people.user, () => probe(user, 'GET', keys)); // step-up once
let n = have;
while (n < 9) {
    const a = await probe(user, 'POST', keys, { name: `s5 race fill ${n}`, scopes: ['documents.view'], lifetimeDays: 1 });
    if (a.status === 200 || a.status === 201) {
        n++;
    } else {
        break;
    }
}
const burst = await Promise.all(Array.from({ length: 5 }, (_, i) => probe(user, 'POST', keys, { name: `s5 race ${i}`, scopes: ['documents.view'], lifetimeDays: 1 })));
const total = ((await probe(user, 'GET', keys)).json ?? []).filter(k => !k.endedAt).length;
const created = burst.filter(a => [200, 201].includes(a.status)).length;
note('RK1', 'a burst of 5 key creates from 9', 'at most 1; never above 10', `created ${created}, limit-refusals ${burst.filter(a => a.code === 'api_key_limit').length}, total active ${total}`, total <= 10);
// clean up every race key of mine
for (const k of (await probe(user, 'GET', keys)).json ?? []) {
    if (!k.endedAt && (k.name ?? '').startsWith('s5 race')) {
        await user.send('DELETE', `${keys}/${k.id}`);
    }
}
note('RK2', 'race keys cleaned up', 'only non-race keys remain', String(((await probe(user, 'GET', keys)).json ?? []).filter(k => !k.endedAt && (k.name ?? '').startsWith('s5 race')).length), ((await probe(user, 'GET', keys)).json ?? []).filter(k => !k.endedAt && (k.name ?? '').startsWith('s5 race')).length === 0);
end();
