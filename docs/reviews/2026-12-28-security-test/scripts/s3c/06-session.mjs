// Session in the browser (item 6) + attachment url/RLO (items 2,3). Storage/cookies/SW enumeration (keys only), sign-out
// then Back/reload, two tabs, and a hostile attachment injected by route interception.
import { launch, person, open, say, go, sleep, site, evil, state, short, form } from './lib.mjs';
open('06-session');
const browser = await launch();

// --- Storage, cookies, service worker, after sign-in. ---
const z = await person(browser, 'z.levchenko');
const page = await z.context.newPage();
await go(page, '/documents', 1500);
const snap = await page.evaluate(async () => {
    const keys = o => Object.keys(o).map(k => `${k}(${(o.getItem(k) || '').length}b)`);
    let idb = []; try { idb = (await indexedDB.databases()).map(d => d.name); } catch {}
    let caches_ = []; try { caches_ = await caches.keys(); } catch {}
    const sw = (await navigator.serviceWorker?.getRegistrations?.() ?? []).map(r => r.active?.scriptURL + ' scope=' + r.scope);
    return { local: keys(localStorage), session: keys(sessionStorage), idb, caches: caches_, sw, cookieVisible: document.cookie, hasTokenInCookie: /odc\.(at|rt)/.test(document.cookie) };
});
say('storage local', snap.local);
say('storage session', snap.session);
say('indexedDB', snap.idb, '| cacheStorage', snap.caches, '| serviceWorkers', snap.sw);
say('document.cookie', JSON.stringify(snap.cookieVisible), '| token cookie visible to JS', snap.hasTokenInCookie);

// --- Two tabs: a protected read works; sign out in tab one; tab two's next read must be 401. ---
const tab2 = await z.context.newPage();
await go(tab2, '/profile', 1200);
const before = await page.evaluate(async s => (await fetch(s + '/api/v1/auth/context', { credentials: 'include' })).status, site);
const headers = await page.evaluate(async s => { const r = await fetch(s + '/documents', { credentials: 'include' }); return { csd: r.headers.get('clear-site-data'), cc: r.headers.get('cache-control') }; }, site);
say('auth/context before sign-out', before, '| /documents headers', JSON.stringify(headers));
// Sign out from the browser (same jar) via the API with the antiforgery token the context carries.
const xsrf = await page.evaluate(async s => { const r = await fetch(s + '/api/v1/auth/context', { credentials: 'include' }); return (await r.json()).antiforgeryToken ?? (await r.json()).csrfToken; }, site).catch(() => null);
const out = await page.evaluate(async ({ s, t }) => { const r = await fetch(s + "/api/v1/auth/sign-out", { method: "POST", credentials: "include", headers: t ? { "X-CSRF-TOKEN": t } : {} }); return { status: r.status, csd: r.headers.get("clear-site-data") }; }, { s: site, t: xsrf });
say('sign-out', JSON.stringify(out));
await sleep(800);
const afterTab2 = await tab2.evaluate(async s => (await fetch(s + '/api/v1/auth/context', { credentials: 'include' })).status, site);
say('tab2 auth/context after sign-out in tab1', afterTab2);
// Back / reload after sign-out: is protected content still shown, or redirected to login?
await go(page, '/documents', 1200); const landed1 = page.url().replace(site, '');
await page.goBack().catch(() => {}); await sleep(800); const backUrl = page.url().replace(site, '');
const bodyAfter = await page.evaluate(() => ({ url: location.pathname, login: !!document.querySelector('input[type=password]'), docs: !!document.querySelector('[class*=documentList],[class*=register]') }));
say('after sign-out: nav /documents landed', landed1, '| goBack url', backUrl, '| shows login', bodyAfter.login, '| shows docs', bodyAfter.docs);
await page.close(); await tab2.close();

// --- Hostile attachment & body injected into a cached chat thread by route interception (S10-02). ---
const t = await person(browser, 't.koval');
const room = state.room;
if (room) {
    const cp = await t.context.newPage();
    await cp.route(/\/api\/v1\/chats\/[^/]+\/messages(\?|$)/, async route => {
        if (route.request().method() !== 'GET') return route.continue();
        const r = await route.fetch(); let j = await r.json().catch(() => null);
        const list = Array.isArray(j) ? j : j?.items ?? j?.messages;
        if (Array.isArray(list) && list[0]) { list[0] = { ...list[0], body: '<a href="javascript:window.__pwn&&__pwn(1)">x</a><img src=x onerror=__pwn&&__pwn(2)>', attachments: [{ id: '00000000-0000-0000-0000-000000000001', fileName: 'rahunok\u202Egpj.exe', url: 'javascript:alert(1)', contentType: 'application/pdf', size: 10, isPhoto: false }] }; }
        await route.fulfill({ response: r, body: JSON.stringify(j) });
    });
    await go(cp, `/o/ORG/chats/${room}`, 2500);
    const m = await cp.evaluate(() => {
        const links = [...document.querySelectorAll('a')].map(a => `${a.getAttribute('download') ?? ''}|${a.getAttribute('href')}`).filter(s => /attachment|javascript|exe/i.test(s));
        const dl = [...document.querySelectorAll('[download]')].map(a => ({ download: a.getAttribute('download'), href: a.getAttribute('href'), dir: getComputedStyle(a).direction, shown: a.textContent.slice(0, 40) }));
        return { links, dl, bad: /onerror=|javascript:/.test(document.querySelector('[class*=message],main')?.innerHTML ?? '') };
    });
    say('injected attachment links', JSON.stringify(m.links));
    say('download anchors', JSON.stringify(m.dl));
    const got = t.seen.take();
    say('injected thread: dialogs', got.dialogs, 'errors', got.errors.slice(0, 2), 'enforced', [...new Set(got.violations.filter(v => v.o === 'enforce').map(v => v.d))]);
    await cp.screenshot({ path: '/out/06-attach.png' });
    await cp.close();
    await t.keep();
} else say('no room in state; skipping attachment interception');
await browser.close();
