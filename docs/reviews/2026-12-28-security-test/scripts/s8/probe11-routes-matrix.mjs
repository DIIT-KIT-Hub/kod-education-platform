// Block 1b: status matrix, route validation, edit-while-sent, stale revision, decision race.
import { makeWorld, docForm, pickType, authorUnits } from './s8lib.mjs';
const w = makeWorld();
const ids = {};
async function idOf(email) { if (ids[email]) return ids[email]; const b = await w.as(email); ids[email] = (await b.in('ORG').refresh()).user.id; return ids[email]; }
function show(tag, r) { console.log(`  [${tag}] status=${r.status} code=${r.code ?? ''} ${(r.detail??'').slice(0,90)}`); }
async function raw(there, method, path, body) { const r = await there.send(method, path, body); let code=null,detail=null; try{const j=JSON.parse(r.text);code=j.code;detail=j.detail??j.title;}catch{} return { status:r.status, code, detail, text:r.text }; }

try {
    const author = 'd.nesterenko@odc.local';
    const approver = 'a.fedorenko@odc.local';
    const second = 'i.hordiienko@odc.local';
    const aId = await idOf(approver), s2 = await idOf(second);
    const authorB = (await w.as(author)).in('ORG'); await authorB.refresh();
    const unit = ((await authorUnits(authorB)).items ?? await authorUnits(authorB))[0];
    const type = (await pickType(authorB, t => !t.numberedAtRegistration))[0];

    console.log('== route validation on create ==');
    show('all-Inform (waits for nobody)', await raw(authorB, 'POST', '/api/v1/documents', docForm({ title:'s8 inform', typeId:type.id, unitId:unit.id, submit:true, stages:[{participants:[{userId:aId,role:'Inform'}]}] })));
    show('same person twice (two stages)', await raw(authorB, 'POST', '/api/v1/documents', docForm({ title:'s8 dup', typeId:type.id, unitId:unit.id, submit:true, stages:[{participants:[{userId:aId,role:'Approve'}]},{participants:[{userId:aId,role:'Approve'}]}] })));
    show('same person two roles one stage', await raw(authorB, 'POST', '/api/v1/documents', docForm({ title:'s8 dup2', typeId:type.id, unitId:unit.id, submit:true, stages:[{participants:[{userId:aId,role:'Approve'},{userId:aId,role:'Acknowledge'}]}] })));
    show('invalid role value (99)', await raw(authorB, 'POST', '/api/v1/documents', docForm({ title:'s8 badrole', typeId:type.id, unitId:unit.id, submit:true, stages:[{participants:[{userId:aId,role:'99'}]}] })));
    show('empty stages submit', await raw(authorB, 'POST', '/api/v1/documents', docForm({ title:'s8 empty', typeId:type.id, unitId:unit.id, submit:true, stages:[] })));

    console.log('\n== status transition matrix on a fresh InSigning doc ==');
    const created = await authorB.json('POST', '/api/v1/documents', docForm({ title:'s8 matrix '+Date.now(), typeId:type.id, unitId:unit.id, submit:true, stages:[{participants:[{userId:aId,role:'Approve'}]}] }));
    const docId = created.id ?? created;
    const card = await authorB.get(`/api/v1/documents/${docId}`);
    const rev = card.revision; const sub = card.submittedAt;
    console.log('doc', docId, 'status', card.status, 'rev', rev, 'sub', sub);
    for (const target of ['Signed','Approved','Rejected','Annulled','Deleting','Completed','InSigning']) {
        show(`PUT status=${target}`, await raw(authorB, 'PUT', `/api/v1/documents/${docId}/status`, { status: target, revision: rev }));
    }

    console.log('\n== edit while InSigning ==');
    show('PUT /documents/{id} while InSigning', await raw(authorB, 'PUT', `/api/v1/documents/${docId}`, { title:'s8 edited', description:'x', documentTypeId:type.id, organizationUnitId:unit.id, revision: rev, stages:[{participants:[{userId:aId,role:'Approve'}]}], signature:{} }));

    console.log('\n== decision race (8 parallel approvals, expect exactly one 204) ==');
    const approverB = (await w.as(approver)).in('ORG'); await approverB.refresh();
    const results = await Promise.all(Array.from({length:8}, () => raw(approverB, 'POST', `/api/v1/documents/${docId}/approval`, { submittedAt: sub, comment:'race' })));
    const counts = {}; for (const r of results) counts[`${r.status}:${r.code??''}`] = (counts[`${r.status}:${r.code??''}`]||0)+1;
    console.log('  race results:', JSON.stringify(counts));
    console.log('S8DOCS', docId);
} catch (e) { console.error('FAIL', e.message); }
console.log('DONE');
