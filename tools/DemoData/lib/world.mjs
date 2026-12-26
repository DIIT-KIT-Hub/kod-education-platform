// What every part of the seeding shares: the people of the demo cabinet, their sign-ins, the state kept between runs.
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname } from 'node:path';
import { ApiError, Browser, sleep } from './client.mjs';
import { form, hash, png, types } from './files.mjs';
import { stepNow, totp } from './totp.mjs';

/** The demo administrator of the full volume (`DemoPopulation.AdministratorEmail`). */
export const administrator = 'sysadmin@odc.local';

/** A person of the demo cabinet as the tool knows them. */
export class Person {
    /**
     * @param {object} card The user card.
     * @param {string} organization The code of the organization the card was read in.
     * @param {Map<string, string>} roleCodes The roles' codes by their identifiers.
     */
    constructor(card, organization, roleCodes) {
        this.id = card.id;
        this.email = card.email;
        this.name = card.fullName;
        this.lastName = card.lastName;
        this.firstName = card.firstName;
        this.isActive = card.isActive;
        this.awaitsActivation = card.awaitsActivation;
        /** The positions by organization: unit, role code, title. */
        this.positions = [];
        this.add(card, organization, roleCodes);
    }

    /**
     * Adds the positions of a card read in an organization.
     * @param {object} card The user card.
     * @param {string} organization The organization's code.
     * @param {Map<string, string>} roleCodes The roles' codes by their identifiers.
     */
    add(card, organization, roleCodes) {
        for (const position of card.positions) {
            this.positions.push({
                organization,
                unitId: position.unitId,
                unit: position.unitName,
                role: roleCodes.get(position.roleId) ?? position.roleName,
                title: position.title,
                isPrimary: position.isPrimary,
            });
        }
    }

    /** The organization of the first position. */
    get organization() {
        return this.positions[0]?.organization ?? null;
    }

    /** Whether the person can sign in with the demo password. */
    get canSignIn() {
        return this.isActive && !this.awaitsActivation;
    }

    /**
     * Whether the person holds a role in an organization.
     * @param {string} organization The organization's code.
     * @param {...string} roles The roles' codes; none means any.
     * @returns {boolean} Whether they do.
     */
    worksIn(organization, ...roles) {
        return this.positions.some(p => p.organization === organization && (roles.length === 0 || roles.includes(p.role)));
    }
}

/** The demo cabinet and the tool's way into it. */
export class World {
    /**
     * @param {{ url: string, state: string, password: string, scale: number, log?: (line: string) => void }} options The settings.
     */
    constructor(options) {
        this.url = options.url.replace(/\/+$/, '');
        this.statePath = options.state;
        this.password = options.password;
        this.scale = options.scale;
        this.log = options.log ?? (line => console.log(line));
        /** What is kept between runs: the authenticators' keys, the parts that are done, identifiers the parts share. */
        this.state = existsSync(this.statePath) ? JSON.parse(readFileSync(this.statePath, 'utf8')) : {};
        this.state.url ??= this.url;
        this.state.accounts ??= {};
        this.state.done ??= {};
        this.state.shared ??= {};
        if (this.state.url !== this.url) {
            throw new Error(`The state file ${this.statePath} belongs to ${this.state.url}: name another one for ${this.url}.`);
        }

        /** @type {Map<string, { browser: Promise<Browser>, since: number }>} */
        this.sessions = new Map();
        /** @type {Person[]} */
        this.people = [];
        /** @type {{ id: string, code: string, name: string }[]} */
        this.organizations = [];
        /** The units of each organization by its code. */
        this.units = {};
        /** The roles of the catalog. */
        this.roles = [];
        this.random = generator(20261226);
        this.problems = 0;
    }

    /** Saves the state. */
    save() {
        mkdirSync(dirname(this.statePath), { recursive: true });
        writeFileSync(this.statePath, JSON.stringify(this.state, null, 1), { mode: 0o600 });
    }

    /**
     * A number of something, scaled by `--scale`.
     * @param {number} count The number at scale 1.
     * @returns {number} At least one.
     */
    count(count) {
        return Math.max(1, Math.round(count * this.scale));
    }

    /**
     * The next unused code of an account's authenticator: a code works once, so a used step is waited out.
     * @param {string} email The account.
     * @returns {Promise<string>} The code.
     */
    async code(email) {
        const account = this.state.accounts[email];
        for (;;) {
            const step = stepNow();
            if (step > (account.lastStep ?? 0)) {
                account.lastStep = step;
                this.save();
                return totp(account.key, step);
            }

            await sleep(1000);
        }
    }

