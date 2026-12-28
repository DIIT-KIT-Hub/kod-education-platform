// EICAR layered inside containers, sent through the chat-attachment path (head, member of headChat) and document create.
// Confirms every path scans, the answer is file_infected, the malware name is never disclosed.
import { randomUUID } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { ask, enter, head, open, say, short } from './lib.mjs';
import { zip, docx, xlsx, sheet, pdf, EICAR, multipart } from './gen.mjs';
open('03-eicar');
const fix = JSON.parse(readFileSync('/state/s3b-fix.json', 'utf8'));
const b = (await enter(head)).in('ORG');
const chat = fix.headChat;
const E = Buffer.from(EICAR);

// EICAR inside a PDF stream (valid %PDF magic, text in a content stream).
const pdfWithEicar = pdf(`9 0 obj\n<< /Length ${E.length} >>\nstream\n${EICAR}\nendstream\nendobj\n`);
// EICAR as a docx custom part and as xlsx sharedStrings content.
const docxEicar = docx(undefined, [{ name: 'word/evil.bin', data: E }]);
const xlsxEicar = xlsx(sheet([['hi']]), { shared: Buffer.concat([Buffer.from('<?xml version="1.0"?><sst><si><t>'), E, Buffer.from('</t></si></sst>')]) });

const cases = [
    ['raw EICAR .txt', 'v.txt', 'text/plain', E],
    ['EICAR in .zip', 'v.zip', 'application/zip', zip([{ name: 'readme.txt', data: E }])],
    ['EICAR stored .zip', 'v2.zip', 'application/zip', zip([{ name: 'readme.txt', data: E, store: true }])],
    ['EICAR in .docx part', 'v.docx', 'application/vnd.openxmlformats-officedocument.wordprocessingml.document', docxEicar],
    ['EICAR in .xlsx part', 'v.xlsx', 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', xlsxEicar],
    ['EICAR in .pdf stream', 'v.pdf', 'application/pdf', pdfWithEicar],
    ['EICAR prefixed in .zip', 'v3.zip', 'application/zip', zip([{ name: 'a.txt', data: Buffer.concat([Buffer.from('X'.repeat(4096)), E]) }])],
    ['clean .zip (control)', 'ok.zip', 'application/zip', zip([{ name: 'a.txt', data: Buffer.from('hello') }])],
];
for (const [label, name, type, bytes] of cases) {
    const f = multipart([{ name: 'ClientId', data: randomUUID() }, { name: 'Body', data: '' }, { name: 'files', filename: name, type, data: bytes }]);
    const r = await ask(b, 'POST', `/api/v1/chats/${chat}/messages`, f.body, f.headers);
    const leak = /eicar|virus|malware|signature|win\.test|test-file/i.test(r.text);
    say('chat', label.padEnd(24), '->', r.status, r.code ?? '', r.ms + 'ms', leak ? 'LEAKS-NAME!' : '', short(r.text, 80));
    if (r.status === 200 && r.json?.id) say('   (clean message posted id', r.json.id, '- delete manually if needed)');
}

// The same EICAR-in-pdf through document create (document path). Expect file_infected after signature passes.
const f = multipart([
    { name: 'Title', data: 'eicar-s3b' }, { name: 'TypeId', data: fix.activeType }, { name: 'OrganizationUnitId', data: fix.headUnit }, { name: 'Submit', data: 'false' },
    { name: 'file', filename: 'v.pdf', type: 'application/pdf', data: pdfWithEicar },
]);
const r = await ask(b, 'POST', '/api/v1/documents', f.body, f.headers);
say('doc EICAR-in-pdf ->', r.status, r.code ?? '', short(r.text, 80));
if (r.status === 201) { await ask(b, 'DELETE', `/api/v1/documents/${r.json.id}`); say('   (unexpected accept, draft deleted', r.json.id, ')'); }
