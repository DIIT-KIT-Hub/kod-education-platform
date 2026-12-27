// The chats: people of the units and projects write to one another, share files, react, correct and delete messages,
// and leave some of them unread. The API dates every message by the moment it is sent, so all of them are new.
import { ApiError, sleep } from '../lib/client.mjs';
import { docx, png, types } from '../lib/files.mjs';
import { Dice, fields, html, staff, uuid } from '../lib/talk-common.mjs';
import { corrections, crowds, endings, own, pairs, slots } from '../lib/talk-dialogues.mjs';

/** The group chats: the organization, the title, the units whose people take part, how many of them at most, whose guests. */
const groups = [
    ['ORG', 'Керівники підрозділів', ['MGMT', 'IT', 'FIN', 'HR', 'LEGAL', 'COMM', 'ADMIN', 'LVIV', 'KYIV', 'ODESA'], 14],
    ['ORG', 'Канцелярія', ['OFFICE'], 8],
    ['ORG', 'Кадри та навчання', ['HR', 'TRAINING'], 9],
    ['ORG', 'Бухгалтерія', ['ACC', 'FIN'], 8],
    ['ORG', 'Бюджет наступного року', ['PLAN', 'FIN', 'PROC', 'MGMT'], 10],
    ['ORG', 'ІТ: загальний', ['IT', 'DEV', 'DEV-WEB', 'DATA', 'QA', 'SUPPORT'], 20],
    ['ORG', 'Розробка та тестування', ['DEV', 'DEV-WEB', 'QA'], 12],
    ['ORG', 'Чергові служби підтримки', ['SUPPORT'], 6],
    ['ORG', 'Договори та закупівлі', ['LEGAL', 'PROC', 'ACC'], 10],
    ['ORG', 'Переїзд архіву', ['ARCHIVE', 'ADMIN', 'OFFICE', 'FLEET'], 9],
    ['ORG', 'Київське представництво', ['KYIV', 'KYIV-SALES', 'KYIV-SERVICE'], 10],
    ['ORG', 'Одеська філія', ['ODESA', 'ODESA-SALES'], 7],
    ['ORG', 'Львівська філія', ['LVIV', 'SALES'], 9],
    ['ORG', 'Продажі: усі філії', ['SALES', 'KYIV-SALES', 'ODESA-SALES'], 12],
    ['ORG', 'Річний звіт: робоча група', ['COMM', 'PLAN', 'DATA', 'MGMT'], 9],
    ['ORG', 'Безпека та перепустки', ['SEC', 'ADMIN', 'OFFICE'], 8],
    ['ORG', 'Спільна програма з фондом', ['COMM', 'MGMT'], 5, 'FUND'],
    ['ORG', 'Постачання від «Північного вітру»', ['PROC', 'LEGAL'], 5, 'NORD'],
    ['FUND', 'Правління фонду', ['FUND-BOARD', 'FUND-FIN'], 8],
    ['FUND', 'Проєкт «Тепла зима»', ['FUND-PROJ', 'FUND-VOL'], 9],
    ['FUND', 'Волонтери', ['FUND-VOL'], 7],
    ['FUND', 'Збори та звітність донорам', ['FUND-FIN', 'FUND-PROJ'], 6, 'ORG'],
    ['NORD', 'Збут і склад', ['NORD-SALES', 'NORD-WH'], 9],
    ['NORD', 'Договірна робота', ['NORD-LEGAL', 'NORD-ACC', 'NORD-MGMT'], 8],
    ['NORD', 'Оперативка товариства', ['NORD-MGMT', 'NORD-ACC', 'NORD-SALES', 'NORD-WH'], 10],
];

/** The kinds of reactions with how often they are chosen: a kind stands here as many times. */
const reactions = ['Like', 'Like', 'Like', 'Like', 'Love', 'Clap', 'Clap', 'Celebrate', 'Laugh', 'Laugh', 'Wow', 'Thinking', 'Sad'];

/**
 * A message of a plan.
 * @typedef {{ author: import('../lib/world.mjs').Person, body: string, file: { kind: string, name: string } | null }} Line
 */

/**
 * A planned chat.
 * @typedef {{ key: string, organization: string, title: string | null, members: import('../lib/world.mjs').Person[], guests: Set<string>, lines: Line[], dice: Dice }} Plan
 */

