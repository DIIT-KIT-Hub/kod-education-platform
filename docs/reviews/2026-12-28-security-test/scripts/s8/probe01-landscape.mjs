// Landscape: perms per account, and AwaitingMe docs (role, canAct, submittedAt).
import { World } from '/tool/lib/world.mjs';
const world = new World({ url: 'https://cabinet.test', state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });

const ORG = ['i.kovalchuk','d.nesterenko','d.romanenko','l.prykhodko','l.romaniuk','i.danyliuk','i.lytvyn','n.kharchenko','a.fedorenko','a.iurchenko','i.hordiienko','i.mishchenko','i.nazarenko','b.tkachuk','l.kuzmenko'];

for (const who of ORG) {
    try {
        const b = await world.as(`${who}@odc.local`);
        const there = b.in('ORG');
        const c = await there.refresh();
        const docPerms = (c.user?.permissions ?? []).filter(p => p.startsWith('documents.') || p.startsWith('appeals.') || p.startsWith('counterparties.')).sort();
        let await0 = [];
        try {
            const list = await there.get('/api/v1/documents?Scope=AwaitingMe&PageSize=100');
            await0 = (list.items ?? []).map(d => ({ id: d.id, role: d.awaitedRole, can: d.canAct, sub: d.submittedAt, pkg: d.packageId, status: d.status, title: (d.title||'').slice(0,20) }));
        } catch (e) { await0 = [`ERR ${e.code||e.status}`]; }
        console.log(`\n### ${who}  perms=[${docPerms.join(',')}]`);
        console.log(`  awaiting=${await0.length}`);
        for (const a of await0.slice(0, 6)) console.log(`   ${JSON.stringify(a)}`);
    } catch (e) {
        console.log(`\n### ${who}  SIGNIN-FAIL ${e.message.slice(0,80)}`);
    }
}
console.log('\nDONE');
