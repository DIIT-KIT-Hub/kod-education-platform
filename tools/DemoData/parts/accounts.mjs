// Everybody who can sign in does so once: the first sign-in connects the authenticator (its key goes into the state
// file) and uploads a profile photo, so the lists show people who have used the cabinet. Then the e-mails about
// notifications are turned off for them, before any other part makes a notification: the demo addresses lead nowhere.
import { silence } from './profiles.mjs';

/**
 * Signs every demo account in and turns its notification e-mails off.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @returns {Promise<void>}
 */
export async function run(world) {
    const people = world.people.filter(p => p.canSignIn && p.email.endsWith('@odc.local'));
    await world.parallel(people, 4, async person => {
        await world.as(person.email);
    }, 'sign-ins');
    await silence(world, people);
}
