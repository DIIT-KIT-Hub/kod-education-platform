// Connectivity probe: sign in as the platform admin and a couple of ORG roles, read context.
import { World } from '/tool/lib/world.mjs';

const world = new World({ url: 'https://cabinet.test', state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });

async function ctx(email, org) {
    const b = await world.as(email);
    const there = b.in(org);
    const c = await there.refresh();
    const perms = (c.user?.permissions ?? []).slice().sort();
    console.log(`${email} @${org}: sub=${c.user?.id?.slice(0,8)} perms=${perms.length} org=${c.organization?.code} orgs=${(c.organizations??[]).map(o=>o.code).join(',')}`);
    return { b, there, c };
}

try {
    await ctx('b.karpenko@odc.local', 'ORG');
    await ctx('i.kovalchuk@odc.local', 'ORG');
    await ctx('d.nesterenko@odc.local', 'ORG');
    console.log('OK');
} catch (e) {
    console.error('FAIL', e.message);
    process.exit(1);
}
