// S7-01: a guest begins no 1:1 chat by identifier alone; with the whole address beside it, yes.
import { as, world, people, probe, line, sleep } from './lib.mjs';
const UNIT = '01a2b5a4-c08d-7f21-a353-c170a4abe717'; // Дирекція
const TYPE = 'd0c70000-0000-7000-8000-000000000003'; // Службова записка
const KOSTIUK = '01a2b5a5-3cbb-780f-a198-de5575315173'; // k.kostiuk (FUND only → guest in ORG)
const ROMANIUK = '01a2b5a5-1091-7c79-b4ee-cf5afeceb9a0'; // m.romaniuk (ORG employee, shares no chat with the guest)

const authorB = await as(people.admin);
const author = authorB.in('ORG');
const pdf = Buffer.from('%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 200]>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF\n');

// create + send a doc naming the guest (Approve), via step-up-free documents.create
const form = new FormData();
for (const [k, v] of Object.entries({ title: `w4b-guest-${Date.now()}`, typeId: TYPE, organizationUnitId: UNIT, 'stages[0].participants[0].userId': KOSTIUK, 'stages[0].participants[0].role': 'Approve', submit: 'true' })) form.append(k, v);
form.append('file', new Blob([pdf], { type: 'application/pdf' }), 'w4b.pdf');
const made = await probe(author, 'POST', '/api/v1/documents', form);
line('create+send doc', { status: made.status, code: made.code, id: made.json?.id, text: made.status >= 300 ? made.text.slice(0, 160) : '' });
const docId = made.json?.id;
if (!docId) process.exit(0);

// as the guest, wait for admission
const guestB = await as(people.fund);
const guest = guestB.in('ORG', true);
let seen = false;
for (let i = 0; i < 18 && !seen; i++) { const r = await probe(guest, 'GET', `/api/v1/documents/${docId}`); if (r.status === 200) seen = true; else await sleep(3000); }
line('guest sees sent doc', { seen });

// S7-01 proper: open-direct with id-only, wrong-email, whole-email
const idOnly = await probe(guest, 'POST', '/api/v1/chats/direct', { userId: ROMANIUK });
line('S7-01 id only', { status: idOnly.status, code: idOnly.code, chat: idOnly.json?.chatId ?? idOnly.json });
const wrongEmail = await probe(guest, 'POST', '/api/v1/chats/direct', { userId: ROMANIUK, email: 'nobody-else@odc.local' });
line('S7-01 wrong email', { status: wrongEmail.status, code: wrongEmail.code });
const rightEmail = await probe(guest, 'POST', '/api/v1/chats/direct', { userId: ROMANIUK, email: 'm.romaniuk@odc.local' });
line('S7-01 whole email', { status: rightEmail.status, chat: rightEmail.json?.chatId ?? rightEmail.json });
const createdChat = rightEmail.json?.chatId ?? rightEmail.json;

// also: a guest cannot search ORG staff by a fragment, only by whole address
const frag = await probe(guest, 'GET', '/api/v1/chats/people?term=rom');
const whole = await probe(guest, 'GET', `/api/v1/chats/people?term=${encodeURIComponent('m.romaniuk@odc.local')}`);
line('guest picker fragment', { status: frag.status, n: frag.json?.length });
line('guest picker whole email', { status: whole.status, n: whole.json?.length });

// cleanup: delete the chat (guest) and the doc (author)
if (createdChat && typeof createdChat === 'string') { const d = await probe(guest, 'DELETE', `/api/v1/chats/${createdChat}`); line('cleanup chat', { status: d.status }); }
const dd = await probe(author, 'DELETE', `/api/v1/documents/${docId}`);
line('cleanup doc (delete)', { status: dd.status, code: dd.code });
if (dd.status >= 300) { // a sent doc may need withdraw+archive; try archive
    const a = await probe(author, 'PUT', `/api/v1/documents/${docId}/status`, { status: 'Archived' });
    line('cleanup doc (archive)', { status: a.status, code: a.code });
}
