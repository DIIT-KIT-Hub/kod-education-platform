// S2b point 1 — second-factor lockout, live. Account i.hrytsenko (locked here; unlocked afterwards by the admin).
// (a) parallel wrong codes: the atomic hold lets at most ONE compare per pending token; (b) five sequential wrong codes
// lock on the 5th; (c) the right code is refused while locked (not compared); (d) a right PASSWORD while locked is
// counted by the guard but never compared by AccountLockout. No code value is printed.
import { makeWorld, pending, raw, codeFor, PW, sleep, Browser } from '/scripts/lib.mjs';

const world = makeWorld();
const EMAIL = 'i.hrytsenko@odc.local';
const wrong = real => String((Number(real) + 7) % 1000000).padStart(6, '0');

async function complete(b, code) {
    const r = await b.once('POST', '/api/v1/auth/login/two-factor', { code, rememberMe: false });
    const t = await r.text(); let j = null; try { j = JSON.parse(t); } catch {}
    return `${r.status}/${j?.code ?? (r.status === 204 ? 'OK' : '')}`;
}

// (a) One pending sign-in, 10 parallel wrong codes -> the atomic hold compares at most one.
const Pa = await pending(EMAIL);
const bad = wrong(await codeFor(world, EMAIL));
const par = await Promise.all(Array.from({ length: 10 }, () => complete(Pa, bad)));
const tally = {}; for (const r of par) tally[r] = (tally[r] ?? 0) + 1;
console.log('(a) 10 parallel wrong codes, one pending sign-in ->', JSON.stringify(tally), '(expect 1 compared, 9 sign_in_busy)');

// (b) Five SEQUENTIAL wrong codes on a fresh pending sign-in -> lock on the 5th. (One already counted in (a).)
const seq = [];
for (let i = 0; i < 6; i++) {
    const Pb = await pending(EMAIL);
    const code = wrong(await codeFor(world, EMAIL).catch(() => '000000'));
    seq.push(await complete(Pb, code));
    await sleep(400);
}
console.log('(b) sequential wrong codes (after (a)) ->', JSON.stringify(seq), '(expect …validation then locked_out)');

// (c) Right code while locked.
await sleep(600);
const P2 = await pending(EMAIL).catch(e => null);
if (P2) {
    const r = await complete(P2, await codeFor(world, EMAIL));
    console.log('(c) RIGHT code while locked ->', r, '(expect 403/locked_out; count must NOT rise)');
}

// (d) Right password while locked.
const L = new Browser('https://cabinet.test'); await L.refresh();
const pw = await raw(L, 'POST', '/api/v1/auth/login', { email: EMAIL, password: PW, rememberMe: false });
console.log('(d) RIGHT password while locked ->', `${pw.status}/${pw.code}`, '(expect generic 400 validation)');
console.log('done — read DB and /data/mail next');
