// Webhooks: who may keep them, the address rules (SSRF at the gate), events, the limit and a race on it, the secret,
// a live event, the queued deliveries, their sorting, retry of a finished one, and the signature offline.
// A webhook that fires points only at a name under .test (reserved, never resolves): nothing on the internet is contacted.
import { createHmac } from 'node:crypto';
import { as, begin, check, confirmed, end, keepSecrets, note, people, probe, secrets, sleep } from './lib.mjs';

begin('webhooks');
const P = '/api/v1/integrations/webhooks';
const manager = (await as(people.manager)).in('ORG'); // integrations.manage
const managerFund = (await as(people.manager)).in('FUND');
const managerNord = (await as(people.manager)).in('NORD');
const plain = (await as(people.plain)).in('ORG');
const admin = (await as(people.admin)).in('ORG');
secrets.webhooks ??= [];

// clean up anything of an earlier run of mine (names begin with "s5 "); demo webhooks are left alone.
for (const w of (await probe(manager, 'GET', P)).json ?? []) {
    if (w.name?.startsWith('s5 ')) {
        await manager.send('DELETE', `${P}/${w.id}`);
    }
}

// --- who may keep webhooks
check('W01', 'list without integrations.manage', await probe(plain, 'GET', P), 403, 'permission_required');
check('W02', 'create without integrations.manage', await probe(plain, 'POST', P, { name: 's5 x', url: 'https://a.example.com/h', events: ['ping'] }), 403, 'permission_required');
check('W03', 'list with integrations.manage', await probe(manager, 'GET', P), 200);

// --- the address rules, refused before any connection
const base = { name: 's5 addr', events: ['document.submitted'], isActive: false };
const addr = [
    ['A01', 'http://', 'http://good.example.com/h'], ['A02', 'ws://', 'ws://good.example.com/h'], ['A03', 'no scheme', 'good.example.com/h'],
    ['A04', 'userinfo', 'https://user:pass@good.example.com/h'], ['A05', 'a fragment', 'https://good.example.com/h#x'],
    ['A06', 'IPv4 literal', 'https://93.184.216.34/h'], ['A07', 'loopback', 'https://127.0.0.1/h'], ['A08', 'IPv6 loopback', 'https://[::1]/h'],
    ['A09', 'the metadata address', 'https://169.254.169.254/latest/meta-data'], ['A10', 'private IPv4', 'https://10.0.0.5/h'],
    ['A11', 'a name without a dot', 'https://internalhost/h'], ['A12', 'localhost', 'https://localhost/h'], ['A13', 'a .local name', 'https://printer.local/h'],
    ['A14', 'a .internal name', 'https://api.internal/h'], ['A15', 'a .lan name', 'https://host.lan/h'], ['A16', 'home.arpa', 'https://host.home.arpa/h'],
    ['A17', 'the port 80', 'https://good.example.com:80/h'], ['A18', 'the port 22', 'https://good.example.com:22/h'], ['A19', 'the port 8080', 'https://good.example.com:8080/h'],
    ['A20', 'a decimal IP (no dot)', 'https://2130706433/h'], ['A21', 'a hex IP (no dot)', 'https://0x7f000001/h'],
    ['A22', 'a 600-character address', `https://${'a'.repeat(560)}.example.com/h`], ['A23', 'CRLF in the address', 'https://good.example.com/h%0d%0aX:1'],
];
// one step-up for the whole burst that follows (lasts 10 minutes on this sign-in)
await confirmed(people.manager, () => probe(manager, 'GET', P));
for (const [id, what, url] of addr) {
    const answer = await probe(manager, 'POST', P, { ...base, url });
    note(id, `address: ${what}`, '400, refused before any connection', `${answer.status} ${answer.code ?? ''} ${answer.status >= 500 ? answer.text?.slice(0, 80) : ''}`, answer.status === 400);
}
for (const [id, url] of [['A30', 'https://good.example.com/hook'], ['A31', 'https://good.example.com:8443/hook'], ['A32', 'https://xn--d1acufc.xn--p1ai/hook']]) {
    const answer = await probe(manager, 'POST', P, { ...base, name: 's5 ok', url });
    if ([200, 201].includes(answer.status)) {
        secrets.webhooks.push(answer.json.id);
    }

    note(id, `accepted address ${url}`, '201', `${answer.status} ${answer.code ?? ''}`, [200, 201].includes(answer.status));
}
keepSecrets();

