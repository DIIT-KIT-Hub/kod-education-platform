// Finishes the fixture: author units for head and clerk and boss, an active type, head's own chat for attachments.
import { readFileSync, writeFileSync } from 'node:fs';
import { ask, enter, head, clerk, boss, open, say } from './lib.mjs';
open('00c-fix');
const fix = JSON.parse(readFileSync('/state/s3b-fix.json', 'utf8'));
for (const [who, email] of [['head', head], ['clerk', clerk], ['boss', boss]]) {
    const b = (await enter(email)).in('ORG');
    try {
        const r = await b.get('/api/v1/documents/author-units');
        const u = Array.isArray(r) ? r : r.items ?? [];
        fix[who + 'Unit'] = u[0]?.id ?? null;
        say(who, 'author-units', u.map(x => `${x.name}|${x.id.slice(0,8)}`).join(', '));
    } catch (e) { say(who, 'author-units ERR', e.status); }
}
fix.activeType = 'd0c70000-0000-7000-8000-000000000001'; // Наказ, active
// head's own chat
const b = (await enter(head)).in('ORG');
try { const r = await b.get('/api/v1/chats'); const it = Array.isArray(r) ? r : r.items ?? []; fix.headChat = it[0]?.id ?? null; } catch { /* */ }
writeFileSync('/state/s3b-fix.json', JSON.stringify(fix, null, 1));
say('fix:', JSON.stringify(fix));
