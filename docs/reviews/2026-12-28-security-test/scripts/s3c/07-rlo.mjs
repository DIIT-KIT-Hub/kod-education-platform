// S10-04: a file named rahunok<U+202E>fdp.docx (and .pdf) on the document card and signing window, its displayed name,
// its download attribute and the server's Content-Disposition. Also a chat attachment named with RLO.
import { launch, person, open, say, go, sleep, site, state, made, short, form } from './lib.mjs';
import { writePdf } from './gen.mjs';
open('07-rlo');
const RLO = '\u202E';
const browser = await launch();
const u = await person(browser, 'm.koval');
const unit = (await u.api.get('/o/ORG/api/v1/documents/author-units')).json?.[0]?.id;
const Memo = 'd0c70000-0000-7000-8000-000000000003';
const pdf = writePdf(['<< /Type /Catalog /Pages 2 0 R >>', '<< /Type /Pages /Kids [3 0 R] /Count 1 >>', '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 200] >>']);
const name = `rahunok${RLO}fdp.docx`; // displays as "rahunokcod.fpf" bidi-reversed; really .docx? actually ends fdp -> reversed
const nameP = `invoice${RLO}cod.pdf`;
async function doc(title, fname, type, bytes) {
    const r = await u.api.post('/o/ORG/api/v1/documents', form([['title', title], ['typeId', Memo], ['organizationUnitId', unit], ['submit', 'false'], ['file', [bytes, type, fname]]]));
    const id = typeof r.json === 'string' ? r.json : r.json?.id;
    if (id) made('document', 'ORG', id, 'm.koval', title); else say('not created', title, r.status, r.code, short(r.text, 140));
    return id;
}
// A .docx needs a real zip signature; reuse a minimal docx via the shared generator? Use a PDF named with RLO instead (accepted), and try the docx name on a zip.
const zip = Buffer.from('PK\x03\x04' + '\x00'.repeat(26), 'latin1'); // minimal-ish; may be rejected as not a real docx
const idDocx = await doc('s3c-rlo-docx', name, 'application/vnd.openxmlformats-officedocument.wordprocessingml.document', zip);
const idPdf = await doc('s3c-rlo-pdf', nameP, 'application/pdf', pdf);
for (const [id, label] of [[idPdf, 'pdf'], [idDocx, 'docx']]) {
    if (!id) continue;
    const page = await u.context.newPage(); await go(page, `/o/ORG/documents/${id}`, 2000);
    const m = await page.evaluate(() => {
        const el = [...document.querySelectorAll('*')].find(e => /rahunok|invoice|\u202E/.test(e.textContent) && e.children.length === 0);
        const dl = [...document.querySelectorAll('[download]')].map(a => ({ download: JSON.stringify(a.getAttribute('download')), href: a.getAttribute('href') }));
        return { shownName: el ? JSON.stringify(el.textContent) : 'not found', dir: el ? getComputedStyle(el).unicodeBidi + '/' + getComputedStyle(el).direction : '', hasRLO: document.body.textContent.includes('\u202E'), download: dl, title: JSON.stringify(document.title) };
    });
    say(label, 'shown name', m.shownName, 'bidi', m.dir, 'tabTitle', m.title);
    say(label, 'download anchors', JSON.stringify(m.download), '| RLO present in DOM', m.hasRLO);
    // Content-Disposition of the file response.
    const cd = await page.evaluate(async (fid) => { const r = await fetch(`/o/ORG/api/v1/documents/${fid}/file`, { credentials: 'include' }); return { status: r.status, cd: r.headers.get('content-disposition'), ct: r.headers.get('content-type') }; }, id);
    say(label, 'file response', JSON.stringify(cd));
    await page.screenshot({ path: `/out/07-${label}.png` });
    await page.close();
}
await u.keep(); await browser.close();
