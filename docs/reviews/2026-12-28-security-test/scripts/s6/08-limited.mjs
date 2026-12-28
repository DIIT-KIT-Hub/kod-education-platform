// Re-probe, slowly, the cells the matrix left `limited` (429 from the integrations/maintenance rate limiters when every
// identity hit the same few addresses at once). One identity at a time, a pause between, so the gate's own answer shows.
import { writeFileSync } from 'node:fs';
import { randomUUID } from 'node:crypto';
import { enter, who, ask, say, read, sleep } from './lib.mjs';
const m = read('/out/matrix2.json');
const none = randomUUID();
const limited = new Set();
for (const [key, c] of Object.entries(m.cells)) for (const a of Object.values(c.answers)) for (const v of Object.values(a)) if (v.verdict === 'limited') limited.add(key);
say('limited addresses', [...limited]);
const permissions = m.permissions;
function judge(cell, name, status, code) {
    if (status === 429 || status === 503 || status === 0) return 'limited';
    const passed = status !== 401 && !(status === 403 && code !== 'step_up_required');
    const granted = cell.required.every(g => g.some(x => permissions[name].includes(x)));
    if (passed === granted) return 'ok';
    if (granted && status === 403 && code !== 'permission_required') return 'handler rule';
    return passed ? 'MISMATCH reached' : 'MISMATCH refused';
}
// admin reaches them (authorized), employee must not (integrations/maintenance) or reaches own (telegram/email)
for (const name of ['admin', 'employee']) {
    const there = (await enter(who[name])).in('ORG');
    for (const key of limited) {
        const [method, p] = key.split(' ');
        const c = m.cells[key];
        for (const kind of (p.includes('{') ? ['gate', 'handler'] : ['gate'])) {
            const path = '/api/v1' + p.replace(/\{[^}]+\}/g, none);
            const r = await ask(there, method, path, kind === 'gate' ? undefined : {}, kind === 'gate' ? { 'X-CSRF-TOKEN': '' } : {});
            c.answers[name][kind] = { status: r.status, code: r.code, verdict: judge(c, name, r.status, r.code) };
            say(name, kind, key, r.status, r.code ?? '', c.answers[name][kind].verdict);
            await sleep(1500);
        }
    }
}
writeFileSync('/out/matrix2.json', JSON.stringify(m, null, 1));
