// S9 — run many import trials in ONE sign-in (conserves 2FA codes).
// Reads /scripts/cases.json: [{label, commit?, files:[{path,name?}]}]. Files are paths under /state.
// Prints one compact line per case: label -> status, accepted/refused, per-file errorCode|format+verdicts.
// For robustness cases it also prints elapsed ms. Never prints secrets.
import { readFileSync } from 'node:fs';
import { World } from '/tool/lib/world.mjs';

const account = process.argv[2] ?? 'b.vasylenko@odc.local';
const casesFile = process.argv[3] ?? 'cases.json'; // under /scripts
const cases = JSON.parse(readFileSync(`/scripts/${casesFile}`, 'utf8'));

const world = new World({ url: 'https://cabinet.test', state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
const browser = (await world.as(account)).in('ORG');
const unit = (await browser.get('/api/v1/documents/author-units'))[0].id;

for (const c of cases) {
    const fd = new FormData();
    fd.append('commit', c.commit ? 'true' : 'false');
    fd.append('organizationUnitId', unit);
    try {
        for (const f of c.files) {
            const bytes = readFileSync(`/state/${f.path}`);
            fd.append('files', new Blob([bytes]), f.name ?? f.path.split('/').pop());
        }
    } catch (e) {
        console.log(`${c.label}: FILE-ERROR ${e.message}`);
        continue;
    }

    const t0 = Date.now();
    let line;
    try {
        const { status, text } = await browser.send('POST', '/api/v1/document-imports', fd);
        const ms = Date.now() - t0;
        let rep;
        try { rep = JSON.parse(text); } catch { rep = null; }
        if (rep?.files) {
            const per = rep.files.map(f => {
                if (f.errorCode) return `ERR:${f.errorCode}`;
                const v = (f.signatures ?? []).map(s => `${s.verdict}/${s.reason}:${s.level ?? '-'}:${s.timeSource}`).join('|');
                return `${f.format}[${v}]${f.documentId ? ` doc=${f.documentId} ${f.registrationNumber}` : ''}`;
            }).join(' ; ');
            line = `status=${status} acc=${rep.accepted} ref=${rep.refused} ${per}`;
        } else {
            line = `status=${status} body=${text.slice(0, 160).replace(/\s+/g, ' ')}`;
        }
        line += ` (${ms}ms)`;
    } catch (e) {
        line = `THREW ${e.status ?? ''} ${e.code ?? ''} ${e.message?.slice(0, 160)} (${Date.now() - t0}ms)`;
    }
    console.log(`${c.label}: ${line}`);
}
