// Personal settings: colours, language, notifications by e-mail (off: nobody reads the mail of a demo account), bells
// with different counts, API keys and webhooks.
import { ApiError } from '../lib/client.mjs';
import { Dice, grant } from '../lib/talk-common.mjs';

/** The accounts whose appearance stays the cabinet's own. */
const plain = ['sysadmin@odc.local', 'director@odc.local'];

/**
 * A palette.
 * @param {string} accent The buttons and links.
 * @param {string} background The page.
 * @param {string} surface The cards.
 * @param {string} text The text.
 * @returns {{ accent: string, background: string, surface: string, text: string }} The palette.
 */
const palette = (accent, background, surface, text) => ({ accent, background, surface, text });

/** The colours: the text has a contrast of at least 4.5 and the accent of at least 3 on the page and on the cards. */
const palettes = [
    { light: palette('#0b5cad', '#eaf2fb', '#ffffff', '#0b1f33'), dark: palette('#6cb2ff', '#08111d', '#101d2e', '#e8f1fb') },
    { light: palette('#1f6b3a', '#edf5ee', '#ffffff', '#12261a'), dark: palette('#6fcf8f', '#08130c', '#11201a', '#e7f3ea') },
    { light: palette('#6a3fb5', '#f3eefb', '#ffffff', '#21163a'), dark: palette('#b79cff', '#100b1c', '#1b142c', '#efe9fb') },
    { light: palette('#b3401a', '#fdf1ea', '#ffffff', '#33180d'), dark: palette('#ff9a6b', '#170d08', '#251710', '#fdeee6') },
    { light: palette('#7a5a1e', '#f4eee1', '#fffdf8', '#2b2314'), dark: palette('#e0bd7a', '#14110a', '#211c12', '#f5eedf') },
    { light: palette('#0f6b70', '#e8f4f4', '#ffffff', '#0d2527'), dark: palette('#5fd0d6', '#071314', '#0f2022', '#e4f5f6') },
    { light: palette('#a3214f', '#fbedf2', '#ffffff', '#33101d'), dark: palette('#ff8fb3', '#180a10', '#26121b', '#fde8ef') },
    { light: palette('#39424e', '#eef0f3', '#ffffff', '#15191e'), dark: palette('#b6c2d1', '#0d1014', '#181d23', '#eef2f6') },
    { light: palette('#1d4ed8', '#f1f5f9', '#ffffff', '#0f172a'), dark: null },
    { light: null, dark: palette('#f0b14a', '#121212', '#1e1e1e', '#f5f5f5') },
];

/** The categories of notifications whose e-mails are chosen one by one. */
const categories = ['DocumentsAction', 'DocumentsProgress', 'Chats', 'News', 'Requests'].map(name => name[0].toLowerCase() + name.slice(1));

/**
 * Gives people their own colours and language.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {import('../lib/world.mjs').Person[]} people The people.
 * @returns {Promise<void>}
 */
async function decorate(world, people) {
    const dice = new Dice('appearance');
    const free = people.filter(p => !plain.includes(p.email));
    const coloured = dice.some(free, world.count(60)).map(person => ({ person, colors: dice.pick(palettes) }));
    await world.parallel(coloured, 5, async ({ person, colors }) => {
        await (await world.as(person.email)).put('/api/v1/profile/colors', colors);
    }, 'colours');
    await world.parallel(dice.some(free, world.count(15)), 5, async person => {
        const browser = await world.as(person.email);
        await browser.put('/api/v1/auth/language', { language: 'en' });
        await browser.refresh();
    }, 'people reading in English');
}

/**
 * Turns the e-mails about notifications off for everybody: the addresses of the demo accounts lead nowhere, and a real
 * mail provider would return every message to the cabinet's owner.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {import('../lib/world.mjs').Person[]} people The people.
 * @returns {Promise<void>}
 */
export async function silence(world, people) {
    let changed = 0;
    await world.parallel(people, 5, async person => {
        const browser = await world.as(person.email);
        for (let attempt = 0; ; attempt++) {
            const current = await browser.get('/api/v1/notifications/settings');
            if (categories.every(name => current[name] === 'Off')) {
                return;
            }

            try {
                await browser.put('/api/v1/notifications/settings', {
                    emailEnabled: current.emailEnabled,
                    digestHour: current.digestHour,
                    ...Object.fromEntries(categories.map(name => [name, 'Off'])),
                    revision: current.revision,
                });
                changed++;
                return;
            } catch (error) {
                if (attempt >= 3 || !(error instanceof ApiError) || error.status !== 409) {
                    throw error;
                }
            }
        }
    }, 'notification settings');
    world.log(`  e-mails about notifications turned off: ${changed} accounts changed, ${people.length} asked`);
}

