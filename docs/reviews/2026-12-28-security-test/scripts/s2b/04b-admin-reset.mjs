import { URL, makeWorld, codeFor, signIn, pending, raw, Browser, Device, registrationChallenge, refreshChallenge, Passkey, sleep } from './lib.mjs';
const log = (...a) => console.log(new Date().toISOString(), ...a);
const world = makeWorld();
const ADMIN = 'b.kuzmenko@odc.local';
const admin = await signIn(world, ADMIN);
const idOf = async (email) => { const r = await raw(admin,'GET',`/api/v1/users?Search=${email.split('@')[0]}&PageSize=5`); return (r.json?.items||[]).find(x=>x.email===email)?.id; };
async function act(method, path, body){ let r=await raw(admin,method,path,body); if(r.status===403&&r.code==='step_up_required'){ await raw(admin,'POST','/api/v1/auth/step-up',{code:await codeFor(world,ADMIN)}); r=await raw(admin,method,path,body);} return r; }

// ---------- Password reset victim: i.hrytsenko. Passkey + device family must be removed. ----------
{ const V='i.hrytsenko@odc.local'; const id=await idOf(V);
  const S=await signIn(world,V);
  // enroll a passkey
  const pk=new Passkey();
  const po=await raw(S,'POST','/api/v1/profile/passkeys/options',{code:await codeFor(world,V)});
  const pa=await raw(S,'POST','/api/v1/profile/passkeys',{credential:pk.register(po.json.options),name:'victim-key'});
  // bind a device family on a SECOND session
  const D=await signIn(world,V); const dev=new Device('P-256');
  // the bind challenge comes from this session's sign-in; re-sign capturing header:
  const Dp=await pending(V); const c2=await codeFor(world,V);
  const r2=await raw(Dp,'POST','/api/v1/auth/login/two-factor',{code:c2,rememberMe:false}); await Dp.refresh();
  const reg=registrationChallenge(r2.headers.get('secure-session-registration'));
  const rb=await raw(Dp,'POST','/api/v1/auth/session/binding',null,{'Secure-Session-Response':dev.prove(reg,true)});
  const did=rb.json?.session_identifier;
  let rr=await raw(Dp,'POST','/api/v1/auth/session/renewal',null,{'Sec-Secure-Session-Id':did});
  let ch=refreshChallenge(rr.headers.get('secure-session-challenge'));
  await raw(Dp,'POST','/api/v1/auth/session/renewal',null,{'Sec-Secure-Session-Id':did,'Secure-Session-Response':dev.prove(ch,false)}); // confirm
  log('4.pwreset: passkey add =',pa.status,'| device bound =',rb.status,'| id?',!!did);
  const P=await pending(V); // pending begun before reset
  // ACTION: password reset
  const a=await act('POST',`/api/v1/users/${id}/password-resets`);
  log('4.pwreset: action =',`${a.status}/${a.code||'ok'}`);
  // session S: change blocked, read flips
  const chg=await raw(S,'PUT','/api/v1/auth/language',{language:'en'});
  log('4.pwreset: change after =',`${chg.status}/${chg.code||'ok'}`);
  let fl='?'; const t0=Date.now(); for(;;){const pr=await raw(S,'GET','/api/v1/profile'); if(pr.status===401){fl=`401 ~${((Date.now()-t0)/1000).toFixed(1)}s`;break;} if(Date.now()-t0>8000){fl='still '+pr.status;break;} await sleep(1200);} 
  log('4.pwreset: profile read flip =',fl);
  // pending completion
  let pc; try{pc=await raw(P,'POST','/api/v1/auth/login/two-factor',{code:await codeFor(world,V),rememberMe:false});}catch(e){pc={status:'threw',code:e.message};}
  log('4.pwreset: pending after =',`${pc.status}/${pc.code||'ok'}`);
  // passkeys removed? device renewal dead? (device family needs a proof; family should be gone → 401)
  let rn=await raw(new Browser(URL),'POST','/api/v1/auth/session/renewal',null,{'Sec-Secure-Session-Id':did});
  log('4.pwreset: device renewal after reset =',`${rn.status}/${rn.code||'-'}`,'(expect 401 ended)');
  // account state via admin card
  const card=await raw(admin,'GET',`/api/v1/users/${id}`);
  log('4.pwreset: card awaitsActivation=',card.json?.awaitsActivation,'passkeyCount=',card.json?.passkeyCount,'(expect true / 0)');
}

// ---------- Authenticator reset victim: i.humeniuk ----------
{ const V='i.humeniuk@odc.local'; const id=await idOf(V);
  const S=await signIn(world,V);
  const P=await pending(V);
  const a=await act('DELETE',`/api/v1/users/${id}/authenticator`);
  log('4.authreset: action =',`${a.status}/${a.code||'ok'}`);
  const chg=await raw(S,'PUT','/api/v1/auth/language',{language:'en'});
  log('4.authreset: change after =',`${chg.status}/${chg.code||'ok'}`);
  let pc; try{pc=await raw(P,'POST','/api/v1/auth/login/two-factor',{code:await codeFor(world,V),rememberMe:false});}catch(e){pc={status:'threw',code:e.message};}
  log('4.authreset: pending after =',`${pc.status}/${pc.code||'ok'}`);
  // now password alone must NOT enrol: login then GET/POST login/authenticator → expect email_code_required
  const np=await pending(V); log('4.authreset: new login next =',np.next);
  const en=await raw(np,'POST','/api/v1/auth/login/authenticator',{code:'123456',rememberMe:false});
  log('4.authreset: enrol with password alone =',`${en.status}/${en.code}`,'(expect 403 email_code_required)');
  const card=await raw(admin,'GET',`/api/v1/users/${id}`);
  log('4.authreset: card twoFactorEnabled=',card.json?.twoFactorEnabled);
}
log('DONE-RESET');
