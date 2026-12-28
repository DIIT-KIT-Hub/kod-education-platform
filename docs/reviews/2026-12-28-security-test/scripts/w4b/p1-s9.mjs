// S9-01: import a CMS signature and the same CMS with trailing bytes. The tailed one must be refused as
// signature_unreadable (bytes after the one object) BEFORE any certificate check; compare the two refusals.
import { readFileSync } from 'node:fs';
import { as, people, probe, line } from './lib.mjs';
const UNIT = '01a2b5a4-c08d-7f21-a353-c170a4abe717';
const org = (await as(people.admin)).in('ORG');

function importOne(name, bytes) {
    const bd = '----w4b' + Math.random().toString(16).slice(2);
    const parts = [];
    for (const [k, v] of [['OrganizationUnitId', UNIT], ['Commit', 'false']]) {
        parts.push(Buffer.from(`--${bd}\r\nContent-Disposition: form-data; name="${k}"\r\n\r\n${v}\r\n`));
    }
    parts.push(Buffer.from(`--${bd}\r\nContent-Disposition: form-data; name="files"; filename="${name}"\r\nContent-Type: application/pkcs7-mime\r\n\r\n`), bytes, Buffer.from('\r\n'));
    parts.push(Buffer.from(`--${bd}--\r\n`));
    return probe(org, 'POST', '/api/v1/document-imports', Buffer.concat(parts), { 'content-type': `multipart/form-data; boundary=${bd}` });
}

const clean = readFileSync('/out/cms.der');
const tailed = readFileSync('/out/cms-tail.der');
const verdict = r => {
    const items = r.json?.items ?? r.json?.results ?? r.json?.files ?? [];
    const first = Array.isArray(items) ? items[0] : null;
    return { status: r.status, code: r.code, verdict: first?.verdict ?? first?.status ?? first?.error ?? first?.code ?? null, raw: JSON.stringify(r.json).slice(0, 280) };
};
line('S9-01 clean CMS', verdict(await importOne('cms.p7s', clean)));
line('S9-01 CMS + tail', verdict(await importOne('cms-tail.p7s', tailed)));
