// The rest: the limits of MCP (messages of a batch against requests), one unit and its staff with a key, a key of FUND,
// exports, the public addresses, health, and what reading through MCP does to notifications.
import { as, begin, check, end, keepSecrets, note, people, probe, raw, secrets, sleep, world } from './lib.mjs';

begin('misc');
const keyed = name => secrets.keys[name].token;
const mcp = (body, token = keyed('mcp'), patient = true) => raw('POST', '/api/v1/mcp', { token, patient, headers: { Accept: 'application/json, text/event-stream' }, body });
const call = (id, name, args) => ({ jsonrpc: '2.0', id, method: 'tools/call', params: { name, arguments: args } });

// --- K55/K56 with an identifier that exists
const admin = await as(people.admin);
const units = await admin.in('ORG').get('/api/v1/users/units');
const unit = units[0].id;
check('K55', 'one unit with a key of structure.view', await raw('GET', `/api/v1/organization-units/${unit}`, { token: keyed('structure') }), 200);
const staffOf = await raw('GET', `/api/v1/organization-units/${unit}/staff`, { token: keyed('structure') });
check('K56', 'the staff of a unit', staffOf, 200);
note('K56b', 'what it tells of people', 'fields', Object.keys((staffOf.json?.items ?? staffOf.json ?? [])[0] ?? {}).join(','), true);
const fundUnit = (await admin.in('FUND').get('/api/v1/users/units'))[0].id;
check('K57', 'a unit of FUND with a key of ORG', await raw('GET', `/api/v1/organization-units/${fundUnit}`, { token: keyed('structure') }), 404);

// --- a key of FUND against identifiers of ORG
await as(people.fund);
await world.stepUp(people.fund);
const fund = (await as(people.fund)).in('FUND');
const made = await probe(fund, 'POST', '/api/v1/integrations/api-keys', { name: 's5 fund', scopes: ['documents.view', 'mcp.read'], lifetimeDays: 1 });
check('T01', 'a key of FUND', made, [200, 201]);
const token = made.json.token;
const mine = secrets.documents[0];
check('T02', 'a document of ORG by its identifier', await raw('GET', `/api/v1/documents/${mine}`, { token }), 404);
check('T03', 'its file', await raw('GET', `/api/v1/documents/${mine}/file`, { token }), 404);
check('T04', 'its history', await raw('GET', `/api/v1/documents/${mine}/history`, { token }), 404);
check('T05', 'the same at /o/ORG', await raw('GET', `/o/ORG/api/v1/documents/${mine}`, { token }), 404);
const through = await mcp(call(1, 'get_document', { id: mine }), token);
note('T06', 'the same through MCP', 'a tool error without data', JSON.stringify(through.json?.result ?? through.json).slice(0, 160), through.json?.result?.isError === true);
check('T07', 'the key revoked', await probe(fund, 'DELETE', `/api/v1/integrations/api-keys/${made.json.id}`), [200, 204]);

// --- MCP: reading leaves the notifications alone, messages of a batch and the limit
const user = await as(people.user);
const unread = async () => (await probe(user, 'GET', '/api/v1/notifications/unread-count')).text;
const before = await unread();
await mcp(call(1, 'get_document', { id: mine }));
note('M1', 'unread notifications after reading through MCP', before, await unread(), before === await unread());
await sleep(61_000);
let messages = 0;
let requests = 0;
let refused = null;
const began = Date.now();
while (Date.now() - began < 50_000 && !refused) {
    const answers = await Promise.all(Array.from({ length: 2 }, () => mcp(Array.from({ length: 10 }, (_, i) => call(i, 'list_documents', { pageSize: 50 })), keyed('mcp'), false)));
    for (const a of answers) {
        if (a.status === 200) { requests++; messages += a.json.filter(m => m.result && !m.result.isError).length; } else { refused = a; }
    }
    if (messages >= 400) { break; }
}
note('M2', 'batches of 10 tool calls in a minute against a limit of 120 a minute', 'the calls counted, or the requests', `${messages} calls answered in ${requests} requests, ${((Date.now() - began) / 1000).toFixed(1)} s${refused ? `, then ${refused.status} ${refused.code ?? ''} Retry-After ${refused.headers.get('retry-after')}` : ', no refusal'}`, messages <= 120);

// --- exports and public addresses
check('X01', 'the export of the register with a key', await raw('POST', '/api/v1/document-exports', { token: keyed('view'), body: {} }), 403, 'api_key_not_allowed');
const sheet = await probe(user, 'POST', '/api/v1/document-exports', {});
note('X02', 'the export by a person', 'a file, or the permission named', `${sheet.status} ${sheet.headers.get('content-type')} ${sheet.headers.get('content-disposition')?.slice(0, 60)} ${sheet.code ?? ''}`, sheet.status < 500);
for (const [id, code] of [['V01', 'ORG-0000-0000-0000-0000-0000-0000-0000-0000'], ['V02', 'NOPE-0000'], ['V03', '%00'], ['V04', '..%2f..%2fusers'], ['V05', `ORG-${'A'.repeat(4000)}`]]) {
    const a = await raw('GET', `/api/v1/verification/${code}`);
    note(id, `the public check of ${code.slice(0, 30)}`, 'the same 404', `${a.status} ${a.code ?? ''}`, [400, 404].includes(a.status));
}
for (const path of ['/health/live', '/health/ready']) {
    const a = await raw('GET', path);
    note('H', path, 'one word, or not served through the proxy', `${a.status} ${a.text.slice(0, 40).replace(/\s+/g, ' ')}`, a.text.length < 20 || a.status >= 400);
}
keepSecrets();
end();
