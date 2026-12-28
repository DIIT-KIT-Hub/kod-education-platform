// The core IDOR matrix: every address that takes an identifier, filled with a real object of ORG / FUND / NORD that the
// attacker has no part in, sent by each attacker identity through each address form (the object's own organization,
// the attacker's organization, the plain address, a third organization). The answer must never be the object and must
// never differ from "not found here" in a way that tells the object exists elsewhere.
//
// It only reads and sends; changing requests carry a body that is valid after the object is looked for, so a 404/403
// proves the gate held, never a 400 for another field. It records the raw answer; a finding is judged in the report.
import { enter, ask, cell, norm, say, row, flush, T, idOf, form, txt, pool } from './lib.mjs';
import { readFileSync } from 'node:fs';

const inv = JSON.parse(readFileSync('/scripts/inventory.json', 'utf8'));
const Order = 'd0c70000-0000-7000-8000-000000000001';
const bogus = '00000000-0000-7000-8000-000000000000';

// Attackers: ordinary ORG employee; ORG head-of-unit (LEGAL is not their unit); FUND employee; NORD employee.
const attackers = { emp: 'k.ponomarenko', headunit: 'k.iakovenko', fund: 'a.nesterenko', nord: 't.kovalchuk' };

// For a route family, the body a changing request needs (valid once the object is found). `o` is the target bag of the
// owning organization. Missing → {} (fails validation after the gate for contracts that need fields).
function bodyFor(it, o) {
    const r = it.p.replace('/api/v1', '');
    const u = o.user, eid = o.user;
    const B = {
        'PUT /documents/{id}': form([['Revision', '1'], ['Title', 'Taken'], ['TypeId', Order], ['OrganizationUnitId', o.unit], ['Stages[0].Participants[0].UserId', eid], ['Stages[0].Participants[0].Role', 'Sign'], ['Submit', 'false'], ['file', txt()]]),
        'PUT /documents/{id}/status': { status: 'Archived' },
        'POST /documents/{id}/rejections': { reason: 'Taken' },
        'POST /documents/{id}/approval': { submittedAt: '1970-01-01T00:00:00Z', comment: 'Taken' },
        'POST /documents/{id}/approval-refusal': { submittedAt: '1970-01-01T00:00:00Z', reason: 'Taken' },
        'POST /documents/{id}/acknowledgement': { submittedAt: '1970-01-01T00:00:00Z' },
        'POST /documents/{id}/comments': { body: 'Taken' },
        'PUT /documents/{id}/comments/{commentId}': { body: 'Taken' },
        'PUT /documents/{id}/deadline': { day: '2030-01-01', reason: 'Taken', submittedAt: '1970-01-01T00:00:00Z', stage: 1 },
        'POST /documents/{id}/resolutions': { text: 'Taken', isControlled: false, assignees: [{ userId: eid, part: 'Responsible' }] },
        'POST /documents/{id}/annulment': { reason: 'Taken' },
        'POST /documents/{id}/links': { documentId: o.documents?.Approved ?? bogus, kind: 'Related' },
        'POST /documents/{id}/annexes': form([['Title', 'Taken'], ['file', txt()]]),
        'PUT /documents/{id}/annexes/order': { annexIds: [o.annex?.annexId ?? bogus] },
        'POST /documents/{id}/acquaintance': { roundId: o.round?.roundId ?? bogus, fileSha256: '0'.repeat(64) },
        'POST /documents/{id}/acquaintance/statement': { roundId: o.round?.roundId ?? bogus, fileSha256: '0'.repeat(64) },
        'POST /documents/{id}/acquaintance/rounds': { recipients: [{ kind: 'Person', id: eid }], note: 'Taken' },
        'POST /documents/{id}/registration': { journalId: 'd0c70001-0000-7000-8000-000000000003' },
        'PUT /documents/{id}/registration': { summary: 'Taken' },
        'PUT /documents/{id}/contract': { subject: 'Taken', prolongation: 'None' },
        'PUT /documents/{id}/case-file': { caseFileId: o.caseFile ?? bogus },
        'POST /documents/{id}/legal-holds': { reason: 'Taken' },
        'POST /documents/{id}/signatures': form([['Format', 'CAdES'], ['Packaging', 'Detached'], ['KeyMedia', 'File'], ['signature', [new Uint8Array([0x30, 3, 2, 1, 0]), 'application/pkcs7-signature', 't.p7s']]]),
        'POST /documents/{id}/views': {},
        'PUT /document-types/{id}': { name: 'Taken', sortOrder: 0, isActive: true, hasOwnNumbers: false },
        'PUT /registration-journals/{id}': { name: 'Taken' },
        'POST /registration-journals/{id}/exports': { format: 'Csv' },
        'PUT /letterheads/{id}': { name: 'Taken', kind: 'General', layout: 'Centered' },
        'PUT /document-templates/{id}': form([['Name', 'Taken'], ['IsActive', 'false']]),
        'PUT /case-files/{id}': { year: 2026, index: 'TAKEN', title: 'Taken', organizationUnitId: o.unit, retentionKind: 'Years', retentionYears: 5 },
        'POST /case-files/{id}/holds': { reason: 'Taken' },
        'POST /case-files/{id}/closure': {},
        'POST /case-files/{id}/transfer': {},
        'PUT /counterparties/{id}': { kind: 'Individual', name: 'Taken' },
        'PUT /counterparties/{id}/status': { isActive: false },
        'PUT /saved-routes/{id}': { name: 'Taken', isShared: false, stages: [{ participants: [{ userId: eid, role: 'Sign' }] }] },
        'PUT /signer-groups/{id}': { name: 'Taken', memberIds: [eid] },
        'POST /members/{memberId}/absences': { substituteId: eid, startsOn: '2030-01-01', endsOn: '2030-01-02', note: 'Taken' },
        'PUT /chats/{id}/messages/{messageId}': { body: '<p>Taken</p>' },
        'POST /chats/{id}/members': { userIds: [idOf('k.ponomarenko')] },
        'POST /chats/{id}/forward': { sourceChatId: o.chat?.id ?? bogus, messageIds: [o.chat?.messageId ?? bogus] },
        'PUT /chats/{id}/read': { sequence: 1 },
        'PUT /chats/{id}/title': { title: 'Taken' },
        'POST /chats/{id}/messages': form([['ClientId', crypto.randomUUID()], ['Body', '<p>Taken</p>']]),
        'POST /chats/{id}/messages/{messageId}/hide': {},
        'POST /tickets/{id}/messages': form([['Body', 'Taken']]),
        'PUT /tickets/{id}/status': { status: 'Closed' },
        'PUT /tickets/{id}/assignee': { assigneeId: null },
        'PUT /tickets/{id}/classification': { category: 'Other', priority: 'Low' },
        'PUT /organization-units/{id}': { code: 'TAKEN1', name: 'Taken', typeId: o.unitType, parentId: o.root, sortOrder: 1, isActive: true },
        'PUT /users/{id}': { email: 'taken@odc.local', lastName: 'T', firstName: 'T', positions: [{ unitId: o.unit, roleId: T.master.role, isPrimary: true }], grantedPermissions: [], deniedPermissions: [] },
        'PUT /users/{id}/status': { isActive: false },
        'POST /documents/{id}/verification-code': {},
        'PUT /appeals/{id}/answer': { documentId: o.documents?.Approved ?? bogus, revision: 1 },
        'POST /appeals/{id}/files': { documentId: o.documents?.Approved ?? bogus, revision: 1 },
        'POST /appeals/{id}/closing': { outcome: 'Satisfied', answeredOn: '2026-01-01', note: 'Taken', revision: 1 },
        'POST /appeals/{id}/erasure': { revision: 1 },
        'PUT /appeal-topics/{id}': { name: 'Taken', sortOrder: 10, isActive: true },
        'PUT /non-working-days/{id}': { day: '2030-01-01', name: 'Taken' },
        'POST /integrations/webhooks/{id}/test': {},
        'PUT /integrations/webhooks/{id}': { name: 'Taken', url: 'https://hooks.example.test/x', events: ['Signed'], isActive: false },
        'POST /integrations/webhooks/{id}/secret': {},
        'POST /integrations/scim-connections/{id}/token': { lifetimeDays: 30 },
        'PUT /notifications/{id}/read': {},
    };
    return B[`${it.m} ${r}`];
}

