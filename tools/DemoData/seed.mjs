// Fills a demo cabinet with documents, chats, requests and the rest through its API, as the people of the demo data
// (Seed:DemoData with Seed:DemoVolume=Full) would do it by hand: every change passes the cabinet's own rules and
// leaves its audit entries, notifications and history. See README.md.
//
//   node --use-system-ca tools/DemoData/seed.mjs --url https://localhost:7180 --state <file> [--only a,b] [--scale 1]
//
// The demo password comes from ODC_DEMO_PASSWORD (the cabinet's Seed:DemoPassword) and is never printed.
import { World } from './lib/world.mjs';

/** The parts in the order they run: a later one uses what an earlier one made. */
const order = [
    'accounts',
    'structure',
    'catalogs',
    'documents',
    'registration',
    'resolutions',
    'acquaintance',
    'contracts',
    'appeals',
    'casefiles',
    'chats',
    'tickets',
    'news',
    'profiles',
];

/**
 * Reads the command line.
 * @param {string[]} argv The arguments.
 * @returns {Record<string, string>} The options by name.
 */
function options(argv) {
    const found = {};
    for (let i = 0; i < argv.length; i++) {
        if (!argv[i].startsWith('--')) {
            throw new Error(`An unexpected argument: ${argv[i]}`);
        }

        const name = argv[i].slice(2);
        found[name] = argv[i + 1] && !argv[i + 1].startsWith('--') ? argv[++i] : 'true';
    }

    return found;
}

const args = options(process.argv.slice(2));
if (!args.url || !args.state) {
    console.error('Usage: node tools/DemoData/seed.mjs --url https://host --state FILE [--only part,part] [--again part,part] [--scale 1] [--insecure]');
    process.exit(2);
}

const password = process.env.ODC_DEMO_PASSWORD;
if (!password) {
    console.error('Set ODC_DEMO_PASSWORD to the Seed:DemoPassword the cabinet was started with.');
    process.exit(2);
}

if (args.insecure) {
    // A developer's own certificate on this machine only; anywhere else name the authority in NODE_EXTRA_CA_CERTS.
    if (!/^https:\/\/(localhost|127\.0\.0\.1)(:\d+)?$/.test(args.url.replace(/\/+$/, ''))) {
        console.error('--insecure is for https://localhost only.');
        process.exit(2);
    }

    process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0';
    process.removeAllListeners('warning');
}

const started = Date.now();
const stamp = () => `${String(Math.floor((Date.now() - started) / 60000)).padStart(2, '0')}:${String(Math.floor(((Date.now() - started) % 60000) / 1000)).padStart(2, '0')}`;
const world = new World({ url: args.url, state: args.state, password, scale: Number(args.scale ?? '1'), log: line => console.log(`${stamp()} ${line}`) });
const only = args.only ? args.only.split(',') : order;
const again = new Set(args.again ? args.again.split(',') : []);
for (const name of [...only, ...again]) {
    if (!order.includes(name)) {
        console.error(`There is no part "${name}". The parts: ${order.join(', ')}.`);
        process.exit(2);
    }
}

await world.load();
let failed = 0;
for (const name of order) {
    if (!only.includes(name) && !again.has(name)) {
        continue;
    }

    if (world.state.done[name] && !again.has(name)) {
        world.log(`${name}: done before`);
        continue;
    }

    const before = world.problems;
    world.log(`${name}: …`);
    try {
        const part = await import(`./parts/${name}.mjs`);
        await part.run(world);
        world.state.done[name] = new Date().toISOString();
        world.save();
        world.log(`${name}: done${world.problems > before ? ` (${world.problems - before} refused)` : ''}`);
    } catch (error) {
        failed++;
        world.log(`${name}: FAILED — ${error.stack ?? error.message}`);
    }
}

world.log(failed === 0 ? `Finished${world.problems ? ` with ${world.problems} steps refused` : ''}.` : `${failed} part(s) failed.`);
process.exit(failed === 0 ? 0 : 1);
