// Cleanup leftovers + a cheap, non-destructive block-16 news probe (view + reaction inflation).
import { makeWorld } from './s8lib.mjs';
const w = makeWorld();
async function raw(there,m,p,b){ const r=await there.once(m,p,b); let j=null; try{j=JSON.parse(await r.text());}catch{} return {status:r.status,code:j?.code,id:j?.id,j}; }

// --- cleanup a.fedorenko saved routes (s8 personal / s8 race) ---
try {
    const fb=(await w.as('a.fedorenko@odc.local')).in('ORG'); await fb.refresh();
    const l=await fb.get('/api/v1/saved-routes'); const arr=Array.isArray(l)?l:(l.items??[]);
    const mine=arr.filter(r=>typeof r.name==='string'&&/^s8 (personal|race)/.test(r.name));
    let del=0; for(const r of mine){ const d=await fb.once('DELETE',`/api/v1/saved-routes/${r.id}`); await d.text().catch(()=>{}); if(d.status<300)del++; }
    console.log(`cleanup saved-routes: found ${mine.length}, deleted ${del}`);
} catch(e){ console.error('cleanup-routes ERR', e.message); }

// --- delete the annex-race draft doc if it still exists ---
try {
    const nb=(await w.as('d.nesterenko@odc.local')).in('ORG'); await nb.refresh();
    const annexRaceDoc='01a2ba26-210d-7182-a118-a8656bcf8b56';
    const d=await nb.once('DELETE',`/api/v1/documents/${annexRaceDoc}`); const t=await d.text().catch(()=>'');
    console.log('delete annex-race draft:', d.status, t.slice(0,80));
} catch(e){ console.error('cleanup-doc ERR', e.message); }

// --- block 16: news view + reaction inflation ---
try {
    const u1=(await w.as('a.iurchenko@odc.local')).in('ORG'); await u1.refresh();
    const news=await u1.get('/api/v1/news?Page=1&PageSize=5'); const items=news.items??news??[];
    const pub=items.find(n=>n.publishedAt||n.isPublished||n.status==='Published')??items[0];
    if(!pub){ console.log('no news article to probe'); }
    else {
        const id=pub.id; console.log('probe article', id, 'views before:', pub.viewCount??pub.views??'?');
        // fire 5 parallel view records
        const views=await Promise.all([0,1,2,3,4].map(()=>raw(u1,'POST',`/api/v1/news/${id}/views`,{})));
        console.log('5× view POST (same user):', views.map(r=>r.status).join(','));
        // reaction toggle race: 5 parallel reactions
        const react=await Promise.all([0,1,2,3,4].map(()=>raw(u1,'POST',`/api/v1/news/${id}/reactions`,{type:'Like'})));
        console.log('5× reaction POST (same user):', react.map(r=>`${r.status}:${r.code??'ok'}`).join(','));
        const after=await u1.get(`/api/v1/news/${id}`);
        console.log('after: views=', after.viewCount??after.views??'?', 'myReaction=', after.myReaction??after.reaction??'?', 'reactionCount=', JSON.stringify(after.reactions??after.reactionCounts??'?').slice(0,80));
        // undo my reaction to leave no trace (toggle off if set)
        if (after.myReaction??after.reaction) { const off=await u1.once('POST',`/api/v1/news/${id}/reactions`,{type:'Like'}); await off.text().catch(()=>{}); console.log('reaction toggled off:', off.status); }
    }
} catch(e){ console.error('news ERR', e.message); }
console.log('DONE');
