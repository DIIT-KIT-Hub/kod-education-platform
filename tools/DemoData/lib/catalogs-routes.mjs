// The shared (base) routes of the demo organizations and the personal ones of their authors.
import { oneOf, ordinaryStaff, staffOf } from './catalogs-staff.mjs';

/** A person on a stage. */
const by = (person, role) => ({ userId: person.id, role });

/**
 * A stage of a route.
 * @param {object[]} participants Who acts.
 * @param {number | null} [daysLimit] The days they have.
 * @param {object[]} [conditions] When the stage is there.
 * @returns {object} The stage.
 */
const stage = (participants, daysLimit = null, conditions = []) => ({ participants, daysLimit, conditions });

/** A condition of a stage. */
const when = (field, operator, ...values) => ({ field, operator, values: values.map(String) });

/**
 * The shared routes of an organization.
 * @param {import('./world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {{ types: Map<string, object>, groups: Map<string, string> }} catalogs The types by their codes and the groups' identifiers by their names.
 * @returns {{ name: string, forType?: string, signature?: object, stages: () => object[] }[]} The routes; the stages are built one by one, so a missing person spoils one route.
 */
export function sharedRoutes(world, organization, catalogs) {
    const head = (unit, ...held) => oneOf(world, organization, unit, ...held);
    const inGroup = (name, role) => {
        if (!catalogs.groups.has(name)) {
            throw new Error(`There is no group «${name}»: run the part "structure" first.`);
        }

        return { sourceKind: 'Group', sourceId: catalogs.groups.get(name), role };
    };
    const inPosition = (unit, held, role) => ({
        sourceKind: 'Position',
        sourceId: world.unit(organization, unit).id,
        roleId: world.roles.find(r => r.code === held).id,
        role,
    });
    const director = organization === 'NORD' ? world.who('NORD', 'head')[0] : world.person(organization === 'FUND' ? 'fund@odc.local' : 'director@odc.local');
    const container = { signatureFormat: 'AsicE', signaturePackaging: 'Detached', signatureLevel: 'B-LT' };
    if (organization === 'FUND') {
        return [
            {
                name: 'Рішення правління',
                stages: () => [stage([inGroup('Правління фонду', 'Approve')], 5), stage([by(head('FUND', 'deputy-head'), 'Approve')], 3), stage([by(director, 'Sign')], 3), stage([by(head('FUND-VOL'), 'Inform')])],
            },
            {
                name: 'Заявка на грант: погодження за сумою',
                forType: 'GRANT-APPLICATION',
                stages: () => [
                    stage([by(head('FUND-PROJ'), 'Approve')], 3),
                    stage([by(head('FUND-FIN'), 'Approve')], 3, [when('amount', 'GreaterOrEqual', 100000)]),
                    stage([inPosition('FUND', 'deputy-head', 'Approve')], 5, [when('amount', 'GreaterOrEqual', 1000000)]),
                    stage([by(head('FUND-VOL'), 'Inform')]),
                ],
            },
            {
                name: 'Договір пожертви',
                forType: 'DONATION-AGREEMENT',
                stages: () => [stage([by(head('FUND-FIN'), 'Approve')], 2), stage([by(director, 'Sign')], 5), stage([by(head('FUND-BOARD', 'records-clerk'), 'Acknowledge')], 2)],
            },
            {
                name: 'Звіт фонду',
                stages: () => [stage([by(head('FUND-FIN'), 'Approve'), by(head('FUND-PROJ'), 'Approve')], 5), stage([inGroup('Координатори проєктів', 'Acknowledge')], 5)],
            },
        ];
    }

    if (organization === 'NORD') {
        return [
            {
                name: 'Наказ по товариству',
                stages: () => [stage([by(head('NORD-LEGAL'), 'Approve')], 2), stage([by(director, 'Sign')], 3), stage([by(head('NORD-MGMT', 'records-clerk'), 'Acknowledge')], 1)],
            },
            {
                name: 'Відвантаження товару',
                forType: 'SHIPMENT-REQUEST',
                stages: () => [
                    stage([by(head('NORD-SALES'), 'Approve')], 1),
                    stage([by(head('NORD-ACC'), 'Approve')], 2, [when('deferred', 'IsTrue')]),
                    stage([by(head('NORD-MGMT', 'deputy-head'), 'Approve')], 2, [when('amount', 'GreaterThan', 300000)]),
                    stage([by(head('NORD-WH'), 'Acknowledge')], 1),
                ],
            },
            {
                name: 'Договір поставки',
                forType: 'SALE-CONTRACT',
                stages: () => [
                    stage([by(head('NORD-LEGAL'), 'Approve')], 3),
                    stage([by(head('NORD-MGMT', 'deputy-head'), 'Approve')], 3, [when('$amount', 'GreaterThan', 200000)]),
                    stage([by(director, 'Sign')], 5),
                    stage([by(head('NORD-ACC'), 'Seal')], 2),
                ],
            },
            {
                name: 'Розгляд рекламації',
                forType: 'CLAIM',
                stages: () => [stage([by(head('NORD-WH'), 'Approve')], 2, [when('reason', 'In', 'Пошкодження', 'Нестача')]), stage([by(head('NORD-SALES'), 'Approve')], 3), stage([by(head('NORD-ACC'), 'Inform')])],
            },
        ];
    }

    const branch = unit => stage([by(head(unit), 'Approve')], 2, [when('$unit', 'Equal', world.unit('ORG', unit).id)]);
    return [
        {
            name: 'Наказ по організації',
            stages: () => [stage([by(head('LEGAL'), 'Approve')], 2), stage([by(director, 'Sign')], 3), stage([inGroup('Керівники департаментів', 'Acknowledge')], 5), stage([by(head('OFFICE'), 'Inform')])],
        },
        {
            name: 'Службова записка керівництву',
            stages: () => [stage([inPosition('MGMT', 'deputy-head', 'Approve')], 3), stage([inGroup('Канцелярія', 'Acknowledge')], 2)],
        },
        {
            name: 'Закупівля: погодження за сумою',
            forType: 'PROCUREMENT-REQUEST',
            stages: () => [
                stage([by(head('PROC'), 'Approve')], 2),
                stage([by(head('PLAN'), 'Approve')], 3, [when('amount', 'GreaterOrEqual', 50000)]),
                stage([inGroup('Комісія із закупівель', 'Approve')], 5, [when('amount', 'GreaterOrEqual', 200000), when('urgent', 'IsFalse')]),
                stage([by(head('IT'), 'Approve')], 2, [when('category', 'Equal', 'Програмне забезпечення')]),
                stage([by(world.person('deputy@odc.local'), 'Approve')], 3),
                stage([by(head('ACC'), 'Inform')]),
            ],
        },
        {
            name: 'Договір постачання: погодження за сумою',
            forType: 'SUPPLY-CONTRACT',
            signature: container,
            stages: () => [
                stage([by(head('LEGAL'), 'Approve'), by(head('PROC'), 'Approve')], 3),
                stage([by(head('FIN'), 'Approve')], 3, [when('$amount', 'GreaterOrEqual', 100000)]),
                stage([by(head('SEC'), 'Approve')], 3, [when('$amount', 'GreaterThan', 1000000)]),
                stage([by(director, 'Sign')], 5),
                stage([by(head('OFFICE'), 'Seal')], 2),
                stage([by(head('ACC'), 'Inform')]),
            ],
        },
        {
            name: 'Договір про надання послуг',
            forType: 'SERVICE-AGREEMENT',
            stages: () => [stage([inGroup('Юрисконсульти', 'Approve')], 3), stage([by(head('ACC'), 'Approve')], 3), stage([by(world.person('deputy@odc.local'), 'Sign')], 5), stage([by(head('OFFICE'), 'Inform')])],
        },
        {
            name: 'Вихідний лист',
            stages: () => [stage([by(head('OFFICE'), 'Approve')], 1), stage([by(director, 'Sign')], 2)],
        },
        {
            name: 'Кадровий наказ організації',
            signature: container,
            stages: () => [stage([by(head('HR'), 'Approve')], 2), stage([by(head('LEGAL'), 'Approve')], 2), stage([by(director, 'Sign')], 3), stage([by(world.person('hr@odc.local'), 'Acknowledge'), by(head('ACC'), 'Acknowledge')], 3)],
        },
        {
            name: 'Заява працівника',
            stages: () => [stage([by(head('HR'), 'Approve')], 3), stage([by(world.person('hr@odc.local'), 'Acknowledge')], 2)],
        },
        {
            name: 'Доступ до інформаційних систем',
            forType: 'ACCESS-REQUEST',
            stages: () => [
                stage([by(head('SEC'), 'Approve')], 2),
                stage([by(head('IT'), 'Approve')], 2, [when('level', 'In', 'Редагування', 'Адміністрування')]),
                stage([by(head('DEV'), 'Approve')], 2, [when('system', 'Equal', 'Середовище розробки')]),
                stage([by(head('SUPPORT'), 'Acknowledge')], 1),
            ],
        },
        {
            name: 'Технічне завдання на розробку',
            forType: 'TECHNICAL-TASK',
            stages: () => [
                stage([by(head('DEV'), 'Approve'), by(head('QA'), 'Approve')], 4),
                stage([by(head('DATA'), 'Approve')], 3, [when('effort', 'GreaterThan', 200), when('priority', 'NotEqual', 'Низький')]),
                stage([by(head('IT'), 'Approve')], 3),
                stage(staffOf(world, 'ORG', 'DEV-WEB', 'employee').filter(p => p.id !== head('DEV').id).slice(0, 3).map(p => by(p, 'Inform'))),
            ],
        },
        {
            name: 'Авансовий звіт',
            forType: 'EXPENSE-REPORT',
            stages: () => [stage([inPosition('ACC', 'head-of-unit', 'Approve')], 3), stage([by(head('FIN', 'deputy-head-of-unit'), 'Approve')], 3, [when('spent', 'GreaterThan', 20000)])],
        },
        {
            name: 'Протокол наради: ознайомлення учасників',
            stages: () => [stage([by(world.person('deputy@odc.local'), 'Approve')], 2), stage([by(head('FIN'), 'Acknowledge'), by(head('IT'), 'Acknowledge'), by(head('HR'), 'Acknowledge'), by(head('LEGAL'), 'Acknowledge')], 3), stage([by(head('OFFICE'), 'Inform')])],
        },
        {
            name: 'Документи філій',
            stages: () => [
                branch('LVIV'),
                branch('KYIV'),
                branch('ODESA'),
                stage([by(head('LEGAL'), 'Approve')], 3, [when('$type', 'In', ...['CONTRACT', 'ACT', 'REGULATION'].map(code => catalogs.types.get(code).id))]),
                stage([by(world.person('deputy@odc.local'), 'Approve')], 3),
                stage([by(head('OFFICE'), 'Inform')]),
            ],
        },
        {
            name: 'Положення та інструкції',
            stages: () => [stage([inGroup('Юрисконсульти', 'Approve')], 5), stage([by(director, 'Sign')], 5), stage([inGroup('Керівники департаментів', 'Acknowledge'), inGroup('Керівники філій та представництв', 'Acknowledge')], 10)],
        },
    ];
}