    /**
     * Signs a demo account in: the demo password, then the authenticator, which the first sign-in connects, then a
     * profile photo when the account has none.
     * @param {string} email The account.
     * @returns {Promise<Browser>} The signed-in browser.
     */
    as(email) {
        // A sign-in nobody touched for an hour ends (only a person's own activity moves that end, and the tool does not
        // pretend to be one), so in a long run a session older than forty minutes gives way to a new sign-in.
        const known = this.sessions.get(email);
        if (known && Date.now() - known.since < 40 * 60_000) {
            return known.browser;
        }

        const entry = { browser: this.signIn(email), since: Date.now() };
        this.sessions.set(email, entry);
        entry.browser.catch(() => {
            if (this.sessions.get(email) === entry) {
                this.sessions.delete(email);
            }
        });
        return entry.browser;
    }

    /**
     * Signs in.
     * @param {string} email The account.
     * @returns {Promise<Browser>} The signed-in browser.
     */
    async signIn(email) {
        const browser = new Browser(this.url);
        await browser.refresh();
        const login = await browser.json('POST', '/api/v1/auth/login', { email, password: this.password, rememberMe: false });
        this.state.accounts[email] ??= {};
        if (login.next === 'Setup') {
            const setup = await browser.json('GET', '/api/v1/auth/login/authenticator');
            this.state.accounts[email].key = setup.sharedKey;
            this.save();
            await browser.json('POST', '/api/v1/auth/login/authenticator', { code: await this.code(email), rememberMe: false });
        } else if (login.next === 'TwoFactor') {
            if (!this.state.accounts[email].key) {
                throw new Error(`${email} already has an authenticator the state file ${this.statePath} does not know.`);
            }

            // Another run of the tool may have used this step's code already (a code works once): the next step's is tried,
            // twice at most, since wrong codes are counted.
            for (let attempt = 0; ; attempt++) {
                try {
                    await browser.json('POST', '/api/v1/auth/login/two-factor', { code: await this.code(email), rememberMe: false });
                    break;
                } catch (error) {
                    if (attempt >= 2 || !(error instanceof ApiError) || error.status !== 400) {
                        throw error;
                    }

                    await sleep(31_000 - (Date.now() % 30_000));
                }
            }
        } else {
            throw new Error(`${email}: an unexpected step after the password: ${login.next}`);
        }

        await browser.refresh();
        if (!browser.context.user.photoId) {
            await browser.json('PUT', '/api/v1/profile/photo', form('file', png(email), 'photo.png', types.png), [200, 204]);
            await browser.refresh();
        }

        return browser;
    }

    /**
     * Confirms the second factor again in a sign-in, which the dangerous changes ask for (403 `step_up_required`).
     * @param {string} email The account.
     * @returns {Promise<void>}
     */
    async stepUp(email) {
        const browser = await this.as(email);
        await browser.json('POST', '/api/v1/auth/step-up', { code: await this.code(email) });
    }

    /**
     * Runs a change that may ask for the second factor again, confirming it when it does.
     * @template T
     * @param {string} email The account.
     * @param {(browser: Browser) => Promise<T>} change The change.
     * @returns {Promise<T>} Its result.
     */
    async withStepUp(email, change) {
        const browser = await this.as(email);
        try {
            return await change(browser);
        } catch (error) {
            if (!(error instanceof ApiError) || error.code !== 'step_up_required') {
                throw error;
            }

            await this.stepUp(email);
            return await change(browser);
        }
    }

    /** The administrator's browser at the plain addresses (the first organization). */
    admin() {
        return this.as(administrator);
    }

    /** Reads the organizations, their units, the roles and everybody who works there. */
    async load() {
        const admin = await this.admin();
        const organizations = await admin.get('/api/v1/organizations');
        this.organizations = (organizations.items ?? organizations).filter(o => o.state === 'Active').map(o => ({ id: o.id, code: o.code, name: o.name }));
        this.roles = await admin.get('/api/v1/users/roles');
        const roleCodes = new Map(this.roles.map(r => [r.id, r.code]));
        const byId = new Map();
        for (const organization of this.organizations) {
            const there = admin.in(organization.code);
            this.units[organization.code] = await there.get('/api/v1/users/units');
            const listed = await there.all('/api/v1/users');
            await this.parallel(listed, 6, async item => {
                const card = await there.get(`/api/v1/users/${item.id}`);
                const known = byId.get(card.id);
                if (known) {
                    known.add(card, organization.code, roleCodes);
                } else {
                    byId.set(card.id, new Person(card, organization.code, roleCodes));
                }
            });
        }

        this.people = [...byId.values()].filter(p => p.positions.length > 0).sort((a, b) => a.email.localeCompare(b.email));
        this.log(`people: ${this.people.length} in ${this.organizations.map(o => o.code).join(', ')}`);
    }

