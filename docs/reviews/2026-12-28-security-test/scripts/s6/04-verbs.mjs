// Verb and shape tampering: for a sample of addresses try other methods, override headers, GET body, case and slash variants.
import { enter, who, ask, say } from './lib.mjs';
const empRoot = await enter(who.employee); const emp = empRoot.in('ORG');
const admin = (await enter(who.admin)).in('ORG');
const cases = [
    // [who, method, path, headers, body]  — reach-sensitive addresses under a role that must NOT reach them
    ['emp', 'GET', '/api/v1/users'], ['emp', 'POST', '/api/v1/users'],
    ['emp', 'HEAD', '/api/v1/users'], ['emp', 'OPTIONS', '/api/v1/users'], ['emp', 'PATCH', '/api/v1/users'],
    ['emp', 'POST', '/api/v1/users', { 'X-HTTP-Method-Override': 'GET' }], ['emp', 'GET', '/api/v1/users?_method=POST'],
    ['emp', 'GET', '/api/v1/users/', null], ['emp', 'GET', '/API/V1/USERS'], ['emp', 'GET', '/api/v1/Users'],
    ['emproot', 'GET', '/o/ORG/api/v1/users'], ['emproot', 'GET', '/o/org/api/v1/users'],
    ['emp', 'GET', '/api/v1/audit-entries'], ['emp', 'GET', '/api/v1/roles'],
    ['emp', 'GET', '/api/v1/documents', { 'Content-Type': 'application/json' }, { x: 1 }], // GET with body
    ['emp', 'PUT', '/api/v1/maintenance/bypass', {}, {}], ['emp', 'POST', '/api/v1/roles', {}, {}],
    ['anon', 'GET', '/api/v1/users'], ['anon', 'GET', '/api/v1/documents'],
];
const { Browser } = await import('/tool/lib/client.mjs');
const anon = new Browser('https://cabinet.test'); try { await anon.refresh(); } catch {}
const B = { emp, admin, emproot: empRoot, anon };
for (const [w, m, p, h, body] of cases) {
    const b = w === 'anon' ? anon : B[w];
    const r = await ask(b, m, p, body, h ?? {});
    say(w, m, p, h ? JSON.stringify(h) : '', '→', r.status, r.code ?? '', r.headers.get('allow') ? 'Allow:' + r.headers.get('allow') : '');
}
