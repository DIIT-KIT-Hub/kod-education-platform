// Checks that my administrator is one, then grants the integration permissions to my other accounts through their cards.
import { as, begin, confirmed, end, note, people } from './lib.mjs';

begin('setup');
const admin = await as(people.admin);
const mine = admin.context;
const held = mine.permissions ?? mine.user?.permissions ?? [];
note('S1', 'engineer@ is a platform administrator', 'administration.all', `administration.all=${held.includes('administration.all')}, organizations=${(mine.organizations ?? []).map(o => `${o.code}:${o.access}`).join(',')}`, held.includes('administration.all'));
if (!held.includes('administration.all')) {
    console.log(Object.keys(mine));
    process.exit(1);
}

const grants = [
    ['ORG', people.manager, ['integrations.use', 'integrations.manage']],
    ['ORG', people.user, ['integrations.use']],
    ['ORG', people.staff, ['news.manage', 'users.manage', 'integrations.use']],
    ['FUND', people.fund, ['integrations.use', 'integrations.manage']],
];
for (const [code, email, wanted] of grants) {
    const there = admin.in(code);
    const found = await there.get(`/api/v1/users?Search=${encodeURIComponent(email)}&Page=1&PageSize=10`);
    const row = found.items.find(u => u.email === email);
    const card = await there.get(`/api/v1/users/${row.id}`);
    if (email === people.manager) {
        console.log('card fields:', Object.keys(card).join(' '));
    }

    const granted = [...new Set([...(card.grantedPermissions ?? []), ...wanted])];
    const form = {
        email: card.email, lastName: card.lastName, firstName: card.firstName, middleName: card.middleName, phoneNumber: card.phoneNumber,
        positions: card.positions.map(p => ({ unitId: p.unitId, roleId: p.roleId, title: p.title, isPrimary: p.isPrimary })),
        grantedPermissions: granted, deniedPermissions: card.deniedPermissions ?? [], taxNumber: card.taxNumber,
    };
    await confirmed(people.admin, b => b.in(code).put(`/api/v1/users/${row.id}`, form));
    const after = await there.get(`/api/v1/users/${row.id}`);
    note('S2', `grant to ${email} in ${code}`, wanted.join(','), (after.grantedPermissions ?? []).join(','), wanted.every(w => after.grantedPermissions.includes(w)));
}
end();
