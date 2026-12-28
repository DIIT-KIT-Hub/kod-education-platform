// Shared by the probes of stream s7: sign-ins kept between runs (state folder, root only), requests that wait the limits
// out, normalized answers. No secret is printed.
import { appendFileSync, existsSync, readFileSync, writeFileSync } from 'node:fs';
import { World } from '/tool/lib/world.mjs';
import { Browser, sleep } from '/tool/lib/client.mjs';
export { sleep, Browser };
export const site = 'https://cabinet.test';
export const world = new World({ url: site, state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
export const mail = n => `${n}@odc.local`;
export const T = existsSync('/state/targets.json') ? JSON.parse(readFileSync('/state/targets.json', 'utf8')) : null;
/** The identifier of one of this stream's accounts. */
export const idOf = n => T.ORG.mine[n] ?? T.FUND.mine[n] ?? T.NORD.mine[n];
const jar = '/state/cookies.json';
const load = () => (existsSync(jar) ? JSON.parse(readFileSync(jar, 'utf8')) : {});
export function keep(name, browser) { const k = load(); k[name] = [...browser.root.cookies]; writeFileSync(jar, JSON.stringify(k), { mode: 0o600 }); }
/** Signs in once and keeps the cookies for the next probe. */
export async function enter(name, fresh = false) {
    const kept = load()[name];
    if (kept && !fresh) {
        const b = new Browser(site); b.cookies = new Map(kept);
        try { const c = await b.refresh(); if (c.user) { await (await b.once('PUT', '/api/v1/auth/session/activity', {})).text(); keep(name, b); b.name = name; return b; } } catch { /* anew */ }
    }
    if (fresh) world.sessions.delete(mail(name));
    const b = await world.as(mail(name)); keep(name, b); b.name = name; return b;
}
export async function stepUp(name, b) { const a = await b.root.send('POST', '/api/v1/auth/step-up', { code: await world.code(mail(name)) }); if (a.status >= 300) throw new Error(`step-up ${a.status}`); }
/** One answer, the limits waited out. */
export async function ask(b, method, path, body, headers = {}) {
    for (let n = 0; ; n++) {
        let r, bytes;
        const at = performance.now();
        try { r = await b.once(method, path, typeof body === 'function' ? body() : body, headers); bytes = Buffer.from(await r.arrayBuffer()); } catch (e) { if (n < 4) { await sleep(2000); continue; } return { status: 0, code: `network:${e.cause?.code ?? e.message}`, json: null, text: '', headers: new Headers() }; }
        const ms = performance.now() - at;
        const type = r.headers.get('content-type') ?? ''; const text = /json|text|html|csv/.test(type) ? bytes.toString('utf8') : '';
        let json = null; try { json = JSON.parse(text); } catch { /* none */ }
        const wait = Number(r.headers.get('retry-after') ?? '0');
        if ((r.status === 429 || r.status === 503) && n < 25 && wait <= 300) { await sleep((wait || 5) * 1000 + 300 + Math.random() * 500); continue; }
        return { status: r.status, code: json?.code ?? null, json, text, size: bytes.length, bytes, type, headers: r.headers, ms };
    }
}
/** What an answer says, without what differs between any two requests: identifiers, the trace, dates. */
export function norm(a) {
    const guid = /[0-9a-f]{8}-?[0-9a-f]{4}-?[0-9a-f]{4}-?[0-9a-f]{4}-?[0-9a-f]{12}/gi;
    let t = a.text;
    if (a.json && typeof a.json === 'object') { const { traceId, ...rest } = a.json; t = JSON.stringify(rest); }
    const h = [...a.headers].filter(([k]) => !/^(date|set-cookie|content-length|traceparent|x-request-id)$/.test(k)).map(([k, v]) => `${k}:${v}`).sort().join('|');
    return `${a.status} ${t.replace(guid, '#')} ${h.replace(guid, '#')}`;
}
export const cell = a => `${a.status}${a.code ? ':' + a.code : ''}`;
export const short = (t, n = 200) => String(t ?? '').replace(/CfDJ8[\w-]+/g, 'CfDJ…').replace(/odc_(pat|scim)_[\w-]+/g, 'odc_…').replace(/\s+/g, ' ').slice(0, n);
export function say(...parts) { const line = parts.map(p => (typeof p === 'string' ? p : JSON.stringify(p))).join(' '); console.log(line); appendFileSync('/out/log.txt', line + '\n'); }
/** A row of the results: what was tried, the answer, whether it held. */
export const rows = [];
export function row(part, what, answer, ok, note = '') { rows.push({ part, what, answer: typeof answer === 'string' ? answer : cell(answer), ok, ...(note ? { note } : {}) }); say(ok ? 'ok  ' : 'BAD ', part, '|', what, '→', typeof answer === 'string' ? answer : cell(answer), note, ok || typeof answer === 'string' ? '' : short(answer.json?.detail ?? answer.text, 240)); return ok; }
export function flush(name) { writeFileSync(`/out/${name}.json`, JSON.stringify(rows, null, 1)); say('=====', name, rows.length, 'rows,', rows.filter(r => !r.ok).length, 'not as expected'); }
export const made = (kind, org, id, note = '') => appendFileSync('/state/created.txt', `${kind}\t${org}\t${id}\t${note}\n`);
export const state = existsSync('/state/s7.json') ? JSON.parse(readFileSync('/state/s7.json', 'utf8')) : {};
export const store = () => writeFileSync('/state/s7.json', JSON.stringify(state, null, 1));
export async function pool(items, n, work) { let i = 0; await Promise.all(Array.from({ length: n }, async () => { while (i < items.length) { const k = i++; await work(items[k], k); } })); }
export async function until(check, seconds = 60, pause = 500) { const t = Date.now(); while (Date.now() - t < seconds * 1000) { if (await check()) return Date.now() - t; await sleep(pause); } return null; }
/** A form from plain fields; a list repeats the field, a `file` is [bytes, type, name]. */
export const form = fields => () => { const f = new FormData(); for (const [k, v] of fields) Array.isArray(v) ? f.append(k, new Blob([v[0]], { type: v[1] }), v[2]) : f.append(k, String(v)); return f; };
export const txt = (t = 'Текст перевірки ізоляції') => [t, 'text/plain', 'probe.txt'];
