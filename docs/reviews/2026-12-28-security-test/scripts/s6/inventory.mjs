// Builds inventory.json from the sources and compares it with docs/API.md. usage (repository root): node …/s6/inventory.mjs
import { readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { join, dirname, relative } from 'node:path';
import { fileURLToPath } from 'node:url';
const here = dirname(fileURLToPath(import.meta.url));
const repo = join(here, '..', '..', '..', '..', '..');
const files = [];
const walk = d => { for (const e of readdirSync(d, { withFileTypes: true })) { if (/^(bin|obj|node_modules|dist|ODC\.Client|Migrations|Native)$/.test(e.name)) continue; const p = join(d, e.name); if (e.isDirectory()) walk(p); else if (e.name.endsWith('.cs')) files.push(p); } };
walk(join(repo, 'src'));
const text = new Map(files.map(f => [f, readFileSync(f, 'utf8').replace(/^\s*\/\/.*$/gm, '')]));
// permission constants
const constants = {};
{ const t = [...text].find(([f]) => f.endsWith('Permissions.cs') && f.includes('Access') && f.includes('SharedKernel'))[1];
  let cls = null; for (const line of t.split('\n')) { const c = /public static class (\w+)/.exec(line); if (c) cls = c[1]; const m = /const string (\w+) = "([^"]+)"/.exec(line); if (m) constants[`Permissions.${cls}.${m[1]}`] = m[2]; } }
const consts = {}; // any other string constants, by Class.Name
for (const [, t] of text) { const cls = /(?:class|record|struct) (\w+)/.exec(t)?.[1]; for (const m of t.matchAll(/const string (\w+)\s*=\s*(\$?)"([^"]*)"/g)) consts[`${cls}.${m[1]}`] = m[3]; }
const perms = s => { const out = []; for (const a of s.split(',').map(x => x.trim()).filter(Boolean)) { const k = a.replace(/^(\w+\.)*(?=Permissions\.)/, ''); out.push(constants[k] ?? `?${a}`); } return out; };
const value = s => { let v = s.replace(/^\$?"/, '').replace(/"$/, ''); for (let i = 0; i < 4; i++) v = v.replace(/(?<!\{)\{([A-Z]\w*\.\w+|[A-Z]\w*)\}(?!\})/g, (x, k) => consts[k] ?? x); v = v.replace(/\{ApiRoutes\.Root\}/g, consts['ApiRoutes.Root'] ?? '/api/v1'); return v.replace(/\{\{/g, '{').replace(/\}\}/g, '}'); };
// requests
const requests = new Map();
for (const [f, t] of text) for (const m of t.matchAll(/((?:^\s*\[[^\n]*\]\s*\n)*)\s*(?:public|internal) sealed (?:partial )?(?:record|class) (\w+)/gm)) {
  if (!/(RequirePermission|NoPermission|RequiresStepUp)/.test(m[1])) continue;
  requests.set(m[2], { file: relative(repo, f).replaceAll('\\', '/'), permissions: [...m[1].matchAll(/RequirePermission\(([^)]*)\)/g)].map(x => perms(x[1])), none: /NoPermission\("((?:[^"\\]|\\.)*)"/.exec(m[1])?.[1] ?? null, stepUp: /RequiresStepUp/.test(m[1]) });
}
const endpoints = new Map();
for (const [f, t] of text) { const m = /class (\w+)[^\n]*: IEndpoint\b/.exec(t); if (m) endpoints.set(m[1], { f, t }); }
const items = []; const used = new Set();
const verb = /(\w+)\s*\.Map(Get|Post|Put|Delete|Patch|Methods)\(\s*((?:\$?"[^"]*"|string\.Empty|[\w.]+))\s*,/g;
for (const [f, t] of text) {
  if (!/Endpoints[\\/]\w+Endpoints\.cs$/.test(f)) continue;
  const cls = /class (\w+)/.exec(t)[1];
  const local = {}; for (const m of t.matchAll(/const string (\w+) = (\$?"[^"]*"|[\w.]+);/g)) local[m[1]] = value(m[2]);
  const resolve = s => { s = s.trim(); if (local[s]) return local[s]; if (/^[\w.]+$/.test(s)) return consts[s] ?? (s === 'string.Empty' ? '' : `?${s}`); return value(s.replace(/\{(\w+)\}/g, (x, k) => local[k] ?? x)); };
  let outer = { prefix: '', perms: [], anon: false };
  for (const st of t.split(';')) {
    const g = /(?:MapGroup\(((?:\$?"(?:[^"]*)"|[\w.]+))\)|Invited\(endpoints, ((?:\$?"[^"]*"|\w+)), proven: (\w+)\))/.exec(st);
    let prefix, chainPerms = [], anon = false;
    if (g) { const p = resolve(g[1] ?? g[2]).replace(/\{ApiRoutes\.Root\}/g, '/api/v1'); const nested = /\bgroup\.MapGroup/.test(st); prefix = nested ? outer.prefix + p : p; if (nested) chainPerms.push(...outer.perms); } else if (/\bgroup\s*\.MapEndpoint/.test(st)) { prefix = outer.prefix; chainPerms.push(...outer.perms); } else continue;
    chainPerms.push(...[...st.matchAll(/RequirePermission\(([^)]*)\)/g)].map(x => perms(x[1]))); anon = /AllowAnonymous\(\)/.test(st);
    if (/var group =/.test(st)) outer = { prefix, perms: [...chainPerms], anon };
    for (const e of st.matchAll(/MapEndpoint<(\w+)>/g)) {
      const ep = endpoints.get(e[1]); used.add(e[1]); if (!ep) { console.log('no source for', e[1]); continue; }
      const tag = /WithTags\(("?[\w ]+"?)\)/.exec(st)?.[1] ?? '';
      const starts = [...ep.t.matchAll(verb)];
      if (!starts.length) console.log('no verb in', e[1]);
      starts.forEach((m, i) => {
        const chain = ep.t.slice(m.index, Math.min(starts[i + 1]?.index ?? ep.t.length, ep.t.indexOf(';', m.index) === -1 ? 1e9 : ep.t.indexOf(';', m.index)));
        const own = [...chain.matchAll(/RequirePermission\(([^)]*)\)/g)].map(x => perms(x[1]));
        const handlerName = /,\s*(\w+)\)/.exec(chain)?.[1];
        // the handler's own body when several verbs share a file
        let body = ep.t; if (starts.length > 1 && handlerName) { const at = ep.t.search(new RegExp(`(Task[^\\n]*|static [^\\n]*) ${handlerName}\\(`)); if (at > 0) { const next = ep.t.slice(at + 10).search(/\n    (private|internal|public) /); body = ep.t.slice(at, next > 0 ? at + 10 + next : undefined); } }
        const reqs = [...new Set([...body.matchAll(/IRequestHandler<(\w+)\s*,/g)].map(x => x[1]))];
        const sub = m[3] === 'string.Empty' ? '' : resolve(consts[`${e[1]}.${m[3]}`] ? `"${consts[`${e[1]}.${m[3]}`]}"` : m[3]).replace(/^\//, '');
        const methods = m[2] === 'Methods' ? (/\[([^\]]*)\]/.exec(chain)?.[1] ?? '').match(/\w+(?="|\b)/g)?.filter(x => /^(GET|POST|PUT|DELETE|PATCH|Get|Post|Put|Delete|Patch)$/.test(x)).map(x => x.toUpperCase()) ?? ['?'] : [m[2].toUpperCase()];
        for (const method of methods) items.push({
          method, path: (prefix + (sub ? `/${sub}` : '')).replace(/^\/?/, '/'), endpoint: e[1], module: /ODC\.Modules\.(\w+)/.exec(f)[1], group: cls, tag: tag.replace(/"/g, ''),
          policies: [...chainPerms, ...own], anonymous: anon || /AllowAnonymous\(\)/.test(chain), withoutAntiforgery: /WithoutAntiforgery/.test(chain),
          requests: reqs.map(r => ({ name: r, ...requests.get(r) })), stepUp: reqs.some(r => requests.get(r)?.stepUp),
          file: relative(repo, ep.f).replaceAll('\\', '/'),
          invited: /Invited\(endpoints/.test(st), form: /IFormFile|ReadFormAsync|IFormCollection/.test(ep.t), limited: [...chain.matchAll(/RequireRateLimiting\(([^)]*)\)/g)].map(x => x[1])[0] ?? null,
        });
      });
    }
  }
}
for (const n of endpoints.keys()) if (!used.has(n)) console.log('endpoint never mapped by a group:', n);
// outside the groups
const extra = [['GET', '/health/live'], ['GET', '/health/ready'], ['POST', '/csp-reports'], ['POST', '/api/v1/live/negotiate'], ['GET', '/api/v1/live'], ['POST', '/api/v1/live'], ['DELETE', '/api/v1/live'], ['GET', '/openapi/v1.json'], ['GET', '/scalar'], ['GET', '/app'], ['POST', '/internal/v1/renewals'], ['GET', '/']];
for (const i of items) { i.required = i.policies.concat(i.requests.flatMap(r => r.permissions ?? [])); const seen = new Set(); i.required = i.required.filter(x => { const k = [...x].sort().join('|'); return !seen.has(k) && seen.add(k); }); }
const doc = readFileSync(join(repo, 'docs/API.md'), 'utf8'); const block = doc.slice(doc.indexOf('api-table:start'), doc.indexOf('api-table:end'));
const documented = new Map(); for (const m of block.matchAll(/^\| `([^`]+)` \| (.+?) \|\s*$/gm)) for (const v of m[2].matchAll(/`([A-Z]+)`( \(без входу\))?/g)) documented.set(`${v[1]} ${m[1].startsWith('/media') && !m[1].startsWith('/media ') ? m[1] : m[1]}`, !!v[2]);
const norm = p => p.replace(/^\/api\/v1/, '').replace(/\{([^:}]+)(:[^}]+)?\}/g, '{$1}');
const mapped = new Map(items.map(i => [`${i.method} ${norm(i.path)}`, i]));
const missing = [...mapped.keys()].filter(k => !documented.has(k)); const phantom = [...documented.keys()].filter(k => !mapped.has(k)); const anon = [...mapped].filter(([k, i]) => documented.has(k) && documented.get(k) !== i.anonymous).map(([k]) => k);
writeFileSync(join(here, 'inventory.json'), JSON.stringify({ generated: '2026-12-28', count: items.length, items, extra, comparison: { mappedNotDocumented: missing, documentedNotMapped: phantom, anonymityDiffers: anon } }, null, 1));
console.log({ items: items.length, documented: documented.size, missing, phantom, anon });
console.log('unresolved', items.filter(i => JSON.stringify(i).includes('?P') || i.path.includes('?')).map(i => `${i.method} ${i.path} ${JSON.stringify(i.required)}`));
console.log('no request', items.filter(i => !i.requests.length).map(i => `${i.method} ${i.path} ${JSON.stringify(i.required)} ${i.endpoint} anon=${i.anonymous}`));
console.log('unmarked request', items.flatMap(i => i.requests.filter(r => !r.file).map(r => `${i.endpoint}:${r.name}`)));
