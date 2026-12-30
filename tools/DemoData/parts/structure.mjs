// What an administrator of people sets up: the organizations' codes, a few roles and types of units of their own, phones
// and individual permissions, groups of signers, absences with substitutes.
import { administrator, generator } from '../lib/world.mjs';
import { ApiError, sleep } from '../lib/client.mjs';
import { day, oneOf, ordinaryStaff, staffOf, unlessTaken } from '../lib/catalogs-staff.mjs';

/** Made-up ЄДРПОУ codes: the range from 99 million on is not given to anybody, the last digit is the check digit. */
const codes = { ORG: '9900010', FUND: '9900020', NORD: '9900030' };

/** Roles the organizations might add to the predefined ones. */
const roles = [
    {
        code: 'accountant',
        name: 'Бухгалтер',
        description: 'Працівник бухгалтерії: документи свого підрозділу та довідник контрагентів.',
        permissions: ['documents.view', 'documents.view.unit', 'documents.create', 'documents.sign', 'signing.use', 'chats.use', 'structure.view', 'counterparties.manage'],
        isLeadership: false,
    },
    {
        code: 'lawyer',
        name: 'Юрист',
        description: 'Правовий супровід: перегляд документів організації та довідник контрагентів.',
        permissions: ['documents.view', 'documents.view.organization', 'documents.create', 'documents.sign', 'signing.use', 'chats.use', 'structure.view', 'counterparties.manage'],
        isLeadership: false,
    },
    {
        code: 'archivist',
        name: 'Архіваріус',
        description: 'Ведення номенклатури справ і зберігання документів.',
        permissions: ['documents.view', 'documents.view.organization', 'documents.create', 'documents.sign', 'signing.use', 'chats.use', 'structure.view', 'documents.casefiles'],
        isLeadership: false,
    },
    {
        code: 'auditor',
        name: 'Внутрішній аудитор',
        description: 'Перегляд документів і журналу аудиту без права змінювати їх.',
        permissions: ['documents.view', 'documents.view.organization', 'structure.view', 'users.view', 'audit.view'],
        isLeadership: false,
    },
];

/** Types of units beyond the predefined ones. */
const unitTypes = [
    { code: 'LABORATORY', name: 'Лабораторія', description: 'Підрозділ, що виконує дослідження та випробування.', sortOrder: 210 },
    { code: 'PROJECT-OFFICE', name: 'Проєктний офіс', description: 'Тимчасовий підрозділ для виконання проєкту.', sortOrder: 220 },
    { code: 'COMMISSION', name: 'Комісія', description: 'Постійно діюча або тимчасова комісія організації.', sortOrder: 230 },
];

/** Why people are away. */
const reasons = [
    'Щорічна відпустка',
    'Щорічна відпустка, на зв\'язку в чаті до обіду',
    'Відрядження до Львова на зустріч із партнерами',
    'Відрядження: перевірка роботи філії',
    'Навчальна відпустка',
    'Відпустка за сімейними обставинами',
    'Підвищення кваліфікації, доступу до пошти не буде',
    'Участь у галузевій конференції',
    'Відпустка без збереження заробітної плати',
    null,
];

/**
 * The individual permissions of each organization: who gets or loses what beside the role.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @returns {Record<string, { person: import('../lib/world.mjs').Person, granted?: string[], denied?: string[] }[]>} The permissions.
 */
