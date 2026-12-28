// Shared by the browser probes of stream s3c: sign-ins handed to a real Chromium, what the browser reports, a second origin.
// No secret is printed. Every host but the site and the second origin resolves to nothing, so no request leaves the machine.
import { appendFileSync, existsSync, readFileSync, writeFileSync } from 'node:fs';
import http from 'node:http';
import { chromium } from 'playwright';
import { World } from '/tool/lib/world.mjs';

export const site = 'https://cabinet.test';
export const evil = 'http://evil.test:8099';
export const sleep = ms => new Promise(r => setTimeout(r, ms));
export const world = new World({ url: site, state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });

const redact = s => String(s).replace(/CfDJ8[\w-]+/g, 'CfDJ…').replace(/[\w.+-]+@(?!odc\.local|example)[\w-]+(\.[\w-]+)+/g, '[address]');
let log = null;
export const open = name => { log = `/out/${name}.log`; writeFileSync(log, ''); };
export const say = (...p) => { const l = redact(p.map(x => (typeof x === 'string' ? x : JSON.stringify(x))).join(' ')); console.log(l); if (log) appendFileSync(log, l + '\n'); };
export const short = (t, n = 200) => String(t ?? '').replace(/\s+/g, ' ').slice(0, n);

/** What the probes share between runs: identifiers of what was created. */
const kept = '/state/s3c.json';
export const state = existsSync(kept) ? JSON.parse(readFileSync(kept, 'utf8')) : { made: [] };
export const store = () => writeFileSync(kept, JSON.stringify(state, null, 1));
export const made = (kind, org, id, who, note = '') => { state.made.push({ kind, org, id, who, note }); store(); };

export const launch = (args = []) => chromium.launch({
    args: [`--ignore-certificate-errors-spki-list=${process.env.SPKI}`,
        '--host-resolver-rules=MAP * ~NOTFOUND, EXCLUDE cabinet.test, EXCLUDE evil.test', ...args],
});

/** Everything the browser reports about a context: dialogs, console, errors, violations, requests past the site, reports. */
export async function watch(context, name) {
    const seen = { dialogs: [], console: [], errors: [], violations: [], outside: [], reports: [], navigations: [], posts: [], popups: 0 };
    await context.exposeBinding('__s3cViolation', (_, v) => { seen.violations.push(v); });
    await context.exposeBinding('__pwn', (_, v) => { seen.dialogs.push('PWNED ' + v); });
    await context.addInitScript(() => {
        document.addEventListener('securitypolicyviolation', e => window.__s3cViolation({
            d: e.effectiveDirective, b: String(e.blockedURI).slice(0, 120), o: e.disposition, f: String(e.sourceFile).slice(-60), l: e.lineNumber,
            c: e.columnNumber, s: String(e.sample).slice(0, 80), p: location.pathname }));
    });
    const attach = page => {
        page.on('dialog', async d => { seen.dialogs.push(`${d.type()}: ${d.message()}`); await d.dismiss().catch(() => {}); });
        page.on('console', m => seen.console.push(`${m.type()}: ${short(m.text(), 260)}`));
        page.on('pageerror', e => seen.errors.push(short(e.message)));
        page.on('crash', () => { seen.crashed = true; });
        page.on('framenavigated', f => { if (f === page.mainFrame()) seen.navigations.push(f.url()); });
    };
    context.on('page', p => { seen.popups++; attach(p); });
    context.on('request', r => {
        const u = r.url();
        if (!u.startsWith(site) && !u.startsWith(evil) && !/^(data|blob|about):/.test(u)) seen.outside.push(`${r.resourceType()} ${u.slice(0, 160)}`);
        if (u.includes('/csp-reports')) seen.reports.push(short(r.postData(), 400));
        if (r.method() !== 'GET') seen.posts.push(`${r.method()} ${u.replace(site, '')}`);
    });
    seen.name = name;
    seen.take = () => { const c = JSON.parse(JSON.stringify(seen)); for (const k of ['dialogs', 'console', 'errors', 'violations', 'outside', 'reports', 'navigations', 'posts']) seen[k].length = 0; return c; };
    return seen;
}

