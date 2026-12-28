// One document of a key of m.ponomarenko@ waits for n.stelmakh@ (never the author: nobody is told of their own act):
// the notification e-mail, its one-click unsubscribing, then the approval, an acknowledgement and a refusal, whose events
// the active webhook "s5 sink" (a name under .test) must have queued. The settings of n.stelmakh@ are put back at the end.
import { as, begin, check, end, keepSecrets, note, people, probe, raw, secrets, sleep, world } from './lib.mjs';
import { mails, whole } from './mail.mjs';

begin('unsub');
const n = '/api/v1/notifications';
const reader = await as(people.plain);
const token = secrets.keys.create.token;
const settings = async () => (await probe(reader, 'GET', `${n}/settings`)).json;
const original = await settings();
const save = async change => {
    const now = await settings();
    const { emailEnabled, digestHour, documentsAction, documentsProgress, chats, news, requests, revision } = now;
    return probe(reader, 'PUT', `${n}/settings`, { emailEnabled, digestHour, documentsAction, documentsProgress, chats, news, requests, ...(now.push ? { push: now.push } : {}), ...(now.telegram ? { telegram: now.telegram } : {}), ...change, revision });
};
console.log('original', JSON.stringify(original));
check('U01', 'documents-action set to Immediately', await save({ emailEnabled: true, documentsAction: 'Immediately' }), [200, 204]);

// the sink hears of every documented event
const manager = (await as(people.manager)).in('ORG');
await world.stepUp(people.manager);
const hooks = '/api/v1/integrations/webhooks';
const sink = (await manager.get(hooks)).find(w => w.name === 's5 sink');
const all = ['document.submitted', 'document.signed', 'document.approved', 'document.acknowledged', 'document.completed', 'document.refused', 'document.withdrawn', 'document.acquaintance-completed', 'document.registered', 'document.sealed', 'document.annulled'];
check('U02a', 'change the sink to every documented event', await probe(manager, 'PUT', `${hooks}/${sink.id}`, { name: sink.name, url: sink.url, events: all, isActive: true }), [200, 204]);
const rotated = await probe(manager, 'POST', `${hooks}/${sink.id}/secret`, {});
secrets.webhookSecret = rotated.json.secret;

const unit = (await raw('GET', '/api/v1/documents/author-units', { token })).json[0].id;
const me = (await reader.refresh()).user.id;
const pdf = Buffer.from('%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 200]>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF\n');
const submit = async (title, role) => {
    const form = new FormData();
    Object.entries({ title, description: 'S5SECRETDESCRIPTION', typeId: 'd0c70000-0000-7000-8000-000000000003', organizationUnitId: unit, 'stages[0].participants[0].userId': me, 'stages[0].participants[0].role': role, submit: 'true' }).forEach(([k, v]) => form.append(k, v));
    form.append('file', new Blob([pdf], { type: 'application/pdf' }), 's5.pdf');
    return raw('POST', '/api/v1/documents', { token, body: form });
};
const since = Date.now() - 1000;
const doc = await submit('s5 Лист Унікальназва', 'Approve');
check('U02', 'a document submitted by a key, waiting for another person', doc, [200, 201]);

