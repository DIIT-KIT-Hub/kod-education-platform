// Block 20: audit-entries robustness, completeness, leak check.
import { makeWorld } from './s8lib.mjs';
const w = makeWorld();
async function raw(there, method, path, body){ const r=await there.send(method,path,body); let code=null,detail=null; try{const j=JSON.parse(r.text);code=j.code;detail=j.detail??j.title;}catch{} return {status:r.status,code,detail,text:r.text}; }

try {
    const admin = (await w.as('b.karpenko@odc.local')).in('ORG');
    await admin.refresh();
    console.log('== audit-entries robustness ==');
    const cases = [
        ['valid ORG', '/api/v1/audit-entries?Trail=ORG&PageSize=5'],
        ['platform', '/api/v1/audit-entries?Trail=platform&PageSize=5'],
        ['nonexistent trail', '/api/v1/audit-entries?Trail=ZZZNOPE&PageSize=5'],
        ['trail with quote', "/api/v1/audit-entries?Trail=' OR 1=1--&PageSize=5"],
        ['From>To', '/api/v1/audit-entries?From=2027-01-01&To=2020-01-01&PageSize=5'],
        ['Action weird', '/api/v1/audit-entries?Action=%00%ff&PageSize=5'],
        ['huge page', '/api/v1/audit-entries?Page=2147483647&PageSize=200'],
        ['negative page', '/api/v1/audit-entries?Page=-1&PageSize=-5'],
        ['KnownTotal huge', '/api/v1/audit-entries?Trail=ORG&KnownTotal=2147483647&Page=2&PageSize=5'],
    ];
    for (const [name, path] of cases) {
        const r = await raw(admin, 'GET', path);
        console.log(`  [${name}] ${r.status} ${r.code??''} ${(r.detail??'').slice(0,60)}`);
    }

    console.log('\n== completeness: entries for s8 docs I created ==');
    const doc = '01a2ba22-3377-79a4-bdd4-b4c96c9ce223';
    // search by action prefixes around the doc; audit has no per-entity filter, so scan recent ORG trail
    const recent = await admin.get('/api/v1/audit-entries?Trail=ORG&PageSize=100');
    const items = recent.items ?? [];
    const mine = items.filter(e => (e.details||'').includes('s8') || (e.action||'').startsWith('documents.'));
    console.log('  recent documents.* entries sample:');
    for (const e of items.filter(e=>(e.action||'').startsWith('documents.')).slice(0,8)) {
        console.log(`   ${e.action} | ${(e.details||'').slice(0,50)} | actor=${(e.actorName||e.userName||'?')}`);
    }
    // leak check: look for any entry whose details contain a raw comment/reason we sent ('race','s8')
    const leaks = items.filter(e => /race|reason-secret|комент/i.test(e.details||''));
    console.log('  potential-leak entries:', leaks.length);
} catch(e){ console.error('FAIL', e.message); }
console.log('DONE');
