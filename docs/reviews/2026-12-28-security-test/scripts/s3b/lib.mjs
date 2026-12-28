// Shared by stream s3b: sign-ins cached, patient requests, a redacting logger. Adapted from s3's lib.
import { appendFileSync, existsSync, readFileSync, writeFileSync } from 'node:fs';
import { World } from '/tool/lib/world.mjs';
import { sleep } from '/tool/lib/client.mjs';

export { sleep };
export const world = new World({ url: 'https://cabinet.test', state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });

export const boss = 'b.vasylenko@odc.local';     // platform administrator
export const clerk = 'h.humeniuk@odc.local';     // records clerk
export const head = 'a.semeniuk@odc.local';      // head of unit
export const ivanenko = 'i.ivanenko@odc.local';  // ordinary employee

const sessions = '/state/cookies-s3b.json';

/** Signs in once, caches cookies, refreshes on expiry. */
export async function enter(email) {
    const kept = existsSync(sessions) ? JSON.parse(readFileSync(sessions, 'utf8')) : {};
    const { Browser } = await import('/tool/lib/client.mjs');
    if (kept[email]) {
        const browser = new Browser('https://cabinet.test');
        browser.cookies = new Map(kept[email]);
        try {
            const context = await browser.refresh();
            if (context.user) { save(email, browser); return browser; }
        } catch { /* re-enter */ }
    }
    const fresh = await world.as(email);
    save(email, fresh);
    return fresh;
}
function save(email, browser) {
    const kept = existsSync(sessions) ? JSON.parse(readFileSync(sessions, 'utf8')) : {};
    kept[email] = [...browser.root.cookies];
    writeFileSync(sessions, JSON.stringify(kept), { mode: 0o600 });
}

/** Confirms the second factor again. */
export async function stepUp(email, browser) {
    const r = await browser.send('POST', '/api/v1/auth/step-up', { code: await world.code(email) });
    if (r.status >= 300) throw new Error(`step-up ${r.status} ${r.text.slice(0, 80)}`);
}

/** Sends, waits out 429/503(busy), refreshes once on 401, returns status/code/ms/headers/text. */
export async function ask(browser, method, path, body, headers) {
    let refreshed = false;
    for (let attempt = 0; ; attempt++) {
        const started = performance.now();
        const response = await browser.once(method, path, typeof body === 'function' ? body() : body, headers);
        const bytes = Buffer.from(await response.arrayBuffer());
        const ms = Math.round(performance.now() - started);
        const wait = Number(response.headers.get('retry-after') ?? '0');
        const type = response.headers.get('content-type') ?? '';
        const text = /json|text|html|csv|xml/.test(type) ? bytes.toString('utf8') : '';
        let json = null; try { json = JSON.parse(text); } catch { /* */ }
        if (response.status === 401 && !refreshed) { refreshed = true; try { await browser.refresh(); } catch { /* */ } continue; }
        if ((response.status === 429 || (response.status === 503 && /busy|unavailable_retry/.test(json?.code ?? ''))) && attempt < 8 && wait <= 120) {
            await sleep((wait || 5) * 1000 + 300); continue;
        }
        return { status: response.status, code: json?.code ?? null, json, text, bytes, ms, headers: response.headers, trace: json?.traceId };
    }
}

const redact = line => String(line).replace(/[\w.+-]+@[\w-]+(?:\.[\w-]+)+/g, a => (/@(odc\.local|[\w.-]*example(\.\w+)?|[\w.-]*\.test)$/i.test(a) ? a : '[address]'));
let logFile = null;
export function open(name) { logFile = `/out/${name}.log`; writeFileSync(logFile, ''); }
export function say(...parts) {
    const line = redact(parts.map(p => (typeof p === 'string' ? p : JSON.stringify(p))).join(' '));
    console.log(line);
    if (logFile) appendFileSync(logFile, line + '\n');
}
export function made(kind, id, note = '') { appendFileSync('/state/created-s3b.txt', `${new Date().toISOString()} ${kind} ${id} ${note}\n`); }
export const short = (t, n = 150) => String(t ?? '').replace(/\s+/g, ' ').slice(0, n);
/** Headers of interest on a download answer. */
export function heads(h) {
    return ['content-type', 'content-disposition', 'x-content-type-options', 'cache-control', 'content-security-policy', 'accept-ranges', 'content-range']
        .map(k => `${k}=${h.get(k) ?? ''}`).filter(s => !s.endsWith('=')).join(' | ');
}
export const fixture = () => JSON.parse(readFileSync('/state/s3b-fix.json', 'utf8'));
export const fx = name => readFileSync('/state/fx/' + name);
/** The title or the first error of a problem answer: which rule refused. */
export const why = r => { const d = r.json?.detail ?? ''; const e = r.json?.errors ? JSON.stringify(r.json.errors) : ''; return short(d || e || r.text, 170); };