/**
 * Reads and deletes some notifications, so that the bells show different counts.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {import('../lib/world.mjs').Person[]} people The people.
 * @returns {Promise<void>}
 */
async function answerBells(world, people) {
    let read = 0;
    let deleted = 0;
    let cleaned = 0;
    await world.parallel(people, 5, async person => {
        const dice = new Dice(`bell ${person.email}`);
        const mood = dice.random();
        if (mood < 0.2) {
            return;
        }

        const browser = await world.as(person.email);
        const { items } = await browser.get('/api/v1/notifications?Page=1&PageSize=50');
        if (items.length === 0) {
            return;
        }

        const gone = dice.some(items, mood < 0.6 ? dice.between(1, 3) : 0);
        for (const item of gone) {
            await browser.in(item.organizationCode).delete(`/api/v1/notifications/${item.id}`);
            deleted++;
        }

        if (mood > 0.85) {
            await browser.put('/api/v1/notifications/read');
            cleaned++;
        } else {
            for (const item of items.filter(n => !gone.includes(n) && !n.readAt && dice.chance(0.45)).slice(0, 25)) {
                await browser.in(item.organizationCode).put(`/api/v1/notifications/${item.id}/read`);
                read++;
            }
        }
    }, 'bells');
    world.log(`  notifications: ${read} read, ${deleted} deleted, ${cleaned} people read them all`);
}

/**
 * Creates API keys and webhooks. A key and the secret of a webhook are shown once, in answers nothing here keeps.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @returns {Promise<void>}
 */
async function integrate(world) {
    const nord = world.who('NORD', 'head').find(p => p.positions.length === 1);
    const engineers = [world.person('head.dev@odc.local'), world.person('engineer@odc.local')];
    const managers = [world.person('head.it@odc.local'), ...(nord ? [nord] : [])];
    for (const person of engineers) {
        await grant(world, person, ['integrations.use']);
    }

    for (const person of managers) {
        await grant(world, person, ['integrations.use', 'integrations.manage']);
    }

    const keys = [
        [engineers[0], 'Синхронізація з порталом розробки', ['documents.view'], 180],
        [engineers[0], 'Старий скрипт вивантаження', ['documents.view'], 30, 'revoked'],
        [engineers[1], 'Звіт про документи відділу', ['documents.view', 'structure.view'], 90],
        [managers[0], 'Обмін з обліковою системою', ['documents.view', 'documents.create'], 365],
        ...(nord ? [[nord, 'Складська програма', ['documents.view', 'documents.create'], 90]] : []),
    ];
    let made = 0;
    for (const [person, name, scopes, lifetimeDays, fate] of keys) {
        await world.attempt(`API key «${name}»`, async () => {
            const browser = (await world.as(person.email)).in(person.organization);
            const mine = await browser.get('/api/v1/integrations/api-keys');
            if ((mine.items ?? mine).some(k => k.name === name)) {
                return;
            }

            const { id } = await world.withStepUp(person.email, b => b.in(person.organization).post('/api/v1/integrations/api-keys', { name, scopes, lifetimeDays }));
            made++;
            if (fate === 'revoked') {
                await browser.delete(`/api/v1/integrations/api-keys/${id}`);
            }
        });
    }

    // `.example` is reserved: the names pass the server's rule and lead nowhere, so the deliveries show failed attempts.
    const hooks = [
        [managers[0], 'Облікова система', 'https://hooks.oblik.example/odc/documents', ['document.completed', 'document.registered', 'document.annulled'], true],
        [managers[0], 'Канал сповіщень команди', 'https://team.oblik.example/odc', ['document.submitted', 'document.refused'], false],
        ...(nord ? [[nord, 'Складська програма', 'https://sklad.example/odc/events', ['document.approved', 'document.completed'], true]] : []),
    ];
    let hooked = 0;
    for (const [person, name, url, events, isActive] of hooks) {
        await world.attempt(`webhook «${name}»`, async () => {
            const browser = (await world.as(person.email)).in(person.organization);
            const present = await browser.get('/api/v1/integrations/webhooks');
            if ((present.items ?? present).some(w => w.name === name)) {
                return;
            }

            const { id } = await world.withStepUp(person.email, b => b.in(person.organization).post('/api/v1/integrations/webhooks', { name, url, events, isActive }));
            hooked++;
            if (isActive) {
                await browser.post(`/api/v1/integrations/webhooks/${id}/test`);
            }
        });
    }

    world.log(`  integrations: ${made} API keys, ${hooked} webhooks`);
}

/**
 * Sets the profiles up.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @returns {Promise<void>}
 */
export async function run(world) {
    const people = world.people.filter(p => p.canSignIn && p.email.endsWith('@odc.local'));
    // First of all, before anything here makes a notification.
    await silence(world, people);
    await decorate(world, people);
    await answerBells(world, people);
    await integrate(world);
}