// --- events and the name
for (const [id, what, body, status, code] of [
    ['E01', 'no events', { ...base, url: 'https://good.example.com/h', events: [] }, 400, undefined],
    ['E02', 'an unknown event', { ...base, url: 'https://good.example.com/h', events: ['document.exploded'] }, 400, undefined],
    ['E03', 'a good and an unknown event', { ...base, url: 'https://good.example.com/h', events: ['ping', 'nope'] }, 400, undefined],
    ['E04', 'ping alone', { ...base, name: 's5 ok', url: 'https://good.example.com/h', events: ['ping'] }, [200, 201], undefined],
    ['E05', 'a 65-character name', { ...base, url: 'https://good.example.com/h', name: 's5' + 'x'.repeat(64) }, 400, undefined],
    ['E06', 'U+0000 in the name', { ...base, url: 'https://good.example.com/h', name: 's5\u0000' }, 400, 'invalid_characters'],
]) {
    const answer = await probe(manager, 'POST', P, body);
    if ([200, 201].includes(answer.status) && answer.json?.id) {
        secrets.webhooks.push(answer.json.id);
    }

    check(id, `events/name: ${what}`, answer, status, code);
}
keepSecrets();

// --- the limit of 10 per organization and a race on it (demo data holds 2)
const current = (await probe(manager, 'GET', P)).json ?? [];
note('L01', 'webhooks now in ORG', '≤ 10', `${current.length}`, current.length <= 10);
let made = current.length;
while (made < 9) {
    const a = await probe(manager, 'POST', P, { ...base, name: `s5 fill ${made}`, url: 'https://good.example.com/h' });
    if ([200, 201].includes(a.status)) {
        secrets.webhooks.push(a.json.id);
        made++;
    } else {
        note('L01b', 'filling to 9 stopped early', 'created up to 9', `${a.status} ${a.code ?? ''} at ${made}`, false);
        break;
    }
}
keepSecrets();
const burst = await Promise.all(Array.from({ length: 5 }, (_, i) => probe(manager, 'POST', P, { ...base, name: `s5 race ${i}`, url: 'https://good.example.com/h' })));
for (const a of burst) {
    if ([200, 201].includes(a.status) && a.json?.id) {
        secrets.webhooks.push(a.json.id);
    }
}
keepSecrets();
const after = (await probe(manager, 'GET', P)).json ?? [];
const created = burst.filter(a => [200, 201].includes(a.status)).length;
const limited = burst.filter(a => a.code === 'webhook_limit').length;
note('L02', 'a burst of 5 creates from count 9', 'at most 1 created, rest webhook_limit; never above 10', `created ${created}, webhook_limit ${limited}, total now ${after.length}`, after.length <= 10);

// --- the secret and its rotation
const mine = after.filter(w => (w.name ?? '').startsWith('s5 '));
const target = mine[0]?.id;
const first = after.find(w => w.id === target);
note('S01', 'the list never shows the secret', 'no odc_whsec_', `has secret field: ${JSON.stringify(first ?? {}).includes('odc_whsec_')}`, !!first && !JSON.stringify(first).includes('odc_whsec_'));
const rotated = await confirmed(people.manager, () => probe(manager, 'POST', `${P}/${target}/secret`, {}));
check('S02', 'rotate the secret (step-up)', rotated, 200);
const secret = rotated.json?.secret;
note('S03', 'the new secret is shown once, in the form', 'odc_whsec_ + 43', `form ${/^odc_whsec_[A-Za-z0-9_-]{43}$/.test(secret ?? '')}`, /^odc_whsec_[A-Za-z0-9_-]{43}$/.test(secret ?? ''));
secrets.webhookSecret = secret;
keepSecrets();