    /**
     * The people who can sign in and hold a role in an organization.
     * @param {string} organization The organization's code.
     * @param {...string} roles The roles' codes; none means any role but the guests' (`external`).
     * @returns {Person[]} The people, the same order on every run.
     */
    who(organization, ...roles) {
        return this.people.filter(p => p.canSignIn && p.email.endsWith('@odc.local')
            && (roles.length === 0 ? p.worksIn(organization) && !p.worksIn(organization, 'external') : p.worksIn(organization, ...roles)));
    }

    /**
     * A person by the address.
     * @param {string} email The address.
     * @returns {Person} The person.
     */
    person(email) {
        const found = this.people.find(p => p.email === email);
        if (!found) {
            throw new Error(`Nobody has the address ${email}: was the cabinet started with Seed:DemoVolume=Full?`);
        }

        return found;
    }

    /**
     * A unit of an organization by its code.
     * @param {string} organization The organization's code.
     * @param {string} code The unit's code.
     * @returns {{ id: string, code: string, name: string }} The unit.
     */
    unit(organization, code) {
        const found = this.units[organization]?.find(u => u.code === code);
        if (!found) {
            throw new Error(`The organization ${organization} has no unit ${code}.`);
        }

        return found;
    }

    /**
     * Picks an item, the same one on every run.
     * @template T
     * @param {T[]} items The items.
     * @returns {T} One of them.
     */
    pick(items) {
        return items[Math.floor(this.random() * items.length)];
    }

    /**
     * Picks several different items.
     * @template T
     * @param {T[]} items The items.
     * @param {number} count How many (at most all of them).
     * @returns {T[]} The chosen ones.
     */
    some(items, count) {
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
     * Runs work on every item, a few at once. A failure of one item is counted and logged, the others go on.
     * @template T
     * @param {T[]} items The items.
     * @param {number} atOnce How many run at once.
     * @param {(item: T, index: number) => Promise<void>} work The work.
     * @param {string} [what] What the items are, for the log.
     * @returns {Promise<number>} How many succeeded.
     */
    async parallel(items, atOnce, work, what = null) {
        let next = 0;
        let done = 0;
        let failed = 0;
        const runner = async () => {
            while (next < items.length) {
                const index = next++;
                try {
                    await work(items[index], index);
                    done++;
                } catch (error) {
                    failed++;
                    this.problems++;
                    if (failed <= 5) {
                        this.log(`  ! ${what ?? 'item'} ${index + 1}: ${error.message.replace(/\s+/g, ' ').slice(0, 400)}`);
                    }
                }

                if (what && (done + failed) % 50 === 0) {
                    this.log(`  ${what}: ${done + failed}/${items.length}`);
                }
            }
        };
        await Promise.all(Array.from({ length: Math.min(atOnce, items.length) }, runner));
        if (what) {
            this.log(`  ${what}: ${done} made${failed ? `, ${failed} failed` : ''}`);
        }

        return done;
    }

    /**
     * Tries a step that may be refused without spoiling the rest; the refusal is counted and logged.
     * @template T
     * @param {string} what What is tried, for the log.
     * @param {() => Promise<T>} step The step.
     * @returns {Promise<T | null>} Its result, or null when it failed.
     */
    async attempt(what, step) {
        try {
            return await step();
        } catch (error) {
            this.problems++;
            this.log(`  ! ${what}: ${error.message.replace(/\s+/g, ' ').slice(0, 400)}`);
            return null;
        }
    }
}

/**
 * A generator of numbers from 0 to 1 that gives the same row on every run (mulberry32).
 * @param {number} seed The seed.
 * @returns {() => number} The generator.
 */
export function generator(seed) {
    let state = seed >>> 0;
    return () => {
        state = (state + 0x6d2b79f5) >>> 0;
        let t = state;
        t = Math.imul(t ^ (t >>> 15), t | 1);
        t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
        return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
    };
}

export { hash };