function permissionsOf(world) {
    const head = (organization, unit) => oneOf(world, organization, unit);
    const drivers = staffOf(world, 'ORG', 'FLEET');
    return {
        ORG: [
            { person: world.person('press@odc.local'), granted: ['news.manage'] },
            { person: head('ORG', 'COMM'), granted: ['news.manage', 'documents.acquaint'] },
            { person: head('ORG', 'SUPPORT'), granted: ['tickets.manage'] },
            { person: staffOf(world, 'ORG', 'SUPPORT', 'employee')[0], granted: ['tickets.manage'] },
            { person: head('ORG', 'OFFICE'), granted: ['documents.seal', 'documents.register', 'documents.journals', 'documents.routes', 'documents.types', 'documents.view.organization'] },
            { person: head('ORG', 'PROC'), granted: ['counterparties.manage'] },
            { person: head('ORG', 'LEGAL'), granted: ['counterparties.manage', 'documents.control', 'documents.view.organization'] },
            { person: head('ORG', 'SEC'), granted: ['audit.view'] },
            { person: head('ORG', 'HR'), granted: ['users.export', 'documents.acquaint'] },
            { person: head('ORG', 'DEV-WEB'), granted: ['integrations.use'] },
            { person: staffOf(world, 'ORG', 'ARCHIVE', 'employee')[0], granted: ['documents.casefiles'] },
            { person: staffOf(world, 'ORG', 'PLAN', 'employee')[0], granted: ['documents.view.unit'] },
            { person: staffOf(world, 'ORG', 'TRAINING', 'employee')[0], granted: ['documents.acquaint'], denied: ['signing.use'] },
            ...drivers.map(person => ({ person, denied: ['signing.use', 'structure.view'] })),
        ],
        FUND: [
            { person: head('FUND', 'FUND-FIN'), granted: ['counterparties.manage', 'documents.seal'] },
            { person: head('FUND', 'FUND-VOL'), granted: ['documents.acquaint'] },
            { person: head('FUND', 'FUND-PROJ'), granted: ['documents.import', 'counterparties.manage'] },
        ],
        NORD: [
            { person: head('NORD', 'NORD-ACC'), granted: ['documents.seal'] },
            { person: head('NORD', 'NORD-LEGAL'), granted: ['counterparties.manage', 'documents.import'] },
            { person: staffOf(world, 'NORD', 'NORD-WH', 'employee')[0], denied: ['signing.use'] },
        ],
    };
}

/**
 * The groups of signers of each organization.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @returns {Record<string, { name: string, people: import('../lib/world.mjs').Person[] }[]>} The groups.
 */
function groupsOf(world) {
    const org = (unit, ...held) => oneOf(world, 'ORG', unit, ...held);
    const fund = (unit, ...held) => oneOf(world, 'FUND', unit, ...held);
    const nord = (unit, ...held) => oneOf(world, 'NORD', unit, ...held);
    return {
        ORG: [
            { name: 'Комісія із закупівель', people: [...staffOf(world, 'ORG', 'PROC'), org('FIN', 'deputy-head-of-unit'), org('LEGAL')] },
            { name: 'Експертна комісія', people: [org('ARCHIVE', 'records-clerk'), org('OFFICE'), org('HR'), org('LEGAL', 'employee')] },
            { name: 'Керівники департаментів', people: [org('FIN'), org('IT'), org('ADMIN'), org('HR'), org('LEGAL'), org('COMM'), org('SEC')] },
            { name: 'Керівники філій та представництв', people: [org('LVIV'), org('KYIV'), org('ODESA')] },
            { name: 'Інвентаризаційна комісія', people: [org('ACC'), org('ADMIN'), ...staffOf(world, 'ORG', 'ACC', 'employee').slice(0, 2)] },
            { name: 'Бюджетний комітет', people: [org('FIN'), org('PLAN'), org('ACC'), world.person('deputy@odc.local')] },
            { name: 'Юрисконсульти', people: staffOf(world, 'ORG', 'LEGAL') },
            { name: 'Робоча група з інформаційної безпеки', people: [org('SEC'), org('IT'), org('DEV'), org('SUPPORT'), org('QA')] },
            { name: 'Канцелярія', people: staffOf(world, 'ORG', 'OFFICE') },
        ],
        FUND: [
            { name: 'Правління фонду', people: [world.person('fund@odc.local'), ...staffOf(world, 'FUND', 'FUND-BOARD', 'employee')] },
            { name: 'Грантова комісія', people: [fund('FUND-PROJ'), fund('FUND-FIN'), fund('FUND-VOL')] },
            { name: 'Координатори проєктів', people: staffOf(world, 'FUND', 'FUND-PROJ') },
        ],
        NORD: [
            { name: 'Договірна комісія', people: [nord('NORD-LEGAL'), nord('NORD-ACC'), nord('NORD-MGMT', 'deputy-head')] },
            { name: 'Комісія з приймання товарів', people: staffOf(world, 'NORD', 'NORD-WH') },
            { name: 'Менеджери зі збуту', people: staffOf(world, 'NORD', 'NORD-SALES') },
        ],
    };
}

