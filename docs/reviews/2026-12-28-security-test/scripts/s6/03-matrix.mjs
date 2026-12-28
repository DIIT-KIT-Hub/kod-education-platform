// Every identity against every address of inventory.json, judged against the permissions the cabinet itself says the identity holds in ORG.
//  read     GET with a real identifier of the right kind
//  gate     a change WITHOUT the antiforgery token: authorization answers first (401/403), else the binding or the antiforgery
//           filter refuses (400/415), so no handler ever runs and nothing can change, whatever the address does
//  handler  a change on an identifier that does not exist, with the token and the body {}: what the pipeline behind the gate says
import { writeFileSync } from 'node:fs';
import { randomUUID } from 'node:crypto';
import { Browser, ask, enter, read, say, site, who, world } from './lib.mjs';
const inventory = read('/scripts/inventory.json').items;
const a = read('/state/ids1.json'), b = read('/state/ids2.json');
const none = randomUUID();
/** Real identifiers by the beginning of the address. */
function real(path) {
    const rules = [
        [/^\/chats\/.*attachments/, { id: a.chat.chat, attachmentId: a.chat.id }], [/^\/chats/, { id: a.chat.chat }], [/^\/media/, { id: b.media }],
        [/^\/news\/\{articleId.*comments/, { articleId: b.newscomment.article, commentId: b.newscomment.id }], [/^\/news/, { id: b.news.id, articleId: b.news.id, slug: b.news.slug }],
        [/^\/tickets/, { id: b.ticket.ticket, attachmentId: b.ticket.id }],
        [/^\/documents.*entries\/\{/, { id: a.entry.doc, roundId: a.entry.round, entryId: a.entry.id }], [/^\/documents.*acquaintance/, { id: a.round.doc, roundId: a.round.id }], [/^\/documents.*contract/, { id: a.contractdoc }], [/^\/documents/, { id: a.documents }],
        [/^\/appeals/, { id: a.appeals }], [/^\/case-files/, { id: a.cases }], [/^\/counterparties/, { id: a.counterparties }], [/^\/registration-journals/, { id: a.journals }], [/^\/resolutions/, { id: a.resolutions }],
        [/^\/document-packs/, { id: 'hr' }], [/^\/document-templates/, { id: a.templates }], [/^\/signing\/tax-number-evidence/, { userId: b.user }], [/^\/members/, { memberId: a.absent }], [/^\/integrations\/webhooks/, { id: a.webhooks }],
        [/^\/notifications/, { id: a.notifications }], [/^\/organizations/, { code: 'FUND' }], [/^\/roles/, { id: b.role }], [/^\/organization-units/, { id: a.units }], [/^\/unit-types/, { id: b.unittype }], [/^\/users/, { id: b.user }], [/^\/verification/, { code: 'ORG-0000' }],
    ];
    return rules.find(([r]) => r.test(path))?.[1] ?? {};
}
const fill = (path, ids) => path.replace(/\{(\w+)(:[^}]+)?\}/g, (_, n) => ids[n] ?? (n === 'kind' ? 'Like' : n === 'provider' ? 'none' : n === 'name' ? 'User' : none));
const people = Object.entries(who).map(([name, email]) => ({ name, email }));
people.push({ name: 'anon' }, { name: 'ended' });
const cells = {}; const permissions = {};
const jobs = [];
// usage: 03-matrix.mjs [names…]  with names: only these identities, only the cells without a judged answer yet, into the existing file
const names = process.argv.slice(2); const before = names.length ? read('/out/matrix2.json') : null;
if (before) { Object.assign(permissions, before.permissions); people.splice(0, people.length, ...people.filter(p => names.includes(p.name))); }
for (const i of inventory) {
    const p = i.path.replace('/api/v1', ''); const kinds = i.method === 'GET' ? ['read'] : i.withoutAntiforgery ? [] : ['gate'];
    if (i.method !== 'GET' && p.includes('{') && !/^\/(profile|notifications|auth|scim|external)/.test(p)) kinds.push('handler');
    cells[`${i.method} ${p}`] = { module: i.module, group: i.group, required: i.required, stepUp: i.stepUp, anonymous: i.anonymous, other: i.invited || /^\/(scim|mcp)/.test(p), answers: before?.cells[`${i.method} ${p}`]?.answers ?? {} };
    for (const kind of kinds) jobs.push({ i, p, key: `${i.method} ${p}`, kind });
}
function judge(cell, name, kind, status, code) {
    if (status === 429 || status === 503 || status === 0) return 'limited';
    const passed = status !== 401 && !(status === 403 && code !== 'step_up_required');
    if (cell.anonymous) return status === 403 && code === 'permission_required' ? 'MISMATCH refused' : 'ok';
    if (name === 'anon' || name === 'ended' || cell.other) return passed ? 'MISMATCH reached' : 'ok';
    const granted = cell.required.every(g => g.some(x => permissions[name].includes(x)));
    if (passed === granted) return 'ok';
    // behind the gate the handler may still refuse by its own rule: another code tells it apart
    if (granted && status === 403 && code !== 'permission_required') return 'handler rule';
    return passed ? 'MISMATCH reached' : 'MISMATCH refused';
}
async function run({ name, email }) {
    let browser, jar = null;
    if (name === 'anon') { browser = new Browser(site); await browser.refresh(); }
    else if (name === 'ended') { // a session of an account of the stream, copied and then signed out
        browser = await enter(who.external, true); jar = new Map(browser.cookies); const token = browser.token; const out = await ask(browser, 'POST', '/api/v1/auth/logout', {}); say('ended session: signed out', out.status);
        browser = new Browser(site); browser.token = token;
    } else browser = await enter(email, names.length > 0);
    const there = browser.in('ORG');
    if (email) permissions[name] = (await ask(there, 'GET', '/api/v1/auth/context')).json.user.permissions;
    let n = 0;
    for (const { i, p, key, kind } of jobs) {
        const known = cells[key].answers[name]?.[kind]; if (known && known.verdict !== 'limited') continue;
        if (jar) browser.cookies = new Map(jar);
        const path = (i.path.startsWith('/api/v1') ? '/api/v1' : '') + fill(p, kind === 'read' ? real(p) : {});
        const body = i.method === 'GET' || (i.form && kind === 'gate') ? undefined : {};
        const r = await ask(there, i.method, path, body, kind === 'gate' ? { 'X-CSRF-TOKEN': '' } : {});
        cells[key].answers[name] = { ...cells[key].answers[name], [kind]: { status: r.status, code: r.code, verdict: judge(cells[key], name, kind, r.status, r.code), items: r.json?.items?.length } };
        if (++n % 150 === 0 && email) await ask(browser, 'PUT', '/api/v1/auth/session/activity', {});
    }
    say(name, 'done', n);
}
// the ended session first (its access token must still be young), then the rest a few at once
if (people.at(-1)?.name === 'ended') await run(people.pop());
await Promise.all(Array.from({ length: 5 }, async () => { for (let p; (p = people.shift());) try { await run(p); } catch (e) { say(p.name, 'FAILED', e.stack.slice(0, 400)); } writeFileSync('/out/matrix2.json', JSON.stringify({ permissions, cells }, null, 1)); }));
const tally = {};
for (const [key, c] of Object.entries(cells)) for (const [name, k] of Object.entries(c.answers)) for (const [kind, v] of Object.entries(k)) { tally[v.verdict] = (tally[v.verdict] ?? 0) + 1; if (v.verdict !== 'ok') say(v.verdict, '|', key, '|', name, kind, v.status, v.code ?? ''); }
say('cells', tally);
