// Step-up on key creation (required when not freshly confirmed; passes after an explicit confirmation), and whether the
// unlocked CountAsync >= limit lets parallel creates pass the cap (confirmed for webhooks in 05/06; here for API keys).
import { as, begin, end, note, people, probe, world } from './lib.mjs';

begin('races');
const keys = '/api/v1/integrations/api-keys';
const user = await as(people.user); // m.ponomarenko, integrations.use

const active = async () => ((await probe(user, 'GET', keys)).json ?? []).filter(k => !k.endedAt);
const cleanRace = async () => {
    for (const k of await active()) {
        if ((k.name ?? '').startsWith('s5 race')) {
            await user.send('DELETE', `${keys}/${k.id}`);
        }
    }
};

await cleanRace();
const have = (await active()).length;
note('RK0', 'active API keys of the owner before the race', '< 10 (the 4 real keys)', String(have), have < 10);

// --- step-up is enforced on creation
const create = name => probe(user, 'POST', keys, { name, scopes: ['documents.view'], lifetimeDays: 1 });
const beforeConfirm = await create('s5 race nostepup');
note('SU1', 'create a key without a fresh confirmation', '403 step_up_required', `${beforeConfirm.status} ${beforeConfirm.code ?? ''}`, beforeConfirm.status === 403 && beforeConfirm.code === 'step_up_required');
if (beforeConfirm.json?.id) {
    await user.send('DELETE', `${keys}/${beforeConfirm.json.id}`);
}
await world.stepUp(people.user); // confirm the second factor (sets ConfirmedAt for 10 min)
const afterConfirm = await create('s5 race fill 0');
note('SU2', 'create right after a confirmation', '200/201', `${afterConfirm.status} ${afterConfirm.code ?? ''}`, [200, 201].includes(afterConfirm.status));

// --- the race: fill to 9, then a burst of 6
let n = (await active()).length;
while (n < 9) {
    const a = await create(`s5 race fill ${n}`);
    if ([200, 201].includes(a.status)) {
        n++;
    } else {
        note('RK0b', 'filling to 9 stopped early', 'reach 9', `${a.status} ${a.code ?? ''} at ${n}`, false);
        break;
    }
}
const burst = await Promise.all(Array.from({ length: 6 }, (_, i) => create(`s5 race ${i}`)));
const total = (await active()).length;
const created = burst.filter(a => [200, 201].includes(a.status)).length;
const refused = burst.filter(a => a.code === 'api_key_limit').length;
note('RK1', 'a burst of 6 key creates from 9 active', 'at most 1 created, rest api_key_limit; never above 10', `created ${created}, api_key_limit ${refused}, total active now ${total}`, total <= 10);

await cleanRace();
const left = (await active()).filter(k => (k.name ?? '').startsWith('s5 race')).length;
note('RK2', 'race keys cleaned up', '0', String(left), left === 0);
note('RK3', 'only the real keys remain', '4', String((await active()).length), (await active()).length <= 6);
end();
