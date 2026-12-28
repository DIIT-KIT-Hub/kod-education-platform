// s1 — SSO callback redirect target (open-redirect check) + a witness: a signed-in employee still works normally.
import { World } from '/tool/lib/world.mjs';
const SITE = 'https://cabinet.test';

async function loc(path) {
    const r = await fetch(SITE + path, { redirect: 'manual' });
    return { status: r.status, location: r.headers.get('location'), len: (await r.text()).length };
}
console.log('== SSO callback (anonymous) redirect targets ==');
console.log('plain:', JSON.stringify(await loc('/api/v1/auth/sso/callback')));
console.log('with state/code:', JSON.stringify(await loc('/api/v1/auth/sso/callback?code=abc&state=xyz')));
console.log('with returnUrl inj:', JSON.stringify(await loc('/api/v1/auth/sso/callback?returnUrl=https://evil.test&code=a&state=b')));
console.log('unsubscribe GET:', JSON.stringify(await loc('/api/v1/notifications/unsubscribe?token=bad')));

console.log('\n== WITNESS: signed-in employee still works (normal state) ==');
try {
    const world = new World({ url: SITE, state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
    const b = await world.as('a.fedorenko@odc.local');
    await b.refresh();
    const t0 = Date.now();
    const ctx = await b.get('/api/v1/auth/context');
    const org = ctx.organizations?.[0]?.code ?? 'ORG';
    const docs = await b.in(org).get('/api/v1/documents?Page=1&PageSize=5');
    console.log(`witness a.fedorenko: context ok (user=${!!ctx.user}), documents ok (n=${(docs.items ?? docs ?? []).length}) in ${Date.now() - t0}ms`);
} catch (e) { console.log('witness error: ' + e.message); }
