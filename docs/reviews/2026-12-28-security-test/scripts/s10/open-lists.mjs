// Block 9: the lists an employee may read behind pages of the menu (names of fields, counts, and whether a taxpayer number is masked).
import { World } from '/tool/lib/world.mjs';
const world = new World({ url: 'https://cabinet.test', state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
const org = (await world.as('i.pavlenko@odc.local')).in('ORG');
for (const path of ['permissions', 'integrations/api-keys', 'case-files', 'counterparties']) {
    const body = await (await org.once('GET', '/api/v1/' + path)).json();
    const items = Array.isArray(body) ? body : body.items ?? body.groups ?? [];
    const first = items[0] ?? {};
    const masked = Object.entries(first).filter(([k]) => /tax|code/i.test(k)).map(([k, v]) => `${k}:${typeof v === 'string' ? v.replace(/\d/g, '9').slice(0, 14) : v}`);
    console.log(path, 'keys of the answer:', Object.keys(body).slice(0, 8).join(','), 'total', body.totalCount ?? items.length, 'fields:', Object.keys(first).join(' '), masked.join(' '));
}