/**
 * Writes one conversation out for the people of a chat.
 * @param {string[]} script The lines of the conversation.
 * @param {import('../lib/world.mjs').Person[]} members The people.
 * @param {Dice} dice The choices.
 * @returns {Line[]} The messages.
 */
function perform(script, members, dice) {
    const values = Object.fromEntries(Object.entries(slots).map(([name, options]) => [name, dice.pick(options)]));
    const cast = dice.some(members);
    return script.map(line => {
        const [, role, kind, name, text] = /^([A-D])(?: \[(photo|file):([^\]]+)\])?: ([\s\S]+)$/.exec(line);
        const written = dice.write(text, values);
        return {
            author: cast['ABCD'.indexOf(role) % cast.length],
            body: written.startsWith('<p>') ? written : `<p>${/<[a-z]/.test(written) ? written : html(written)}</p>`,
            file: kind ? { kind, name: dice.write(name, values) } : null,
        };
    });
}

/**
 * Writes the messages of a chat: different conversations one after another.
 * @param {string} organization The organization's code.
 * @param {import('../lib/world.mjs').Person[]} members The people.
 * @param {number} length About how many messages.
 * @param {Dice} dice The choices.
 * @returns {Line[]} The messages.
 */
function converse(organization, members, length, dice) {
    const scripts = dice.some([...pairs, ...(own[organization] ?? []), ...(own[organization] ?? []), ...(members.length > 3 ? [...crowds, ...crowds] : [])]);
    const seen = new Set();
    const lines = [];
    for (const script of scripts) {
        if (lines.length >= length) {
            break;
        }

        if (!seen.has(script)) {
            seen.add(script);
            lines.push(...perform(script, members, dice));
            if (dice.chance(0.4)) {
                lines.push({ author: dice.pick(members), body: `<p>${dice.pick(endings)}</p>`, file: null });
            }
        }
    }

    return lines;
}

/**
 * Plans the one-to-one chats: mostly people of one organization, a few across two of them.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @returns {Plan[]} The plans.
 */
function planDirect(world) {
    const dice = new Dice('direct chats');
    const shares = { ORG: 40, FUND: 10, NORD: 10 };
    const plans = [];
    const taken = new Set();
    for (const [organization, share] of Object.entries(shares)) {
        const people = world.who(organization);
        // The accounts the owner opens first have several chats each.
        const first = organization === 'ORG' ? ['sysadmin@odc.local', 'director@odc.local', 'clerk@odc.local', 'head.it@odc.local'].map(email => world.person(email)) : [];
        for (let i = 0, tries = 0; i < world.count(share) && tries < 1000; tries++) {
            const one = i < 12 && first.length > 0 ? first[i % first.length] : dice.pick(people);
            const other = dice.pick(people);
            const key = [one.id, other.id].sort().join(':');
            if (one === other || taken.has(key)) {
                continue;
            }

            taken.add(key);
            i++;
            const own = new Dice(`direct ${one.email} ${other.email}`);
            plans.push({ key: `direct ${key}`, organization, title: null, members: [one, other], guests: new Set(), lines: converse(organization, [one, other], own.between(14, 36), own), dice: own });
        }
    }

    return plans;
}

/**
 * Plans the group chats.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @returns {Plan[]} The plans.
 */
function planGroups(world) {
    return new Dice('groups').some(groups, world.count(groups.length)).map(([organization, title, units, most, visitors]) => {
        const dice = new Dice(`group ${title}`);
        const people = staff(world, organization, units);
        const members = dice.some(people, most);
        const guests = visitors ? dice.some(world.who(visitors).filter(p => !p.worksIn(organization)), 3) : [];
        const everybody = [...members, ...guests];
        return {
            key: `group ${title}`,
            organization,
            title,
            members: everybody,
            guests: new Set(guests.map(p => p.id)),
            lines: converse(organization, everybody, dice.between(55, 100), dice),
            dice,
        };
    });
}

/**
 * The file of a message.
 * @param {{ kind: string, name: string }} file What to make.
 * @param {string} seed What its content follows.
 * @returns {{ data: Buffer, name: string, type: string }} The file.
 */
function make(file, seed) {
    if (file.kind === 'photo') {
        return { data: png(seed, 640, 420), name: `${file.name}.png`, type: types.png };
    }

    const text = ['Чернетка для обговорення. Зауваження прошу залишати в чаті.', 'Відповідальні та строки уточнюються під час погодження.', 'Остаточна редакція буде створена окремим документом у кабінеті.'];
    return { data: docx(file.name, text), name: `${file.name}.docx`, type: types.docx };
}

