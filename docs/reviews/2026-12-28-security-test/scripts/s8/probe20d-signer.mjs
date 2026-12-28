import { makeWorld } from './s8lib.mjs';
const w = makeWorld();
try {
    const admin = (await w.as('b.karpenko@odc.local')).in('ORG');
    await admin.refresh();
    const items = (await admin.get('/api/v1/audit-entries?Trail=ORG&PageSize=100')).items ?? [];
    const e = items.find(x => x.action === 'documents.approval-declined');
    for (const c of (e?.changes ?? [])) {
        if (/Signer|Comment|Reason/i.test(JSON.stringify(c))) {
            console.log('entity=', c.entity, 'state=', c.state);
            for (const side of ['before','after']) {
                const o = c[side]; if (!o) continue;
                for (const [k,v] of Object.entries(o)) if (/comment|reason|refus|declin/i.test(k)) console.log(`  ${side}.${k} = ${JSON.stringify(v)}`);
            }
        }
    }
    // also: a document comment entry (documents.commented) — the body must be masked
    const cm = items.find(x => x.action === 'documents.commented');
    if (cm) { console.log('\ndocuments.commented details=', cm.details); for (const c of cm.changes??[]) { const o=c.after||c.before||{}; for(const[k,v]of Object.entries(o)) if(/body|text|comment/i.test(k)) console.log(`  ${c.entity}.${k}=${JSON.stringify(v)}`);} }
} catch(e){ console.error('FAIL', e.message); }
console.log('DONE');
