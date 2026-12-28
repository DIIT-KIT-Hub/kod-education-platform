// Search-term injection (trigram ILIKE and full-text ToTsQuery) and the CSV/XLSX export neutralizer. The date-extreme 500
// of /api/v1/audit-entries is confirmed separately (S3-01). usage: injection.mjs
import { ask, boss, enter, open, say, short } from './lib.mjs';
const enc = s => [...Buffer.from(s)].map(byte => '%' + byte.toString(16).padStart(2, '0')).join('');

open('injection');
const b = (await enter(boss)).in('ORG');

say('== search-term injection (trigram + full text): only 5XX or >3s shown');
const terms = ["'", '\\', '%', '_', "' OR '1'='1", "';SELECT pg_sleep(5)--", 'a & b | c:* ! (d)', ':*', "'||(SELECT pg_sleep(5))||'", '\uD800', '\uDFFF', '\uD800\uDC00', 'a'.repeat(5000), 'слово '.repeat(40), '& '.repeat(300), '!:*&|() '.repeat(300), '<<<'.repeat(1000)];
const searchProbes = [
    ['/api/v1/documents', 'Search', ''],
    ['/api/v1/documents', 'Search', 'Content=true'],
    ['/api/v1/documents/tags', 'term', ''],
    ['/api/v1/users', 'Search', ''],
    ['/api/v1/counterparties', 'Search', ''],
    ['/api/v1/chats/people', 'term', ''],
];
let clean = 0;
for (const [path, name, extra] of searchProbes) for (const v of terms) {
    const r = await ask(b, 'GET', `${path}?${[extra, `${name}=${enc(v)}`].filter(Boolean).join('&')}`);
    if (r.status >= 500 || r.ms > 3000) say('  !', path, name, `(${v.length})`, short(v, 20), r.status, r.code ?? '', r.ms + 'ms', r.trace ?? '');
    else clean++;
}
say(`  ${clean} search probes clean (200/400, under 3s)`);

say('== exports (formula neutralization + the 1s ReDoS timeout of FormulaStartPattern)');
for (const fmt of ['Csv', 'Xlsx']) {
    const r = await ask(b, 'POST', '/api/v1/document-exports', { Format: fmt, Search: '' });
    say('  export', fmt, r.status, r.code ?? '', r.ms + 'ms', 'bytes=' + r.bytes.length, 'head=' + r.bytes.subarray(0, 8).toString('latin1').replace(/[^ -~]/g, '.'));
}
