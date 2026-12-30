// What the parts about communication share: texts with variants, forms with several files, permissions.
import { createHash } from 'node:crypto';
import { ApiError, sleep } from './client.mjs';
import { generator, hash } from './world.mjs';

/** A repeatable source of choices of its own: work that runs in parallel must not share the world's one. */
export class Dice {
    /** @param {string} seed What the choices follow. */
    constructor(seed) {
        this.random = generator(hash(seed));
    }

    /**
     * Picks an item.
     * @template T
     * @param {T[]} items The items.
     * @returns {T} One of them.
     */
    pick(items) {
        return items[Math.floor(this.random() * items.length)];
    }

    /**
     * Picks several different items in a random order.
     * @template T
     * @param {T[]} items The items.
     * @param {number} [count] How many; all of them (shuffled) when left out.
     * @returns {T[]} The chosen ones.
     */
    some(items, count = items.length) {
        const rest = [...items];
        const chosen = [];
        while (chosen.length < count && rest.length > 0) {
            chosen.push(rest.splice(Math.floor(this.random() * rest.length), 1)[0]);
        }

        return chosen;
    }

    /**
     * A whole number between two bounds, both included.
     * @param {number} from The least.
     * @param {number} to The most.
     * @returns {number} The number.
     */
    between(from, to) {
        return from + Math.floor(this.random() * (to - from + 1));
    }

    /**
     * Whether a chance comes true.
     * @param {number} probability From 0 to 1.
     * @returns {boolean} Whether it does.
     */
    chance(probability) {
        return this.random() < probability;
    }

    /**
     * Writes a text out: `{a|b}` becomes one of its variants, `%name` the value of a slot.
     * @param {string} text The pattern.
     * @param {Record<string, string>} [slots] The values.
     * @returns {string} The text.
     */
    write(text, slots = {}) {
        return text
            .replace(/\{([^{}]*)\}/g, (_, variants) => this.pick(variants.split('|')))
            .replace(/%([a-z]+)/g, (whole, name) => slots[name] ?? whole);
    }
}

/**
 * An identifier made from a text, so that a repeated run sends the same one.
 * @param {string} text The text.
 * @returns {string} A UUID.
 */
export function uuid(text) {
    const hex = createHash('sha256').update(text).digest('hex');
    return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-4${hex.slice(13, 16)}-8${hex.slice(17, 20)}-${hex.slice(20, 32)}`;
}

/**
 * A multipart form with any number of files.
 * @param {Record<string, string>} values The fields.
 * @param {{ data: Buffer, name: string, type: string }[]} [files] The files, sent in the field `files`.
 * @returns {() => FormData} A function that builds the form (a request may be sent again).
 */
export function fields(values, files = []) {
    return () => {
        const body = new FormData();
        for (const [name, value] of Object.entries(values)) {
            body.append(name, value);
        }

        for (const file of files) {
            body.append('files', new Blob([file.data], { type: file.type }), file.name);
        }

        return body;
    };
}

/**
 * Makes sure a demo person holds permissions of their own beside those of their role: the predefined roles give the
 * requests, the news and the integrations to the system administrator alone. Only `@odc.local` accounts are changed.
 * @param {import('./world.mjs').World} world The cabinet.
 * @param {import('./world.mjs').Person} person The person, who works in one organization only.
 * @param {string[]} permissions The codes of the permissions.
 * @returns {Promise<boolean>} Whether they hold them now.
 */
export async function grant(world, person, permissions) {
    if (!person.email.endsWith('@odc.local')) {
        return false;
    }

    const done = await world.attempt(`permissions of ${person.email}`, async () => {
        for (let attempt = 0; ; attempt++) {
            try {
                return await world.withStepUp('sysadmin@odc.local', async admin => {
                    const there = admin.in(person.organization);
                    const card = await there.get(`/api/v1/users/${person.id}`);
                    if (permissions.every(code => card.effectivePermissions.includes(code))) {
                        return true;
                    }

                    await there.put(`/api/v1/users/${person.id}`, {
                        email: card.email,
                        lastName: card.lastName,
                        firstName: card.firstName,
                        middleName: card.middleName,
                        phoneNumber: card.phoneNumber,
                        taxNumber: card.taxNumber,
                        positions: card.positions.map(p => ({ unitId: p.unitId, roleId: p.roleId, title: p.title, isPrimary: p.isPrimary })),
                        grantedPermissions: [...new Set([...card.grantedPermissions, ...permissions])],
                        deniedPermissions: card.deniedPermissions.filter(code => !permissions.includes(code)),
                        revision: card.revision,
                    });
                    return true;
                });
            } catch (error) {
                // 409: the account changed meanwhile. 400: another run used this step's code of the administrator.
                const taken = error instanceof ApiError && error.status === 400 && error.message.includes('/step-up');
                if (attempt >= (taken ? 2 : 5) || (!taken && !(error instanceof ApiError && error.status === 409))) {
                    throw error;
                }

                await sleep(taken ? 31_000 - (Date.now() % 30_000) : 2000);
            }
        }
    });
    if (!done) {
        return false;
    }

    // The permissions travel in the access token: saving the language the person has already issues it anew.
    const browser = await world.as(person.email);
    const context = await browser.refresh();
    if (!permissions.every(code => context.user.permissions?.includes(code))) {
        await browser.put('/api/v1/auth/language', { language: context.language });
        await browser.refresh();
    }

    return true;
}

/**
 * The people of an organization's units who can sign in and do not work elsewhere.
 * @param {import('./world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string[]} codes The units' codes.
 * @returns {import('./world.mjs').Person[]} The people.
 */
export function staff(world, organization, codes) {
    const units = new Set(codes.map(code => world.unit(organization, code).id));
    return world.who(organization).filter(p => p.positions.some(x => units.has(x.unitId)));
}

/**
 * Escapes a text for HTML.
 * @param {string} text The text.
 * @returns {string} The markup.
 */
export const html = text => text.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
