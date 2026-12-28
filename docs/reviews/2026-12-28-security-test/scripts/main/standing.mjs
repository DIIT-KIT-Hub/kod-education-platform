// What GET /api/v1/auth/context answers for a sign-in that another sign-in of the same person ended (S2B-01).
// Prints statuses and whether the answer names a user; never a value.
import { World } from '/tool/lib/world.mjs';

const email = process.argv[2];
const world = new World({ url: 'https://cabinet.test', state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });

/** Pauses. */
const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

/** The status of a read and whether it names a user. */
async function look(browser, path) {
    const answer = await browser.once('GET', path);
    let named = '-';
    if (path.endsWith('/context')) {
        const body = await answer.json().catch(() => null);
        named = body?.user ? 'user' : 'nobody';
    }

    return `${path} ${answer.status} ${named}`;
}

const first = await world.signIn(email);
console.log('before', await look(first, '/api/v1/auth/context'), '|', await look(first, '/api/v1/profile'));
const session = await first.json('GET', '/api/v1/auth/session').catch(() => null);
const second = await world.signIn(email);
const sessions = await second.json('GET', '/api/v1/profile/sessions');
const list = Array.isArray(sessions) ? sessions : sessions.items ?? sessions.sessions ?? [];
console.log('sessions', list.length, 'keys', Object.keys(list[0] ?? {}).join(','), 'session keys', Object.keys(session ?? {}).join(','));
const other = list.filter((s) => !(s.isCurrent ?? s.current));
for (const s of other) {
    const ended = await second.once('DELETE', `/api/v1/profile/sessions/${s.id}`);
    console.log('ended another sign-in', ended.status);
}

for (const wait of [0, 3000, 4000, 6000]) {
    await sleep(wait);
    console.log(`after +${wait}ms`, await look(first, '/api/v1/auth/context'), '|', await look(first, '/api/v1/profile'));
}
