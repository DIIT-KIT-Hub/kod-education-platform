// Run on the developer's machine: writes addresses.json, every address and method of docs/API.md. node addresses.mjs
import { readFileSync, writeFileSync } from 'node:fs';

const api = readFileSync(new URL('../../../../API.md', import.meta.url), 'utf8');
const rows = [];
for (const [, path, methods] of api.matchAll(/^\| `(\/[^`]*)` \| (.*?) \|\s*$/gm)) {
    for (const [, method, note] of methods.matchAll(/`([A-Z]+)`( \(без входу\))?/g)) {
        rows.push({ method, path: `/api/v1${path}`, anonymous: !!note });
    }
}

writeFileSync(new URL('addresses.json', import.meta.url), JSON.stringify(rows, null, 0));
console.log(rows.length, 'addresses');
