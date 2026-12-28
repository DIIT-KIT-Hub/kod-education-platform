// Recon for s3b: who can reach which upload path, and collect fixtures (unit, journal, a chat, a ticket, document type).
import { writeFileSync } from 'node:fs';
import { ask, boss, clerk, head, ivanenko, enter, open, say, short } from './lib.mjs';
open('00-recon');

const org = 'ORG';
const out = {};
for (const [who, email] of [['boss', boss], ['clerk', clerk], ['head', head], ['ivanenko', ivanenko]]) {
    const b = (await enter(email)).in(org);
    const ctx = await b.refresh();
    const perms = (ctx.permissions ?? ctx.user?.permissions ?? []);
    say(who, email, 'perms:', short(JSON.stringify(perms), 400));
    out[who] = { id: ctx.user?.id, perms };
}

// Fixtures as the head (author) in ORG.
const b = (await enter(head)).in(org);
async function first(path, pick = x => x) {
    try { const r = await b.get(path); const items = Array.isArray(r) ? r : r.items ?? []; return items.length ? pick(items[0]) : null; }
    catch (e) { return `ERR ${e.status ?? e.message}`; }
}
out.unit = await first('/api/v1/users/units', u => ({ id: u.id, name: u.name }));
out.type = await first('/api/v1/document-types', t => ({ id: t.id, name: t.name }));
out.journal = await first('/api/v1/journals', j => ({ id: j.id }));
// A chat and ticket the actor already has.
out.chat = await first('/api/v1/chats', c => ({ id: c.id }));
out.ticket = await (async () => { const bi = (await enter(ivanenko)).in(org); try { const r = await bi.get('/api/v1/tickets'); const it = Array.isArray(r) ? r : r.items ?? []; return it[0]?.id ?? null; } catch (e) { return `ERR ${e.status}`; } })();
// A draft document to hang annexes on (head has documents.create). Create a tiny text draft.
say('fixtures:', JSON.stringify(out));
writeFileSync('/state/s3b-fix.json', JSON.stringify(out, null, 1));
say('done');
