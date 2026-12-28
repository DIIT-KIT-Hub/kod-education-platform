// Delete everything this stream created: the two chats and the documents in state.made. Reports what remains.
import { launch, person, open, say, state, store } from './lib.mjs';
open('99-cleanup');
const browser = await launch();
const people = {};
async function who(name) { return people[name] ??= await person(browser, name); }
const left = [];
for (const m of [...state.made]) {
    const p = await who(m.who === 'v.boiko' ? 'v.boiko' : m.who === 't.koval' ? 't.koval' : 'm.koval');
    let res;
    if (m.kind === 'chat') res = await p.api.del(`/o/${m.org}/api/v1/chats/${m.id}`);
    else if (m.kind === 'document') res = await p.api.del(`/o/${m.org}/api/v1/documents/${m.id}`);
    else if (m.kind === 'news') res = await p.api.del(`/api/v1/news/${m.id}`);
    say('delete', m.kind, m.id, m.note || '', '→', res.status, res.code || '');
    if (res.status < 300 || res.status === 404) state.made = state.made.filter(x => x.id !== m.id);
    else left.push(`${m.kind} ${m.id} (${res.status} ${res.code})`);
}
store();
// Confirm the chats are gone.
const t = await who('t.koval');
for (const id of ['01a2ba53-acdc-7210-b53b-1b0568afc656', '01a2ba55-77ef-702e-85be-bd0706d995d5']) {
    const r = await t.api.get(`/o/ORG/api/v1/chats/${id}`); say('verify chat', id, '→', r.status, r.code || '');
}
say('REMAINING in made', state.made.length, left);
for (const k of Object.keys(people)) await people[k].keep();
await browser.close();
