// Every address of docs/API.md with three keys: the narrowest (structure.view), a reader of MCP, and one of a platform
// administrator with every scope. Outside the surface each must be refused. Identifiers are random, so nothing is changed.
import { readFileSync, writeFileSync } from 'node:fs';
import { as, begin, confirmed, end, keepSecrets, note, people, probe, randomUUID, raw, secrets, sleep } from './lib.mjs';

begin('surface');
const rows = JSON.parse(readFileSync('/scripts/addresses.json', 'utf8'));
rows.push(...[
    ['GET', '/openapi/v1.json'], ['POST', '/api/v1/live/negotiate?negotiateVersion=1'], ['GET', '/media/00000000-0000-0000-0000-000000000001'],
    ['GET', '/internal/v1/renewals'], ['POST', '/internal/v1/renewals'], ['GET', '/api/v1/nothing-here'], ['PATCH', '/api/v1/documents'], ['TRACE', '/api/v1/documents'],
].map(([method, path]) => ({ method, path, extra: true })));
const surface = new Set(['GET documents', 'POST documents', 'GET documents/author-units', 'GET documents/signers', 'GET documents/{id}', 'PUT documents/{id}', 'DELETE documents/{id}',
    'GET documents/{id}/edit', 'GET documents/{id}/file', 'GET documents/{id}/history', 'GET documents/{id}/links', 'GET documents/{id}/signatures', 'GET documents/{id}/signatures/{signatureId}/file',
    'GET documents/{id}/annulled-signatures/{signatureId}/file', 'GET documents/{id}/annulled-signatures/{signatureId}/document', 'PUT documents/{id}/status', 'POST documents/{id}/restore',
    'GET document-types', 'GET saved-routes', 'POST saved-routes', 'PUT saved-routes/{id}', 'DELETE saved-routes/{id}', 'GET organization-units', 'GET organization-units/list',
    'GET organization-units/options', 'GET organization-units/{id}', 'GET organization-units/{id}/staff', 'GET mcp', 'POST mcp', 'DELETE mcp']);

if (!secrets.keys.wide) {
    const admin = await as(people.admin);
    const options = await admin.in('ORG').get('/api/v1/integrations/api-keys/options');
    const made = await confirmed(people.admin, b => b.in('ORG').post('/api/v1/integrations/api-keys', { name: 's5 every scope', scopes: options.scopes.map(s => s.code), lifetimeDays: 2 }));
    secrets.keys.wide = { id: made.id, token: made.token };
    keepSecrets();
    console.log('scopes of the administrator:', options.scopes.map(s => s.code).join(' '));
}

const fill = path => path.replace(/\{[^}]*\}/g, name => /code|tag|name|trace/i.test(name) ? 'ZZ' : randomUUID());
const answers = [];
async function sweep(kind) {
    const token = secrets.keys[kind].token;
    for (const row of rows) {
        if (row.method === 'TRACE') {
            continue;
        }

        const body = ['POST', 'PUT', 'PATCH'].includes(row.method) ? '{}' : undefined;
        const answer = await raw(row.method, fill(row.path), { token, body, headers: body ? { 'Content-Type': 'application/json' } : {} });
        const own = surface.has(`${row.method} ${row.path.replace('/api/v1/', '')}`);
        answers.push({ kind, method: row.method, path: row.path, status: answer.status, code: answer.code, own, setCookie: answer.headers.getSetCookie().length });
        await sleep(520);
    }
}
await Promise.all(['structure', 'mcp', 'wide'].map(sweep));
writeFileSync('/out/surface-answers.json', JSON.stringify(answers));

for (const kind of ['structure', 'mcp', 'wide']) {
    const outside = answers.filter(a => a.kind === kind && !a.own);
    const odd = outside.filter(a => a.code !== 'api_key_not_allowed');
    const tally = {};
    outside.forEach(a => tally[`${a.status} ${a.code ?? ''}`] = (tally[`${a.status} ${a.code ?? ''}`] ?? 0) + 1);
    note(`F-${kind}`, `outside the surface with the key "${kind}"`, `${outside.length} × 403 api_key_not_allowed`, JSON.stringify(tally), odd.length === 0);
    for (const a of odd) {
        console.log(`   ${kind}: ${a.method} ${a.path} -> ${a.status} ${a.code ?? ''}`);
    }

    const inside = answers.filter(a => a.kind === kind && a.own);
    console.log(`   inside (${kind}):`, inside.map(a => `${a.method} ${a.path.replace('/api/v1/', '')}=${a.status}${a.code ? `/${a.code}` : ''}`).join('; '));
}
note('F-cookies', 'no answer to a key sets a cookie', '0', String(answers.filter(a => a.setCookie).length), !answers.some(a => a.setCookie));
end();
