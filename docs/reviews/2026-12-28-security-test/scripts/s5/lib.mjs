// What every suite of the stream shares: sign-ins kept between runs, requests with a bearer token alone, and the table of
// cases. Secrets (tokens of keys, connections and webhooks) stay in /state/secrets.json and never reach the output.
import { appendFileSync, existsSync, readFileSync, writeFileSync } from 'node:fs';
import { randomUUID } from 'node:crypto';
import { World } from '/tool/lib/world.mjs';
import { Browser, sleep } from '/tool/lib/client.mjs';

export { sleep, randomUUID };
export const site = 'https://cabinet.test';
export const people = {
    admin: 'engineer@odc.local',
    manager: 'l.lytvyn@odc.local',
    user: 'm.ponomarenko@odc.local',
    staff: 'm.romaniuk@odc.local',
    plain: 'n.stelmakh@odc.local',
    fund: 'k.kostiuk@odc.local',
    fund2: 'm.savchenko@odc.local',
    nord: 'n.petrenko@odc.local',
};

const read = (path, other) => existsSync(path) ? JSON.parse(readFileSync(path, 'utf8')) : other;
const write = (path, value) => writeFileSync(path, JSON.stringify(value), { mode: 0o600 });

export const world = new World({ url: site, state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
const sessions = read('/state/sessions.json', {});
export const secrets = read('/state/secrets.json', {});
export const keepSecrets = () => write('/state/secrets.json', secrets);

const open = new Map();
/** A signed-in browser of the person; the cookies of the last run are used while their sign-in stands. */
export async function as(email) {
    if (open.has(email)) {
        return open.get(email);
    }

    const saved = sessions[email];
    let browser = null;
    if (saved) {
        const former = new Browser(site);
        saved.forEach(([name, value]) => former.cookies.set(name, value));
        try {
            const context = await former.refresh();
            browser = context.user?.email === email ? former : null;
        } catch {
            browser = null;
        }
    }

    browser ??= await world.signIn(email);
    world.sessions.set(email, { browser: Promise.resolve(browser), since: Date.now() });
    open.set(email, browser);
    keepSessions();
    return browser;
}

export function keepSessions() {
    for (const [email, browser] of open) {
        sessions[email] = [...browser.cookies];
    }

    write('/state/sessions.json', sessions);
}

export function forget(email) {
    open.delete(email);
    delete sessions[email];
    write('/state/sessions.json', sessions);
}

/** The person confirms with the second factor once per run, when the cabinet asks for it. */
export async function confirmed(email, change) {
    await as(email);
    const answer = await world.withStepUp(email, change);
    keepSessions();
    return answer;
}

/** One request without cookies. Waits out a limit unless told not to. */
export async function raw(method, path, { token, headers = {}, body, patient = true, timeout = 60_000 } = {}) {
    const all = { ...headers };
    if (token) {
        all.Authorization = `Bearer ${token}`;
    }

    let payload = body;
    if (body !== undefined && body !== null && typeof body !== 'string' && !(body instanceof FormData) && !(body instanceof Uint8Array)) {
        payload = JSON.stringify(body);
        all['Content-Type'] ??= 'application/json';
    }

    for (let attempt = 0; ; attempt++) {
        const started = performance.now();
        const response = await fetch(site + path, { method, headers: all, body: payload, redirect: 'manual', signal: AbortSignal.timeout(timeout) });
        const text = await response.text();
        const took = performance.now() - started;
        const wait = Number(response.headers.get('retry-after') ?? '0');
        if (patient && (response.status === 429 || response.status === 503) && attempt < 8 && wait <= 90) {
            await sleep((wait || 5) * 1000 + 300);
            continue;
        }

        let json = null;
        try {
            json = JSON.parse(text);
        } catch {
            json = null;
        }

        return { status: response.status, text, json, headers: response.headers, took, code: json?.code ?? json?.scimType ?? null };
    }
}

/** The status and the code of a request of a signed-in browser, whatever it answers. */
export async function probe(browser, method, path, body, headers) {
    const { status, text, response } = await browser.send(method, path, body, headers);
    let json = null;
    try {
        json = JSON.parse(text);
    } catch {
        json = null;
    }

    return { status, text, json, code: json?.code ?? null, headers: response.headers };
}

export const mask = text => String(text)
    .replace(/odc_(pat|scim)_[A-Za-z0-9_-]+/g, 'odc_$1_****')
    .replace(/odc_whsec_[A-Za-z0-9_-]+/g, 'odc_whsec_****')
    .replace(/CfDJ8[A-Za-z0-9_-]+/g, 'CfDJ8****');

const counts = { ok: 0, other: 0 };
let suite = 'misc';
export function begin(name) {
    suite = name;
    writeFileSync(`/out/${suite}.jsonl`, '');
}

/** One line of the table: what was tried, what was expected and what came; ok is decided by the caller. */
export function note(id, what, expected, observed, ok) {
    counts[ok ? 'ok' : 'other']++;
    const row = { id, what, expected, observed: mask(observed).slice(0, 400), ok };
    appendFileSync(`/out/${suite}.jsonl`, JSON.stringify(row) + '\n');
    console.log(`${ok ? 'ok ' : '!! '} ${id} | ${what} | exp: ${expected} | got: ${row.observed}`);
}

/** The usual case: an answer compared with a status and, when named, a code. */
export function check(id, what, answer, status, code) {
    const wanted = [].concat(status);
    const ok = wanted.includes(answer.status) && (code === undefined || answer.code === code);
    const seen = `${answer.status}${answer.code ? ` ${answer.code}` : ''}${ok ? '' : ` ${answer.text?.slice(0, 220)}`}`;
    note(id, what, `${wanted.join('/')}${code ? ` ${code}` : ''}`, seen, ok);
    return ok;
}

export function end() {
    keepSessions();
    keepSecrets();
    console.log(`-- ${suite}: ${counts.ok} as expected, ${counts.other} otherwise`);
}

export const scimUser = 'urn:ietf:params:scim:schemas:core:2.0:User';
export const scimPatch = 'urn:ietf:params:scim:api:messages:2.0:PatchOp';