// A real identifier of the target bag for a route parameter. Returns null when the matrix has none (skip).
function valueFor(o, family, name, master) {
    const d = o.documents ?? {};
    const pick = () => d.Approved ?? d.Signed ?? d.InSigning ?? d.Draft ?? Object.values(d)[0];
    switch (`${family}/${name}`) {
        case 'documents/id': return pick();
        case 'documents/signatureId': case 'documents/commentId': return o.comment?.commentId ?? bogus;
        case 'documents/linkId': return o.link?.linkId ?? bogus;
        case 'documents/annexId': return o.annex?.annexId ?? bogus;
        case 'documents/roundId': return o.round?.roundId ?? bogus;
        case 'documents/entryId': return o.round?.entryId ?? bogus;
        case 'documents/invitationId': return bogus;
        case 'document-types/id': return o.type;
        case 'registration-journals/id': return o.journal;
        case 'counterparties/id': return o.counterparty;
        case 'document-templates/id': return o.template;
        case 'letterheads/id': return o.letterhead;
        case 'resolutions/id': return o.resolution?.id;
        case 'resolutions/userId': return o.resolution?.userId;
        case 'resolutions/signatureId': return bogus;
        case 'case-files/id': return o.caseFile;
        case 'appeals/id': return o.appeal;
        case 'appeals/documentId': return o.appealFile?.documentId ?? bogus;
        case 'appeal-topics/id': return o.topic;
        case 'non-working-days/id': return o.day;
        case 'document-integrity/id': return o.filed;
        case 'destruction-acts/id': return o.act ?? bogus;
        case 'legal-holds/id': return o.heldCase ?? bogus;
        case 'saved-routes/id': return o.personalRoute ?? o.sharedRoute;
        case 'signer-groups/id': return o.group;
        case 'members/memberId': return o.absence?.memberId ?? o.user;
        case 'members/id': return o.absence?.id ?? bogus;
        case 'chats/id': return o.chat?.id;
        case 'chats/messageId': return o.chat?.messageId ?? bogus;
        case 'chats/userId': return o.chat?.userId ?? o.user;
        case 'chats/attachmentId': return o.attachment?.attachmentId ?? bogus;
        case 'chats/kind': return 'Like';
        case 'organization-units/id': return o.unit;
        case 'users/id': return o.user;
        case 'users/provider': return 'google';
        case 'notifications/id': return o.notification;
        case 'tickets/id': return master.ticket?.id;
        case 'tickets/attachmentId': return master.ticketFile?.attachmentId ?? bogus;
        case 'organizations/id': return o.root;
        case 'organizations/code': return o.code;
        case 'media/id': return o.photo?.attachmentId ?? bogus;
        case 'integrations/id': return family === 'integrations' ? (o.webhook ?? bogus) : bogus;
        case 'integrations/deliveryId': return o.delivery ?? bogus;
        default: return undefined;
    }
}

