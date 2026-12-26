// What the parts about the life of a document after it is written share (registration, resolutions, acquaintance):
// repeatable choices per item, days, and who works where.
import { generator, hash } from './world.mjs';

/** @typedef {import('./world.mjs').World} World */
/** @typedef {import('./world.mjs').Person} Person */

/**
 * The world with random choices of its own, the same for one key whatever ran before: an item of the same key is the
 * same on every run and at every scale, so a rerun meets what it made instead of making it twice.
 * @param {World} world The cabinet.
 * @param {string} key What the choices follow.
 * @returns {World} A view of the world for `pick`, `some`, `between` and `chance` only.
 */
export function diceOf(world, key) {
    const dice = Object.create(world);
    dice.random = generator(hash(key));
    return dice;
}

/**
 * A Kyiv day.
 * @param {number} [ahead] How many days after today (before it when negative).
 * @returns {string} The day as `yyyy-mm-dd`.
 */
export function dayOf(ahead = 0) {
    return new Intl.DateTimeFormat('sv-SE', { timeZone: 'Europe/Kyiv' }).format(new Date(Date.now() + ahead * 86_400_000));
}

/**
 * The nearest weekday at or before a day in the past.
 * @param {number} ago How many days ago.
 * @returns {string} The day as `yyyy-mm-dd`.
 */
export function weekdayBefore(ago) {
    for (let back = ago; ; back++) {
        const day = dayOf(-back);
        if (![0, 6].includes(new Date(`${day}T12:00:00Z`).getUTCDay())) {
            return day;
        }
    }
}

/**
 * Writes a day as Ukrainian documents do.
 * @param {string} day The day as `yyyy-mm-dd`.
 * @returns {string} The day as `dd.mm.yyyy`.
 */
export function written(day) {
    return day.split('-').reverse().join('.');
}

/**
 * The identifiers of a unit and of every unit under it.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string} unitId The unit.
 * @returns {Set<string>} The identifiers.
 */
export function branchOf(world, organization, unitId) {
    // The units come as a tree walked from the top, each with its depth.
    const units = world.units[organization];
    const start = units.findIndex(u => u.id === unitId);
    const branch = new Set([unitId]);
    for (let i = start + 1; start >= 0 && i < units.length && units[i].depth > units[start].depth; i++) {
        branch.add(units[i].id);
    }

    return branch;
}

/**
 * The staff of a unit and of the units under it, without the guests.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string} unitId The unit.
 * @param {...string} roles The roles' codes; none means any.
 * @returns {Person[]} The people.
 */
export function staffOf(world, organization, unitId, ...roles) {
    const branch = branchOf(world, organization, unitId);
    return world.who(organization).filter(p => p.positions.some(at => at.organization === organization
        && branch.has(at.unitId) && at.role !== 'external' && (roles.length === 0 || roles.includes(at.role))));
}

/**
 * The first head of an organization.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @returns {Person} The head.
 */
export function headOf(world, organization) {
    return world.who(organization, 'head')[0];
}

/**
 * The position a person mainly holds in an organization.
 * @param {Person} person The person.
 * @param {string} organization The organization's code.
 * @returns {{ unitId: string, unit: string, role: string, title: string }} The position.
 */
export function positionOf(person, organization) {
    const held = person.positions.filter(p => p.organization === organization);
    return held.find(p => p.isPrimary) ?? held[0];
}

/**
 * The code of the unit a person mainly works in.
 * @param {World} world The cabinet.
 * @param {Person} person The person.
 * @param {string} organization The organization's code.
 * @returns {string} The unit's code.
 */
export function unitCodeOf(world, person, organization) {
    const { unitId } = positionOf(person, organization);
    return world.units[organization].find(u => u.id === unitId).code;
}

/**
 * Finds the approvers of a document: the head of the author's unit, then the head of the organization or a deputy;
 * nobody twice and never the author.
 * @param {World} world The cabinet.
 * @param {World} dice The choices.
 * @param {string} organization The organization's code.
 * @param {Person} author The author.
 * @returns {{ email: string, role: 'Approve' }[][]} The stages.
 */
export function approversOf(world, dice, organization, author) {
    const unitHeads = staffOf(world, organization, positionOf(author, organization).unitId, 'head-of-unit').filter(p => p !== author);
    const top = world.who(organization, 'head', 'deputy-head').filter(p => p !== author);
    const first = unitHeads.length > 0 && dice.chance(0.7) ? dice.pick(unitHeads) : null;
    return [first, dice.pick(top.filter(p => p !== first))].filter(Boolean).map(p => [{ email: p.email, role: 'Approve' }]);
}

/**
 * Logs how many there are of each kind.
 * @param {World} world The cabinet.
 * @param {string} what What was counted.
 * @param {Record<string, number>} counts The counts by name.
 */
export function tell(world, what, counts) {
    world.log(`  ${what}: ${Object.entries(counts).map(([name, count]) => `${name} ${count}`).join(', ')}`);
}

/**
 * Counts one more of a kind.
 * @param {Record<string, number>} counts The counts by name.
 * @param {string} name The kind.
 */
export function count(counts, name) {
    counts[name] = (counts[name] ?? 0) + 1;
}
