// Does the client issue requests concurrently? Fire N parallel GETs, time overlap.
import { makeWorld } from './s8lib.mjs';
const w = makeWorld();
const b = (await w.as('a.iurchenko@odc.local')).in('ORG'); await b.refresh();
const N = 8;
const t0 = Date.now();
const marks = [];
await Promise.all(Array.from({length:N}, (_,i)=> (async()=>{
    const s = Date.now()-t0;
    const r = await b.once('GET','/api/v1/documents?PageSize=1');
    await r.text().catch(()=>{});
    const e = Date.now()-t0;
    marks.push({i, s, e});
})()));
marks.sort((a,b)=>a.s-b.s);
for (const m of marks) console.log(`req${m.i}: start=${m.s}ms end=${m.e}ms dur=${m.e-m.s}ms`);
const totalWall = Math.max(...marks.map(m=>m.e));
const sumDur = marks.reduce((a,m)=>a+(m.e-m.s),0);
console.log(`wall=${totalWall}ms  sum-of-durations=${sumDur}ms  -> ${totalWall < sumDur*0.6 ? 'CONCURRENT' : 'SERIALIZED'}`);
console.log('DONE');
