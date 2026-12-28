import { URL, PW, makeWorld, codeFor, signIn, pending, raw, totp, stepNow, findMail, codeFromMail, sleep, Browser } from './lib.mjs';
const log = (...a) => console.log(new Date().toISOString(), ...a);
const world = makeWorld();
const ADMIN = 'b.kuzmenko@odc.local';
const admin = await signIn(world, ADMIN);
const idOf = async (email) => { const r=await raw(admin,'GET',`/api/v1/users?Search=${email.split('@')[0]}&PageSize=5`); return (r.json?.items||[]).find(x=>x.email===email)?.id; };
const stepUp = async () => raw(admin,'POST','/api/v1/auth/step-up',{code:await codeFor(world,ADMIN)});
async function adminPut(path, body){ let r=await raw(admin,'PUT',path,body); if(r.status===403&&r.code==='step_up_required'){await stepUp(); r=await raw(admin,'PUT',path,body);} return r; }
async function waitMail(email, since){ for(let i=0;i<20;i++){ const m=findMail(email, since); const c=m&&codeFromMail(m); if(c) return c; await sleep(1500);} return null; }

// 1. Unblock a.mishchenko
{ const id=await idOf('a.mishchenko@odc.local'); const r=await adminPut(`/api/v1/users/${id}/status`,{isActive:true}); log('restore: unblock a.mishchenko =',`${r.status}/${r.code||'ok'}`); }

// 2. Strip b.iakovenko's extra granted permissions
{ const id=await idOf('b.iakovenko@odc.local'); const c=(await raw(admin,'GET',`/api/v1/users/${id}`)).json;
  const granted=(c.grantedPermissions||[]).filter(p=>p!=='integrations.use'&&p!=='documents.view');
  const form={email:c.email,lastName:c.lastName,firstName:c.firstName,middleName:c.middleName,phoneNumber:c.phoneNumber,
    positions:(c.positions||[]).map(p=>({unitId:p.unitId,roleId:p.roleId,title:p.title,isPrimary:p.isPrimary})),
    grantedPermissions:granted,deniedPermissions:c.deniedPermissions||[],taxNumber:c.taxNumber};
  const r=await adminPut(`/api/v1/users/${id}`,form); log('restore: strip b.iakovenko perms =',`${r.status}/${r.code||'ok'}`,'now granted:',granted.length); }

// 3. Reactivate i.hrytsenko (password removed → awaitsActivation). Set password back to PW.
{ const V='i.hrytsenko@odc.local'; const since=Date.now();
  const b=new Browser(URL);
  await b.refresh();
  const start=await raw(b,'POST','/api/v1/auth/activation',{email:V});
  log('restore: i.hrytsenko activation start =',`${start.status}/${start.code||'ok'}`);
  const code=await waitMail(V, since);
  log('restore: activation code received:',!!code);
  if(code){
    const vc=await raw(b,'POST','/api/v1/auth/activation/code',{code});
    const sp=await raw(b,'POST','/api/v1/auth/activation/password',{newPassword:PW});
    log('restore: i.hrytsenko verify =',`${vc.status}/${vc.code||'ok'}`,'| set password =',`${sp.status}/${sp.code||'ok'}`);
    // confirm sign-in with PW + existing authenticator
    try{ const s=await signIn(world,V); log('restore: i.hrytsenko sign-in OK, families via re-auth'); }catch(e){ log('restore: i.hrytsenko sign-in failed',e.message); }
  }
}

// 4. Re-enrol i.humeniuk authenticator (admin reset it → email-code flow, then new key)
{ const V='i.humeniuk@odc.local'; const since=Date.now();
  const b=await pending(V); log('restore: i.humeniuk login next =',b.next);
  const sent=await raw(b,'POST','/api/v1/auth/login/authenticator/email-code',{});
  log('restore: email-code sent =',`${sent.status}/${sent.code||'ok'}`,'token?',!!sent.json?.token);
  const code=await waitMail(V, since);
  log('restore: i.humeniuk email code received:',!!code);
  if(code && sent.json?.token){
    const cf=await raw(b,'POST','/api/v1/auth/login/authenticator/email-code/confirmation',{token:sent.json.token,code});
    log('restore: email-code confirm =',`${cf.status}/${cf.code||'ok'}`);
    const key=await raw(b,'GET','/api/v1/auth/login/authenticator');
    const sk=key.json?.sharedKey;
    if(sk){ await sleep(Math.max(0,31000-Date.now()%30000)); const st=stepNow();
      const en=await raw(b,'POST','/api/v1/auth/login/authenticator',{code:totp(sk,st),rememberMe:false});
      log('restore: i.humeniuk re-enrol =',`${en.status}/${en.code||'ok'}`);
      if(en.status===200){ world.state.accounts[V]={key:sk,lastStep:stepNow()}; world.save(); log('restore: saved new i.humeniuk key (len',sk.length,')'); }
    }
  }
}
log('DONE-RESTORE');