/** Who keeps the groups and the other catalogs of each organization: they hold `documents.routes` and `documents.types`. */
const keepers = { ORG: 'clerk@odc.local', FUND: 'fund@odc.local' };

/**
 * The address of the person who keeps the catalogs of an organization.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @returns {string} The address.
 */
export function keeperOf(world, organization) {
    return keepers[organization] ?? world.who(organization, 'head')[0].email;
}

/**
 * Completes seven digits of a ЄДРПОУ code with the check digit (the rule of `EdrpouCode` for codes above 60 million).
 * @param {string} digits Seven digits.
 * @returns {string} The code.
 */
function edrpou(digits) {
    const remainder = added => [...digits].reduce((sum, digit, i) => sum + (i + 1 + added) * Number(digit), 0) % 11;
    const first = remainder(0);
    return digits + (first < 10 ? first : remainder(2) % 10);
}

/**
 * Gives an organization a ЄДРПОУ code when it has none.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {{ id: string, code: string }} organization The organization.
 * @returns {Promise<void>}
 */
async function writeCode(world, organization) {
    await world.withStepUp(administrator, async browser => {
        const there = browser.in(organization.code);
        const unit = await there.get(`/api/v1/organization-units/${organization.id}`);
        if (unit.edrpou) {
            return;
        }

        const { code, name, shortName, parentId, sortOrder, isActive, revision } = unit;
        const digits = edrpou(codes[organization.code]);
        await there.put(`/api/v1/organization-units/${organization.id}`, { code, name, shortName, typeId: unit.type.id, parentId, sortOrder, isActive, edrpou: digits, revision });
        world.log(`  ${organization.code}: ЄДРПОУ ${digits}`);
    });
}

/**
 * Changes a person's phone and individual permissions, everything else staying as the card shows it.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {{ person: import('../lib/world.mjs').Person, phone: string | null, granted: string[], denied: string[] }} change The change.
 * @returns {Promise<boolean>} Whether anything had to change.
 */
async function writeCard(world, organization, change) {
    for (let attempt = 0; ; attempt++) {
        try {
            return await world.withStepUp(administrator, async browser => {
                const there = browser.in(organization);
                const card = await there.get(`/api/v1/users/${change.person.id}`);
                const granted = [...new Set([...card.grantedPermissions, ...change.granted])];
                const denied = [...new Set([...card.deniedPermissions, ...change.denied])].filter(p => !granted.includes(p));
                const phoneNumber = card.phoneNumber ?? change.phone;
                if (granted.length === card.grantedPermissions.length && denied.length === card.deniedPermissions.length && phoneNumber === card.phoneNumber) {
                    return false;
                }

                await there.put(`/api/v1/users/${card.id}`, {
                    email: card.email,
                    lastName: card.lastName,
                    firstName: card.firstName,
                    middleName: card.middleName,
                    phoneNumber,
                    positions: card.positions.map(({ unitId, roleId, title, isPrimary }) => ({ unitId, roleId, title, isPrimary })),
                    grantedPermissions: granted,
                    deniedPermissions: denied,
                    taxNumber: card.taxNumber,
                    revision: card.revision,
                });
                return true;
            });
        } catch (error) {
            // Another change of accounts holds the rule's lock, or the person has just signed in.
            if (attempt >= 4 || !(error instanceof ApiError) || error.status !== 409) {
                throw error;
            }

            await sleep(1500);
        }
    }
}

