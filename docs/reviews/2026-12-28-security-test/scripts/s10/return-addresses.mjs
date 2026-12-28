// Block 2 (no network; run with Node on the developer's machine from any folder): what the client's own safeReturnUrl
// and the installed router make of hostile return addresses. Usage: node return-addresses.mjs <src/ODC.Client>
import { readFileSync, readdirSync } from 'node:fs';
import { pathToFileURL } from 'node:url';
import { stripTypeScriptTypes } from 'node:module';
const client = process.argv[2];
const code = stripTypeScriptTypes(readFileSync(`${client}/src/shared/lib/navigation.ts`, 'utf8').replace(/^import .*$/gm, ''));
const { safeReturnUrl } = await import('data:text/javascript,' + encodeURIComponent(code));
const { createMemoryRouter, resolvePath, createPath } = await import(pathToFileURL(`${client}/node_modules/react-router/dist/development/index.js`).href)
    .catch(async () => import(pathToFileURL(`${client}/node_modules/react-router/dist/development/${readdirSync(`${client}/node_modules/react-router/dist/development`).find((f) => /^index.*\.m?js$/.test(f))}`).href));
const values = ['//evil.example', '/\\evil.example', '\\\\evil.example', '/\t/evil.example', '/%09/evil.example', '/.//evil.example', '/..//evil.example', '/x/..//evil.example',
    '/./\\evil.example', 'https://evil.example', 'javascript:alert(1)', '/javascript:alert(1)', '/%2f%2fevil.example', '/%5cevil.example', '///evil.example', '/@evil.example', '/?u=//evil.example', '/#//evil.example', '/ /evil.example', '/\u00a0/evil.example', '/\u2028/evil.example'];
let bad = 0;
for (const value of values) {
    const allowed = safeReturnUrl(value);
    let final = '-';
    for (const base of ['/', '/o/ORG']) {
        const path = createPath(resolvePath(allowed, '/account/login'));
        const joined = base === '/' ? path : (base + path);
        const target = new URL(joined, 'https://cabinet.test');
        final = target.href;
        if (target.origin !== 'https://cabinet.test') bad++;
    }
    console.log(JSON.stringify(value).padEnd(32), '->', JSON.stringify(allowed).padEnd(28), '->', final);
}
console.log('left the origin:', bad);