/** The names authors give to routes of their own; `signs` — the last person signs. */
const personalNames = [
    { name: 'Мій звичайний маршрут' },
    { name: 'Щотижневий звіт' },
    { name: 'Погодження з керівником' },
    { name: 'Лист партнерам', signs: true },
    { name: 'Рахунки на оплату' },
    { name: 'Заявки відділу' },
    { name: 'Договори до 50 тис. грн', signs: true },
    { name: 'Швидке погодження' },
    { name: 'Матеріали для наради' },
    { name: 'Плани роботи на місяць' },
];

/**
 * Plans the personal routes: a few authors of each organization, one or two routes each, through people close to them.
 * @param {import('./world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {number} count How many authors.
 * @returns {{ author: import('./world.mjs').Person, routes: { name: string, stages: object[] }[] }[]} The routes by their authors.
 */
export function personalRoutes(world, organization, count) {
    const staff = ordinaryStaff(world, organization);
    const heads = staff.filter(p => p.worksIn(organization, 'head-of-unit', 'deputy-head'));
    const step = Math.max(1, Math.floor(staff.length / count));
    const authors = staff.filter((_, i) => i % step === 0).slice(0, count);
    return authors.map((author, index) => {
        const unit = author.positions[0].unitId;
        const near = staff.filter(p => p.id !== author.id && p.positions.some(at => at.unitId === unit));
        const routes = [index, index + 3].slice(0, index % 2 === 0 ? 2 : 1).map((at, second) => {
            const { name, signs } = personalNames[at % personalNames.length];
            const chosen = [near[second % Math.max(1, near.length)], heads[(index * 3 + second) % heads.length], heads[(index * 5 + second + 1) % heads.length]]
                .filter((p, i, all) => p && p.id !== author.id && all.findIndex(other => other?.id === p.id) === i);
            const stages = chosen.map((p, i) => stage([by(p, i === chosen.length - 1 && signs ? 'Sign' : 'Approve')], i % 2 === 0 ? 2 : null));
            const last = heads.find(p => p.id !== author.id && !chosen.includes(p));
            if (last && index % 3 === 0) {
                stages.push(stage([by(last, second === 0 ? 'Acknowledge' : 'Inform')]));
            }

            return { name, stages };
        });
        return { author, routes };
    });
}
