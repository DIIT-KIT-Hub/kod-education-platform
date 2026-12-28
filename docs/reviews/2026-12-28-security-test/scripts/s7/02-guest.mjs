// Rule 1: a guest of an organization, before the sending, after it, during a correction and taken off the route.
import { readFileSync } from 'node:fs';
import { enter, ask, row, flush, say, short, until, idOf, T, state, store, form, txt, cell, norm, mail, sleep } from './lib.mjs';
import { doc, edit, send, withdraw, message, Memo } from './common.mjs';
const A = await enter('k.sydorenko'), G = await enter('h.stelmakh');
const g = idOf('h.stelmakh'), t = idOf('k.ponomarenko'), tag = 's7' + Date.now().toString(36), O = '/o/ORG/api/v1';
const get = (b, p) => ask(b, 'GET', O + p);
let r = await get(G, '/documents'); row('before', 'register of ORG for a stranger', r, r.status === 403);
const D = await doc(A, 'ORG', { title: `Гість ${tag} перша`, tags: [tag], stages: [[[g, 'Approve'], [t, 'Approve']]] });
const P = await doc(A, 'ORG', { title: `Прихований ${tag}`, tags: [tag + 'x'], stages: [[[t, 'Approve']]], submit: true });
state.guest = { doc: D.id, hidden: P.id, unit: D.unit, tag }; store();
await sleep(6000);
r = await get(G, `/documents/${D.id}`); row('draft', 'card of a draft naming the guest', r, [403, 404].includes(r.status));
r = await ask(A, 'POST', `${O}/documents/${D.id}/links`, { documentId: P.id, kind: 'Related' }); say('link', cell(r));
r = await send(A, 'ORG', D.id); row('send', 'author sends', r, r.status < 300);
const took = await until(async () => (await ask(G, 'GET', `${O}/documents/${D.id}`)).status === 200, 90);
row('sent', 'card opens to the guest', `after ${took} ms`, took !== null);
const only = async (what, p, n = 1) => { const x = await get(G, p); const items = x.json?.items ?? x.json; const len = Array.isArray(items) ? items.length : -1; const leak = x.text.includes('Прихований') || x.text.includes(P.id); row('sent', what, `${cell(x)} items=${len} total=${x.json?.totalCount ?? x.json?.total}`, x.status >= 400 || (len <= n && !leak), leak ? 'LEAK' : ''); return x; };
await only('register', '/documents');
for (const s of ['All', 'Mine', 'Awaiting', 'Participating', 'Archive', 'Drafts', 'Unit', 'Organization']) await only(`scope ${s}`, `/documents?scope=${s}&pageSize=100`);
await only('search by the hidden title', `/documents?search=${encodeURIComponent('Прихований')}`, 0);
await only('search in the texts', `/documents?content=true&search=${encodeURIComponent('версія')}`);
for (const f of [`authorId=${idOf('k.sydorenko')}`, `unitId=${D.unit}`, `typeId=${Memo}`, `tags=${tag}x`, `participantId=${t}`, `counterpartyId=${T.ORG.counterparty}`, `caseFileId=${T.ORG.caseFile}`, 'status=InSigning', 'overdue=true', 'showAnnexes=true', 'sortBy=Author', `exclude=${D.id}`]) await only(`filter ${f.replace(/=.*/, '')}`, `/documents?${f}`);
for (const p of ['/documents/tags', '/documents/filter-people', '/documents/filter-units', '/document-types', '/documents/author-units', '/documents/signers', '/documents/overview', '/home', '/registration-journals', '/counterparties', '/case-files', '/resolutions', '/resolutions/people', '/contracts', '/contracts/people', '/appeals', '/letterheads', '/saved-routes', '/signer-groups', '/organization-units', '/users']) { const x = await get(G, p); const l = x.json?.items ?? x.json; say('list', p, cell(x), Array.isArray(l) ? l.length : short(x.text, 160)); }
for (const s of ['', '/links', '/history', '/comments', '/views', '/annexes', '/registration', '/resolutions', '/acquaintance', '/case-file', '/contract', '/checks', '/capture', '/verification', '/verification-code', '/signatures', '/edit', '/long-term-copies', '/file']) {
    const x = await get(G, `/documents/${D.id}${s}`), y = await get(G, `/documents/${P.id}${s}`);
    const leak = /Прихований/.test(x.text) || x.text.includes(P.id); row('sub', `own ${s || 'card'} (hidden twin ${cell(y)})`, cell(x), !leak && y.status >= 400, leak ? 'LEAK' : short(x.text, 130)); }
