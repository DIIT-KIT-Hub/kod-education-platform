// Clear the anon/ended cells the limiter left: a FRESH ended session (sign in, logout, reuse the access token at once)
// and an anonymous client, over the rate-limited addresses, slowly. Both must get 401 unauthenticated.
import { writeFileSync } from 'node:fs';
import { randomUUID } from 'node:crypto';
import { Browser, enter, who, ask, say, read, sleep, site } from './lib.mjs';
const m = read('/out/matrix2.json'); const none = randomUUID();
const limited = [...new Set(Object.entries(m.cells).filter(([k, c]) => Object.values(c.answers).some(a => Object.values(a).some(v => v.verdict === 'limited'))).map(([k]) => k))];
// fresh ended session on the external account
const live = await enter(who.external, true); const token = live.token; const jar = new Map(live.root.cookies);
await ask(live, 'POST', '/api/v1/auth/logout', {}); say('ended session prepared (logged out)');
const ended = new Browser(site); ended.token = token;
const anon = new Browser(site); try { await anon.refresh(); } catch {}
for (const [name, b, restore] of [['ended', ended, () => { ended.cookies = new Map(jar); }], ['anon', anon, () => {}]]) {
    for (const key of limited) {
        const [method, p] = key.split(' '); const c = m.cells[key];
        for (const kind of (p.includes('{') ? ['gate', 'handler'] : ['gate'])) {
            if (c.answers[name]?.[kind]?.verdict !== 'limited') continue;
            restore();
            const r = await ask(b, method, '/api/v1' + p.replace(/\{[^}]+\}/g, none), kind === 'gate' ? undefined : {}, kind === 'gate' ? { 'X-CSRF-TOKEN': '' } : {});
            const verdict = (r.status === 429 || r.status === 503) ? 'limited' : (r.status === 401 ? 'ok' : 'MISMATCH reached');
            c.answers[name][kind] = { status: r.status, code: r.code, verdict };
            say(name, kind, key, r.status, r.code ?? '', verdict);
            await sleep(1200);
        }
    }
}
writeFileSync('/out/matrix2.json', JSON.stringify(m, null, 1));