/**
 * Finds the chat of a plan, or opens it.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {Plan} plan The plan.
 * @returns {Promise<{ id: string, isNew: boolean }>} The chat; one that already has messages was made by an earlier run.
 */
async function open(world, plan) {
    const [creator, ...others] = plan.members;
    const browser = (await world.as(creator.email)).in(plan.organization);
    if (plan.title === null) {
        const { id } = await browser.post('/api/v1/chats/direct', { userId: others[0].id });
        return { id, isNew: (await browser.get(`/api/v1/chats/${id}`)).lastSequence < plan.lines.length };
    }

    const found = (await browser.get('/api/v1/chats')).find(c => c.organizationCode === plan.organization && c.title?.startsWith(plan.title));
    if (found) {
        return { id: found.id, isNew: found.lastSequence < plan.lines.length };
    }

    const { id } = await browser.post('/api/v1/chats', { title: plan.title, memberIds: others.map(p => p.id) });
    return { id, isNew: true };
}

/**
 * Waits until a guest may work in the chat's organization: the admission is delivered after the chat was saved.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {Plan} plan The plan.
 * @param {string} chat The chat.
 * @returns {Promise<void>}
 */
async function admit(world, plan, chat) {
    for (const guest of plan.members.filter(p => plan.guests.has(p.id))) {
        const browser = (await world.as(guest.email)).in(plan.organization);
        for (let attempt = 0; ; attempt++) {
            try {
                await browser.get(`/api/v1/chats/${chat}`);
                break;
            } catch (error) {
                // A read keeps the former rights for up to a minute, and the worker admits the guest a moment after the request.
                if (attempt >= 90 || !(error instanceof ApiError) || ![403, 404].includes(error.status)) {
                    throw error;
                }

                await sleep(1000);
            }
        }
    }
}

/**
 * Sends the messages of a chat and whatever people do with them.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {Plan} plan The plan.
 * @param {Record<string, number>} made The counts, added to.
 * @returns {Promise<{ plan: Plan, id: string, messages: any[] } | null>} The chat with its messages, or nothing when an earlier run made it.
 */
async function hold(world, plan, made) {
    const chat = await open(world, plan);
    if (!chat.isNew) {
        return null;
    }

    const { dice } = plan;
    const as = async person => (await world.as(person.email)).in(plan.organization);
    const count = (what, number = 1) => { made[what] = (made[what] ?? 0) + number; };
    const act = async (what, step) => {
        if (await world.attempt(`${what} in ${plan.key}`, async () => { await step(); return true; })) {
            count(what);
        }
    };
    await admit(world, plan, chat.id);
    count(plan.title === null ? 'direct chats' : 'groups');
    const root = `/api/v1/chats/${chat.id}`;
    const messages = [];
    for (const [index, line] of plan.lines.entries()) {
        const seed = `${plan.key} ${index}`;
        const files = line.file ? [make(line.file, seed)] : [];
        const sent = await world.attempt(`message in ${plan.key}`, async () =>
            await (await as(line.author)).post(`${root}/messages`, fields({ ClientId: uuid(seed), Body: line.body }, files)));
        if (sent) {
            messages.push({ ...sent, by: line.author });
            count('messages');
            count('files', files.length);
        }
    }

    for (const message of messages) {
        if (dice.chance(plan.title === null ? 0.1 : 0.2)) {
            for (const person of dice.some(plan.members.filter(p => p !== message.by), dice.between(1, plan.title === null ? 1 : 4))) {
                await act('reactions', async () => (await as(person)).post(`${root}/messages/${message.id}/reactions/${dice.pick(reactions)}`));
            }
        }

        const fate = dice.random();
        if (fate < 0.03) {
            await act('edited', async () => (await as(message.by)).put(`${root}/messages/${message.id}`, { body: message.body.replace(/<\/p>(?![\s\S]*<\/p>)/, `${dice.pick(corrections)}</p>`) }));
        } else if (fate < 0.045) {
            message.gone = true;
            await act('deleted', async () => (await as(message.by)).delete(`${root}/messages/${message.id}`));
        } else if (fate < 0.06) {
            message.gone = true;
            await act('hidden', async () => (await as(dice.pick(plan.members))).post(`${root}/messages/${message.id}/hide`));
        }
    }

    return { plan, id: chat.id, messages };
}

