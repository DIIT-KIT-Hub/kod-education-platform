// S9 — commit a forged (untrusted self-signed) signed file, then probe post-commit honesty and guardrails:
//   display (card, protocol, public page), lifecycle refusals (send/annul/delete/edit),
//   duplicate detection (identical re-import vs trailing-byte re-import), byte-for-byte download.
// Finishes by archiving everything it committed and printing the numbers (imported docs cannot be deleted).
// Self-paces around the 20/hour import limit. Prints only facts, never secrets.
import { readFileSync as read } from 'node:fs';
import { createHash as hash } from 'node:crypto';
import { World } from '/tool/lib/world.mjs';

const sha = (b) => hash('sha256').update(b).digest('hex');
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

const world = new World({ url: 'https://cabinet.test', state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
const me = 'b.vasylenko@odc.local';
const browser = (await world.as(me)).in('ORG');
const units = await browser.get('/api/v1/documents/author-units');
const unit = units[0]?.id;
console.log('unit:', unit);

/** Commit one container, self-pacing around the hourly import limit. */
async function commit(path, name) {
    const bytes = read(`/state/${path}`);
    for (let attempt = 0; attempt < 60; attempt++) {
        const fd = new FormData();
        fd.append('commit', 'true');
        fd.append('organizationUnitId', unit);
        fd.append('files', new Blob([bytes]), name);
        const { status, text, response } = await browser.send('POST', '/api/v1/document-imports', fd);
        if (status === 429) {
            const wait = Math.min(Number(response.headers.get('retry-after') ?? '60') || 60, 120);
            console.log(`  [${name}] 429, waiting ${wait}s (attempt ${attempt})`);
            await sleep(wait * 1000 + 500);
            continue;
        }
        return { status, report: safeJson(text), uploaded: sha(bytes) };
    }
    throw new Error('import stayed rate-limited');
}

function safeJson(t) { try { return JSON.parse(t); } catch { return { raw: t.slice(0, 300) }; } }

/** A call that may be refused; records status + code without throwing. */
async function probe(method, path, body) {
    const { status, text } = await browser.send(method, path, body);
    let code = null; try { code = JSON.parse(text).code ?? null; } catch { /* non-json */ }
    return { status, code, text: code ? '' : text.slice(0, 160) };
}

/** Create the public verification code, handling step-up if demanded. Returns {status, body}. */
async function makeCode(id) {
    let { status, text } = await browser.send('POST', `/api/v1/documents/${id}/verification-code`);
    if (status === 403 && text.includes('step_up_required')) {
        await world.stepUp(me);
        ({ status, text } = await browser.send('POST', `/api/v1/documents/${id}/verification-code`));
    }
    return { status, body: safeJson(text) };
}

/** Pull the usable code value out of a verification-code DTO. */
function codeOf(dto) {
    if (!dto || typeof dto !== 'object') return null;
    if (typeof dto.code === 'string') return dto.code;
    if (typeof dto.address === 'string') return dto.address.split('/').pop();
    if (typeof dto.url === 'string') return dto.url.split('/').pop();
    return null;
}

const out = {};

// 1. Commit the forged enveloped CAdES (untrusted self-signed cert, attacker-chosen name + real-format taxid).
const a = await commit('mat/env_cades.p7s', 'forged.p7s');
out.commitA = { status: a.status, accepted: a.report?.accepted, files: a.report?.files };
const docA = a.report?.files?.[0]?.documentId;
console.log('commit A:', JSON.stringify(out.commitA));

if (docA) {
    // 2. Card + protocol as the importer.
    out.cardA = await safe(() => browser.get(`/api/v1/documents/${docA}`), (d) => ({ status: d.status, origin: d.origin, isImported: d.isImported, signatures: d.signatures?.length, canBeDeleted: d.canBeDeleted }));
    out.protocolA = await safe(() => browser.get(`/api/v1/documents/${docA}/verification`), (p) => ({ isImported: p.isImported, imported: (p.importedSignatures ?? p.signatures)?.map(s => `${s.signerName ?? s.signerFullName}:${s.verdict}/${s.reason}:${s.level}:${s.timeSource}`) }));

    // 3. Lifecycle guardrails (each expected to be refused for an imported document).
    out.lifecycle = {
        send: await probe('PUT', `/api/v1/documents/${docA}/status`, { status: 'InSigning', revision: 0 }),
        annul: await probe('POST', `/api/v1/documents/${docA}/annulment`, { reason: 's9 probe' }),
        delete: await probe('DELETE', `/api/v1/documents/${docA}`),
        edit: await probe('PUT', `/api/v1/documents/${docA}`, { title: 's9', revision: 0 }),
    };

    // 4. Public verification code + anonymous public page.
    const code = await makeCode(docA);
    out.verificationCode = { status: code.status, created: codeOf(code.body) !== null }; // the code itself is a secret
    const vc = await safe(() => browser.get(`/api/v1/documents/${docA}/verification-code`), (v) => v);
    const codeValue = codeOf(code.body) ?? codeOf(vc);
    if (codeValue) {
        out.publicPage = await safe(() => browser.get(`/api/v1/verification/${codeValue}`), (v) => ({ state: v.state, isImported: v.isImported, signatures: v.signatures?.length, importedSignatures: (v.importedSignatures ?? []).map(s => `${s.signerName}:${s.verdict}/${s.reason}:${s.level}:${s.timeSource}`) }));
    }

    // 5. Byte-for-byte download of the stored file.
    try {
        const file = await browser.download(`/api/v1/documents/${docA}/file`);
        out.download = { bytes: file.length, sha: sha(file).slice(0, 16), matchesUpload: sha(file) === a.uploaded };
    } catch (e) { out.download = { error: String(e).slice(0, 120) }; }
}

// 6. Duplicate detection: identical bytes (expect refused), then trailing-byte variant (expect NEW doc).
const dup = await commit('mat/env_cades.p7s', 'forged-again.p7s');
out.reimportIdentical = { status: dup.status, accepted: dup.report?.accepted, refused: dup.report?.refused, firstCode: dup.report?.files?.[0]?.reason ?? dup.report?.files?.[0] };
const b = await commit('out/env_trailer.p7s', 'forged-trailer.p7s');
const docB = b.report?.files?.[0]?.documentId;
out.reimportTrailer = { status: b.status, accepted: b.report?.accepted, documentId: docB, number: b.report?.files?.[0]?.registrationNumber, distinctFromA: docB && docB !== docA };

// 7. Cleanup: archive what was committed (imported docs can only be archived; archiving = PUT status Archived).
const toArchive = [docA, docB].filter(Boolean);
out.archived = [];
for (const id of toArchive) {
    const r = await probe('PUT', `/api/v1/documents/${id}/status`, { status: 'Archived' });
    const num = await safe(() => browser.get(`/api/v1/documents/${id}`), (d) => d.registrationNumber ?? d.number ?? null);
    out.archived.push({ id, status: r.status, code: r.code, number: num });
}

async function safe(fn, map) { try { return map(await fn()); } catch (e) { return { error: String(e).slice(0, 200) }; } }

console.log('\n==== RESULT ====');
console.log(JSON.stringify(out, null, 1));
