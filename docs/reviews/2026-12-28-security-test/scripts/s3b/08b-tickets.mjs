// Ticket attachment file checks with a valid category (only failing cases, so no ticket is created).
import { randomUUID } from 'node:crypto';
import { ask, enter, head, open, say, short } from './lib.mjs';
import { zip, EICAR, multipart } from './gen.mjs';
open('08b-tickets');
const b = (await enter(head)).in('ORG');
const E = Buffer.from(EICAR);
for (const [label, name, type, bytes] of [
    ['EICAR in .zip', 'v.zip', 'application/zip', zip([{ name: 'a.txt', data: E }])],
    ['content mismatch exe/.pdf', 'x.pdf', 'application/pdf', Buffer.from('MZ\x90\x00 fake exe')],
    ['disallowed ext .html', 'x.html', 'text/html', Buffer.from('<h1>hi</h1>')],
]) {
    const f = multipart([{ name: 'Category', data: 'Question' }, { name: 'Priority', data: 'Normal' },
        { name: 'Subject', data: 's3b-' + randomUUID().slice(0, 6) }, { name: 'Description', data: 'test' },
        { name: 'files', filename: name, type, data: bytes }]);
    const r = await ask(b, 'POST', '/api/v1/tickets', f.body, f.headers);
    say('ticket', label.padEnd(26), '->', r.status, r.code ?? '', short(r.text, 60));
    if (r.status === 201 && r.json?.id) say('  UNEXPECTED ticket created', r.json.id);
}