/** Requests with a context's own cookies (one jar: a second one would replay a rotated refresh token). */
export function api(context) {
    let token = null;
    const call = async (method, path, body, headers = {}) => {
        for (let n = 0; ; n++) {
            if (method !== 'GET' && !token) token = (await (await context.request.get(site + '/api/v1/auth/context')).json()).antiforgeryToken;
            const options = { method, headers: { Origin: site, ...(method !== 'GET' ? { 'X-CSRF-TOKEN': token } : {}), ...headers }, maxRedirects: 0 };
            if (body instanceof FormData) options.multipart = body; else if (body !== undefined) options.data = body;
            const r = await context.request.fetch(site + path, options);
            const text = await r.text();
            const wait = Number(r.headers()['retry-after'] ?? 0);
            if ((r.status() === 429 || r.status() === 503) && n < 10 && wait <= 120) { await sleep((wait || 5) * 1000 + 300); continue; }
            if (r.status() === 400 && text.includes('"antiforgery"') && n < 2) { token = null; continue; }
            let json = null; try { json = JSON.parse(text); } catch { /* none */ }
            return { status: r.status(), json, text, code: json?.code ?? '', headers: r.headers() };
        }
    };
    return { get: p => call('GET', p), post: (p, b = {}) => call('POST', p, b), put: (p, b = {}) => call('PUT', p, b), del: p => call('DELETE', p), call };
}

/** A person in a browser context of their own: the kept sign-in, else a new one over HTTP handed to the context. */
export async function person(browser, name, options = {}) {
    const email = `${name}@odc.local`, file = `/state/ctx-${name}.json`;
    const context = await browser.newContext({ locale: 'uk-UA', viewport: { width: 1366, height: 800 }, ...options });
    let user = null;
    if (existsSync(file)) {
        await context.addCookies(JSON.parse(readFileSync(file, 'utf8')));
        const r = await context.request.get(site + '/api/v1/auth/context');
        user = r.ok() ? (await r.json()).user : null;
    }
    if (!user) {
        await context.clearCookies();
        const b = await world.as(email);
        world.sessions.delete(email);
        await context.addCookies([...b.cookies].map(([n, value]) => ({ name: n, value, url: site + '/', secure: true, httpOnly: /Http/.test(n), sameSite: 'Strict' })));
        user = (await (await context.request.get(site + '/api/v1/auth/context')).json()).user;
    }
    if (!user) throw new Error(`${name}: not signed in`);
    const seen = await watch(context, name);
    const keep = async () => writeFileSync(file, JSON.stringify(await context.cookies()), { mode: 0o600 });
    await keep();
    return { name, email, id: user.id, user, context, seen, api: api(context), keep, forget: () => writeFileSync(file, '[]') };
}

/** Opens a page of the site and waits until it is quiet. */
export async function go(page, path, wait = 1500) {
    const r = await page.goto(path.startsWith('http') ? path : site + path, { waitUntil: 'load', timeout: 60000 }).catch(e => ({ failed: short(e.message) }));
    await page.waitForLoadState('networkidle', { timeout: 8000 }).catch(() => {});
    await sleep(wait);
    return r;
}

/** The second origin: pages by path. */
export function second(pages) {
    const hits = [];
    const server = http.createServer((q, a) => {
        hits.push(`${q.method} ${q.url} referer=${q.headers.referer ?? '-'}`);
        const p = pages[q.url.split('?')[0]];
        if (typeof p === 'function') return p(q, a);
        a.writeHead(p ? 200 : 404, { 'Content-Type': 'text/html; charset=utf-8' }); a.end(p ?? 'none');
    });
    return new Promise(r => server.listen(8099, '127.0.0.1', () => r({ hits, close: () => server.close() })));
}

export const form = pairs => { const f = new FormData(); for (const [k, v] of pairs) Array.isArray(v) ? f.append(k, new File([v[0]], v[2], { type: v[1] })) : f.append(k, String(v)); return f; };
/** One message to a chat. */
export const message = (p, org, chat, body, files = []) => p.api.post(`/o/${org}/api/v1/chats/${chat}/messages`, form([['clientId', crypto.randomUUID()], ['body', body], ...files.map(x => ['files', x])]));