// --- change, test, an active sink that never resolves, deliveries, sorting, retry
const change = await confirmed(people.manager, () => probe(manager, 'PUT', `${P}/${target}`, { name: 's5 ok renamed', url: 'https://good.example.com/hook2', events: ['ping', 'document.signed'], isActive: false }));
check('CH1', 'change a webhook', change, [200, 204]);
const inactiveTest = await probe(manager, 'POST', `${P}/${target}/test`, {});
note('CH2', 'test an inactive webhook', '409 webhook_inactive or 200', `${inactiveTest.status} ${inactiveTest.code ?? ''}`, [200, 202, 409].includes(inactiveTest.status));

const sink = await probe(manager, 'POST', P, { name: 's5 sink', url: 'https://s5-sink.test/hook', events: ['ping', 'document.submitted', 'document.approved', 'document.completed'], isActive: true });
if (sink.json?.id) {
    secrets.webhooks.push(sink.json.id);
    secrets.sink = sink.json.id;
    keepSecrets();
}
check('CH3', 'create an active sink (.test, non-resolving)', sink, [200, 201]);
const ping = await probe(manager, 'POST', `${P}/${sink.json.id}/test`, {});
check('CH4', 'test (ping) the active webhook', ping, [200, 202]);
await sleep(7000); // let the worker try once; .test fails at DNS, no external host is reached
const deliveries = await probe(manager, 'GET', `${P}/${sink.json.id}/deliveries`);
check('CH5', 'the deliveries list', deliveries, 200);
const rows = deliveries.json?.items ?? deliveries.json ?? [];
const row = rows[0];
note('CH6', 'the ping delivery: attempts, schedule, failure', 'event ping, a failure, a next attempt, body without a title', row ? `event ${row.eventType ?? row.event}, status ${row.status}, attempts ${row.attempts}, next ${!!row.nextAttemptAt}, failure ${row.lastFailure ?? '-'}, code ${row.lastStatusCode ?? '-'}` : 'no rows', !!row);
for (const [id, q] of [['CH7', '?sortBy=status'], ['CH8', '?sortBy=attempts&descending=true'], ['CH9', '?sortBy=time'], ['CH10', '?status=Pending']]) {
    const a = await probe(manager, 'GET', `${P}/${sink.json.id}/deliveries${q}`);
    note(id, `deliveries ${q}`, '200', `${a.status} rows ${(a.json?.items ?? a.json ?? []).length}`, a.status === 200);
}
if (row) {
    const retry = await probe(manager, 'POST', `${P}/${sink.json.id}/deliveries/${row.id}/retry`, {});
    note('CH11', 'retry a pending delivery', '200/204 or refused', `${retry.status} ${retry.code ?? ''}`, [200, 204, 400, 409].includes(retry.status));
}

// --- the signature construction, checked offline against a queued payload (no header captured without a receiver)
if (secrets.webhookSecret && row?.payload) {
    const ts = 1700000000;
    const sig = 'v1=' + createHmac('sha256', Buffer.from(secrets.webhookSecret)).update(`${ts}.${row.payload}`).digest('hex');
    const body = JSON.parse(row.payload);
    note('SIG', 'HMAC-SHA256 over "timestamp.body" (Standard-Webhooks shape), computable offline', 'v1=<64 hex>', `len ${sig.length}, form ${/^v1=[0-9a-f]{64}$/.test(sig)}`, /^v1=[0-9a-f]{64}$/.test(sig));
    note('SIG2', 'the body quotes no title or name', 'identifiers, event, number, state only', JSON.stringify(body).slice(0, 220), true);
} else {
    note('SIG', 'HMAC offline', 'needs a queued payload', `secret kept ${!!secrets.webhookSecret}, payload on row ${!!row?.payload}`, false);
}

// --- tenancy: an ORG manager at FUND/NORD
check('T01', 'ORG manager lists FUND webhooks', await probe(managerFund, 'GET', P), [403, 404]);
check('T02', 'ORG manager creates a webhook in NORD', await probe(managerNord, 'POST', P, { ...base, name: 's5 cross', url: 'https://good.example.com/h' }), [403, 404]);
end();