/**
 * Sets the individual permissions and the phones, one account after another: each change takes the lock of the
 * platform's administrators.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {{ person: import('../lib/world.mjs').Person, granted?: string[], denied?: string[] }[]} wanted The permissions.
 * @param {number} phones How many people get a phone beside them.
 * @returns {Promise<void>}
 */
async function writeCards(world, organization, wanted, phones) {
    const staff = ordinaryStaff(world, organization);
    const changes = new Map(wanted.filter(w => w.person).map(w => [w.person.id, { person: w.person, granted: w.granted ?? [], denied: w.denied ?? [] }]));
    const step = Math.max(1, Math.floor(staff.length / phones));
    for (let i = 0; i < staff.length && i / step < phones; i += step) {
        if (!changes.has(staff[i].id)) {
            changes.set(staff[i].id, { person: staff[i], granted: [], denied: [] });
        }
    }

    // The digits after the city code begin with 000: such numbers are given to nobody.
    const cities = { ORG: '44', FUND: '32', NORD: '48' };
    let changed = 0;
    await world.parallel([...changes.values()], 1, async (change, index) => {
        const phone = `+380 ${cities[organization] ?? '44'} 000-${String(10 + (index % 90))}-${String((index * 37) % 100).padStart(2, '0')}`;
        changed += await writeCard(world, organization, { ...change, phone }) ? 1 : 0;
    });
    world.log(`  ${organization}: ${changed} cards changed (phones; individual permissions of ${wanted.length} people)`);
}

/**
 * Creates the groups of signers an organization lacks.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {{ name: string, people: import('../lib/world.mjs').Person[] }[]} groups The groups.
 * @returns {Promise<void>}
 */
async function writeGroups(world, organization, groups) {
    const keeper = (await world.as(keeperOf(world, organization))).in(organization);
    const known = new Set((await keeper.get('/api/v1/signer-groups')).map(g => g.name));
    await world.parallel(groups.filter(g => !known.has(g.name)), 3, async group => {
        await unlessTaken(world, group.name, () => keeper.post('/api/v1/signer-groups', { name: group.name, memberIds: [...new Set(group.people.map(p => p.id))] }));
    }, `${organization}: signer groups`);
}

/**
 * Plans who is away and who stands in. The absent and the substitutes are two separate sets, so there are no chains.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {import('../lib/world.mjs').Person[]} first Who is away today, before the others.
 * @param {number} count How many absences.
 * @returns {{ person: import('../lib/world.mjs').Person, substitute: import('../lib/world.mjs').Person, periods: { from: number, days: number, note: string | null }[] }[]} The plan.
 */
function planAbsences(world, organization, first, count) {
    const random = generator(count * 7919 + organization.length);
    const between = (from, to) => from + Math.floor(random() * (to - from + 1));
    const staff = ordinaryStaff(world, organization).filter(p => p.organization === organization);
    const twice = Math.floor(count / 4);
    const people = Math.max(1, count - twice);
    const step = Math.max(2, Math.floor(staff.length / people));
    const absent = [...new Set([...first, ...staff.filter((_, i) => i % step === 1)])].slice(0, people);
    const present = staff.filter(p => !absent.includes(p));
    return absent.map((person, index) => {
        const unit = person.positions[0].unitId;
        const near = present.filter(p => p.positions.some(at => at.unitId === unit));
        const heads = present.filter(p => p.worksIn(organization, 'head-of-unit', 'deputy-head', 'deputy-head-of-unit'));
        const pool = near.length > 0 ? near : heads.length > 0 ? heads : present;
        const isAway = index < first.length || index % 4 === 0;
        const start = isAway ? 0 : between(3, 60);
        const length = between(3, 21);
        const periods = [{ from: start, days: length, note: reasons[between(0, reasons.length - 1)] }];
        if (index < twice) {
            periods.push({ from: start + length + between(30, 150), days: between(2, 24), note: reasons[between(0, reasons.length - 1)] });
        }

        return { person, substitute: pool[index % pool.length], periods };
    });
}

