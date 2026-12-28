// S9b — probe the two already-committed self-forged (Indeterminate/UnknownIssuer) imported docs.
// No new commits. Prints facts only. The signer name shown here is from a THROWAWAY self-signed cert
// (not the real sample person), so it is safe to print — it is exactly what a reader would be shown.
// usage: probe_committed.mjs <docId1> <docId2> ...
import { readFileSync as read } from 'node:fs';
import { createHash as hash } from 'node:crypto';
import { World } from '/tool/lib/world.mjs';
const sha = (b) => hash('sha256').update(b).digest('hex').slice(0, 16);
const ids = process.argv.slice(2);
const world = new World({ url: 'https://cabinet.test', state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
const me = 'z.doroshenko@odc.local';
const owner = (await world.as(me)).in('ORG');

async function safe(fn, map) { try { return map(await fn()); } catch (e) { return { err: String(e.status ?? '') + ' ' + String(e.code ?? e.message ?? e).slice(0, 80) }; } }
async function probe(b, method, path, body) { const { status, text } = await b.send(method, path, body); let code = null; try { code = JSON.parse(text).code ?? null; } catch {} return `${status}${code ? '/' + code : ''}`; }
const sigLine = (s) => `${(s.signerName ?? s.signerFullName ?? '∅')}|${s.verdict}/${s.reason}:${s.level ?? '-'}:${s.timeSource ?? '-'}|iss=${s.issuer ? 'Y' : '∅'}|tax=${s.taxId ?? '∅'}`;

for (const id of ids) {
    console.log(`\n### DOC ${id}`);
    console.log('card:', JSON.stringify(await safe(() => owner.get(`/api/v1/documents/${id}`), (d) => ({ origin: d.origin, isImported: d.isImported, status: d.status, title: d.title, number: d.registrationNumber ?? d.number, canBeDeleted: d.canBeDeleted, canBeArchived: d.canBeArchived, sigs: d.signatures?.length }))));
    console.log('import:', JSON.stringify(await safe(() => owner.get(`/api/v1/documents/${id}/import`), (d) => ({ verdict: d.verdict, sigs: (d.signatures ?? []).map(sigLine) }))));
    console.log('protocol:', JSON.stringify(await safe(() => owner.get(`/api/v1/documents/${id}/verification`), (p) => ({ isImported: p.isImported, sigs: (p.importedSignatures ?? p.signatures ?? []).map(sigLine) }))));
    console.log('lifecycle:',
        'send=' + await probe(owner, 'PUT', `/api/v1/documents/${id}/status`, { status: 'InSigning', revision: 0 }),
        'edit=' + await probe(owner, 'PUT', `/api/v1/documents/${id}`, { title: 's9b-x', revision: 0 }),
        'delete=' + await probe(owner, 'DELETE', `/api/v1/documents/${id}`),
        'annul=' + await probe(owner, 'POST', `/api/v1/documents/${id}/annulment`, { reason: 's9b probe' }),
        'recheck=' + await probe(owner, 'POST', `/api/v1/documents/${id}/import/checks`));
    // byte-for-byte container download
    console.log('download:', JSON.stringify(await safe(() => owner.download(`/api/v1/documents/${id}/import/file`), (f) => ({ bytes: f.length, sha: sha(f) }))));
    // public verification code + anonymous public page
    let codeStatus = await owner.send('POST', `/api/v1/documents/${id}/verification-code`);
    if (codeStatus.status === 403 && codeStatus.text.includes('step_up')) { await world.stepUp(me); codeStatus = await owner.send('POST', `/api/v1/documents/${id}/verification-code`); }
    let codeVal = null; try { const d = JSON.parse(codeStatus.text); codeVal = d.code ?? (d.address ?? d.url ?? '').split('/').pop() ?? null; } catch {}
    console.log('verif-code:', codeStatus.status, 'created=', !!codeVal);
    if (codeVal) {
        // anonymous (no sign-in) public page
        const anon = new World({ url: 'https://cabinet.test', state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
        const pub = anon.anonymous ? anon.anonymous().in('ORG') : owner; // fallback
        console.log('public:', JSON.stringify(await safe(() => fetch(`https://cabinet.test/api/v1/verification/${codeVal}`).then(r => r.json()), (v) => ({ state: v.state, isImported: v.isImported, annulledAt: v.annulledAt ?? null, sigs: (v.signatures ?? []).map(sigLine), typeName: v.typeName ?? v.type ?? null }))));
    }
}

// reads as other users
for (const [email, org] of [['h.humeniuk@odc.local', 'ORG'], ['h.stelmakh@odc.local', 'FUND'], ['external@odc.local', 'ORG']]) {
    try {
        const b = (await world.as(email)).in(org);
        const r = [];
        for (const id of ids) r.push(`${id.slice(0, 8)}=${await probe(b, 'GET', `/api/v1/documents/${id}`)}`);
        console.log(`as ${email} (${org}):`, r.join(' '));
    } catch (e) { console.log(`as ${email}: signin-failed ${String(e).slice(0, 80)}`); }
}

// cleanup: archive both (imported docs cannot be deleted)
console.log('\n### ARCHIVE');
for (const id of ids) console.log(`${id.slice(0, 8)} archive=` + await probe(owner, 'PUT', `/api/v1/documents/${id}/status`, { status: 'Archived' }));
