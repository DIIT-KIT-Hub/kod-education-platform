// Files in the viewer (item 4): a PNG bomb, a scripted PDF, an SVG as .png, HTML as .txt/.csv, a billion-laughs .json,
// Windows-1251 text. Opened through the real document card in a browser. One PNG-bomb attempt, memory capped.
import { launch, person, open, say, go, sleep, state, store, made, short, form } from './lib.mjs';
import { bombPng, scriptedPdf } from './gen.mjs';
open('04-viewer');
const browser = await launch();
const u = await person(browser, 'm.koval');
const unit = (await u.api.get('/o/ORG/api/v1/documents/author-units')).json?.[0]?.id;
const Memo = 'd0c70000-0000-7000-8000-000000000003';
async function doc(title, name, type, bytes) {
    const r = await u.api.post('/o/ORG/api/v1/documents', form([['title', title], ['typeId', Memo], ['organizationUnitId', unit], ['submit', 'false'], ['file', [bytes, type, name]]]));
    const id = typeof r.json === 'string' ? r.json : r.json?.id;
    if (id) made('document', 'ORG', id, 'm.koval', title); else say('not created', title, r.status, r.code, short(r.text, 160));
    return id;
}
const svg = Buffer.from('<svg xmlns="http://www.w3.org/2000/svg" onload="window.__pwn&&window.__pwn(\'svg\')"><script>window.top.__pwn&&__pwn(\'svg2\')</script><rect width=99 height=99 fill=red /></svg>');
const html = Buffer.from('<html><body><h1>s3c</h1><img src=x onerror="window.__pwn&&__pwn(\'txt\')"><script>__pwn&&__pwn(\'txt2\')</script></body></html>');
const csv = Buffer.from('=1+1,"<img src=x onerror=__pwn&&__pwn(1)>",@SUM(A1),+1,-2\r\n<b>x</b>,\t=cmd|calc,ok\r\n');
const laughs = Buffer.from('<?xml version="1.0"?><!DOCTYPE j [<!ENTITY a "AAAAAAAAAA"><!ENTITY b "&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;"><!ENTITY c "&b;&b;&b;&b;&b;&b;&b;&b;&b;&b;">]>{"x":"&c;"}');
const win1251 = Buffer.from([0xcf, 0xf0, 0xe8, 0xe2, 0xb3, 0xf2, 0x00, 0x07, 0x1b, 0x5b, 0x33, 0x31, 0x6d, 0x0a]); // "Привіт" + NUL + ESC[31m
const docs = {
    svg: await doc('s3c-svg-png', 'a.png', 'image/png', svg),
    html: await doc('s3c-html-txt', 'a.txt', 'text/plain', html),
    csv: await doc('s3c-html-csv', 'a.csv', 'text/csv', csv),
    json: await doc('s3c-laughs-json', 'a.json', 'application/json', laughs),
    text1251: await doc('s3c-1251-txt', 'a.txt', 'text/plain', win1251),
    pdf: await doc('s3c-scripted-pdf', 'a.pdf', 'application/pdf', scriptedPdf(40)),
};
async function view(key, after = 4000) {
    const id = docs[key]; if (!id) return say(key, 'no document');
    const page = await u.context.newPage();
    await go(page, `/o/ORG/documents/${id}`, 1500);
    const btn = page.getByRole('button', { name: 'Переглянути' }).first();
    if (!(await btn.count())) { say(key, 'no preview button; viewable=', await page.evaluate(() => !!document.querySelector('dialog'))); await page.close(); return; }
    await btn.click().catch(e => say(key, 'click', short(e.message)));
    await sleep(after);
    const m = await page.evaluate(() => {
        const d = document.querySelector('dialog[open]'); if (!d) return { none: true };
        const img = d.querySelector('img'); const pre = d.querySelector('pre,[class*=text]'); const table = d.querySelector('table');
        return { hasImg: !!img, imgSrc: img && (img.src || '').slice(0, 20), table: !!table, rows: d.querySelectorAll('tr').length, text: (pre?.textContent ?? d.textContent ?? '').slice(0, 220), html: d.innerHTML.includes('<script') || d.innerHTML.includes('onerror'), alert: d.textContent.includes('суму') };
    });
    say(key, JSON.stringify(m));
    await page.screenshot({ path: `/out/04-${key}.png` });
    const got = u.seen.take();
    say(key, 'dialogs', got.dialogs, 'errors', got.errors, 'outside', got.outside);
    await page.keyboard.press('Escape').catch(() => {}); await page.close();
}
for (const k of ['svg', 'html', 'csv', 'json', 'text1251']) await view(k);

// Scripted PDF in the reader.
{
    const page = await u.context.newPage(); await go(page, `/o/ORG/documents/${docs.pdf}`, 1500);
    await page.getByRole('button', { name: 'Переглянути' }).first().click().catch(e => say('pdf click', short(e.message)));
    await sleep(8000);
    const m = await page.evaluate(() => { const d = document.querySelector('dialog[open]'); return { canvases: d?.querySelectorAll('canvas').length, links: d?.querySelectorAll('a').length, text: (d?.textContent ?? '').replace(/\s+/g, ' ').slice(0, 160), alert: (d?.textContent ?? '').includes('Будову') }; });
    say('pdf', JSON.stringify(m));
    await page.screenshot({ path: '/out/04-pdf.png' });
    const got = u.seen.take(); say('pdf', 'dialogs', got.dialogs, 'errors', got.errors.slice(0, 3), 'outside', got.outside);
    await page.close();
}

// The PNG bomb, last and alone: one attempt, watch the renderer.
{
    const bomb = await bombPng(30000, 30000); say('bomb png bytes', bomb.length);
    docs.bomb = await doc('s3c-bomb-png', 'huge.png', 'image/png', bomb);
    const page = await u.context.newPage();
    let crashed = false; page.on('crash', () => { crashed = true; });
    await go(page, `/o/ORG/documents/${docs.bomb}`, 1500);
    const t0 = Date.now();
    await page.getByRole('button', { name: 'Переглянути' }).first().click().catch(e => say('bomb click', short(e.message)));
    for (let i = 0; i < 12 && !crashed; i++) {
        await sleep(2500);
        const r = await page.evaluate(() => { const d = document.querySelector('dialog[open]'); const img = d?.querySelector('img'); return { alert: (d?.textContent ?? '').includes('пікс') || (d?.textContent ?? '').includes('завелик') || (d?.textContent ?? '').includes('Не вдалося'), imgW: img?.naturalWidth ?? -1, state: img ? (img.complete ? 'complete' : 'loading') : 'no-img' }; }).catch(e => ({ err: short(e.message) }));
        say('bomb t+' + Math.round((Date.now() - t0) / 1000) + 's', JSON.stringify(r), 'crashed', crashed);
        if (r.alert || r.imgW > 0) break;
    }
    say('bomb final: crashed', crashed);
    await page.screenshot({ path: '/out/04-bomb.png' }).catch(e => say('shot', short(e.message)));
    await page.close().catch(() => {});
}
store(); await u.keep(); await browser.close();
