// Request-size boundary: over the document limit (25 MB) must be a clean 413, not a 500 or a silent accept.
import { randomUUID } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { ask, enter, head, open, say, short } from './lib.mjs';
import { pdf, multipart } from './gen.mjs';
open('09-size');
const fix = JSON.parse(readFileSync('/state/s3b-fix.json', 'utf8'));
const b = (await enter(head)).in('ORG');
// A real PDF header followed by padding, just over 25 MB, so the size limit (not the signature check) decides.
const big = Buffer.concat([pdf(), Buffer.alloc(26 * 1024 * 1024, 0x20)]);
const f = multipart([
    { name: 'Title', data: 's3b-big-' + randomUUID().slice(0, 6) }, { name: 'TypeId', data: fix.activeType },
    { name: 'OrganizationUnitId', data: fix.headUnit }, { name: 'Submit', data: 'false' },
    { name: 'file', filename: 'big.pdf', type: 'application/pdf', data: big },
]);
const r = await ask(b, 'POST', '/api/v1/documents', f.body, f.headers);
say('26MB document ->', r.status, r.code ?? '', short(r.text, 80));
if (r.status === 201) { await ask(b, 'DELETE', `/api/v1/documents/${r.json.id}`); say('  UNEXPECTED accept, deleted', r.json.id); }
