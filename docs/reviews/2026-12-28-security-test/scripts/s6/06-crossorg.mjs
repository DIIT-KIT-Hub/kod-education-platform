// "A head elsewhere is nobody here": the FUND head against ORG addresses; and the head-of-unit document-visibility boundary.
import { randomUUID } from 'node:crypto';
import { enter, who, ask, say, read } from './lib.mjs';
const fx = read('/state/fixtures.json');
const none = randomUUID();
const fund = await enter(who.fundhead);
const org = fund.in('ORG');
for (const [label, p] of [['list docs', '/api/v1/documents'], ['users', '/api/v1/users'], ['audit', '/api/v1/audit-entries'], ['a signed doc', `/api/v1/documents/${fx.doc}`], ['roles', '/api/v1/roles'], ['dashboard', '/api/v1/dashboard'], ['news', '/api/v1/news'], ['own org docs', '/o/FUND/api/v1/documents']]) {
    const b = p.startsWith('/o/') ? fund : org; const r = await ask(b, 'GET', p);
    say('fundhead@ORG', label, '→', r.status, r.code ?? '', Array.isArray(r.json?.items) ? `items=${r.json.items.length}` : Array.isArray(r.json) ? `n=${r.json.length}` : '');
}
// head-of-unit scope: head.fin (documents.view.unit only) against a document outside its unit, and the manage overview.
const hu = (await enter(who.headunit)).in('ORG');
for (const [label, p, m] of [['see a signed doc outside unit', `/api/v1/documents/${fx.doc}`, 'GET'], ['its route', `/api/v1/documents/${fx.doc}/route`, 'GET'], ['its file', `/api/v1/documents/${fx.doc}/file`, 'GET'], ['delete (bogus id, gate only)', `/api/v1/documents/${none}`, 'DELETE'], ['overview needs manage', '/api/v1/documents/overview', 'GET'], ['register', '/api/v1/documents?Scope=Accessible', 'GET']]) {
    const r = await ask(hu, m, p, m === 'DELETE' ? {} : undefined, m === 'DELETE' ? { 'X-CSRF-TOKEN': '' } : {});
    say('headunit', label, '→', r.status, r.code ?? '', Array.isArray(r.json?.items) ? `items=${r.json.items.length}` : '');
}
