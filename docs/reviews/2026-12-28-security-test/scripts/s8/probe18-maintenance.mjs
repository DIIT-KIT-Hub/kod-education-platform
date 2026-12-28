// Block 18: maintenance mode. Short window, ended by us, EndsAutomatically safety net.
import { makeWorld } from './s8lib.mjs';
const w = makeWorld();
const sleep = ms => new Promise(r=>setTimeout(r,ms));
const MC = '__Host-Http-odc.maintenance';

// raw single request (no 503-retry), returns status/code/retry-after
async function one(there, method, path, body, extraCookie){
    const root = there.root;
    let restore = null;
    if (extraCookie) { restore = root.cookies.get(MC); root.cookies.set(MC, extraCookie); }
    const r = await there.once(method, path, body);
    const text = await r.text().catch(()=> '');
    if (extraCookie) { if (restore===undefined||restore===null) root.cookies.delete(MC); else root.cookies.set(MC, restore); }
    let code=null; try{ code=JSON.parse(text).code; }catch{}
    return { status:r.status, code, ra:r.headers.get('retry-after') };
}
function log(t,r){ console.log(`  [${t}] ${r.status} ${r.code??''} retry-after=${r.ra??'-'}`); }

let windowId=null, adminB=null;
try {
    adminB = (await w.as('b.karpenko@odc.local')).in('ORG'); await adminB.refresh();
    const userB = (await w.as('a.fedorenko@odc.local')).in('ORG'); await userB.refresh();
    const fakeDoc = '00000000-0000-7000-8000-000000000001';
    await w.stepUp('b.karpenko@odc.local'); // one step-up covers 10 min

    const now = Date.now();
    const iso = ms => new Date(now+ms).toISOString();
    console.log('T0=', new Date(now).toISOString());
    // Schedule: ReadOnly, announced now, starts +12s, ends +180s auto (safety net)
    const sched = await adminB.json('POST','/api/v1/maintenance/windows', {
        mode:'ReadOnly', startsAt: iso(6000), endsAt: iso(80000), announcedFrom: iso(0), endsAutomatically:true,
        messageUk:'s8 перевірка', messageEn:'s8 test' });
    windowId = sched.id ?? sched;
    console.log('scheduled window', windowId);

    // Announced phase
    const st1 = await adminB.get('/api/v1/maintenance');
    console.log('status after schedule:', JSON.stringify(st1).slice(0,200));

    // --- wait for ReadOnly ---
    await sleep(13000);
    console.log('\n== READ-ONLY phase ==', new Date().toISOString());
    log('user GET documents (read passes)', await one(userB,'GET','/api/v1/documents?PageSize=1'));
    log('user POST saved-route (write refused)', await one(userB,'POST','/api/v1/saved-routes',{Name:'s8 ro '+Date.now(),IsShared:false,Signature:{},Stages:[]}));
    log('user POST users/searches (read-by-POST, marked?)', await one(userB,'POST','/api/v1/users/searches',{taxNumber:'1234567899'}));
    log('user POST document-exports (export, marked?)', await one(userB,'POST','/api/v1/document-exports',{}));
    log('anon-ish GET /api/v1/maintenance (Always)', await one(userB,'GET','/api/v1/maintenance'));
    log('user POST live/negotiate', await one(userB,'POST','/api/v1/live/negotiate?negotiateVersion=1'));
    // bypass: begin for admin
    const bp = await adminB.once('PUT','/api/v1/maintenance/bypass'); await bp.text().catch(()=>{});
    console.log('  begin bypass status', bp.status);
    const cookie = adminB.root.cookies.get(MC);
    console.log('  bypass cookie present:', !!cookie, 'len', cookie?.length);
    log('admin WITH bypass POST approval on fake doc (expect 404 not 503)', await one(adminB,'POST',`/api/v1/documents/${fakeDoc}/approval`,{submittedAt:new Date().toISOString()}));
    log('user borrows admin bypass cookie -> write (expect 503)', await one(userB,'POST','/api/v1/saved-routes',{Name:'s8 steal '+Date.now(),IsShared:false,Signature:{},Stages:[]}, cookie));

    // --- switch to FULL ---
    const win = (await adminB.get('/api/v1/maintenance/windows')).items?.find?.(x=>x.id===windowId) ?? (await adminB.get('/api/v1/maintenance/windows'))[0];
    const rev = win?.revision ?? 1;
    await adminB.json('PUT',`/api/v1/maintenance/windows/${windowId}`, { mode:'Full', startsAt:new Date(Date.now()-1000).toISOString(), endsAt:iso(180000), announcedFrom:iso(0), endsAutomatically:true, messageUk:'s8', messageEn:'s8', revision: rev });
    console.log('\n== FULL phase ==', new Date().toISOString());
    log('user GET documents (refused in full)', await one(userB,'GET','/api/v1/documents?PageSize=1'));
    log('GET /api/v1/maintenance (Always)', await one(userB,'GET','/api/v1/maintenance'));
    log('admin WITH bypass GET documents (passes)', await one(adminB,'GET','/api/v1/documents?PageSize=1'));
    log('user borrows admin bypass -> GET documents (expect 503)', await one(userB,'GET','/api/v1/documents?PageSize=1', cookie));
} catch(e){ console.error('ERROR', e.message); }
finally {
    // ALWAYS end the window and bypass
    try {
        if (adminB && windowId) {
            const end = await adminB.once('POST',`/api/v1/maintenance/windows/${windowId}/end`); await end.text().catch(()=>{});
            console.log('\nend window status', end.status);
        }
        if (adminB) { const d = await adminB.once('DELETE','/api/v1/maintenance/bypass'); await d.text().catch(()=>{}); }
        if (adminB) { const st = await adminB.get('/api/v1/maintenance').catch(()=>null); console.log('final status:', JSON.stringify(st).slice(0,160)); }
    } catch(e){ console.error('CLEANUP-FAIL', e.message); }
}
console.log('DONE');
