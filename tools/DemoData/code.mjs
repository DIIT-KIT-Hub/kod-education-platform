// Prints the present code of a demo account's authenticator, from the key the seeding kept in its state file, so a
// person can sign in as that account:  node tools/DemoData/code.mjs --state <file> clerk@odc.local
import { existsSync, readFileSync } from 'node:fs';
import { stepNow, totp } from './lib/totp.mjs';

const args = process.argv.slice(2);
const at = args.indexOf('--state');
const file = at >= 0 ? args[at + 1] : null;
const email = args.find((value, index) => !value.startsWith('--') && index !== at + 1);
if (!file || !existsSync(file)) {
    console.error('Usage: node tools/DemoData/code.mjs --state FILE [address]');
    process.exit(2);
}

const accounts = JSON.parse(readFileSync(file, 'utf8')).accounts ?? {};
if (!email) {
    console.log(Object.keys(accounts).filter(name => accounts[name].key).sort().join('\n'));
    process.exit(0);
}

const account = accounts[email];
if (!account?.key) {
    console.error(`The state file holds no authenticator of ${email}.`);
    process.exit(1);
}

const step = stepNow();
console.log(`${totp(account.key, step)}  (${30 - (Math.floor(Date.now() / 1000) % 30)} s left; the key for an authenticator app: ${account.key})`);
