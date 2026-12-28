// Tests the renewal path on a WEB-served endpoint by dropping the access cookie (forces web->auth back-channel renewal).
import { readFileSync } from 'node:fs';
const SITE='https://cabinet.test';
const s=JSON.parse(readFileSync('/state/out/session.json','utf8'));
const p=s.org?`/o/${s.org}`:'';
const noAt=s.jar.split('; ').filter(c=>!c.startsWith('__Host-Http-odc.at=')).join('; ');
const hasRt=s.jar.includes('__Host-Http-odc.rt=');
async function g(cookie,label){const r=await fetch(SITE+p+'/api/v1/documents?Page=1&PageSize=3',{headers:{Origin:SITE,Cookie:cookie},redirect:'manual'});
const t=(await r.text()).slice(0,120);let code=null;try{code=t.startsWith('{')?JSON.parse(t).code:null;}catch{}
const kept=r.headers.getSetCookie().map(c=>c.split('=')[0]);
// did any cookie get cleared? (Set-Cookie with empty/expired)
const cleared=r.headers.getSetCookie().filter(c=>/=;|Max-Age=0|Expires=Thu, 01 Jan 1970/i.test(c)).map(c=>c.split('=')[0]);
console.log(`${label}: ${r.status} ${code||''} ra=${r.headers.get('retry-after')||'-'} setc=[${kept.join(',')}] cleared=[${cleared.join(',')}] | ${t.replace(/\s+/g,' ')}`);}
console.log('session has rt:',hasRt,'; dropping at cookie, GET web-served /documents');
await g(noAt,'renewal(web endpoint, no at)');
await g(s.jar,'control(full jar, has at)');
