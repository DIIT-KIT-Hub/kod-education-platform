// The requests to the support: problems, wishes and questions of many people, and what the handlers did with them.
import { docx, png, types } from '../lib/files.mjs';
import { Dice, fields, grant, staff } from '../lib/talk-common.mjs';
import { greetings, patterns, reminders, returns, thanks } from '../lib/talk-tickets.mjs';

/** How a request ends, as often as it stands here. */
const outcomes = ['New', 'New', 'New', 'InProgress', 'InProgress', 'InProgress', 'Waiting', 'Waiting', 'Waiting', 'Resolved', 'Resolved', 'Resolved', 'Resolved', 'Closed', 'Closed', 'Closed', 'Closed', 'Closed', 'Reopened', 'Reopened'];

/**
 * The file of a request.
 * @param {string | undefined} file The kind and the name (`photo:…`, `file:…`), or nothing.
 * @param {string} seed What its content follows.
 * @returns {{ data: Buffer, name: string, type: string }[]} The files.
 */
function attach(file, seed) {
    if (!file) {
        return [];
    }

    const [kind, name] = file.split(':');
    return kind === 'photo'
        ? [{ data: png(seed, 800, 500), name: `${name}.png`, type: types.png }]
        : [{ data: docx(name, ['Додаток до звернення.', 'Просимо врахувати наведене оформлення та перелік полів.']), name: `${name}.docx`, type: types.docx }];
}

/**
 * Carries a request through to its outcome.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {{ id: string, author: any, handler: any, other: any, outcome: string, pattern: string[], dice: Dice }} ticket The request.
 * @returns {Promise<void>}
 */
async function handle(world, ticket) {
    const { dice, outcome, pattern } = ticket;
    const [category, priority, , , question, answer, solution] = pattern;
    const root = `/api/v1/tickets/${ticket.id}`;
    const say = async (person, text, files = []) => (await world.as(person.email)).post(`${root}/messages`, fields({ Body: text }, files));
    const mark = async (person, status) => (await world.as(person.email)).put(`${root}/status`, { status });
    const assign = async (by, to) => (await world.as(by.email)).put(`${root}/assignee`, { assigneeId: to.id });
    if (outcome === 'New') {
        if (dice.chance(0.3)) {
            await assign(ticket.other, ticket.handler);
        } else if (dice.chance(0.3)) {
            await say(ticket.author, dice.pick(reminders));
        }

        return;
    }

    if (dice.chance(0.4)) {
        await assign(ticket.other, ticket.handler);
    }

    await say(ticket.handler, dice.pick(greetings));
    if (dice.chance(0.15)) {
        await (await world.as(ticket.handler.email)).put(`${root}/classification`, { category, priority: priority === 'High' ? 'Critical' : 'High' });
    }

    if (dice.chance(0.15)) {
        await assign(ticket.handler, ticket.other);
    }

    if (outcome === 'InProgress' && dice.chance(0.5)) {
        await say(ticket.author, dice.pick(reminders));
        return;
    }

    await say(ticket.handler, question);
    await mark(ticket.handler, 'WaitingForAuthor');
    if (outcome === 'Waiting') {
        return;
    }

    // The author's answer puts the request back in progress by itself.
    await say(ticket.author, answer, dice.chance(0.15) ? attach('photo:Знімок екрана', `${ticket.id} answer`) : []);
    if (outcome === 'InProgress') {
        return;
    }

    await say(ticket.handler, solution);
    await mark(ticket.handler, 'Resolved');
    if (outcome === 'Reopened') {
        await say(ticket.author, dice.pick(returns));
        if (dice.chance(0.5)) {
            await say(ticket.handler, 'Дякуємо, перевіряємо ще раз.');
        }
    } else if (outcome === 'Closed') {
        if (dice.chance(0.6)) {
            // A thank-you is an answer too: the request is in progress again until the author closes it.
            await say(ticket.author, dice.pick(thanks));
        }

        await mark(dice.chance(0.5) ? ticket.author : ticket.handler, 'Closed');
    }
}

/**
 * Submits the requests and answers them.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @returns {Promise<void>}
 */
export async function run(world) {
    const dice = new Dice('tickets');
    const desk = staff(world, 'ORG', ['SUPPORT']).filter(p => p.positions.length === 1);
    const people = dice.some(world.people.filter(p => p.canSignIn && p.email.endsWith('@odc.local') && !desk.includes(p) && p.email !== 'sysadmin@odc.local'));
    const plans = Array.from({ length: world.count(110) }, (_, i) => {
        const pattern = patterns[i % patterns.length];
        const own = new Dice(`ticket ${i}`);
        return { pattern, dice: own, author: people[(i * 7) % people.length], outcome: dice.pick(outcomes), subject: own.write(pattern[2]), description: own.write(pattern[3]) };
    });

    const submitted = [];
    await world.parallel(dice.some(plans), 5, async plan => {
        const browser = await world.as(plan.author.email);
        const mine = await browser.all('/api/v1/tickets/mine');
        if (mine.some(t => t.subject === plan.subject)) {
            return;
        }

        const priority = plan.dice.chance(0.25) ? plan.dice.pick(['Low', 'Normal', 'High', 'Critical']) : plan.pattern[1];
        const { id } = await browser.post('/api/v1/tickets', fields(
            { Category: plan.pattern[0], Priority: priority, Subject: plan.subject, Description: plan.description },
            attach(plan.pattern[7], plan.subject)));
        submitted.push({ ...plan, id });
    }, 'requests');

    // Everybody who handles requests gets an e-mail about each new one, so the desk is given the right only now.
    const handlers = [world.person('sysadmin@odc.local')];
    for (const person of desk) {
        if (await grant(world, person, ['tickets.manage'])) {
            handlers.push(person);
        }
    }

    world.log(`  handlers: ${handlers.length}`);
    await world.parallel(submitted, 5, async plan => {
        const [handler, other] = plan.dice.some(handlers, 2);
        await handle(world, { ...plan, handler, other: other ?? handler });
    }, 'requests handled');
    const all = await (await world.admin()).all('/api/v1/tickets');
    const states = {};
    for (const ticket of all) {
        states[ticket.status] = (states[ticket.status] ?? 0) + 1;
    }

    world.log(`  requests in the cabinet: ${all.length} (${Object.entries(states).map(([state, number]) => `${state} ${number}`).join(', ')})`);
}
