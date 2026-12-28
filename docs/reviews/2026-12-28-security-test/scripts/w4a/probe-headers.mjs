// Prints status + security headers for a set of paths (used while web is down to see what the proxy answers).
const SITE='https://cabinet.test';
const paths=process.argv.slice(2);
for(const p of paths){
  try{const r=await fetch(SITE+p,{headers:{Origin:SITE},redirect:'manual'});
  const h=n=>r.headers.get(n)||'-';
  const t=(await r.text()).slice(0,80).replace(/\s+/g,' ');
  console.log(`${p} -> ${r.status} ra=${h('retry-after')} hsts=${h('strict-transport-security')!=='-'} nosniff=${h('x-content-type-options')} ct=${h('content-type')} srv=${h('server')} | ${t}`);
  }catch(e){console.log(`${p} -> ERR ${e.message.slice(0,50)}`);}
}
