// Shared helpers for S8 probes.
import { World } from '/tool/lib/world.mjs';

export function makeWorld() {
    return new World({ url: 'https://cabinet.test', state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
}

/** A minimal, well-formed single-page PDF whose first bytes are %PDF-. */
export function minimalPdf(tag = 's8') {
    const body = `%PDF-1.4
1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj
2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj
3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 612 792]>>endobj
trailer<</Size 4/Root 1 0 R>>
%% ${tag}
%%EOF`;
    return Buffer.from(body, 'latin1');
}

/** Build a multipart form for POST /documents. stages = [[{userId,role}], ...] role in 'Sign'|'Approve'|'Acknowledge'|'Inform'|'Seal'. */
export function docForm(opts) {
    return () => {
        const fd = new FormData();
        fd.append('Title', opts.title);
        if (opts.description) fd.append('Description', opts.description);
        fd.append('TypeId', opts.typeId);
        fd.append('OrganizationUnitId', opts.unitId);
        fd.append('Submit', String(opts.submit ?? false));
        (opts.tags ?? []).forEach((t, i) => fd.append(`Tags[${i}]`, t));
        (opts.counterpartyIds ?? []).forEach((c, i) => fd.append(`CounterpartyIds[${i}]`, c));
        (opts.stages ?? []).forEach((stage, si) => {
            stage.participants.forEach((p, pi) => {
                const base = `Stages[${si}].Participants[${pi}]`;
                if (p.userId) fd.append(`${base}.UserId`, p.userId);
                fd.append(`${base}.Role`, p.role);
                if (p.sourceKind) fd.append(`${base}.SourceKind`, p.sourceKind);
                if (p.sourceId) fd.append(`${base}.SourceId`, p.sourceId);
                if (p.roleId) fd.append(`${base}.RoleId`, p.roleId);
                if (p.invitedName) fd.append(`${base}.InvitedName`, p.invitedName);
                if (p.invitedEmail) fd.append(`${base}.InvitedEmail`, p.invitedEmail);
                if (p.invitedTaxNumber) fd.append(`${base}.InvitedTaxNumber`, p.invitedTaxNumber);
                if (p.invitedEdrpou) fd.append(`${base}.InvitedEdrpou`, p.invitedEdrpou);
            });
            if (stage.daysLimit != null) fd.append(`Stages[${si}].DaysLimit`, String(stage.daysLimit));
            (stage.conditions ?? []).forEach((c, ci) => {
                const cb = `Stages[${si}].Conditions[${ci}]`;
                for (const [k, v] of Object.entries(c)) if (v != null) fd.append(`${cb}.${k}`, String(v));
            });
        });
        if (opts.signatureFormat) fd.append('SignatureFormat', opts.signatureFormat);
        if (opts.signatureInternational != null) fd.append('SignatureInternational', String(opts.signatureInternational));
        const pdf = opts.file ?? minimalPdf(opts.title);
        fd.append('file', new Blob([pdf], { type: 'application/pdf' }), (opts.fileName ?? 's8.pdf'));
        return fd;
    };
}

/** Pick a usable (active, non-builtin-or-any) document type id in an org. */
export async function pickType(there, predicate = () => true) {
    const types = await there.get('/api/v1/document-types');
    const items = types.items ?? types;
    return (items.filter(t => (t.isActive ?? true) && predicate(t)));
}

/** Author units the signed-in person can create in. */
export async function authorUnits(there) {
    return await there.get('/api/v1/documents/author-units');
}
