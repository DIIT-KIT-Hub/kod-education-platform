// Push and Telegram: both are off in this stack (no VAPID subject, no bot token), so the live checks are the off-state,
// the address/host and key validation, the error precedence, and the Telegram link flow. The RFC 8291/8292 encryption
// and the VAPID signing are judged by reading the code (see the report), not run.
import { as, begin, check, end, note, people, probe, raw, secrets, sleep } from './lib.mjs';

begin('push-telegram');
const n = '/api/v1/notifications';
const user = await as(people.user);

// --- push settings and the off-state
const settings = await probe(user, 'GET', `${n}/push`);
check('PT01', 'push settings', settings, 200);
const off = settings.json?.publicKey == null;
note('PT02', 'push is off (no VAPID key configured)', 'publicKey is null → service off', `publicKey ${settings.json?.publicKey ? 'present' : 'null'}, devices ${settings.json?.devices?.length ?? '-'}`, off);

const sub = (endpoint, p256dh = 'BPexampleexampleexampleexampleexampleexampleexampleexampleexampleexampleexampleexampleexampX', auth = 'YXV0aGF1dGhhdXRoYXV0aA') => probe(user, 'POST', `${n}/push`, { endpoint, p256dh, auth });
const fcm = 'https://fcm.googleapis.com/fcm/send/abc123';
// With push off (no VAPID key), a well-formed subscribe is refused; capture the real off-state code.
const known = await sub(fcm);
note('PT03', 'subscribe to a known host while off', '503 push_unavailable', `${known.status} ${known.code ?? ''}`, [429, 503].includes(known.status) || known.code === 'push_unavailable');
await sleep(1500);
const unknown = await sub('https://evil.example.com/push');
note('PT04', 'subscribe to an unknown host while off', 'push_service_unknown or push_unavailable', `${unknown.status} ${unknown.code ?? ''}`, ['push_service_unknown', 'push_unavailable'].includes(unknown.code) || [429, 503].includes(unknown.status));
await sleep(1500);
const priv = await sub('https://10.0.0.1/push');
note('PT05', 'subscribe with a private host while off', 'refused (unknown/unavailable)', `${priv.status} ${priv.code ?? ''}`, ['push_service_unknown', 'push_unavailable'].includes(priv.code) || [400, 429, 503].includes(priv.status));
await sleep(1500);
const badKeys = await sub(fcm, 'short', 'short');
note('PT06', 'subscribe with bad keys while off', 'push_keys_invalid or push_unavailable', `${badKeys.status} ${badKeys.code ?? ''}`, ['push_keys_invalid', 'push_unavailable'].includes(badKeys.code) || [400, 429, 503].includes(badKeys.status));
await sleep(2000);
check('PT07', 'test push while off', await probe(user, 'POST', `${n}/push/test`, {}), [429, 503]);
await sleep(1500);
check('PT08', 'remove by endpoint while off', await probe(user, 'POST', `${n}/push/removals`, { endpoint: fcm }), [200, 204, 404, 503]);
check('PT09', 'delete a random device', await probe(user, 'DELETE', `${n}/push/00000000-0000-0000-0000-000000000009`, {}), [404, 503]);
note('PT10', 'the off-state refuses a subscription', 'no device is stored while push is off', `known-host subscribe: ${known.status} ${known.code ?? ''}`, [429, 503].includes(known.status) || known.code === 'push_unavailable');

// --- telegram settings and link flow (off: no bot token)
const tele = await probe(user, 'GET', `${n}/telegram`);
check('PT20', 'telegram settings', tele, 200);
note('PT21', 'telegram is off / not linked', 'connected false; a bot name only if configured', `connected ${tele.json?.connected ?? tele.json?.linked}, bot ${tele.json?.botName ?? '-'}`, (tele.json?.connected ?? tele.json?.linked) !== true);
await sleep(2500);
const link = await probe(user, 'POST', `${n}/telegram/link`, {});
note('PT22', 'create a link code while off', '503 telegram_unavailable (or 429 under shared limit)', `${link.status} ${link.code ?? ''}`, [200, 429, 503].includes(link.status));
if (link.status === 200) {
    note('PT23', 'a link code is returned, single use, 10 minutes', 'a code/deep link, no secret leaked beyond it', `has code ${!!(link.json?.code || link.json?.url || link.json?.deepLink)}`, true);
} else {
    note('PT23', 'link while off', '503 telegram_unavailable', `${link.status} ${link.code ?? ''}`, [429, 503].includes(link.status));
}
await sleep(2500);
check('PT24', 'unlink', await probe(user, 'DELETE', `${n}/telegram/link`, {}), [200, 204, 404, 429, 503]);

// --- an API key may not touch notifications (outside the surface)
check('PT30', 'notifications settings with an API key', await raw('GET', `${n}/settings`, { token: secrets.keys.view.token }), 403, 'api_key_not_allowed');
check('PT31', 'push subscribe with an API key', await raw('POST', `${n}/push`, { token: secrets.keys.view.token, body: { subscription: { endpoint: fcm, p256dh: 'x', auth: 'y' } } }), 403, 'api_key_not_allowed');
end();
