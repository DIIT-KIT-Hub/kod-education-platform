// What the parts "structure" and "catalogs" share: people by their unit and role, the day in Kyiv, small lookups.
import { ApiError } from './client.mjs';

/**
 * The people who can sign in and hold a position in a unit, the same order on every run.
 * @param {import('./world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string} unit The unit's code.
 * @param {...string} roles The roles' codes; none means any.
 * @returns {import('./world.mjs').Person[]} The people.
 */
export function staffOf(world, organization, unit, ...roles) {
    const { id } = world.unit(organization, unit);
    return world.people.filter(p => p.canSignIn && p.positions.some(at => at.organization === organization && at.unitId === id
        && at.role !== 'external' && (roles.length === 0 || roles.includes(at.role))));
}

/**
 * The first person of a unit with a role.
 * @param {import('./world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string} unit The unit's code.
 * @param {...string} roles The roles' codes; none means the head of the unit.
 * @returns {import('./world.mjs').Person} The person.
 */
export function oneOf(world, organization, unit, ...roles) {
    const wanted = roles.length > 0 ? roles : ['head-of-unit'];
    const found = staffOf(world, organization, unit, ...wanted)[0];
    if (!found) {
        throw new Error(`Nobody in ${organization}/${unit} holds ${wanted.join(' or ')}.`);
    }

    return found;
}

/**
 * The people who work in an organization first of all: no guests, no heads of the organization, no system administrator.
 * @param {import('./world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @returns {import('./world.mjs').Person[]} The people.
 */
export function ordinaryStaff(world, organization) {
    return world.who(organization).filter(p => p.organization === organization && !p.worksIn(organization, 'system-admin', 'head'));
}

/**
 * A day in Kyiv as the API writes it.
 * @param {number} [after] How many days from today.
 * @returns {string} The day, `yyyy-MM-dd`.
 */
export function day(after = 0) {
    const today = new Date(`${new Date().toLocaleDateString('en-CA', { timeZone: 'Europe/Kyiv' })}T00:00:00Z`);
    today.setUTCDate(today.getUTCDate() + after);
    return today.toISOString().slice(0, 10);
}

/**
 * Creates something that an earlier run, or somebody else, may have made already.
 * @param {import('./world.mjs').World} world The cabinet, whose log tells what was left out.
 * @param {string} name What is created.
 * @param {() => Promise<any>} create The creation.
 * @returns {Promise<boolean>} Whether it was created now.
 */
export async function unlessTaken(world, name, create) {
    try {
        await create();
        return true;
    } catch (error) {
        if (error instanceof ApiError && error.status === 409 && error.code?.endsWith('_taken')) {
            world.log(`  «${name}» is left out: ${error.code}`);
            return false;
        }

        throw error;
    }
}
