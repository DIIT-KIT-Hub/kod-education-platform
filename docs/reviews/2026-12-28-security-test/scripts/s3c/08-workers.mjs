// The workers' own CSP headers (item 7) + a document title/tag with HTML renders as text (item 3).
import { launch, person, open, say, go, sleep, site, state, made, short, form } from './lib.mjs';
open('08-workers');
const browser = await launch();
const u = await person(browser, 'm.koval');
const page = await u.context.newPage();
await go(page, '/signing', 1500);
// Discover worker script URLs and fetch their headers (same-origin, so all headers are readable).
const paths = await page.evaluate(async () => {
    const out = {};
    const sample = ['/assets/workers/', '/assets/pdf/', '/push-worker.js'];
    // find real worker asset names from the module graph
    const scripts = [...document.scripts].map(s => s.src);
    out.scripts = scripts.slice(0, 3);
    return out;
});
async function headers(p) { return page.evaluate(async (u) => { try { const r = await fetch(u, { credentials: 'include' }); return { status: r.status, csp: r.headers.get('content-security-policy'), ct: r.headers.get('content-type'), xcto: r.headers.get('x-content-type-options') }; } catch (e) { return { err: e.message }; } }, p); }
// Known worker files in the client: eusign worker and pdf worker have hashed names under /assets; fetch the folders' index and a couple of guesses + push-worker.
for (const p of ['/push-worker.js', '/assets/workers/eusign.worker.js', '/assets/pdf/pdf.worker.js']) say('header', p, JSON.stringify(await headers(p)));
// Also confirm a probe of an arbitrary /assets/workers/ path gets the worker policy (path-based).
say('header', '/assets/workers/anything.js', JSON.stringify(await headers('/assets/workers/anything.js')));
say('header', '/assets/pdf/anything.js', JSON.stringify(await headers('/assets/pdf/anything.js')));

// Document title + tag with HTML: render the card, confirm the title/tag are text, not markup.
const unit = (await u.api.get('/o/ORG/api/v1/documents/author-units')).json?.[0]?.id;
const Memo = 'd0c70000-0000-7000-8000-000000000003';
const r = await u.api.post('/o/ORG/api/v1/documents', form([['title', 's3c <img src=x onerror=window.__pwn&&__pwn(1)> <b>T</b>'], ['typeId', Memo], ['organizationUnitId', unit], ['submit', 'false'], ['tags[0]', '<script>__pwn&&__pwn(2)</script>'], ['file', [Buffer.from('%PDF-1.7\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 99 99]>>endobj\nxref\n0 4\n0000000000 65535 f \n0000000009 00000 n \n0000000052 00000 n \n0000000101 00000 n \ntrailer<</Size 4/Root 1 0 R>>\nstartxref\n160\n%%EOF'), 'application/pdf', 'a.pdf']]]));
const id = typeof r.json === 'string' ? r.json : r.json?.id;
if (id) { made('document', 'ORG', id, 'm.koval', 's3c-title-html');
    const cp = await u.context.newPage(); await go(cp, `/o/ORG/documents/${id}`, 2000);
    const m = await cp.evaluate(() => ({ titleHasImg: !!document.querySelector('h1 img, [class*=title] img, [class*=heading] img'), bodyHasScript: /<script>__pwn|onerror=/.test(document.querySelector('main')?.innerHTML ?? ''), tabTitle: JSON.stringify(document.title), h1: JSON.stringify([...document.querySelectorAll('h1,[class*=title]')].map(e => e.textContent).join(' | ').slice(0, 120)) }));
    say('title/tag card', JSON.stringify(m)); const g = u.seen.take(); say('title card dialogs', g.dialogs, 'enforced', [...new Set(g.violations.filter(v => v.o === 'enforce').map(v => v.d))]);
    await cp.close();
} else say('title doc not created', r.status, r.code, short(r.text, 140));
await u.keep(); await browser.close();
