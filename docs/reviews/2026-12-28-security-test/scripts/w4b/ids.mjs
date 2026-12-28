// Gather ids for the upload batch: ORG author units, document types, and a few user ids.
import { as, people, probe, line } from './lib.mjs';
const b = await as(people.admin);
const org = b.in('ORG');
const units = (await probe(org, 'GET', '/api/v1/documents/author-units')).json ?? [];
line('units', units.slice(0, 3).map(u => ({ id: u.id, name: u.name })));
const types = (await probe(org, 'GET', '/api/v1/document-types')).json ?? [];
line('types', (types.items ?? types).slice(0, 6).map(t => ({ id: t.id, code: t.code, name: t.name })));
// user ids via signing-in the two people and reading their context
for (const e of [people.fund, 'm.romaniuk@odc.local']) {
    try { const ctx = await (await as(e)).refresh(); line('user', { email: e, id: ctx.user?.id }); }
    catch (err) { line('user ERR', { email: e, msg: String(err).slice(0, 100) }); }
}
