import { readFileSync } from 'node:fs';
const SITE='https://cabinet.test';
const s=JSON.parse(readFileSync('/state/out/session.json','utf8'));
const p=s.org?`/o/${s.org}`:'';
const noAt=s.jar.split('; ').filter(c=>!c.startsWith('__Host-Http-odc.at=')).join('; ');
const r=await fetch(SITE+p+'/api/v1/documents?Page=1&PageSize=3',{headers:{Origin:SITE,Cookie:noAt},redirect:'manual'});
const t=await r.text();let j={};try{j=JSON.parse(t);}catch{}
console.log('status',r.status,'code',j.code,'retry-after',r.headers.get('retry-after'));
console.log('set-cookie count',r.headers.getSetCookie().length,'=> (read Set-Cookie above: this label proves nothing)');
