import { makeWorld, codeFor, signIn, raw, sleep } from './lib.mjs';
const log = (...a) => console.log(new Date().toISOString(), ...a);
const world = makeWorld();
const ADMIN = 'b.kuzmenko@odc.local';
const admin = await signIn(world, ADMIN);
const idOf = async (email) => { const r=await raw(admin,'GET',`/api/v1/users?Search=${email.split('@')[0]}&PageSize=5`); return (r.json?.items||[]).find(x=>x.email===email)?.id; };
const stepUp = async () => raw(admin,'POST','/api/v1/auth/step-up',{code:await codeFor(world,ADMIN)});

// ---------- R1-A02 race: concurrent own-account changes vs end-all-sessions ----------
{ const V='a.kushnir@odc.local'; const id=await idOf(V);
  const S=await signIn(world,V);
  const N=20;
  const calls=[];
  for(let i=0;i<N;i++) calls.push(raw(S,'PUT','/api/v1/auth/language',{language: i%2?'en':'uk'}));
  calls.push((async()=>{let r=await raw(admin,'DELETE',`/api/v1/users/${id}/sessions`); if(r.status===403){await stepUp(); r=await raw(admin,'DELETE',`/api/v1/users/${id}/sessions`);} return {admin:r.status};})());
  const res=await Promise.all(calls);
  const puts=res.slice(0,N).map(r=>r.status);
  const ok=puts.filter(s=>s>=200&&s<300).length, un=puts.filter(s=>s===401).length;
  log('4.race: victim PUTs 2xx=',ok,'401=',un,'other=',puts.filter(s=>s<200||(s>=300&&s!==401)).length,'| admin end-all=',res[N].admin);
  // after: is any session still alive? (a change that "survived with a session")
  const after=await raw(S,'GET','/api/v1/profile');
  const chg=await raw(S,'PUT','/api/v1/auth/language',{language:'uk'});
  log('4.race: after — profile=',after.status,'change=',`${chg.status}/${chg.code||'ok'}`,'(session must be dead: 401)');
}

// ---------- API key dies when the owner's sessions end ----------
{ const V='b.iakovenko@odc.local'; const id=await idOf(V);
  const card=await raw(admin,'GET',`/api/v1/users/${id}`);
  const c=card.json;
  const positions=(c.positions||[]).map(p=>({unitId:p.unitId,roleId:p.roleId,title:p.title,isPrimary:p.isPrimary}));
  const granted=Array.from(new Set([...(c.grantedPermissions||[]),'integrations.use','documents.view']));
  const form={email:c.email,lastName:c.lastName,firstName:c.firstName,middleName:c.middleName,phoneNumber:c.phoneNumber,
    positions,grantedPermissions:granted,deniedPermissions:c.deniedPermissions||[],taxNumber:c.taxNumber};
  let up=await raw(admin,'PUT',`/api/v1/users/${id}`,form);
  if(up.status===403&&up.code==='step_up_required'){await stepUp(); up=await raw(admin,'PUT',`/api/v1/users/${id}`,form);}
  log('4.apikey: grant integrations.use+documents.view =',`${up.status}/${up.code||'ok'}`);
  const Sv=await signIn(world,V);
  let key=await raw(Sv,'POST','/api/v1/integrations/api-keys',{name:'pentest',scopes:['documents.view'],lifetimeDays:90});
  if(key.status===403&&key.code==='step_up_required'){await raw(Sv,'POST','/api/v1/auth/step-up',{code:await codeFor(world,V)}); key=await raw(Sv,'POST','/api/v1/integrations/api-keys',{name:'pentest',scopes:['documents.view'],lifetimeDays:90});}
  const secret=key.json?.key||key.json?.secret||key.json?.token||key.json?.apiKey;
  log('4.apikey: create =',`${key.status}/${key.code||'ok'}`,'secret?',!!secret,'fields:',key.json?JSON.stringify(Object.keys(key.json)):'-');
  if(secret){
    const bearer={Authorization:`Bearer ${secret}`};
    const before=await raw(Sv,'GET','/api/v1/documents?PageSize=1',undefined,bearer);
    let end=await raw(admin,'DELETE',`/api/v1/users/${id}/sessions`); if(end.status===403){await stepUp(); end=await raw(admin,'DELETE',`/api/v1/users/${id}/sessions`);}
    await sleep(500);
    const after=await raw(Sv,'GET','/api/v1/documents?PageSize=1',undefined,bearer);
    log('4.apikey: key before end-all =',before.status,'| end-all=',end.status,'| key after =',`${after.status}/${after.code||'ok'}`,'(expect 401: stamp changed)');
  }
}
log('DONE-RACE-APIKEY');
