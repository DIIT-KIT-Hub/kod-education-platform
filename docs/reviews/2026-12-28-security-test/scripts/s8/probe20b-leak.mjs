// Check whether approve-comment / decline-reason / deadline reason / annulment reason leak into audit details.
import { makeWorld } from './s8lib.mjs';
const w = makeWorld();
try {
    const admin = (await w.as('b.karpenko@odc.local')).in('ORG');
    await admin.refresh();
    const items = (await admin.get('/api/v1/audit-entries?Trail=ORG&PageSize=100')).items ?? [];
    const hit = items.filter(e => /race/i.test(JSON.stringify(e)));
    console.log('entries containing "race":', hit.length);
    for (const e of hit.slice(0,5)) console.log('  ', JSON.stringify(e).slice(0,300));
    console.log('\n-- documents.approved / approval-declined details --');
    for (const e of items.filter(e => ['documents.approved','documents.approval-declined'].includes(e.action)).slice(0,6)) {
        console.log(`  ${e.action}: details="${e.details}"`);
    }
    // show the full field set of one approved entry
    const one = items.find(e => e.action === 'documents.approved');
    if (one) console.log('\nfields of an approved entry:', Object.keys(one).join(','));
} catch(e){ console.error('FAIL', e.message); }
console.log('DONE');