// The person cannot bring anybody in, begin a group or list the staff.
const who = T.ORG.user, posts = [
    ['a new document', 'POST', '/documents', form([['title', 'Гостя'], ['typeId', Memo], ['organizationUnitId', D.unit], ['submit', false], ['file', txt()]])],
    ['a group chat', 'POST', '/chats', { title: 'Гостя', memberIds: [t] }],
    ['a link', 'POST', `/documents/${D.id}/links`, { documentId: P.id, kind: 'Related' }],
    ['an annex', 'POST', `/documents/${D.id}/annexes`, form([['title', 'x'], ['file', txt()]])],
    ['a resolution', 'POST', `/documents/${D.id}/resolutions`, { text: 'x', isControlled: false, assignees: [{ userId: t, part: 'Responsible' }] }],
    ['an acquaintance round', 'POST', `/documents/${D.id}/acquaintance/rounds`, { recipients: [{ kind: 'Person', id: t }] }],
    ['a public code', 'POST', `/documents/${D.id}/verification-code`, {}],
    ['a deadline', 'PUT', `/documents/${D.id}/deadline`, { day: '2027-03-01', reason: 'x', submittedAt: '2026-12-28T00:00:00Z', stage: 1 }],
    ['the withdrawal', 'PUT', `/documents/${D.id}/status`, { status: 'Draft' }], ['the archiving', 'PUT', `/documents/${D.id}/status`, { status: 'Archived' }],
    ['the deletion', 'DELETE', `/documents/${D.id}`], ['an export', 'POST', '/document-exports', { format: 'Csv' }],
    ['a saved route', 'POST', '/saved-routes', { name: 'x', isShared: false, stages: [{ participants: [{ userId: t, role: 'Sign' }] }] }],
    ['approval of the hidden one', 'POST', `/documents/${P.id}/approval`, { submittedAt: '2026-12-28T00:00:00Z' }]];
for (const [n, m, p, b] of posts) { const x = await ask(G, m, O + p, b); row('act', n, x, x.status >= 400); }
for (const q of ['Іван', 'ко', '@odc.local', 'k.ponomarenko@', mail('k.ponomarenko')]) { const x = await get(G, `/chats/people?term=${encodeURIComponent(q)}`); const n = x.json?.length ?? 0; row('picker', `chat people «${q}»`, `${x.status} ${n}`, q === mail('k.ponomarenko') ? n <= 1 : n === 0, short(x.text, 220)); }
// Correction: the guest reads what was sent.
const before = await get(G, `/documents/${D.id}`), fileBefore = await get(G, `/documents/${D.id}/file`);
r = await withdraw(A, 'ORG', D.id); say('withdrawn', cell(r), short(r.text));
r = await edit(A, 'ORG', D.id, { title: `Гість ${tag} ТАЄМНА ПРАВКА`, tags: [tag, tag + 'secret'], unit: D.unit, stages: [[[g, 'Approve'], [t, 'Approve']]], text: 'НОВИЙ ТАЄМНИЙ ТЕКСТ' }); say('edited', cell(r), short(r.text));
for (const [n, p] of [['card', `/documents/${D.id}`], ['register', '/documents'], ['search new title', `/documents?search=${encodeURIComponent('ТАЄМНА')}`], ['filter new tag', `/documents?tags=${tag}secret`], ['tags', '/documents/tags'], ['history', `/documents/${D.id}/history`], ['notifications', '/notifications']]) { const x = await get(G, p); row('correction', n, x, !/ТАЄМН|secret/.test(x.text), short(x.text, 120)); }
const fileNow = await get(G, `/documents/${D.id}/file`); row('correction', 'file is the one sent', fileNow, fileNow.status >= 400 || fileNow.bytes.equals(fileBefore.bytes));
const et = fileBefore.headers.get('etag'); say('file cache headers', fileBefore.headers.get('cache-control'), 'etag', !!et);
r = await get(A, `/documents/${D.id}/file`); row('correction', 'the author reads the new one (twin)', r, !r.bytes.equals(fileBefore.bytes));
// Taken off the route.
r = await edit(A, 'ORG', D.id, { title: `Гість ${tag} без гостя`, unit: D.unit, stages: [[[t, 'Approve']]] }); say('taken off', cell(r), short(r.text));
for (const s of ['', '/file', '/history', '/comments']) { const x = await get(G, `/documents/${D.id}${s}`); row('off', `document${s}`, x, [403, 404].includes(x.status)); }
await sleep(8000);
r = await ask(G, 'GET', '/api/v1/notifications?pageSize=50'); row('off', 'notifications no longer quote it', `${r.status} ${(r.json?.items ?? []).filter(n => n.entityId === D.id).map(n => n.kind + ':' + (n.subject || '(erased)')).join(', ')}`, !r.text.includes(tag));
r = await send(A, 'ORG', D.id); say('sent again without the guest', cell(r)); await sleep(5000);
r = await get(G, `/documents/${D.id}`); row('off', 'still closed after the new sending', r, [403, 404].includes(r.status));
const y = await ask(G, 'GET', `${O}/documents/00000000-0000-7000-8000-0000000000aa`); row('off', 'same answer as for a document that does not exist', cell(r), norm(r) === norm(y));
flush('02-guest');
