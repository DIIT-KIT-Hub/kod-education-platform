// Sign-out then Back/reload, two tabs, Clear-Site-Data; and a re-dump of the hostile-injected chat thread's anchors.
import { launch, person, open, say, go, sleep, site, state } from './lib.mjs';
open('06b-signout');
const browser = await launch();
const t = await person(browser, 't.koval');

// Re-dump the injected thread's anchors and the enforced CSP.
if (state.room) {
    const cp = await t.context.newPage();
    await cp.route(/\/api\/v1\/chats\/[^/]+\/messages(\?|$)/, async route => {
        if (route.request().method() !== 'GET') return route.continue();
        const r = await route.fetch(); let j = await r.json().catch(() => null);
        const list = Array.isArray(j) ? j : j?.items ?? j?.messages;
        if (Array.isArray(list)) for (const msg of list) { msg.body = '<a id=js href="javascript:window.__pwn&&__pwn(1)">clickme</a> <img src=x onerror="__pwn&&__pwn(2)">'; msg.attachments = [{ id: '00000000-0000-0000-0000-000000000001', fileName: 'rahunok\u202Egpj.exe', url: 'javascript:alert(1)', contentType: 'application/pdf', size: 10, isPhoto: false }]; }
        await route.fulfill({ response: r, body: JSON.stringify(j) });
    });
    await go(cp, `/o/ORG/chats/${state.room}`, 3000);
    const m = await cp.evaluate(() => ({
        anchors: [...document.querySelectorAll('a')].map(a => `href=${a.getAttribute('href')} download=${a.getAttribute('download') ?? ''} text=${a.textContent.slice(0, 24)}`),
        jsAnchor: (() => { const a = document.getElementById('js'); return a ? { href: a.href, protocol: (a.protocol || ''), text: a.textContent } : 'none'; })(),
        attachmentHrefs: [...document.querySelectorAll('[download],a[href*=attachment]')].map(a => `${a.getAttribute('download')}|${a.getAttribute('href')}`),
    }));
    say('all anchors', JSON.stringify(m.anchors));
    say('js anchor', JSON.stringify(m.jsAnchor), '| attachment hrefs', JSON.stringify(m.attachmentHrefs));
    // Click the javascript: anchor: CSP must stop it (no dialog).
    const d = t.seen.take();
    const jsA = cp.locator('#js'); if (await jsA.count()) { await jsA.click().catch(() => {}); await sleep(1200); }
    const after = t.seen.take();
    say('after clicking js anchor: dialogs', after.dialogs, '| enforced', [...new Set([...d.violations, ...after.violations].filter(v => v.o === 'enforce').map(v => v.d))], '| url', cp.url().replace(site, ''));
    await cp.close();
}

// Sign-out, two tabs, Back.
const page = await t.context.newPage(); await go(page, '/documents', 1500);
const tab2 = await t.context.newPage(); await go(tab2, '/profile', 1200);
const x = await page.evaluate(async s => { const r = await fetch(s + '/api/v1/auth/context', { credentials: 'include' }); const j = await r.json(); return j.antiforgeryToken ?? ''; }, site);
const out = await page.evaluate(async ({ s, t }) => { const r = await fetch(s + '/api/v1/auth/logout', { method: 'POST', credentials: 'include', headers: { 'X-CSRF-TOKEN': t } }); return { status: r.status, csd: r.headers.get('clear-site-data') }; }, { s: site, t: x });
say('logout', JSON.stringify(out));
await sleep(1000);
const tab2after = await tab2.evaluate(async s => { const r = await fetch(s + '/api/v1/auth/context', { credentials: 'include' }); return r.status; }, site);
say('tab2 auth/context after logout in tab1', tab2after);
// Reload the protected page and Back.
await page.reload().catch(() => {}); await sleep(1200);
const r1 = await page.evaluate(() => ({ url: location.pathname, login: !!document.querySelector('input[type=password]'), hasDocs: !!document.querySelector('[class*=register],[class*=documentList],table') }));
say('after logout, reload /documents:', JSON.stringify(r1));
await tab2.reload().catch(() => {}); await sleep(1000);
const r2 = await tab2.evaluate(() => ({ url: location.pathname, login: !!document.querySelector('input[type=password]') }));
say('tab2 reload /profile:', JSON.stringify(r2));
// Storage after sign-out.
const st = await page.evaluate(() => ({ local: Object.keys(localStorage), session: Object.keys(sessionStorage), cookie: document.cookie }));
say('storage after logout: local', st.local, 'session', st.session, 'cookie', JSON.stringify(st.cookie));
await page.close(); await tab2.close();
await browser.close();
