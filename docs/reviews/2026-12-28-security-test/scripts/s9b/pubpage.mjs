// S9b — read the anonymous public verification page for the committed self-forged (Indeterminate) docs.
// The names are s9's invented throwaway values (not the real sample person), so printing is safe.
// usage: pubpage.mjs <docId> ...
import { World } from '/tool/lib/world.mjs';
const ids = process.argv.slice(2);
const world = new World({ url: 'https://cabinet.test', state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
const me = 'z.doroshenko@odc.local';
const owner = (await world.as(me)).in('ORG');

for (const id of ids) {
    let code = null, address = null;
    try { const dto = await owner.get(`/api/v1/documents/${id}/verification-code`); code = dto?.code ?? null; address = dto?.address ?? null; console.log(`${id.slice(0,8)} code len=${code?.length} address-tail=${(address??'').slice(-12)}`); }
    catch (e) { console.log(`${id.slice(0,8)} get-code err`, String(e.status ?? e).slice(0,60)); }
    const codeFromAddress = address ? address.split(/[/#]/).filter(Boolean).pop() : null;
    const val = codeFromAddress ?? code;
    if (!val) { console.log(`${id.slice(0,8)} no code value`); continue; }
    // try both the plain code and the org-prefixed address tail
    for (const v of [...new Set([val, code].filter(Boolean))]) {
    const r = await fetch(`https://cabinet.test/api/v1/verification/${v}`, { headers: { accept: 'application/json' } });
    let body; try { body = await r.json(); } catch { body = { raw: 'non-json' }; }
    console.log(`${id.slice(0,8)} public status=${r.status}:`, JSON.stringify(body));
    if (r.status === 200) break;
    }
}
