// What 05 and 06 left: changing a webhook (its address too), the ports and names allowed, the race on the limit three
// times, the counter of failures, and masking. Every address is under .test; every webhook made here is switched off.
import { as, begin, check, end, note, people, probe, secrets, sleep, world } from './lib.mjs';

begin('webhooks2');
const P = '/api/v1/integrations/webhooks';
const manager = (await as(people.manager)).in('ORG');
await world.stepUp(people.manager);
const events = ['document.submitted'];
const list = async () => (await probe(manager, 'GET', P)).json;
const make = body => probe(manager, 'POST', P, { events, isActive: false, ...body });
const drop = async starts => { for (const w of (await list()).filter(w => w.name.startsWith(starts))) { await probe(manager, 'DELETE', `${P}/${w.id}`); } };

// --- the limit of 10, three times
await drop('s5x');
for (let round = 1; round <= 3; round++) {
    let n = (await list()).length;
    for (; n < 9; n++) {
        const a = await make({ name: `s5x fill ${n}`, url: 'https://hook.s5.test/a' });
        if (a.status >= 300) { console.log('fill stopped', a.status, a.code); break; }
    }
    const burst = await Promise.all(Array.from({ length: 5 }, (_, i) => make({ name: `s5x race ${i}`, url: 'https://hook.s5.test/a' })));
    const total = (await list()).length;
    note(`L1${round}`, `round ${round}: 5 creations at once from ${n}`, 'at most 10 in all', `answers ${burst.map(a => `${a.status}${a.code ? ` ${a.code}` : ''}`).join(', ')}; ${total} in all`, total <= 10);
    await drop('s5x race');
}
await drop('s5x');
const one = await make({ name: 's5x base', url: 'https://hook.s5.test/a' });
check('A40', 'an ordinary address', one, [200, 201]);
const id = one.json.id;
const change = body => probe(manager, 'PUT', `${P}/${id}`, { name: 's5x base', url: 'https://hook.s5.test/a', events, isActive: false, ...body });
const kept = async () => (await list()).find(w => w.id === id);

// --- a change is held to the same rules as a creation
for (const [cid, url] of [['CA01', 'http://hook.s5.test/a'], ['CA02', 'https://127.0.0.1/'], ['CA03', 'https://169.254.169.254/latest'], ['CA04', 'https://[::ffff:10.0.0.1]/'], ['CA05', 'https://localhost/'], ['CA06', 'https://web.internal/'], ['CA07', 'https://hook.s5.test:22/'], ['CA08', 'https://u:p@hook.s5.test/'], ['CA09', 'https://db/'], ['CA10', 'https://127.1/'], ['CA11', 'https://0x7f.1/'], ['CA12', 'https://localhost./'], ['CA13', 'https://printer.LOCAL./'], ['CA14', 'https://①②⑦.⓪.⓪.①/'], ['CA15', 'https://017700000001/'], ['CA16', 'file:///etc/passwd'], ['CA17', 'https://hook.s5.test\\@127.0.0.1/']]) {
    const a = await change({ url });
    const now = (await kept()).url;
    note(cid, `change the address to ${url}`, '400, the former one kept (or a harmless public name)', `${a.status} ${a.code ?? ''}; kept ${now}`, a.status === 400 && now === 'https://hook.s5.test/a');
}
check('CA20', 'port 8443', await change({ url: 'https://hook.s5.test:8443/a' }), [200, 204]);
check('CA21', 'a Cyrillic host', await change({ url: 'https://гачок.s5.test/a' }), [200, 204]);
note('CA22', 'what is kept', 'an address', (await kept()).url, true);
check('CA23', 'no events', await change({ events: [] }), 400);
check('CA24', 'an unknown event', await change({ events: ['document.exploded'] }), 400);
check('CA25', 'every documented event', await change({ events: ['document.submitted', 'document.signed', 'document.approved', 'document.acknowledged', 'document.completed', 'document.refused', 'document.withdrawn', 'document.acquaintance-completed', 'document.registered', 'document.sealed', 'document.annulled'] }), [200, 204]);
check('CA26', 'an unknown webhook', await probe(manager, 'PUT', `${P}/00000000-0000-0000-0000-000000000001`, { name: 'x', url: 'https://hook.s5.test/', events, isActive: false }), 404);
check('CA27', 'the test of a switched-off one', await probe(manager, 'POST', `${P}/${id}/test`, {}), 409, 'webhook_inactive');
check('CA28', 'a change by an employee without the permission', await probe((await as(people.plain)).in('ORG'), 'PUT', `${P}/${id}`, { name: 'x', url: 'https://hook.s5.test/', events, isActive: false }), 403);
note('CA29', 'the list', 'no secret', '', !JSON.stringify(await list()).includes('whsec'));

// --- the sink of 06: failures counted, a delivery's test, nothing shown of the body
const sink = (await list()).find(w => w.name === 's5 sink');
if (sink) {
    note('SK1', 'the active webhook whose name leads nowhere', 'failures counted', JSON.stringify({ active: sink.isActive, failures: sink.consecutiveFailures }), sink.consecutiveFailures > 0);
    check('SK2', 'ping it', await probe(manager, 'POST', `${P}/${sink.id}/test`, {}), [200, 202, 204]);
    await sleep(15_000);
    const rows = (await probe(manager, 'GET', `${P}/${sink.id}/deliveries?sortBy=time&descending=true`)).json.items;
    note('SK3', 'the deliveries', 'ping, approved, acknowledged, refused, completed among them', rows.map(r => `${r.eventType}:${r.status}:${r.attempts}:${r.lastFailure}`).join(' '), rows.some(r => r.eventType === 'ping'));
}

await drop('s5x');
note('Z', 'left', 'the demo webhooks and the sink', (await list()).map(w => w.name).join(', '), true);
end();
