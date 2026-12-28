// S9 — drive POST /api/v1/document-imports (trial or commit) with files from /state/mat.
// usage: imp.mjs <account> <trial|commit> <file[:name]> [file[:name] ...]
// Each arg after the mode is a path under /state (e.g. mat/env_cades.p7s) optionally with an
// upload name after ':' (defaults to the base name). Prints the JSON report (secrets are not in it).
import { readFileSync } from 'node:fs';
import { World } from '/tool/lib/world.mjs';

const [account, mode, ...specs] = process.argv.slice(2);
const commit = mode === 'commit';

const world = new World({
    url: 'https://cabinet.test',
    state: '/state/demo-data.json',
    password: process.env.ODC_DEMO_PASSWORD,
    scale: 1,
    log: () => {},
});

const browser = (await world.as(account)).in('ORG');
const units = await browser.get('/api/v1/documents/author-units');
const unit = units[0]?.id;
console.log('author-units:', units.map(u => `${u.code ?? ''}=${u.id}`).join(', ') || '(none)');

const fd = new FormData();
fd.append('commit', commit ? 'true' : 'false');
fd.append('organizationUnitId', unit);
for (const spec of specs) {
    const [path, name] = spec.split(':');
    const bytes = readFileSync(`/state/${path}`);
    const filename = name ?? path.split('/').pop();
    fd.append('files', new Blob([bytes]), filename);
}

const { status, text } = await browser.send('POST', '/api/v1/document-imports', fd);
console.log('status:', status);
try {
    const report = JSON.parse(text);
    console.log(JSON.stringify(report, null, 1));
} catch {
    console.log('body:', text.slice(0, 800));
}
