import { makeWorld, codeFor, signIn, pending, raw, totp, stepNow, findMail, codeFromMail, sleep } from './lib.mjs';
const log = (...a) => console.log(new Date().toISOString(), ...a);
const world = makeWorld();
const ADMIN='b.kuzmenko@odc.local', V='p.marchenko@odc.local';
const admin=await signIn(world,ADMIN);
const id=(await raw(admin,'GET',`/api/v1/users?Search=p.marchenko&PageSize=5`)).json.items.find(x=>x.email===V).id;
let r=await raw(admin,'DELETE',`/api/v1/users/${id}/authenticator`);
if(r.status===403){await raw(admin,'POST','/api/v1/auth/step-up',{code:await codeFor(world,ADMIN)}); r=await raw(admin,'DELETE',`/api/v1/users/${id}/authenticator`);}
log('reset p.marchenko authenticator =',r.status);
const since=Date.now();
const b=await pending(V);
const sent=await raw(b,'POST','/api/v1/auth/login/authenticator/email-code',{});
let code=null; for(let i=0;i<20;i++){const m=findMail(V,since); code=m&&codeFromMail(m); if(code)break; await sleep(1500);}
const cf=await raw(b,'POST','/api/v1/auth/login/authenticator/email-code/confirmation',{token:sent.json.token,code});
log('email-code confirm =',cf.status);
const sk=(await raw(b,'GET','/api/v1/auth/login/authenticator')).json.sharedKey;
await sleep(Math.max(0,31000-Date.now()%30000));
const en=await raw(b,'POST','/api/v1/auth/login/authenticator',{code:totp(sk,stepNow()),rememberMe:false});
log('re-enrol =',en.status);
if(en.status===200){ world.state.accounts[V]={key:sk,lastStep:stepNow()}; world.save(); log('saved p.marchenko key len',sk.length); }
log('DONE');
