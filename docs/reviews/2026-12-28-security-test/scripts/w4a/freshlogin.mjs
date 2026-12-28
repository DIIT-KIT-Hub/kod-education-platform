const SITE='https://cabinet.test';
async function req(m,p,b){const h={Origin:SITE};let pl=b;if(b){pl=JSON.stringify(b);h['Content-Type']='application/json';}
const r=await fetch(SITE+p,{method:m,headers:h,body:pl,redirect:'manual'});const t=(await r.text()).slice(0,140);
return `${m} ${p} -> ${r.status} ra=${r.headers.get('retry-after')||'-'} ${t.replace(/\s+/g,' ')}`;}
// need antiforgery first
const c=await fetch(SITE+'/api/v1/auth/context',{headers:{Origin:SITE}});
console.log('auth/context during outage ->', c.status);
console.log(await req('POST','/api/v1/auth/login',{email:'director@odc.local',password:'x',rememberMe:false}));
