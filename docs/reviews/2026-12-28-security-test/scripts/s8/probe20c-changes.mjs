// Precisely check the `changes` jsonb of approve/decline/comment entries for comment/reason leakage.
import { makeWorld } from './s8lib.mjs';
const w = makeWorld();
try {
    const admin = (await w.as('b.karpenko@odc.local')).in('ORG');
    await admin.refresh();
    const items = (await admin.get('/api/v1/audit-entries?Trail=ORG&PageSize=100')).items ?? [];
    for (const act of ['documents.approved','documents.approval-declined','documents.deadline-moved','documents.annulment-started']) {
        const e = items.find(x => x.action === act);
        if (!e) { console.log(`${act}: (none in recent page)`); continue; }
        const ch = JSON.stringify(e.changes ?? null);
        console.log(`\n${act} changes (first 600):`);
        console.log('  ' + (ch ? ch.slice(0,600) : 'null'));
        // look for masked markers
        console.log('  has "***":', /\*\*\*/.test(ch||''), ' mentions Comment/Reason key:', /comment|reason|коментар/i.test(ch||''));
    }
} catch(e){ console.error('FAIL', e.message); }
console.log('DONE');
