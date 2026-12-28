// Block 15 (saved-route isolation) + block 17 (own_account, shared-route gate).
import { makeWorld } from './s8lib.mjs';
const w = makeWorld();
const ids = {};
async function idOf(email){ if(ids[email])return ids[email]; const b=await w.as(email); ids[email]=(await b.in('ORG').refresh()).user.id; return ids[email]; }
async function raw(there, method, path, body){ const r=await there.send(method,path,body); let code=null,detail=null,id=null; try{const j=JSON.parse(r.text);code=j.code;detail=j.detail??j.title;id=j.id;}catch{} return {status:r.status,code,detail,id}; }
function show(t,r){ console.log(`  [${t}] ${r.status} ${r.code??''} ${(r.detail??'').slice(0,70)}`); }

try {
    const owner='a.fedorenko@odc.local', other='i.hordiienko@odc.local';
    const aId=await idOf(owner), oId=await idOf(other);
    const ownerB=(await w.as(owner)).in('ORG'); await ownerB.refresh();
    // create a personal saved route
    const route = { Name:'s8 personal '+Date.now(), IsShared:false, Signature:{}, Stages:[{Participants:[{UserId:oId, Role:'Approve'}]}] };
    const created = await raw(ownerB,'POST','/api/v1/saved-routes', route);
    show('create personal route (owner)', created);
    const rid = created.id;

    const otherB=(await w.as(other)).in('ORG'); await otherB.refresh();
    show('other LISTS owner personal route? (should be absent)', { status: (await otherB.get('/api/v1/saved-routes')).find?.(()=>true)?0:0, code: '', detail: 'see count below' });
    const otherList = await otherB.get('/api/v1/saved-routes');
    const visible = (Array.isArray(otherList)?otherList:otherList.items??[]).some(r=>r.id===rid);
    console.log('   other can see owner personal route in list:', visible);
    show('other UPDATEs owner personal route', await raw(otherB,'PUT',`/api/v1/saved-routes/${rid}`, route));
    show('other DELETEs owner personal route', await raw(otherB,'DELETE',`/api/v1/saved-routes/${rid}`));

    // shared route without documents.routes
    show('create SHARED route (no documents.routes)', await raw(ownerB,'POST','/api/v1/saved-routes', {...route, Name:'s8 shared '+Date.now(), IsShared:true}));

    // name race: two parallel creates with same name
    const nm='s8 race '+Date.now();
    const rr = await Promise.all([0,1].map(()=>raw(ownerB,'POST','/api/v1/saved-routes', {...route, Name:nm})));
    console.log('  name-race results:', rr.map(r=>`${r.status}:${r.code??''}`).join(', '));

    // own_account reset (b.karpenko resets own password -> 400 own_account, no change)
    const admin=(await w.as('b.karpenko@odc.local')).in('ORG'); await admin.refresh();
    const myId=(await admin.refresh()).user.id;
    show('admin resets OWN password (own_account)', await raw(admin,'POST',`/api/v1/users/${myId}/password-resets`, {}));

    // cleanup: delete the personal routes I made
    for (const r of (await ownerB.get('/api/v1/saved-routes')).filter?.(()=>true) ?? []) {}
    const mine = ((await ownerB.get('/api/v1/saved-routes'))).filter?.(x=>false) ?? [];
    console.log('S8OWNER', aId);
} catch(e){ console.error('FAIL', e.message); }
console.log('DONE');