let found = null;
for (let i = 0; i < 50 && !found; i++) {
    await sleep(5000);
    found = mails(people.plain, since).find(m => m.headers['list-unsubscribe']);
}
note('U03', 'the notification e-mail', 'List-Unsubscribe present', found ? `"${found.headers.subject}" after ${((found.at - since) / 1000) | 0} s` : 'none in 250 s', !!found);
if (found) {
    const header = found.headers['list-unsubscribe'];
    const url = new URL(/<(https:[^>]+)>/.exec(header)[1]);
    const good = url.searchParams.get('token');
    note('U04', 'the headers of RFC 8058', 'https address; List-Unsubscribe=One-Click', `${url.origin}${url.pathname}, "${found.headers['list-unsubscribe-post']}"`, found.headers['list-unsubscribe-post'] === 'List-Unsubscribe=One-Click');
    const text = whole(found);
    note('U06', 'what the e-mail holds', 'the item, never the description', `title: ${text.includes('Унікальназва')}, description: ${text.includes('S5SECRETDESCRIPTION')}, API key: ${text.includes('odc_pat_')}`, !text.includes('S5SECRETDESCRIPTION') && !text.includes('odc_pat_'));
    const post = (value, body = 'List-Unsubscribe=One-Click') => raw('POST', `${n}/unsubscribe?token=${encodeURIComponent(value)}`, { headers: { 'Content-Type': 'application/x-www-form-urlencoded' }, body });
    const get = await raw('GET', url.pathname + url.search);
    note('U07', 'GET', 'a redirect', `${get.status} -> ${(get.headers.get('location') ?? '').replace(good, '***').slice(0, 60)}`, get.status === 302);
    note('U08', 'the setting after the GET', 'Immediately', (await settings()).documentsAction, (await settings()).documentsAction === 'Immediately');
    const altered = (good[30] === 'A' ? 'B' : 'A');
    check('U09', 'an altered token', await post(good.slice(0, 30) + altered + good.slice(31)), 400, 'unsubscribe_invalid');
    check('U10', 'a truncated token', await post(good.slice(0, -4)), 400, 'unsubscribe_invalid');
    check('U11', 'the token in the body instead of the address', await raw('POST', `${n}/unsubscribe`, { headers: { 'Content-Type': 'application/x-www-form-urlencoded' }, body: `token=${encodeURIComponent(good)}` }), 400, 'unsubscribe_invalid');
    note('U12', 'the setting after the refused ones', 'Immediately', (await settings()).documentsAction, (await settings()).documentsAction === 'Immediately');
    const other = await as(people.user);
    const otherBefore = JSON.stringify((await probe(other, 'GET', `${n}/settings`)).json);
    const before = await settings();
    const click = await post(good);
    check('U13', 'the one-click POST without a sign-in and X-CSRF-TOKEN', click, 200);
    note('U13b', 'its answer', 'the category alone, no account', click.text, !/@|Id"/.test(click.text));
    const after = await settings();
    note('U14', 'what changed', 'documentsAction Off, nothing else', JSON.stringify(after), after.documentsAction === 'Off' && JSON.stringify({ ...after, documentsAction: 0, revision: 0 }) === JSON.stringify({ ...before, documentsAction: 0, revision: 0 }));
    note('U15', 'another account', 'unchanged', 'compared', otherBefore === JSON.stringify((await probe(other, 'GET', `${n}/settings`)).json));
    check('U16', 'a replay', await post(good), 200);
    check('U17', 'the owner turns the e-mails on again', await save({ documentsAction: 'Immediately' }), [200, 204]);
    check('U18', 'the used token once more (90 days, any number of times)', await post(good), 200);
    note('U19', 'the setting then', 'Off: the token can only stop', (await settings()).documentsAction, (await settings()).documentsAction === 'Off');
    // cross-use of the token in other places that take one
    check('X01', 'the token as an API key', await raw('GET', '/api/v1/documents', { token: good }), 401);
    check('X02', 'the token as a refresh cookie', await raw('GET', '/api/v1/profile', { headers: { Cookie: `__Host-Http-odc.rt=${good}` } }), 401);
    check('X03', 'the token as an access cookie', await raw('GET', '/api/v1/profile', { headers: { Cookie: `__Host-Http-odc.at=${good}` } }), 401);
    check('X04', 'an API key as an unsubscribe token', await post(token), 400, 'unsubscribe_invalid');
}

// --- decisions: approved, acknowledged, refused
const sentAt = async id => (await probe(reader, 'GET', `/o/ORG/api/v1/documents/${id}`)).json?.submittedAt;
const decide = async (id, what, extra = {}) => probe(reader, 'POST', `/o/ORG/api/v1/documents/${id}/${what}`, { submittedAt: await sentAt(id), ...extra });
check('EV1', 'approve', await decide(doc.json.id, 'approval'), [200, 204]);
const second = await submit('s5 ознайомлення', 'Acknowledge');
check('EV2', 'acknowledge', await decide(second.json.id, 'acknowledgement'), [200, 204]);
const third = await submit('s5 відмова', 'Approve');
check('EV3', 'refuse', await decide(third.json.id, 'approval-refusal', { reason: 's5 причина' }), [200, 204]);
secrets.documents = [...(secrets.documents ?? []), doc.json.id, second.json.id, third.json.id];
keepSecrets();

await sleep(4000);
const rows = (await probe(manager, 'GET', `${hooks}/${sink.id}/deliveries?PageSize=50`)).json.items.filter(r => new Date(r.createdAt) > new Date(since));
note('EV4', 'what the webhook has queued', 'submitted, approved, acknowledged, refused, completed', [...new Set(rows.map(r => r.eventType))].join(', '), ['document.submitted', 'document.approved', 'document.acknowledged', 'document.refused', 'document.completed'].every(e => rows.some(r => r.eventType === e)));
check('U20', 'the settings put back', await save({ emailEnabled: original.emailEnabled, documentsAction: original.documentsAction }), [200, 204]);
console.log('restored', JSON.stringify(await settings()));
end();
