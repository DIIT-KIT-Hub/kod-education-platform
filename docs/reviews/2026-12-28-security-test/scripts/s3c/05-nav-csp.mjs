// Navigation, framing, return addresses, open redirect, postMessage, and a CSP walk of the main pages (items 5, 7, 8).
import { launch, person, open, say, go, second, sleep, site, evil, short } from './lib.mjs';
open('05-nav-csp');
const browser = await launch();
const emp = await person(browser, 't.ostapenko');
const adm = await person(browser, 'i.fedorenko');

// --- Framing from the second origin: /account/login and a signed-in page. ---
const s = await second({ '/frame-login': `<iframe id=f src="${site}/account/login"></iframe>`, '/frame-app': `<iframe id=f src="${site}/documents"></iframe>` });
for (const which of ['frame-login', 'frame-app']) {
    const page = await emp.context.newPage();
    await page.goto(`${evil}/${which}`).catch(() => {}); await sleep(2500);
    const r = await page.evaluate(() => { const f = document.getElementById('f'); let access = 'blocked'; try { access = f.contentDocument ? 'READABLE:' + (f.contentDocument.body?.innerText.slice(0, 40) ?? 'empty') : 'opaque'; } catch (e) { access = 'cross-origin-denied'; } return { access }; });
    say('frame', which, JSON.stringify(r));
    await page.close();
}

// --- Return addresses: signed-in visit to /account/login?returnUrl=X lands where? (requireAnonymous → safeReturnUrl). ---
const returns = ['/.//evil.example', '/%5cevil.example', '/%09/evil.example', '//evil.example', '/\\evil.example', 'https:evil.example', '/o/ORG/../../evil', 'https://evil.test:8099/x', '/\t/evil.example', 'javascript:alert(1)'];
const page = await emp.context.newPage();
for (const r of returns) {
    await go(page, `/account/login?returnUrl=${encodeURIComponent(r)}`, 1200);
    say('returnUrl', JSON.stringify(r), '→ landed', page.url().replace(site, ''), 'origin', new URL(page.url()).origin);
}
// Former /app/... redirect.
for (const p of ['/app/documents', '/app/../evil', '/app/%2f%2fevil.example']) { await go(page, p, 800); say('former', p, '→', page.url().replace(site, ''), new URL(page.url()).origin); }

// --- postMessage: send a hostile message from the opener to a cabinet page; does anything act on it? ---
{
    const win = await emp.context.newPage();
    await go(win, '/documents', 1200);
    emp.seen.take();
    await win.evaluate(() => { for (const m of ['{"userId":"00000000-0000-0000-0000-000000000000"}', 'signout', { type: 'navigate', to: '//evil' }]) window.postMessage(m, '*'); window.dispatchEvent(new MessageEvent('message', { data: 'x', origin: 'https://evil.test' })); });
    await sleep(2000);
    say('after postMessage still at', win.url().replace(site, ''), 'errors', emp.seen.take().errors);
    await win.close();
}
await page.close(); s.close();

// --- CSP walk of the main pages as an employee and the administrator: enforced violations = a finding. ---
const empPages = ['/', '/documents', '/documents/new', '/chats', '/news', '/requests', '/profile', '/profile/security', '/profile/notifications', '/signing', '/signing/verify', '/notifications', '/structure', '/integrations', '/help', '/help/documents', '/account/sign-out'];
const admPages = ['/admin/users', '/admin/organizations', '/admin/roles', '/admin/units', '/admin/unit-types', '/admin/document-types', '/admin/registration-journals', '/admin/appeal-topics', '/admin/non-working-days', '/admin/requests', '/admin/audit', '/admin/backups', '/admin/maintenance', '/admin/sign-in-providers', '/contracts', '/counterparties', '/appeals', '/case-files', '/documents/routes', '/documents/overview'];
async function walk(who, pages, label) {
    const pg = await who.context.newPage();
    const enforced = []; const reports = [];
    for (const p of pages) {
        who.seen.take();
        const res = await go(pg, p, 1200);
        const got = who.seen.take();
        const ef = got.violations.filter(v => v.o === 'enforce');
        if (ef.length) enforced.push(`${p}: ${ef.map(v => v.d + '|' + v.b + '|' + v.f + ':' + v.l).join(', ')}`);
        reports.push(...got.reports);
        if (res?.failed) say(label, p, 'nav failed', res.failed);
        if (got.errors.length) say(label, p, 'console errors', got.errors.slice(0, 2));
    }
    say(label, 'pages walked', pages.length, '| ENFORCED CSP violations:', enforced.length ? enforced : 'none', '| /csp-reports hit', reports.length);
    await pg.close();
}
await walk(emp, empPages, 'employee');
await walk(adm, admPages, 'admin');
await emp.keep(); await adm.keep(); await browser.close();
