// Block 8: what the site serves to an anonymous visitor: status, headers, source maps, and what the bundles contain.
// Prints no secret: a hit of a secret-like pattern is shown by its kind, file and first four characters only.
import { readFileSync } from 'node:fs';
const site = 'https://cabinet.test';
const wait = (ms) => new Promise((done) => setTimeout(done, ms));
async function get(path, headers = {}) {
    for (;;) {
        const answer = await fetch(site + path, { redirect: 'manual', headers });
        if (answer.status !== 429) return answer;
        await wait(1000 * Number(answer.headers.get('retry-after') ?? 10));
    }
}
const names = ['content-type', 'cache-control', 'etag', 'content-security-policy', 'content-security-policy-report-only', 'x-content-type-options',
    'x-frame-options', 'referrer-policy', 'permissions-policy', 'cross-origin-opener-policy', 'cross-origin-embedder-policy',
    'cross-origin-resource-policy', 'strict-transport-security', 'reporting-endpoints', 'set-cookie', 'access-control-allow-origin', 'server', 'x-powered-by', 'location'];

const index = await (await get('/')).text();
console.log('INDEX\n' + index + '\n');
const queue = [...index.matchAll(/(?:src|href)="(\/[^"]+)"/g)].map((m) => m[1]);
const files = new Map();
while (queue.length > 0) {
    const path = queue.shift();
    if (files.has(path) || !/\.(m?js|css)$/.test(path)) continue;
    const answer = await get(path);
    const text = await answer.text();
    files.set(path, { status: answer.status, text });
    if (answer.status !== 200) continue;
    for (const m of text.matchAll(/["'`(](?:\.\/|\/assets\/|assets\/)([\w.\-/]+\.(?:m?js|css))["'`)]/g)) {
        const next = '/assets/' + m[1].replace(/^assets\//, '');
        if (!files.has(next)) queue.push(next);
    }
    await wait(5);
}
const good = [...files].filter(([, f]) => f.status === 200);
console.log(`bundle files: ${good.length}, bytes: ${good.reduce((n, [, f]) => n + f.text.length, 0)}, not found: ${[...files].filter(([, f]) => f.status !== 200).map(([p, f]) => p + ' ' + f.status).join(', ')}`);

const all = good.map(([p]) => p);
const pick = (re) => all.find((p) => re.test(p));
const css = pick(/\.css$/);
const font = good.map(([, f]) => /\/assets\/[\w.\-]+\.woff2/.exec(f.text)?.[0]).find(Boolean);
const workerName = good.map(([, f]) => /\/assets\/workers\/[\w.\-]+\.js/.exec(f.text)?.[0]).find(Boolean);
const version = good.map(([, f]) => /\b(6\.\d+\.\d+)\b/.exec(f.text)?.[1]).find(Boolean);
console.log({ css, font, workerName, version });
const probes = ['/', '/index.html', '/o/ORG/documents', pick(/index-[\w-]+\.js$/) ?? all[0], css, font, workerName, `/assets/pdf/6.5.438/pdf.worker.min.js`,
    '/favicon.svg', '/manifest.webmanifest', '/push-worker.js', '/theme-init.js', '/lib/eusign/euscp.ex.js', '/assets/nothing.js', '/nothing.txt', '/.git/config',
    '/appsettings.json', '/api/v1/nothing', '/api/v1/auth/context', '/media/00000000-0000-0000-0000-000000000001', '/openapi/v1.json', '/health/ready'].filter(Boolean);
for (const path of probes) {
    const answer = await get(path);
    await answer.arrayBuffer();
    console.log(`\n## ${path} -> ${answer.status}`);
    for (const name of names) {
        const value = answer.headers.get(name);
        if (value) console.log(`  ${name}: ${name === 'set-cookie' ? value.replace(/=[^;,]{4,}/g, '=***') : value}`);
    }
}
const maps = [];
for (const path of all) {
    if (files.get(path).text.includes('sourceMappingURL=') ) maps.push('comment in ' + path);
}
for (const path of [...all.slice(0, 12), workerName].filter(Boolean)) {
    const status = (await get(path + '.map')).status;
    if (status !== 404) maps.push(`${path}.map ${status}`);
}
console.log('\nSOURCE MAPS', maps.length ? maps : 'none');

const password = process.env.ODC_DEMO_PASSWORD;
const kinds = {
    'windows path': /[A-Z]:\\\\?Users[\\\w. -]+/g, 'unix home': /\/(?:home|Users|root)\/[\w./-]+/g, 'local address': /@odc\.local/g,
    'localhost': /\blocalhost(?::\d+)?/g, 'private ip': /\b(?:10\.\d+\.\d+\.\d+|192\.168\.\d+\.\d+|172\.(?:1[6-9]|2\d|3[01])\.\d+\.\d+)\b/g,
    'private key': /-----BEGIN[ A-Z]*PRIVATE KEY/g, 'jwt': /\beyJ[\w-]{10,}\.[\w-]{10,}\./g, 'api key': /\bodc_(?:pat|scim)_[\w-]{8,}/g,
    'aws/google key': /\b(?:AKIA[0-9A-Z]{16}|AIza[\w-]{35})\b/g, 'repo name': /kod-education-platform/gi, 'react dev build': /react-dom\.development|jsxDEV/g,
    'eval': /\beval\(|new Function\(/g, 'debugger': /\bdebugger;/g,
};
console.log('\nBUNDLE');
for (const [kind, pattern] of Object.entries(kinds)) {
    const hits = good.flatMap(([p, f]) => [...f.text.matchAll(pattern)].map((m) => `${p}: ${/key|jwt/.test(kind) ? m[0].slice(0, 4) + '…' : f.text.slice(Math.max(0, m.index - 40), m.index + 60).replace(/\s+/g, ' ')}`));
    console.log(`${kind}: ${hits.length}`, hits.slice(0, 6));
}
console.log('demo password in a bundle:', good.some(([, f]) => password && f.text.includes(password)));
const hosts = new Map();
for (const [p, f] of good) for (const m of f.text.matchAll(/\b(?:https?|wss?):\/\/([a-z0-9.-]+)/gi)) hosts.set(m[1], (hosts.get(m[1]) ?? new Set()).add(p));
console.log('hosts named:', [...hosts].map(([h, s]) => `${h} (${s.size})`).join(', '));
