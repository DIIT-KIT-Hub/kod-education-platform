// The export of the register as a person: both formats, formulas in a title, and that a key cannot ask for it (X01 of 16).
import { as, begin, end, note, people, probe } from './lib.mjs';

begin('exports');
const user = (await as(people.user)).in('ORG');
const title = '=HYPERLINK("https://x.test","s5")';
const units = await user.get('/api/v1/documents/author-units');
const form = new FormData();
form.append('title', title);
form.append('typeId', 'd0c70000-0000-7000-8000-000000000003');
form.append('organizationUnitId', units[0].id);
form.append('file', new Blob([Buffer.from('%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Kids[]/Count 0>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF\n')], { type: 'application/pdf' }), 's5.pdf');
const doc = await probe(user, 'POST', '/api/v1/documents', form);
note('X10', 'a draft whose title is a formula', '201', `${doc.status} ${doc.code ?? ''}`, doc.status === 201);
for (const format of ['Csv', 'Xlsx', 'Exe']) {
    const a = await probe(user, 'POST', '/api/v1/document-exports', { format, scope: 'Authored' });
    const line = a.text.split('\n').find(l => l.includes('HYPERLINK'))?.slice(0, 160);
    note(`X11-${format}`, `export ${format}`, format === 'Exe' ? '400' : 'a file', `${a.status} ${a.headers.get('content-type')} ${a.code ?? ''} ${format === 'Csv' ? `line: ${line}` : ''}`, format === 'Exe' ? a.status === 400 : a.status === 200);
}
if (doc.json?.id) {
    const gone = await probe(user, 'DELETE', `/api/v1/documents/${doc.json.id}`);
    note('X12', 'the draft deleted', '204', String(gone.status), gone.status < 300);
}
end();