const owners = { ORG: T.ORG, FUND: T.FUND, NORD: T.NORD };
owners.ORG.code = 'ORG'; owners.FUND.code = 'FUND'; owners.NORD.code = 'NORD';
const thirdOf = code => ({ ORG: 'NORD', FUND: 'ORG', NORD: 'FUND' }[code]);

const browsers = {};
const perms = {};
for (const [k, email] of Object.entries(attackers)) { const b = await enter(email); browsers[k] = b; }
// Each attacker's home organization (the one of their position).
const home = { emp: 'ORG', headunit: 'ORG', fund: 'FUND', nord: 'NORD' };

// GET-only here: reads at REAL cross-organization / cross-unit objects are safe and exhaustive. Mutating verbs are
// fired at throwaway objects in 03-mutations.mjs so a weak gate cannot damage real demo data.
const routes = inv.filter(it => it.m === 'GET' && it.p.includes('{') && it.p.startsWith('/api/v1/') && !it.i && !it.p.includes('/scim/v2'));

let n = 0;
for (const own of ['ORG', 'FUND', 'NORD']) {
    const o = owners[own];
    for (const it of routes) {
        const family = it.p.split('/')[3];
        // Fill the path with the owning organization's real identifiers.
        let path = it.p; let missing = false;
        for (const m of it.p.matchAll(/\{(\w+)\}/g)) {
            const v = valueFor(o, family, m[1], T.master);
            if (v === undefined || v === null) { missing = true; break; }
            path = path.replace(`{${m[1]}}`, encodeURIComponent(v));
        }
        if (missing) continue;
        const body = it.m === 'GET' ? undefined : bodyFor(it, o);
        // Address forms: the object's own org, the attacker's home org (`/o/MINE`), the plain address (resolves to the
        // attacker's default org). A third org is the same shape as `own` for a non-member, so it is left out.
        const forms = [['own', `/o/${own}`], ['mine', 'home'], ['plain', '']];
        await Promise.all(Object.entries(browsers).map(async ([attacker, b]) => {
            for (const [fname, prefix] of forms) {
                const pfx = prefix === 'home' ? `/o/${home[attacker]}` : prefix;
                const r = await ask(b, it.m, pfx + path, body);
                const leak = o.titles && Object.values(o.titles).some(t => t && r.text && r.text.includes(t));
                const refused = ![200, 201, 202, 204].includes(r.status);
                const ok = refused && !leak;
                row(`${own}:${attacker}:${fname}`, `${it.m} ${it.p.replace('/api/v1', '')}`, r, ok, leak ? 'LEAK' : (refused ? '' : 'SERVED'));
                n++;
            }
        }));
    }
}
say('total requests', n);
flush('matrix');
