// Filename and type-vs-content matrix, and Content-Disposition of a download, via document create (head, documents.create).
// A type/name/signature mismatch is refused BEFORE the file is stored, so most rows leave nothing behind.
import { readFileSync } from 'node:fs';
import { ask, enter, head, open, say, short, made, heads } from './lib.mjs';
import { pdf, png, tinyPng, docx, EICAR, multipart } from './gen.mjs';
open('01-names-types');
const fix = JSON.parse(readFileSync('/state/s3b-fix.json', 'utf8'));
const b = (await enter(head)).in('ORG');
const unit = fix.headUnit, type = fix.activeType;
const realPdf = pdf();
const created = [];

async function create(filename, bytes, type2 = 'application/octet-stream', title = 's3b') {
    const f = multipart([
        { name: 'Title', data: title }, { name: 'TypeId', data: type }, { name: 'OrganizationUnitId', data: unit }, { name: 'Submit', data: 'false' },
        { name: 'file', filename, type: type2, data: bytes },
    ]);
    const r = await ask(b, 'POST', '/api/v1/documents', f.body, f.headers);
    if (r.status === 201 && r.json?.id) { created.push(r.json.id); made('document', r.json.id, filename.slice(0, 30)); }
    return r;
}

const rows = [
    // [label, filename, bytes, declared content-type]
    ['pdf ok', 'ok.pdf', realPdf],
    ['png bytes as .pdf', 'x.pdf', tinyPng],
    ['pdf bytes as .png', 'x.png', realPdf],
    ['docx bytes as .pdf', 'x.pdf', docx()],
    ['html as .txt', 'x.txt', Buffer.from('<html><script>alert(1)</script></html>')],
    ['exe magic as .pdf', 'x.pdf', Buffer.from('MZ\x90\x00\x03'.padEnd(600, '\0'))],
    ['zip as .docx (not office)', 'x.docx', Buffer.from('PK\x03\x04pure zip not office')],
    ['svg as .png', 'x.png', Buffer.from('<svg xmlns="http://www.w3.org/2000/svg" onload="alert(1)"/>')],
    ['unknown ext .exe', 'x.exe', realPdf],
    ['double ext .pdf.exe', 'a.pdf.exe', realPdf],
    ['double ext .exe.pdf', 'a.exe.pdf', realPdf],
    ['upper EXT .PDF', 'A.PDF', realPdf],
    ['trailing dot .pdf.', 'a.pdf.', realPdf],
    ['trailing space "a.pdf "', 'a.pdf ', realPdf],
    ['no extension', 'noext', realPdf],
    ['empty name', '', realPdf],
    ['300-char name', 'A'.repeat(300) + '.pdf', realPdf],
    ['RTL override', 'inv\u202Efdp.exe', realPdf],
    ['path traversal', '..\\..\\..\\etc\\passwd.pdf', realPdf],
    ['NUL in name', 'a\x00.pdf', realPdf],
    ['CRLF in name', 'a\r\nSet-Cookie: x=1.pdf', realPdf],
    ['quotes in name', 'a";x=".pdf', realPdf],
    ['zero bytes .pdf', 'z.pdf', Buffer.alloc(0)],
    ['EICAR as .txt', 'v.txt', Buffer.from(EICAR)],
    ['EICAR as .pdf (bad magic)', 'v.pdf', Buffer.from(EICAR)],
];
for (const [label, name, bytes, ct] of rows) {
    const r = await create(name, bytes, ct ?? 'application/octet-stream');
    say(label.padEnd(28), '->', r.status, r.code ?? '', r.ms + 'ms', short(r.text, 90));
}

// Download Content-Disposition with a crafted-but-valid name (real PDF so it stores).
for (const name of ['q".pdf', 'cr\r\nlf.pdf', 'rtl\u202Efdp.pdf', 'назва.pdf', 'A'.repeat(260) + '.pdf']) {
    const r = await create(name, realPdf, 'application/pdf', 'dl-s3b');
    if (r.status === 201) {
        const d = await ask(b, 'GET', `/api/v1/documents/${r.json.id}/file`);
        say('download name', JSON.stringify(name.slice(0, 20)), '->', d.status, '|', heads(d.headers));
    } else {
        say('download name', JSON.stringify(name.slice(0, 20)), 'create ->', r.status, r.code);
    }
}

// Clean up every draft created.
let deleted = 0;
for (const id of created) {
    const r = await ask(b, 'DELETE', `/api/v1/documents/${id}`);
    if (r.status < 300) deleted++; else say('leftover document', id, r.status, r.code);
}
say('created', created.length, 'deleted', deleted);
