// Documents, chats and the live channel for the staged cases of stream s7.
import { ask, form, txt, made, say, short, T, idOf, sleep } from './lib.mjs';
export const Order = 'd0c70000-0000-7000-8000-000000000001', Memo = 'd0c70000-0000-7000-8000-000000000003';
/** Creates a document of `org`; stages: [[ [userId, role], ... ], ...]. */
export async function doc(b, org, { title, stages = [], submit = false, tags = [], text = 'Перша версія файла', unit, extra = [] }) {
    const u = unit ?? (await ask(b, 'GET', `/o/${org}/api/v1/documents/author-units`)).json?.[0]?.id;
    const f = [['title', title], ['typeId', Memo], ['organizationUnitId', u], ...tags.map((t, i) => [`tags[${i}]`, t])];
    stages.forEach((s, i) => s.forEach(([id, role], k) => f.push([`stages[${i}].participants[${k}].userId`, id], [`stages[${i}].participants[${k}].role`, role])));
    f.push(['submit', submit], ...extra, ['file', txt(text + ' ' + crypto.randomUUID())]);
    const r = await ask(b, 'POST', `/o/${org}/api/v1/documents`, form(f));
    const id = typeof r.json === 'string' ? r.json : r.json?.id;
    if (id) made('document', org, id, title); else say('document not created', r.status, r.code, short(r.text, 400));
    return { id, r, unit: u };
}
/** Changes a document as its form would (every field given again). */
export async function edit(b, org, id, { title, stages, tags = [], submit = false, text, unit }) {
    const m = (await ask(b, 'GET', `/o/${org}/api/v1/documents/${id}/edit`)).json;
    const f = [['revision', m.revision ?? m.document?.revision ?? 0], ['title', title], ['typeId', Memo], ['organizationUnitId', unit], ...tags.map((t, i) => [`tags[${i}]`, t])];
    stages.forEach((s, i) => s.forEach(([u, role], k) => f.push([`stages[${i}].participants[${k}].userId`, u], [`stages[${i}].participants[${k}].role`, role])));
    f.push(['submit', submit]); if (text) f.push(['file', txt(text)]);
    return ask(b, 'PUT', `/o/${org}/api/v1/documents/${id}`, form(f));
}
export const rev = async (b, org, id) => { const j = (await ask(b, 'GET', `/o/${org}/api/v1/documents/${id}`)).json; const e = (await ask(b, 'GET', `/o/${org}/api/v1/documents/${id}/edit`)).json; return j?.revision ?? j?.actions?.revision ?? e?.revision; };
export const send = async (b, org, id) => ask(b, 'PUT', `/o/${org}/api/v1/documents/${id}/status`, { status: 'InSigning', revision: await rev(b, org, id) });
export const withdraw = (b, org, id) => ask(b, 'PUT', `/o/${org}/api/v1/documents/${id}/status`, { status: 'Draft' });
export const message = (b, org, chat, body, files = []) => ask(b, 'POST', `/o/${org}/api/v1/chats/${chat}/messages`, form([['clientId', crypto.randomUUID()], ['body', `<p>${body}</p>`], ...files.map(x => ['files', x])]));
export const PNG = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAABAAAAAQCAIAAACQkWg2AAAAF0lEQVR4nGP4z8BAEiJN9aiGUQ1DSgMA8Yb/AXK3XWkAAAAASUVORK5CYII=', 'base64');
/** A live connection over long polling (after docker/smoke/lib.mjs). */
export class Live {
    constructor(b, org) { this.b = b; this.p = org ? `/o/${org}` : ''; this.got = []; }
    async start() {
        const n = await ask(this.b, 'POST', `${this.p}/api/v1/live/negotiate?negotiateVersion=1`, '');
        this.status = n.status; this.code = n.code; if (n.status !== 200) return this;
        this.url = `${this.p}/api/v1/live?id=${encodeURIComponent(n.json.connectionToken)}`;
        const first = this.b.once('GET', this.url); const h = await this.b.once('POST', this.url, '{"protocol":"json","version":1}\u001e'); await h.arrayBuffer();
        this.open = true; this.loop = this.read(first); return this;
    }
    async read(p) { while (this.open) { let r, t; try { r = await p; t = await r.text(); } catch { this.closed = 'network'; this.open = false; break; } if (r.status !== 200) { this.closed = r.status; this.open = false; break; }
        for (const x of t.split('\u001e').filter(Boolean)) { const m = JSON.parse(x); if (m.type === 1) this.got.push({ target: m.target, args: JSON.stringify(m.arguments), at: Date.now() }); else if (m.type === 7) { this.closed = 'closed by the server'; this.open = false; } }
        if (this.open) p = this.b.once('GET', this.url); } }
    invoke(target, ...args) { return this.b.once('POST', this.url, JSON.stringify({ type: 1, target, arguments: args }) + '\u001e').then(async r => { await r.arrayBuffer(); return r.status; }); }
    seen(word, since = 0) { return this.got.filter(m => m.at >= since && (m.args.includes(word) || m.target === word)).length; }
    async stop() { this.open = false; if (this.url) await this.b.once('DELETE', this.url).then(r => r.arrayBuffer()).catch(() => {}); }
}
export { sleep, T, idOf };
