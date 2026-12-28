// Crafted PDFs as document files (head): create stores (magic+size only), worker indexing stays robust.
// Then range + conditional-request checks on a stored file download.
import { readFileSync } from 'node:fs';
import { ask, enter, head, open, say, short, heads, made } from './lib.mjs';
import { pdf, multipart } from './gen.mjs';
open('07-pdf-download');
const fix = JSON.parse(readFileSync('/state/s3b-fix.json', 'utf8'));
const b = (await enter(head)).in('ORG');

const deepArray = '9 0 obj\n' + '['.repeat(500) + '1' + ']'.repeat(500) + '\nendobj\n';
const hugeStream = `9 0 obj\n<< /Length 50 /Filter /FlateDecode >>\nstream\n${'x'.repeat(50)}\nendstream\nendobj\n`;
const pdfs = [
    ['valid small pdf', pdf()],
    ['2000-page pdf', pdf('', 2000)],
    ['deeply nested array', pdf(deepArray)],
    ['bad flate stream', pdf(hugeStream)],
    ['%PDF then garbage', Buffer.concat([Buffer.from('%PDF-1.7\n'), Buffer.alloc(2048, 0x41)])],
];
const created = [];
for (const [label, bytes] of pdfs) {
    const f = multipart([
        { name: 'Title', data: 'pdf-s3b-' + label.replace(/\W+/g, '-') }, { name: 'TypeId', data: fix.activeType },
        { name: 'OrganizationUnitId', data: fix.headUnit }, { name: 'Submit', data: 'false' },
        { name: 'file', filename: 'd.pdf', type: 'application/pdf', data: bytes },
    ]);
    const r = await ask(b, 'POST', '/api/v1/documents', f.body, f.headers);
    say('create', label.padEnd(22), '->', r.status, r.code ?? '', r.ms + 'ms', short(r.text, 60));
    if (r.status === 201 && r.json?.id) { created.push([r.json.id, label]); made('document', r.json.id, label); }
}

// Give the worker time to attempt indexing, then look for a crash.
await new Promise(r => setTimeout(r, 15000));

// Download the first stored file: default, HEAD, range, conditional (If-Range / If-None-Match).
if (created.length) {
    const id = created[0][0];
    const full = await ask(b, 'GET', `/api/v1/documents/${id}/file`);
    say('download default ->', full.status, 'len', full.bytes?.length, '|', heads(full.headers));
    const etag = full.headers['etag'], lastMod = full.headers['last-modified'];
    const rng = await ask(b, 'GET', `/api/v1/documents/${id}/file`, null, { Range: 'bytes=0-9' });
    say('range 0-9 ->', rng.status, 'len', rng.bytes?.length, 'content-range=', rng.headers['content-range'] ?? '(none)');
    const rngBad = await ask(b, 'GET', `/api/v1/documents/${id}/file`, null, { Range: 'bytes=99999999-' });
    say('range past end ->', rngBad.status, 'content-range=', rngBad.headers['content-range'] ?? '(none)');
    const multi = await ask(b, 'GET', `/api/v1/documents/${id}/file`, null, { Range: 'bytes=0-1,5-9,2-3' });
    say('multi-range ->', multi.status, 'content-type=', multi.headers['content-type'], 'len', multi.bytes?.length);
    if (etag) { const cond = await ask(b, 'GET', `/api/v1/documents/${id}/file`, null, { 'If-None-Match': etag }); say('if-none-match ->', cond.status, '(304 expected)'); }
    say('etag=', etag ?? '(none)', 'last-modified=', lastMod ?? '(none)');
}

let deleted = 0;
for (const [id] of created) { const r = await ask(b, 'DELETE', `/api/v1/documents/${id}`); if (r.status < 300) deleted++; else say('leftover doc', id, r.status, r.code); }
say('created', created.length, 'deleted', deleted);