/**
 * Renames groups, brings people in and out, forwards messages, clears a history, and leaves the chats read to
 * different places.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {{ plan: Plan, id: string, messages: any[] }} chat The chat.
 * @param {{ plan: Plan, id: string, messages: any[] }[]} all Every chat of this run.
 * @param {Record<string, number>} made The counts, added to.
 * @returns {Promise<void>}
 */
async function settle(world, chat, all, made) {
    const { plan, messages } = chat;
    const { dice } = plan;
    const as = async (person, where = plan.organization) => (await world.as(person.email)).in(where);
    const act = async (what, step) => {
        if (await world.attempt(`${what} in ${plan.key}`, async () => { await step(); return true; })) {
            made[what] = (made[what] ?? 0) + 1;
        }
    };
    const root = `/api/v1/chats/${chat.id}`;
    const [owner, ...others] = plan.members;
    let present = [...plan.members];
    if (plan.title !== null) {
        if (dice.chance(0.3)) {
            await act('renamed', async () => (await as(owner)).put(`${root}/title`, { title: `${plan.title} ${dice.pick(['2026', '(робочий)', '· основний чат'])}` }));
        }

        const newcomers = dice.some(world.who(plan.organization).filter(p => !present.includes(p)), dice.between(0, 2));
        if (newcomers.length > 0) {
            await act('people added', async () => (await as(owner)).post(`${root}/members`, { userIds: newcomers.map(p => p.id) }));
            present.push(...newcomers);
        }

        // Guests stay: a chat of two organizations without its guests shows nothing.
        const leavers = others.filter(p => !plan.guests.has(p.id));
        if (leavers.length > 4 && dice.chance(0.35)) {
            const [removed] = dice.some(leavers, 1);
            await act('people removed', async () => (await as(owner)).delete(`${root}/members/${removed.id}`));
            present = present.filter(p => p !== removed);
        }

        const rest = leavers.filter(p => present.includes(p));
        if (rest.length > 4 && dice.chance(0.35)) {
            const [gone] = dice.some(rest, 1);
            await act('people left', async () => (await as(gone)).delete(`${root}/members/${gone.id}`));
            present = present.filter(p => p !== gone);
        }
    }

    for (const person of dice.some(present, 2)) {
        // Only between two chats of one organization, and only what the person still sees there.
        const target = all.find(c => c !== chat && c.plan.organization === plan.organization && !c.forwardedTo && c.plan.members.includes(person));
        const chosen = messages.filter(m => !m.gone);
        if (target && chosen.length > 3 && dice.chance(0.6)) {
            const from = dice.between(0, chosen.length - 3);
            await act('forwards', async () => (await as(person)).post(`/api/v1/chats/${target.id}/forward`, {
                sourceChatId: chat.id,
                messageIds: chosen.slice(from, from + dice.between(1, 3)).map(m => m.id),
            }));
            target.forwardedTo = true;
        }
    }

    const last = messages.at(-1)?.sequence ?? 0;
    for (const person of present) {
        const mood = dice.random();
        if (mood < 0.45) {
            await act('read whole', async () => (await as(person)).put(`${root}/read`, { sequence: last + 20 }));
        } else if (mood < 0.7) {
            await act('read partly', async () => (await as(person)).put(`${root}/read`, { sequence: Math.floor(last * (0.5 + dice.random() / 2)) }));
        }
    }

    if (dice.chance(0.06)) {
        await act('histories cleared', async () => (await as(dice.pick(present))).post(`${root}/clear`));
    }
}

/**
 * Fills the chats.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @returns {Promise<void>}
 */
export async function run(world) {
    const plans = new Dice('order').some([...planGroups(world), ...planDirect(world)]);
    const made = {};
    const chats = [];
    await world.parallel(plans, 6, async plan => {
        const chat = await hold(world, plan, made);
        if (chat) {
            chats.push(chat);
        }
    }, 'chats');
    // The order the conversations ended in differs from run to run.
    chats.sort((a, b) => a.plan.key.localeCompare(b.plan.key));
    await world.parallel(chats, 4, chat => settle(world, chat, chats, made), 'chats settled');
    world.log(`  chats: ${Object.entries(made).map(([what, number]) => `${what} ${number}`).join(', ')}`);
}