/**
 * Records the absences: most people write their own, the rest is written by the personnel officer.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {import('../lib/world.mjs').Person[]} first Who is away today.
 * @param {number} count How many absences.
 * @returns {Promise<void>}
 */
async function writeAbsences(world, organization, first, count) {
    const officer = world.who(organization, 'hr-specialist')[0];
    let made = 0;
    let away = 0;
    let met = 0;
    await world.parallel(planAbsences(world, organization, first, count), 3, async ({ person, substitute, periods }, index) => {
        const byOfficer = index % 3 === 2 && officer && officer.id !== substitute.id;
        const browser = (await world.as(byOfficer ? officer.email : person.email)).in(organization);
        const address = `/api/v1/members/${person.id}/absences`;
        if ((await browser.get(address)).absences.length > 0) {
            return;
        }

        for (const { from, days, note } of periods) {
            try {
                await browser.post(address, { substituteId: substitute.id, startsOn: day(from), endsOn: day(from + days - 1), note });
                made++;
                away += from === 0 ? 1 : 0;
            } catch (error) {
                // Absences recorded before (another run, the people themselves) meet these days.
                if (!(error instanceof ApiError) || !['absence_overlap', 'substitute_absent', 'absence_of_substitute'].includes(error.code)) {
                    throw error;
                }

                met++;
            }
        }
    });
    world.log(`  ${organization}: ${made} absences, ${away} of them today${met ? `, ${met} left out: they met others` : ''}`);
}

/**
 * Adds the roles and the types of units that every organization of the cabinet shares.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @returns {Promise<void>}
 */
async function writeSharedCatalogs(world) {
    const admin = await world.admin();
    const listed = async path => new Set((await admin.all(path)).map(item => item.code.toLowerCase()));
    const knownRoles = await listed('/api/v1/roles');
    await world.parallel(roles.filter(r => !knownRoles.has(r.code)), 1, async role => {
        await world.withStepUp(administrator, browser => browser.post('/api/v1/roles', role));
    }, 'roles');
    const knownTypes = await listed('/api/v1/unit-types');
    await world.parallel(unitTypes.filter(t => !knownTypes.has(t.code.toLowerCase())), 1, async type => {
        await admin.post('/api/v1/unit-types', { ...type, icon: null, isOrganization: false });
    }, 'unit types');
}

/**
 * Sets the people's side of the three organizations up.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @returns {Promise<void>}
 */
export async function run(world) {
    await writeSharedCatalogs(world);
    const permissions = permissionsOf(world);
    const groups = groupsOf(world);
    const away = {
        ORG: ['FIN', 'HR', 'KYIV', 'SUPPORT'].map(unit => oneOf(world, 'ORG', unit)),
        FUND: [oneOf(world, 'FUND', 'FUND-PROJ')],
        NORD: [oneOf(world, 'NORD', 'NORD-SALES')],
    };
    const phones = { ORG: 30, FUND: 7, NORD: 7 };
    const absences = { ORG: 25, FUND: 5, NORD: 5 };
    for (const organization of world.organizations.filter(o => o.code in groups)) {
        const { code } = organization;
        await world.attempt(`${code}: the ЄДРПОУ code`, () => writeCode(world, organization));
        await world.attempt(`${code}: the cards`, () => writeCards(world, code, permissions[code], world.count(phones[code])));
        await world.attempt(`${code}: the groups`, () => writeGroups(world, code, groups[code]));
        await world.attempt(`${code}: the absences`, () => writeAbsences(world, code, away[code], world.count(absences[code])));
    }
}
