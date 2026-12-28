// S2 own e-mail change (point 6). Reject paths only — no account's address is actually changed.
// a) changing the address needs the authenticator code; without it -> rejected, no change.
// b) a non-address profile change needs no code.
// c) the confirmation-code endpoint on an already-proven address -> 409.
import { World } from '/tool/lib/world.mjs';
const url = 'https://cabinet.test';
const world = new World({ url, state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
const EMAIL = 'a.mishchenko@odc.local';
const b = await world.as(EMAIL);
const before = (await b.json('GET', '/api/v1/auth/context')).user.email;
console.log('current address:', before === EMAIL ? '(matches)' : '(UNEXPECTED)');

/** PUT /api/v1/profile; returns {status, code, errors}. */
async function put(body) {
    const r = await b.once('PATCH', '/api/v1/profile', body);
    const t = await r.text(); let j = null; try { j = JSON.parse(t); } catch {}
    return { status: r.status, code: j?.code ?? '', errors: j?.errors ? Object.keys(j.errors).join(',') : '' };
}
// a) new address, NO code -> rejected.
console.log('a) change address, no code  ->', JSON.stringify(await put({ email: 'a.mishchenko+probe@odc.local' })));
// a') new address, WRONG code (one wrong authenticator code; <5 so no lock) -> rejected.
console.log("a') change address, wrong code ->", JSON.stringify(await put({ email: 'a.mishchenko+probe@odc.local', authenticatorCode: '000000' })));
// verify unchanged
const mid = (await b.json('GET', '/api/v1/auth/context')).user.email;
console.log('address after reject attempts:', mid === EMAIL ? '(unchanged)' : `(CHANGED to ${mid} — investigate)`);
// b) non-address change (phone), no code -> should be accepted; then restore phone.
const cur = await b.json('GET', '/api/v1/profile');
const origPhone = cur.phoneNumber ?? null;
console.log('b) set phone, no code       ->', JSON.stringify(await put({ email: EMAIL, phoneNumber: '+380441234567' })), '(expect 2xx: no code needed)');
await put({ email: EMAIL, phoneNumber: origPhone }); // restore
console.log("   phone restored to original:", (await b.json('GET', '/api/v1/profile')).phoneNumber === origPhone);
// c) confirmation-code endpoint on an already-proven address.
{
    const r = await b.once('POST', '/api/v1/profile/email/code');
    const t = await r.text(); let j = null; try { j = JSON.parse(t); } catch {}
    console.log('c) POST profile/email/code ->', r.status, j?.code ?? '', '(expect 409 email_already_confirmed for a proven address)');
}
console.log('done');
