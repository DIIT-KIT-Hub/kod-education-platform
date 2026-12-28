// Shared by the probes of stream s3: sign-ins, patient requests that never print a secret, a line per check.
import { appendFileSync, existsSync, readFileSync, writeFileSync } from 'node:fs';
import { World } from '/tool/lib/world.mjs';
import { sleep } from '/tool/lib/client.mjs';

export { sleep };
export const world = new World({ url: 'https://cabinet.test', state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });

/** The platform administrator of the stream, and the others. */
export const boss = 'b.vasylenko@odc.local';
export const ivanenko = 'i.ivanenko@odc.local';
export const mishchenko = 'i.mishchenko@odc.local';
export const nazarenko = 'i.nazarenko@odc.local';
export const pavlenko = 'i.pavlenko@odc.local';
export const clerk = 'h.humeniuk@odc.local';
export const head = 'a.semeniuk@odc.local';

const sessions = '/state/cookies.json';

/**
 * Signs in once and keeps the cookies in the state folder for the next probe (a sign-in costs an authenticator step).
 * @param {string} email The account.
 */
export async function enter(email) {
    const kept = existsSync(sessions) ? JSON.parse(readFileSync(sessions, 'utf8')) : {};
    const { Browser } = await import('/tool/lib/client.mjs');
    const browser = new Browser('https://cabinet.test');
    if (kept[email]) {
        browser.cookies = new Map(kept[email]);
        try {
            const context = await browser.refresh();
            if (context.user) {
                await active(browser);
                save(email, browser);
                return browser;
            }
        } catch { /* signed in anew below */ }
    }

    const fresh = await world.as(email);
    save(email, fresh);
    return fresh;
}

/** Tells the cabinet that the person is active, as the pages do. */
export async function active(browser) {
    await browser.once('PUT', '/api/v1/auth/session/activity', {}).then(r => r.text());
}

/** Keeps the cookies (the state folder is root's alone). */
export function save(email, browser) {
    const kept = existsSync(sessions) ? JSON.parse(readFileSync(sessions, 'utf8')) : {};
    kept[email] = [...browser.root.cookies];
    writeFileSync(sessions, JSON.stringify(kept), { mode: 0o600 });
}

/** Confirms the second factor again. */
export async function stepUp(email, browser) {
    const answer = await browser.send('POST', '/api/v1/auth/step-up', { code: await world.code(email) });
    if (answer.status >= 300) throw new Error(`step-up ${answer.status}`);
}

/** Sends, waits out the limits, and answers status, code, JSON, time. */
export async function ask(browser, method, path, body, headers) {
    let refreshed = false;
    for (let attempt = 0; ; attempt++) {
        const started = performance.now();
        const response = await browser.once(method, path, typeof body === 'function' ? body() : body, headers);
        const bytes = Buffer.from(await response.arrayBuffer());
        const ms = Math.round(performance.now() - started);
        const wait = Number(response.headers.get('retry-after') ?? '0');
        const type = response.headers.get('content-type') ?? '';
        const text = /json|text|html|csv/.test(type) ? bytes.toString('utf8') : '';
        let json = null;
        try { json = JSON.parse(text); } catch { /* no JSON */ }
        if (response.status === 401 && !refreshed) {
            refreshed = true;
            try { await browser.refresh(); } catch { /* re-enter below */ }
            continue;
        }
        if ((response.status === 429 || (response.status === 503 && !/unavailable|low/.test(json?.code ?? ''))) && attempt < 20 && wait <= 300) {
            await sleep((wait || 5) * 1000 + 300);
            continue;
        }
        return { status: response.status, code: json?.code ?? null, json, text, bytes, ms, headers: response.headers, trace: json?.traceId };
    }
}

const file = name => `/out/${name}.log`;
let log = null;
/** Opens the probe's own log. */
export function open(name) { log = file(name); writeFileSync(log, ''); }
/** Prints and keeps a line. */
export function say(...parts) {
    // The owner's address (the only one outside the demo domain) never reaches an output.
    const line = parts.map(p => (typeof p === 'string' ? p : JSON.stringify(p))).join(' ')
        .replace(/[\w.+-]+@[\w-]+(?:\.[\w-]+)+/g, a => (/@(odc\.local|[\w.-]*example(\.\w+)?|[\w.-]*\.test)$/i.test(a) ? a : '[address]'));
    console.log(line);
    if (log) appendFileSync(log, line + '\n');
}

/** Remembers an object the stream created. */
export function made(kind, id, note = '') { appendFileSync('/state/created.txt', `${new Date().toISOString()} ${kind} ${id} ${note}\n`); }

export const short = (text, length = 160) => String(text ?? '').replace(/\s+/g, ' ').slice(0, length);
