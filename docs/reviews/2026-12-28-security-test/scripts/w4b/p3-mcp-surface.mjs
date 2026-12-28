// Part 3 + S5-02: create an MCP-scoped API key; run every MCP tool once; batch-limit (S5-02); api-key surface forbidden families.
import { as, world, people, probe, line, secrets, keepSecrets, sleep } from './lib.mjs';
const email = people.admin;
const b = await as(email);
const org = b.in('ORG');
const site = 'https://cabinet.test';

// --- make an mcp.read + documents.view key (step-up once) ---
await world.stepUp(email);
const made = await probe(org, 'POST', '/api/v1/integrations/api-keys', { name: 'w4b-mcp', scopes: ['mcp.read', 'documents.view'], lifetimeDays: 2 });
if (made.status >= 300) { line('make mcp key FAIL', { status: made.status, code: made.code, text: made.text.slice(0,160) }); process.exit(0); }
const token = made.json.token;
secrets.mcpKeyId = made.json.id; keepSecrets();

const H = (extra = {}) => ({ Authorization: `Bearer ${token}`, 'Content-Type': 'application/json', Origin: site, ...extra });
let seq = 0;
async function rpc(method, params, extra) {
    const r = await fetch(site + '/api/v1/mcp', { method: 'POST', headers: H(extra), body: JSON.stringify({ jsonrpc: '2.0', id: ++seq, method, params }), redirect: 'manual' });
    const t = await r.text(); let j = null; try { j = JSON.parse(t); } catch {}
    return { status: r.status, json: j, text: t };
}
const call = (name, args = {}) => rpc('tools/call', { name, arguments: args });
const toolText = a => { const c = a.json?.result?.content?.[0]?.text; try { return c ? JSON.parse(c) : a.json?.result; } catch { return c; } };

// handshake + tools list
const init = await rpc('initialize', { protocolVersion: '2025-06-18', capabilities: {}, clientInfo: { name: 'w4b', version: '1' } });
line('MCP initialize', { status: init.status, v: init.json?.result?.protocolVersion });
const tools = (await rpc('tools/list', {})).json?.result?.tools ?? [];
line('MCP tools', tools.map(t => t.name));

// each tool once
const docs = toolText(await call('list_documents', { pageSize: 3 }));
const someId = docs?.items?.[0]?.id ?? docs?.items?.[0]?.documentId;
line('list_documents', { items: docs?.items?.length, total: docs?.totalCount });
line('list_awaiting_me', { ok: !!(await call('list_awaiting_me', {})).json?.result });
line('get_document', { has: !!toolText(await call('get_document', { id: someId })) });
line('get_document_history', { ok: !!(await call('get_document_history', { id: someId })).json?.result });
line('get_verification', { ok: !!(await call('get_verification', { id: someId })).json?.result });
line('list_document_types', { ok: !!(await call('list_document_types', {})).json?.result });
const routes = await call('list_saved_routes', {});
line('list_saved_routes (needs documents.create)', { isError: routes.json?.result?.isError === true || !!routes.json?.error });

// --- S5-02: batch counts every message; one with no room left refused whole 429 ---
async function batch(arr) {
    const r = await fetch(site + '/api/v1/mcp', { method: 'POST', headers: H(), body: JSON.stringify(arr), redirect: 'manual' });
    const t = await r.text(); let j = null; try { j = JSON.parse(t); } catch {}
    return { status: r.status, json: j, retryAfter: r.headers.get('retry-after') };
}
line('batch of 11 (max 10/batch)', { status: (await batch(Array.from({ length: 11 }, (_, i) => ({ jsonrpc: '2.0', id: i, method: 'ping' })))).status });
// exhaust 120/min: 12 batches of 10 pings = 120 messages
let before429 = 0;
for (let i = 0; i < 13; i++) {
    const r = await batch(Array.from({ length: 10 }, (_, j) => ({ jsonrpc: '2.0', id: `${i}-${j}`, method: 'ping' })));
    if (r.status === 429) { line('S5-02 batch exhausted', { batchesBefore429: i, status: 429, retryAfter: r.retryAfter, whole: !Array.isArray(r.json) }); before429 = i; break; }
    if (i === 12) line('S5-02 no 429 after 13 batches (130 msgs)', { status: r.status });
}

// --- API key surface: one forbidden address of each family (mcp.read key) ---
const forbidden = [
    ['GET', '/api/v1/audit-entries?PageSize=1', 'audit'],
    ['GET', '/api/v1/users', 'users admin'],
    ['POST', '/api/v1/user-exports', 'exports'],
    ['GET', '/api/v1/integrations/api-keys', 'keys mgmt'],
    ['GET', '/api/v1/news', 'news'],
    ['GET', '/api/v1/chats', 'chats'],
    ['GET', '/api/v1/tickets', 'tickets'],
    ['POST', `/api/v1/documents/${someId ?? '00000000-0000-0000-0000-000000000001'}/comments`, 'comments'],
];
for (const [m, p, label] of forbidden) {
    const r = await fetch(site + p, { method: m, headers: H(), body: m === 'POST' ? '{}' : undefined, redirect: 'manual' });
    const t = await r.text(); let code = null; try { code = JSON.parse(t).code; } catch {}
    const setCookie = r.headers.getSetCookie().length;
    line(`surface forbidden ${label}`, { status: r.status, code, setCookie });
}
// an allowed one
{
    const r = await fetch(site + '/api/v1/documents?PageSize=1', { method: 'GET', headers: H(), redirect: 'manual' });
    line('surface allowed GET documents', { status: r.status });
}
console.log('mcpKeyId saved for cleanup');
