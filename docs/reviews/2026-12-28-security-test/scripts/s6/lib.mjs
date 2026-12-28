// Shared by the probes of stream s6: sign-ins kept between runs (state folder, root only), patient requests, no secrets printed.
import { appendFileSync, existsSync, readFileSync, writeFileSync } from 'node:fs';
import { World } from '/tool/lib/world.mjs';
import { Browser, sleep } from '/tool/lib/client.mjs';
export { sleep, Browser };
export const site = 'https://cabinet.test';
export const world = new World({ url: site, state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
/** The identities of the stream by a short name. */
export const who = {
    admin: 'i.fedorenko@odc.local', head: 'director@odc.local', deputy: 'deputy@odc.local', headunit: 'head.fin@odc.local', dephu: 'a.kovalchuk@odc.local',
    clerk: 'clerk@odc.local', hr: 'hr@odc.local', external: 'external@odc.local', employee: 'press@odc.local',
    accountant: 'n.vakulenko@odc.local', archivist: 'n.vlasenko@odc.local', auditor: 'p.kostiuk@odc.local', lawyer: 'p.sydorenko@odc.local',
    individual: 's.demchenko@odc.local', fundhead: 'fund@odc.local',
};
const jar = '/state/cookies.json';
const load = () => (existsSync(jar) ? JSON.parse(readFileSync(jar, 'utf8')) : {});
export function save(email, browser) { const kept = load(); kept[email] = [...browser.root.cookies]; writeFileSync(jar, JSON.stringify(kept), { mode: 0o600 }); }
/** Signs in once and keeps the cookies for the next probe. */
export async function enter(email, fresh = false) {
    const kept = load()[email];
    if (kept && !fresh) {
        const browser = new Browser(site); browser.cookies = new Map(kept);
        try { const c = await browser.refresh(); if (c.user) { await (await browser.once('PUT', '/api/v1/auth/session/activity', {})).text(); save(email, browser); return browser; } } catch { /* anew */ }
    }
    if (fresh) world.sessions.delete(email);
    const browser = await world.as(email); save(email, browser); return browser;
}
export async function stepUp(email, browser) { const a = await browser.send('POST', '/api/v1/auth/step-up', { code: await world.code(email) }); if (a.status >= 300) throw new Error(`step-up ${a.status} ${a.text.slice(0, 200)}`); }
/** One answer, the limits waited out: status, code, JSON, text. */
export async function ask(browser, method, path, body, headers = {}) {
    for (let attempt = 0; ; attempt++) {
        let r;
        try { r = await browser.once(method, path, typeof body === 'function' ? body() : body, headers); } catch (e) { if (attempt < 3) { await sleep(2000); continue; } return { status: 0, code: `network:${e.cause?.code ?? e.message}`, json: null, text: '', headers: new Headers() }; }
        const bytes = Buffer.from(await r.arrayBuffer());
        const type = r.headers.get('content-type') ?? ''; const text = /json|text|html|csv/.test(type) ? bytes.toString('utf8') : '';
        let json = null; try { json = JSON.parse(text); } catch { /* none */ }
        const wait = Number(r.headers.get('retry-after') ?? '0');
        if ((r.status === 429 || (r.status === 503 && !/unavailable|low|off/.test(json?.code ?? ''))) && attempt < 20 && wait <= 300) { await sleep((wait || 5) * 1000 + 300); continue; }
        return { status: r.status, code: json?.code ?? null, json, text, size: bytes.length, type, headers: r.headers };
    }
}
export const read = name => JSON.parse(readFileSync(name, 'utf8'));
export const short = (t, n = 160) => String(t ?? '').replace(/\s+/g, ' ').slice(0, n);
export function say(...parts) {
    const line = parts.map(p => (typeof p === 'string' ? p : JSON.stringify(p))).join(' ').replace(/[\w.+-]+@[\w-]+(?:\.[\w-]+)+/g, a => (/@(odc\.local|[\w.-]*example(\.\w+)?|[\w.-]*\.test)$/i.test(a) ? a : '[address]'));
    console.log(line); appendFileSync('/out/log.txt', line + '\n');
}
export const made = (kind, id, note = '') => appendFileSync('/state/created.txt', `${new Date().toISOString()} ${kind} ${id} ${note}\n`);
