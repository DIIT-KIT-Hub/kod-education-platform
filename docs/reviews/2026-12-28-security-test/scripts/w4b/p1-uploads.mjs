// Upload-dependent Part 1 checks (needs clamd + processing): S3B-01 docx DTD, workbook huge shared strings,
// S3B-02 import form shapes, S10-04 direction-mark file names in chat / ticket / document uploads.
import { as, people, probe, line } from './lib.mjs';
import { docx, xlsx, multipart } from './gen.mjs';

const UNIT = '01a2b5a4-c08d-7f21-a353-c170a4abe717';
const TYPE = 'd0c70000-0000-7000-8000-000000000003';
const ROMANIUK = '01a2b5a5-1091-7c79-b4ee-cf5afeceb9a0';
const b = await as(people.admin);
const org = b.in('ORG');
const RLO = '\u202E', RLM = '\u200F';
const evilName = `rep${RLO}gnp${RLM}.pdf`; // after cleaning: repgnp.pdf
const pdf = Buffer.from('%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 200]>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF\n');

// ---- S3B-01: a .docx template whose document.xml carries a DTD ----
const dtdDoc = Buffer.from('<?xml version="1.0"?><!DOCTYPE w [<!ENTITY x SYSTEM "file:///etc/passwd">]><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p><w:r><w:t>&x;</w:t></w:r></w:p></w:body></w:document>');
{
    const f = multipart([{ name: 'TypeId', data: TYPE }, { name: 'Name', data: 'w4b-dtd-' + Date.now() }, { name: 'file', filename: 't.docx', type: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document', data: docx(dtdDoc) }]);
    const r = await probe(org, 'POST', '/api/v1/document-templates', f.body, f.headers);
    line('S3B-01 docx DTD template', { status: r.status, code: r.code, is500: r.status === 500 });
    if (r.status === 201 && r.json?.id) await probe(org, 'DELETE', `/api/v1/document-templates/${r.json.id}`);
}

// ---- workbook with huge shared strings (3M small entries, compresses tiny) ----
{
    const shared = Buffer.from(`<?xml version="1.0"?><sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" count="3000000" uniqueCount="3000000">${'<si><t>x</t></si>'.repeat(3000000)}</sst>`);
    const sheet = `<?xml version="1.0"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" t="s"><v>0</v></c></row></sheetData></worksheet>`;
    const f = multipart([{ name: 'file', filename: 'u.xlsx', type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', data: xlsx(sheet, { shared }) }]);
    const r = await probe(org, 'POST', '/api/v1/user-imports?dryRun=true', f.body, f.headers);
    line('workbook huge shared strings', { status: r.status, code: r.code, is500: r.status === 500, text: r.text.slice(0, 120) });
}

// ---- S3B-02: import form shapes ----
{
    // item lacking counterparties/fields/tags (the original null-list 500)
    const f1 = multipart([
        { name: 'OrganizationUnitId', data: UNIT }, { name: 'Commit', data: 'false' }, { name: 'TypeId', data: TYPE },
        { name: 'Items[0].File', data: '0' }, { name: 'Items[0].Title', data: 'w4b import' },
        { name: 'files', filename: 'a.pdf', type: 'application/pdf', data: pdf },
    ]);
    const r1 = await probe(org, 'POST', '/api/v1/document-imports', f1.body, f1.headers);
    line('S3B-02 item no counterparties', { status: r1.status, code: r1.code, is500: r1.status === 500 });
    // malformed: Items[0].File non-numeric
    const f2 = multipart([
        { name: 'OrganizationUnitId', data: UNIT }, { name: 'Commit', data: 'false' },
        { name: 'Items[0].File', data: 'abc' }, { name: 'files', filename: 'a.pdf', type: 'application/pdf', data: pdf },
    ]);
    const r2 = await probe(org, 'POST', '/api/v1/document-imports', f2.body, f2.headers);
    line('S3B-02 File=abc', { status: r2.status, code: r2.code, is500: r2.status === 500 });
    // empty form (no files)
    const f3 = multipart([{ name: 'OrganizationUnitId', data: UNIT }]);
    const r3 = await probe(org, 'POST', '/api/v1/document-imports', f3.body, f3.headers);
    line('S3B-02 no files', { status: r3.status, code: r3.code, is500: r3.status === 500 });
}

// ---- S10-04: direction marks in file names ----
// chat
{
    const chat = await probe(org, 'POST', '/api/v1/chats', { title: 'w4b-rlo', memberIds: [ROMANIUK] });
    const chatId = chat.json?.chatId ?? chat.json;
    if (typeof chatId === 'string') {
        const f = multipart([{ name: 'ClientId', data: crypto.randomUUID() }, { name: 'Body', data: '' }, { name: 'files', filename: evilName, type: 'application/pdf', data: pdf }]);
        const sent = await probe(org, 'POST', `/api/v1/chats/${chatId}/messages`, f.body, f.headers);
        const msgs = await probe(org, 'GET', `/api/v1/chats/${chatId}/messages`);
        const names = (msgs.json?.items ?? msgs.json ?? []).flatMap(m => (m.attachments ?? []).map(a => a.name ?? a.fileName));
        line('S10-04 chat attachment name', { sent: sent.status, names, hasMark: names.some(n => /[\u202A-\u202E\u2066-\u2069\u200E\u200F\u061C]/.test(n ?? '')) });
        await probe(org, 'DELETE', `/api/v1/chats/${chatId}`);
    } else line('S10-04 chat create fail', { status: chat.status, code: chat.code, text: chat.text.slice(0, 120) });
}
// ticket
{
    const f = multipart([{ name: 'Category', data: 'Other' }, { name: 'Priority', data: 'Low' }, { name: 'Subject', data: 'w4b rlo' }, { name: 'Description', data: 'x' }, { name: 'files', filename: evilName, type: 'application/pdf', data: pdf }]);
    const t = await probe(org, 'POST', '/api/v1/tickets', f.body, f.headers);
    const ticketId = t.json?.ticketId ?? t.json?.id ?? t.json;
    let names = [];
    if (typeof ticketId === 'string') {
        const card = await probe(org, 'GET', `/api/v1/tickets/${ticketId}`);
        names = (card.json?.attachments ?? card.json?.messages?.flatMap(m => m.attachments ?? []) ?? []).map(a => a.name ?? a.fileName);
    }
    line('S10-04 ticket attachment name', { create: t.status, ticketId: typeof ticketId === 'string', names, hasMark: names.some(n => /[\u202A-\u202E\u2066-\u2069\u200E\u200F\u061C]/.test(n ?? '')) });
}
// document
{
    const f = multipart([{ name: 'title', data: 'w4b rlo doc' }, { name: 'typeId', data: TYPE }, { name: 'organizationUnitId', data: UNIT }, { name: 'submit', data: 'false' }, { name: 'file', filename: evilName, type: 'application/pdf', data: pdf }]);
    const d = await probe(org, 'POST', '/api/v1/documents', f.body, f.headers);
    const docId = d.json?.id;
    let fileName = null;
    if (docId) { const card = await probe(org, 'GET', `/api/v1/documents/${docId}`); fileName = card.json?.fileName ?? card.json?.file?.name ?? card.json?.file?.fileName; await probe(org, 'DELETE', `/api/v1/documents/${docId}`); }
    line('S10-04 document file name', { create: d.status, fileName, hasMark: /[\u202A-\u202E\u2066-\u2069\u200E\u200F\u061C]/.test(fileName ?? '') });
}
