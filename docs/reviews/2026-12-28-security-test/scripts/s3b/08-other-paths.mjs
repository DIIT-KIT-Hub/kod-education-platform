// Spot-checks on the remaining upload paths: signing/files refusal, ticket attachments, annex (shared engine).
import { randomUUID } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { ask, enter, head, open, say, short, made } from './lib.mjs';
import { zip, pdf, png, EICAR, multipart } from './gen.mjs';
open('08-other-paths');
const fix = JSON.parse(readFileSync('/state/s3b-fix.json', 'utf8'));
const b = (await enter(head)).in('ORG');
const E = Buffer.from(EICAR);

// (a) /signing/files must refuse before parsing: head's tax number is unconfirmed.
{
    const f = multipart([{ name: 'Format', data: 'CAdES' }, { name: 'Packaging', data: 'Detached' }, { name: 'Level', data: 'BES' },
        { name: 'signature', filename: 's.p7s', type: 'application/pkcs7-signature', data: Buffer.from('dummy') },
        { name: 'files', filename: 'd.pdf', type: 'application/pdf', data: pdf() }]);
    const r = await ask(b, 'POST', '/api/v1/signing/files', f.body, f.headers);
    say('signing/files (unconfirmed tax) ->', r.status, r.code ?? '', short(r.text, 70));
}

// (b) ticket attachments: only failing cases so no ticket is created.
for (const [label, name, type, bytes] of [
    ['EICAR in .zip', 'v.zip', 'application/zip', zip([{ name: 'a.txt', data: E }])],
    ['content mismatch (exe as .pdf)', 'x.pdf', 'application/pdf', Buffer.from('MZ\x90\x00 fake exe')],
    ['disallowed ext .html', 'x.html', 'text/html', Buffer.from('<h1>hi</h1>')],
]) {
    const f = multipart([{ name: 'Category', data: 'Question' }, { name: 'Priority', data: 'Normal' },
        { name: 'Subject', data: 's3b-' + randomUUID().slice(0, 6) }, { name: 'Description', data: 'test' },
        { name: 'files', filename: name, type, data: bytes }]);
    const r = await ask(b, 'POST', '/api/v1/tickets', f.body, f.headers);
    say('ticket', label.padEnd(30), '->', r.status, r.code ?? '', short(r.text, 60));
    if (r.status === 201 && r.json?.id) { made('ticket', r.json.id, label); say('  (unexpected ticket created', r.json.id, ')'); }
}

// (c) annex path: create a parent draft, add annexes with hostile files, then delete the parent.
{
    const pf = multipart([{ name: 'Title', data: 's3b-parent-' + randomUUID().slice(0, 6) }, { name: 'TypeId', data: fix.activeType }, { name: 'OrganizationUnitId', data: fix.headUnit }, { name: 'Submit', data: 'false' }, { name: 'file', filename: 'p.pdf', type: 'application/pdf', data: pdf() }]);
    const pr = await ask(b, 'POST', '/api/v1/documents', pf.body, pf.headers);
    say('parent create ->', pr.status, pr.code ?? '');
    if (pr.status === 201) {
        const pid = pr.json.id; made('document', pid, 'annex parent');
        for (const [label, name, type, bytes] of [
            ['EICAR in .pdf stream', 'a.pdf', 'application/pdf', pdf(`9 0 obj\n<< /Length ${E.length} >>\nstream\n${EICAR}\nendstream\nendobj\n`)],
            ['content mismatch', 'a.pdf', 'application/pdf', png(8, 8)],
            ['valid annex', 'a.pdf', 'application/pdf', pdf()],
        ]) {
            const af = multipart([{ name: 'Title', data: 'annex-' + randomUUID().slice(0, 6) }, { name: 'TypeId', data: fix.activeType }, { name: 'file', filename: name, type, data: bytes }]);
            const ar = await ask(b, 'POST', `/api/v1/documents/${pid}/annexes`, af.body, af.headers);
            say('annex', label.padEnd(22), '->', ar.status, ar.code ?? '', short(ar.text, 50));
        }
        const d = await ask(b, 'DELETE', `/api/v1/documents/${pid}`);
        say('parent delete ->', d.status, d.code ?? '');
    }
}
say('done');
