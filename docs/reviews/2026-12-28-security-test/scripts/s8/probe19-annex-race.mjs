// Block 19: annex counter race (no CountLimits lock; relies on unique number index).
import { makeWorld, docForm, minimalPdf, pickType, authorUnits } from './s8lib.mjs';
const w = makeWorld();
const ids = {};
async function idOf(email){ if(ids[email])return ids[email]; const b=await w.as(email); ids[email]=(await b.in('ORG').refresh()).user.id; return ids[email]; }

function annexForm(i){
    return () => { const fd=new FormData(); fd.append('Title',`s8 annex ${i}`); fd.append('file', new Blob([minimalPdf('annex'+i)],{type:'application/pdf'}), `a${i}.pdf`); return fd; };
}
async function raw(there, method, path, body){ const r=await there.send(method,path,body); let code=null,detail=null,id=null; try{const j=JSON.parse(r.text);code=j.code;detail=j.detail??j.title;id=j.id;}catch{} return {status:r.status,code,detail,id}; }

try {
    const author='d.nesterenko@odc.local';
    const aId=await idOf('a.fedorenko@odc.local');
    const authorB=(await w.as(author)).in('ORG'); await authorB.refresh();
    const unit=((await authorUnits(authorB)).items ?? await authorUnits(authorB))[0];
    const type=(await pickType(authorB, t=>!t.numberedAtRegistration))[0];
    // draft main (not submitted) so annexes can be added
    const created=await authorB.json('POST','/api/v1/documents', docForm({ title:'s8 annex-race '+Date.now(), typeId:type.id, unitId:unit.id, submit:false, stages:[{participants:[{userId:aId,role:'Approve'}]}] }));
    const main=created.id ?? created;
    console.log('main',main);
    const N=8;
    const results=await Promise.all(Array.from({length:N},(_,i)=>raw(authorB,'POST',`/api/v1/documents/${main}/annexes`,annexForm(i))));
    const counts={}; for(const r of results) counts[`${r.status}:${r.code??''}`]=(counts[`${r.status}:${r.code??''}`]||0)+1;
    console.log('race:',JSON.stringify(counts));
    // read the card: annexCount and annex numbers
    const card=await authorB.get(`/api/v1/documents/${main}`);
    console.log('card.annexCount=', card.annexCount, 'status=', card.status);
    // list annexes via register with ShowAnnexes & packageId filter
    const list=await authorB.all(`/api/v1/documents?ShowAnnexes=true&PageSize=100`);
    const annexes=list.filter(d=>d.packageId===main);
    const nums=annexes.map(a=>a.registrationNumber).sort();
    console.log('annex count listed=', annexes.length, 'numbers=', JSON.stringify(nums));
    const dupNums = nums.filter((n,i)=>n && nums.indexOf(n)!==i);
    console.log('DUPLICATE NUMBERS:', JSON.stringify([...new Set(dupNums)]));
    console.log('S8MAIN', main);
} catch(e){ console.error('FAIL',e.message); }
console.log('DONE');
