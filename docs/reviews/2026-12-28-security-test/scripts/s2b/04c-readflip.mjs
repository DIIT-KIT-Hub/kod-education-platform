import { makeWorld, codeFor, signIn, raw, sleep } from './lib.mjs';
const log = (...a) => console.log(new Date().toISOString(), ...a);
const world = makeWorld();
const ADMIN = 'b.kuzmenko@odc.local', V = 'a.kushnir@odc.local';
const admin = await signIn(world, ADMIN);
const r = await raw(admin, 'GET', `/api/v1/users?Search=a.kushnir&PageSize=5`);
const id = (r.json?.items||[]).find(x=>x.email===V)?.id;
const S = await signIn(world, V);
// end all sessions
let a = await raw(admin, 'DELETE', `/api/v1/users/${id}/sessions`);
if (a.status===403){ await raw(admin,'POST','/api/v1/auth/step-up',{code:await codeFor(world,ADMIN)}); a=await raw(admin,'DELETE',`/api/v1/users/${id}/sessions`);}
log('end-all =', a.status);
const t0 = Date.now();
for (let i=0;i<30;i++){
  const ctx = await raw(S,'GET','/api/v1/auth/context');
  const prof = await raw(S,'GET','/api/v1/profile');
  const dt=((Date.now()-t0)/1000).toFixed(1);
  if (ctx.status===401 && prof.status===401){ log(`both reads 401 at ~${dt}s`); break; }
  if (i%3===0) log(`t~${dt}s ctx=${ctx.status} profile=${prof.status} rtSet=${ctx.setRt}`);
  await sleep(1500);
}
log('DONE');
