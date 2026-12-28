// s1 — sign-in enumeration & throttle probes. Only WRONG passwords (never a real sign-in, no session created).
// Compares the answer and timing for account states a stranger might try to tell apart, and observes the backoff.
const SITE = 'https://cabinet.test';
const sleep = ms => new Promise(r => setTimeout(r, ms));
const WRONG = 'Definitely-Wrong-Password-999999';

/** Bootstrap an anonymous session: af cookie + antiforgery token, reused for all logins. */
async function session() {
    const jar = new Map();
    const r = await fetch(SITE + '/api/v1/auth/context', { redirect: 'manual' });
    for (const line of r.headers.getSetCookie?.() ?? []) { const [p] = line.split(';'); const i = p.indexOf('='); jar.set(p.slice(0, i).trim(), p.slice(i + 1)); }
    const token = (await r.json()).antiforgeryToken;
    return { jar, token };
}
let S = null;
async function login(email, password = WRONG) {
    S ??= await session();
    const t0 = process.hrtime.bigint();
    const r = await fetch(SITE + '/api/v1/auth/login', {
        method: 'POST', redirect: 'manual',
        headers: {
            'Content-Type': 'application/json', 'X-CSRF-TOKEN': S.token,
            Cookie: [...S.jar].map(([k, v]) => `${k}=${v}`).join('; '), Origin: SITE,
        },
        body: JSON.stringify({ email, password, rememberMe: false }),
    });
    const text = await r.text();
    const ms = Number(process.hrtime.bigint() - t0) / 1e6;
    let code = ''; try { const j = JSON.parse(text); code = j.code ?? j.detail ?? ''; } catch { /* */ }
    return { status: r.status, code, ms, len: text.length, retry: r.headers.get('retry-after'), body: text.slice(0, 130) };
}
const median = a => [...a].sort((x, y) => x - y)[Math.floor(a.length / 2)];

// Account states (addresses from the demo set given to S1 as victims + known states).
const KNOWN_ACTIVE = 'a.fedorenko@odc.local';
const KNOWN_ACTIVE2 = 'a.iurchenko@odc.local';
const AWAITS = 'h.didenko@odc.local';     // awaits activation
const BLOCKED = 'h.romanenko@odc.local';  // blocked
const unknown = () => `nobody-${Math.random().toString(36).slice(2, 10)}@odc.local`;

async function identity() {
    console.log('==== RESPONSE IDENTITY (one wrong password each; interleaved) ====');
    const targets = { unknown: unknown, knownActive: () => KNOWN_ACTIVE, awaits: () => AWAITS, blocked: () => BLOCKED, unknownBadDomain: () => `x@${Math.random().toString(36).slice(2)}.invalid` };
    for (const [name, addr] of Object.entries(targets)) {
        const r = await login(addr());
        console.log(`${name.padEnd(16)} -> ${r.status} len=${r.len} retry=${r.retry} body=${r.body.replace(/\n/g, ' ')}`);
        await sleep(1500);
    }
}

async function timing() {
    console.log('\n==== TIMING MEDIANS (ms) — unknown (fresh each) vs known-active; interleaved, N=6 ====');
    const uk = [], kn = [];
    for (let i = 0; i < 6; i++) {
        const u = await login(unknown()); if (u.status === 400) uk.push(u.ms);
        await sleep(400);
        const k = await login(KNOWN_ACTIVE2); if (k.status === 400) kn.push(k.ms);
        await sleep(400);
        if (uk.at(-1) === undefined || kn.at(-1) === undefined) break;
    }
    console.log(`unknown  n=${uk.length} median=${median(uk)?.toFixed(1)} all=[${uk.map(x => x.toFixed(0))}]`);
    console.log(`known    n=${kn.length} median=${median(kn)?.toFixed(1)} all=[${kn.map(x => x.toFixed(0))}]`);
    console.log('(both should be ~equal because the handler hashes a dummy password for unknown accounts)');
}

async function backoff() {
    console.log('\n==== BACKOFF on ONE throwaway unknown address (FreeFailures then sign_in_delayed) ====');
    const addr = unknown();
    for (let i = 1; i <= 9; i++) {
        const r = await login(addr);
        console.log(`attempt ${i}: ${r.status} ${r.code} retry=${r.retry} ms=${r.ms.toFixed(0)}`);
        if (r.status === 429) { if (i > 7) break; }
        await sleep(300);
    }
}

async function race() {
    console.log('\n==== PARALLEL RACE: 20 simultaneous wrong-password on one fresh unknown address ====');
    const addr = unknown();
    const res = await Promise.all(Array.from({ length: 20 }, () => login(addr)));
    const by = {};
    for (const r of res) { const k = `${r.status}/${r.code || ''}`; by[k] = (by[k] || 0) + 1; }
    console.log('status/code counts:', JSON.stringify(by));
    console.log('(503 server_busy = PasswordLane cap; 429 sign_in_delayed = throttle; 400 = counted+hashed)');
}

const which = process.argv[2] ?? 'all';
if (which === 'all' || which === 'identity') await identity();
if (which === 'all' || which === 'timing') await timing();
if (which === 'all' || which === 'backoff') await backoff();
if (which === 'all' || which === 'race') await race();
