// Fires concurrent web-served requests that need renewal (drop at) + valid-token web requests, during auth pause.
import { readFileSync } from 'node:fs';
const SITE='https://cabinet.test';
const s=JSON.parse(readFileSync('/state/out/session.json','utf8'));
const p=s.org?`/o/${s.org}`:'';
const noAt=s.jar.split('; ').filter(c=>!c.startsWith('__Host-Http-odc.at=')).join('; ');
const N=Number(process.argv[2]||15);
async function one(cookie){const t0=Date.now();try{
const r=await fetch(SITE+p+'/api/v1/documents?Page=1&PageSize=2',{headers:{Origin:SITE,Cookie:cookie},redirect:'manual'});
let j={};try{j=JSON.parse(await r.text());}catch{}
return {status:r.status,code:j.code,ms:Date.now()-t0};}catch(e){return{status:'ERR',code:e.message.slice(0,40),ms:Date.now()-t0};}}
// N renewal requests (need auth) in parallel
const t0=Date.now();
const renew=await Promise.all(Array.from({length:N},()=>one(noAt)));
const renewMs=Date.now()-t0;
// then a valid-token request right after, to see if web still answers others
const valid=await one(s.jar);
const codes={};for(const r of renew){const k=`${r.status}/${r.code||''}`;codes[k]=(codes[k]||0)+1;}
const times=renew.map(r=>r.ms).sort((a,b)=>a-b);
console.log(`${N} concurrent renewal reqs during auth pause: wall=${renewMs}ms`);
console.log('  outcomes:',JSON.stringify(codes));
console.log('  latency ms min/med/max:',times[0],times[times.length>>1],times[times.length-1]);
console.log(`  valid-token request after: ${valid.status} ${valid.code||''} ${valid.ms}ms (web still serves others)`);
