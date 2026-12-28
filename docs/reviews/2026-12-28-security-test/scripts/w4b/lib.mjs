// Shared helpers for stream w4b: sign-ins (kept between runs), raw requests, and the demo world.
// Secrets (webhook/API/SCIM secrets) stay in /state/secrets-w4b.json and never reach the output.
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { randomUUID, createHmac } from 'node:crypto';
import { World } from '/tool/lib/world.mjs';
import { Browser, sleep } from '/tool/lib/client.mjs';

export { sleep, randomUUID, createHmac };
export const site = 'https://cabinet.test';

export const people = {
    admin: 'engineer@odc.local', // ORG system-admin (all permissions, incl. integrations)
    admin2: 'b.karpenko@odc.local', // ORG system-admin
    manager: 'l.lytvyn@odc.local', // ORG employee
    clerk: 'clerk@odc.local', // ORG records-clerk
    fund: 'k.kostiuk@odc.local', // FUND employee
    fundHead: 'fund@odc.local', // FUND head
    nord: 'n.petrenko@odc.local', // NORD employee
};

const read = (path, other) => (existsSync(path) ? JSON.parse(readFileSync(path, 'utf8')) : other);
const write = (path, value) => writeFileSync(path, JSON.stringify(value), { mode: 0o600 });

export const world = new World({ url: site, state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
const sessions = read('/state/sessions-w4b.json', {});
export const secrets = read('/state/secrets-w4b.json', {});
export const keepSecrets = () => write('/state/secrets-w4b.json', secrets);

const open = new Map();
/** A signed-in browser of the person; reuses cookies of the last run while the sign-in stands. */
export async function as(email) {
    if (open.has(email)) return open.get(email);
    const saved = sessions[email];
    let browser = null;
    if (saved) {
        const former = new Browser(site);
        saved.forEach(([name, value]) => former.cookies.set(name, value));
        try {
            const ctx = await former.refresh();
            browser = ctx.user?.email === email ? former : null;
        } catch {
            browser = null;
        }
    }
    if (!browser) browser = await world.as(email);
    sessions[email] = [...browser.cookies.entries()];
    write('/state/sessions-w4b.json', sessions);
    open.set(email, browser);
    return browser;
}

/** Sends a request once and reads status/text/code without the retry loop (for things that must fail). */
export async function probe(scoped, method, path, body, headers = {}) {
    const response = await scoped.once(method, path, body, headers);
    const ct = response.headers.get('content-type') ?? '';
    const text = /avif|octet-stream|pdf|zip|image\//.test(ct) ? '' : await response.text();
    let json = null;
    try { json = JSON.parse(text); } catch { json = null; }
    return { status: response.status, text, json, code: json?.code ?? json?.scimType ?? null, headers: response.headers };
}

/** Pretty one-line result. */
export function line(label, obj) {
    console.log(label.padEnd(44), typeof obj === 'string' ? obj : JSON.stringify(obj));
}
