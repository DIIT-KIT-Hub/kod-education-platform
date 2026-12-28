// Part 1, admin-reachable checks: S3-01 (audit day filter takes whole Kyiv day, both ends).
import { as, people, probe, line } from './lib.mjs';

const admin = (await as(people.admin)).in('ORG'); // engineer: system-admin, administration.all + audit.view

for (const q of [
    'From=0001-01-01&To=9999-12-31',
    'From=0001-01-01',
    'To=9999-12-31',
    'From=2026-12-28&To=2026-12-28',
    'From=2026-01-01&To=2026-12-31',
    'From=9999-12-31&To=0001-01-01', // inverted
]) {
    const r = await probe(admin, 'GET', `/api/v1/audit-entries?${q}&Page=1&PageSize=5`);
    line(`S3-01 audit ${q}`, { status: r.status, code: r.code, total: r.json?.total ?? null, items: r.json?.items?.length ?? null });
}

// platform trail, same extremes (crosses UTC boundary differently)
for (const q of ['Trail=platform&From=0001-01-01&To=9999-12-31', 'Trail=ORG&From=0001-01-01&To=9999-12-31']) {
    const r = await probe(admin, 'GET', `/api/v1/audit-entries?${q}&Page=1&PageSize=3`);
    line(`S3-01 ${q}`, { status: r.status, code: r.code, items: r.json?.items?.length ?? null });
}
