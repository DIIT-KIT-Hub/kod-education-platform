// The PNG decompression bomb in the viewer (S10-03), plus a .txt preview to confirm text is escaped. One bomb attempt.
import { launch, person, open, say, go, sleep, state, store, made, short, form } from './lib.mjs';
import { bombPng } from './gen.mjs';
open('04b-bomb');
const browser = await launch();
const u = await person(browser, 'm.koval');
const unit = (await u.api.get('/o/ORG/api/v1/documents/author-units')).json?.[0]?.id;
const Memo = 'd0c70000-0000-7000-8000-000000000003';
async function doc(title, name, type, bytes) {
    const r = await u.api.post('/o/ORG/api/v1/documents', form([['title', title], ['typeId', Memo], ['organizationUnitId', unit], ['submit', 'false'], ['file', [bytes, type, name]]]));
    const id = typeof r.json === 'string' ? r.json : r.json?.id;
    if (id) made('document', 'ORG', id, 'm.koval', title); else say('not created', title, r.status, r.code, short(r.text, 140));
    return id;
}
// .txt with HTML inside, previewed as text.
const txt = await doc('s3c-text-view', 'a.txt', 'text/plain', Buffer.from('s3c <b>bold</b> <img src=x onerror=window.__pwn&&__pwn(1)> <script>__pwn&&__pwn(2)</script> plain'));
if (txt) {
    const page = await u.context.newPage(); await go(page, `/o/ORG/documents/${txt}`, 1500);
    const btns = await page.getByRole('button', { name: 'Переглянути' }).count();
    say('txt preview buttons', btns);
    if (btns) { await page.getByRole('button', { name: 'Переглянути' }).first().click(); await sleep(3000);
        const m = await page.evaluate(() => { const d = document.querySelector('dialog[open]'); return { text: (d?.textContent ?? '').replace(/\s+/g,' ').slice(0,160), hasImg: !!d?.querySelector('img[src^=blob],img[src=x]'), rawHtml: /<script|onerror=/.test(d?.innerHTML ?? '') }; });
        say('txt', JSON.stringify(m)); const g = u.seen.take(); say('txt dialogs', g.dialogs, 'errors', g.errors);
        await page.screenshot({ path: '/out/04b-txt.png' }); }
    await page.close();
}
// The bomb.
const bomb = await bombPng(30000, 30000); say('bomb png bytes', bomb.length);
const id = await doc('s3c-bomb-png', 'huge.png', 'image/png', bomb);
if (id) {
    const page = await u.context.newPage(); let crashed = false; page.on('crash', () => { crashed = true; });
    await go(page, `/o/ORG/documents/${id}`, 1500);
    const btns = await page.getByRole('button', { name: 'Переглянути' }).count(); say('bomb: viewable buttons', btns);
    const t0 = Date.now();
    await page.getByRole('button', { name: 'Переглянути' }).first().click().catch(e => say('bomb click', short(e.message)));
    for (let i = 0; i < 14 && !crashed; i++) {
        await sleep(2500);
        const r = await page.evaluate(() => { const d = document.querySelector('dialog[open]'); const img = d?.querySelector('img'); const txt = d?.textContent ?? ''; return { refused: /пікс|завелик|Не вдалося показати|більш/i.test(txt), imgW: img?.naturalWidth ?? -1, state: img ? (img.complete ? 'complete' : 'loading') : 'no-img', rss: Math.round((performance.memory?.usedJSHeapSize ?? 0) / 1e6) }; }).catch(e => ({ err: short(e.message, 120) }));
        say('bomb t+' + Math.round((Date.now() - t0) / 1000) + 's', JSON.stringify(r), 'crashed', crashed);
        if (r.refused || r.imgW > 0 || r.err) break;
    }
    say('bomb final crashed', crashed);
    await page.screenshot({ path: '/out/04b-bomb.png' }).catch(() => {});
    await page.close().catch(() => {});
}
store(); await u.keep(); await browser.close();
