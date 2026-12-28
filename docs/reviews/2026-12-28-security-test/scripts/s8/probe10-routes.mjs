// Block 1: routes & decisions. Create a controllable Approve-route doc, then abuse decisions.
import { makeWorld, docForm, pickType, authorUnits } from './s8lib.mjs';
const w = makeWorld();

const ids = {};
async function idOf(email) {
    if (ids[email]) return ids[email];
    const b = await w.as(email);
    const c = await b.in('ORG').refresh();
    ids[email] = c.user.id;
    return ids[email];
}

function show(tag, r) { console.log(`  [${tag}] status=${r.status} code=${r.code ?? ''} ${(r.detail??'').slice(0,80)}`); }
async function raw(there, method, path, body) {
    const r = await there.send(method, path, body);
    let code = null, detail = null;
    try { const j = JSON.parse(r.text); code = j.code; detail = j.detail ?? j.title; } catch {}
    return { status: r.status, code, detail, text: r.text };
}

try {
    const author = 'd.nesterenko@odc.local';
    const approver = 'a.fedorenko@odc.local';
    const stranger = 'i.hordiienko@odc.local';
    const [aId, sId] = [await idOf(approver), await idOf(stranger)];
    const authorB = (await w.as(author)).in('ORG');
    await authorB.refresh();
    const units = await authorUnits(authorB);
    const unit = (units.items ?? units)[0];
    const types = await pickType(authorB, t => !t.numberedAtRegistration);
    const type = types[0];
    console.log(`author unit=${unit?.id?.slice(0,8)} (${unit?.name}); type=${type?.id?.slice(0,8)} (${type?.name})`);

    // Create an Approve-only route: stage1 approver, submitted.
    const created = await authorB.json('POST', '/api/v1/documents', docForm({
        title: 's8 route-abuse ' + Date.now(), typeId: type.id, unitId: unit.id, submit: true,
        stages: [{ participants: [{ userId: aId, role: 'Approve' }] }],
    }));
    const docId = created.id ?? created;
    console.log('created doc', docId);

    // Read current submittedAt from the approver's awaiting list / card.
    const approverB = (await w.as(approver)).in('ORG');
    await approverB.refresh();
    const card = await approverB.get(`/api/v1/documents/${docId}`);
    const sub = card.submittedAt ?? card.sentAt;
    console.log('submittedAt=', sub, 'status=', card.status, 'awaitedRole=', card.awaitedRole);

    console.log('\n-- refusal cases (change nothing) --');
    show('wrong-role: acknowledge an Approve doc', await raw(approverB, 'POST', `/api/v1/documents/${docId}/acknowledgement`, { submittedAt: sub }));
    show('stale submittedAt (epoch)', await raw(approverB, 'POST', `/api/v1/documents/${docId}/approval`, { submittedAt: '1970-01-01T00:00:00Z', comment: null }));
    const strangerB = (await w.as(stranger)).in('ORG');
    await strangerB.refresh();
    show('non-participant approves', await raw(strangerB, 'POST', `/api/v1/documents/${docId}/approval`, { submittedAt: sub, comment: null }));
    const authorApprove = await raw(authorB, 'POST', `/api/v1/documents/${docId}/approval`, { submittedAt: sub, comment: null });
    show('author approves own doc', authorApprove);

    console.log('\n-- accept then replay --');
    show('legit approve', await raw(approverB, 'POST', `/api/v1/documents/${docId}/approval`, { submittedAt: sub, comment: 's8' }));
    show('replay approve', await raw(approverB, 'POST', `/api/v1/documents/${docId}/approval`, { submittedAt: sub, comment: 's8' }));
    show('decline after approve', await raw(approverB, 'POST', `/api/v1/documents/${docId}/approval-refusal`, { submittedAt: sub, reason: 's8' }));

    // Final state
    await approverB.refresh();
    const after = await approverB.get(`/api/v1/documents/${docId}`);
    console.log('\nfinal status=', after.status);
    console.log('S8DOC', docId);
} catch (e) {
    console.error('FAIL', e.message);
}
console.log('DONE');
