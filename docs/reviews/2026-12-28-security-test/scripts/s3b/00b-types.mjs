import { writeFileSync } from 'node:fs';
import { ask, enter, head, clerk, open, say, short } from './lib.mjs';
import { pdf, multipart } from './gen.mjs';
open('00b-types');
const b = (await enter(head)).in('ORG');
const types = await b.get('/api/v1/document-types');
const list = Array.isArray(types) ? types : types.items ?? [];
say('types:', list.map(t => `${t.name}|${t.id.slice(0,8)}|active=${t.isActive}`).join('  '));
const fix = JSON.parse((await import('node:fs')).readFileSync('/state/s3b-fix.json', 'utf8'));
const active = list.find(t => t.isActive);
say('picked active:', active ? `${active.name} ${active.id}` : 'NONE');
// Try a clean create with the active type to confirm the form shape.
if (active) {
    const f = multipart([
        { name: 'Title', data: 'probe clean' }, { name: 'TypeId', data: active.id }, { name: 'OrganizationUnitId', data: fix.unit.id }, { name: 'Submit', data: 'false' },
        { name: 'file', filename: 'ok.pdf', type: 'application/pdf', data: pdf() },
    ]);
    const r = await ask(b, 'POST', '/api/v1/documents', f.body, f.headers);
    say('clean create ->', r.status, r.code, short(r.text, 200));
    if (r.status === 201) { await ask(b, 'DELETE', `/api/v1/documents/${r.json.id}`); fix.activeType = active.id; writeFileSync('/state/s3b-fix.json', JSON.stringify(fix, null, 1)); say('activeType saved, draft deleted'); }
}
// journals + chats for later probes
for (const p of ['/api/v1/journals', '/api/v1/registration/journals', '/api/v1/chats']) {
    try { const r = await b.get(p); const it = Array.isArray(r) ? r : r.items ?? []; say(p, '->', it.length, it[0] ? JSON.stringify(it[0]).slice(0,120) : ''); }
    catch (e) { say(p, 'ERR', e.status ?? e.message); }
}
