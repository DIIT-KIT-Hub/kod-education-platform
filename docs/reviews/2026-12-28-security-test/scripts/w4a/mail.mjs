// Sends one document to somebody for acknowledgement and leaves it unread: the cabinet writes an e-mail about two minutes later.
import { randomUUID } from 'node:crypto'; import { load, call, show } from './w4lib.mjs'; import { pdf } from './files.mjs';
const c = load('c'), p = '/o/ORG/api/v1'; const units = (await call(c, 'GET', `${p}/documents/author-units`, { full: true })).json, types = (await call(c, 'GET', `${p}/document-types`, { full: true })).json;
const ida = (await call(load('a'), 'GET', '/api/v1/auth/context', { full: true })).json.user.id; const f = new FormData();
for (const [k, v] of Object.entries({ Title: `W4A mail ${randomUUID()}`, TypeId: (types.items ?? types).find(x => x.isActive !== false && !(x.fields ?? []).some(y => y.isRequired)).id, OrganizationUnitId: (units.items ?? units)[0].id, Submit: 'true', 'Stages[0].Participants[0].UserId': ida, 'Stages[0].Participants[0].Role': 'Acknowledge' })) f.append(k, v);
f.append('file', new Blob([pdf('mail', 20000)], { type: 'application/pdf' }), 'mail.pdf'); show('document sent', await call(c, 'POST', `${p}/documents`, { form: f, body: f }));
