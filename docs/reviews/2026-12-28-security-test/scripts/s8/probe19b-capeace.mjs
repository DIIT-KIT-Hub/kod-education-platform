// Block 19: prove the count-then-insert cap race in DEPLOYED code (no CountLimits lock).
// Personal saved-route cap = 50. Pre-create 49, race a burst, measure final count, clean up.
import { makeWorld } from './s8lib.mjs';
const w = makeWorld();
const owner='a.iurchenko@odc.local';
const tag='s8cap'+Date.now();
async function raw(there,m,p,b){ const r=await there.once(m,p,b); let j=null; try{j=JSON.parse(await r.text());}catch{} return {status:r.status,code:j?.code,id:j?.id}; }

try {
    const b=(await w.as(owner)).in('ORG'); await b.refresh();
    const meId=(await b.refresh()).user.id;
    // need a valid participant: use a colleague id
    const part=(await (await w.as('i.hordiienko@odc.local')).in('ORG').refresh()).user.id;
    const body=(n)=>({Name:`${tag} ${n}`, IsShared:false, Signature:{}, Stages:[{Participants:[{UserId:part,Role:'Approve'}]}]});

    async function listMine(){ const l=await b.get('/api/v1/saved-routes'); const arr=Array.isArray(l)?l:(l.items??[]); return arr.filter(r=>typeof r.name==='string'&&r.name.startsWith(tag)); }

    // 1) create 49 sequentially (send retries 429/503)
    let made=0;
    for (let i=0;i<49;i++){ const r=await b.json('POST','/api/v1/saved-routes', body(i)); if(r?.id||r) made++; }
    const before=(await listMine()).length;
    console.log(`pre-created ${made}, list shows ${before} (cap is 50)`);

    // 2) race a burst of 6 distinct-name creates at the boundary
    const burst=await Promise.all(Array.from({length:40},(_,i)=>i).map(i=>raw(b,'POST','/api/v1/saved-routes', body("race"+i))));
    console.log('burst:', burst.map(r=>`${r.status}:${r.code??'ok'}`).join(', '));
    const after=(await listMine()).length;
    console.log(`FINAL count = ${after}  (cap 50; >50 proves the race)`);

    // 3) cleanup: delete all tagged routes
    let del=0;
    for (const r of await listMine()){ const d=await b.once('DELETE',`/api/v1/saved-routes/${r.id}`); await d.text().catch(()=>{}); if(d.status<300) del++; }
    const left=(await listMine()).length;
    console.log(`deleted ${del}, remaining ${left}`);
} catch(e){ console.error('ERR', e.message); }
console.log('DONE');
