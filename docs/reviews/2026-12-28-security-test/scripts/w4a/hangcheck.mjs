const SITE='https://cabinet.test';
for (const path of ['/api/v1/auth/context','/api/v1/profile']) {
  const ac=new AbortController();const to=setTimeout(()=>ac.abort(),8000);const t0=Date.now();
  try{const r=await fetch(SITE+path,{headers:{Origin:SITE},signal:ac.signal});console.log(`${path} -> ${r.status} ${Date.now()-t0}ms`);}
  catch(e){console.log(`${path} -> still hanging/aborted at ${Date.now()-t0}ms (${e.name})`);}
  clearTimeout(to);
}
