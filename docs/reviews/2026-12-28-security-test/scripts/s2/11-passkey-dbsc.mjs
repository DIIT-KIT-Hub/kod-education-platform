// S2 passkeys (point 5) and device-bound sessions (point 3): live rejection paths + the DBSC registration offer.
// Full WebAuthn/EC positive flows need a credential and are covered by code review (Clients/SoftwarePasskey).
import { World } from '/tool/lib/world.mjs';
import { Browser } from '/tool/lib/client.mjs';
const url = 'https://cabinet.test';
const world = new World({ url, state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
const PW = process.env.ODC_DEMO_PASSWORD; const EMAIL = 'b.iakovenko@odc.local';
async function j(b, m, p, body) { const r = await b.once(m, p, body); const t = await r.text(); let x = null; try { x = JSON.parse(t); } catch {} return { status: r.status, code: x?.code ?? '', hasChallenge: !!(x && (x.challenge || x.publicKey?.challenge || x.options)), headers: r.headers }; }

console.log('=== passkey login (usernameless) options + assertion ===');
const A = new Browser(url); await A.refresh();
const opt = await j(A, 'POST', '/api/v1/auth/login/passkey/options', {});
console.log('login/passkey/options (anon) ->', opt.status, opt.code, 'challenge:', opt.hasChallenge);
// Garbage assertion -> must fail generically.
const asrt = await j(A, 'POST', '/api/v1/auth/login/passkey', { id: 'AAAA', rawId: 'AAAA', type: 'public-key', response: { clientDataJSON: 'e30', authenticatorData: 'AAAA', signature: 'AAAA' } });
console.log('login/passkey (garbage assertion) ->', asrt.status, asrt.code, '(expect passkey_failed)');

console.log('=== adding a passkey needs step-up + authenticator code ===');
const b = await world.as(EMAIL);
const addNoStep = await j(b, 'POST', '/api/v1/profile/passkeys/options', {});
console.log('profile/passkeys/options without step-up ->', addNoStep.status, addNoStep.code, '(expect 403 step_up_required)');

console.log('=== DBSC: registration offer on sign-in + binding/renewal rejection ===');
// Fresh sign-in; capture whether Secure-Session-Registration is offered.
const C = new Browser(url); await C.refresh();
await C.json('POST', '/api/v1/auth/login', { email: EMAIL, password: PW, rememberMe: false });
let reg = null;
for (let i = 0; ; i++) {
    const r = await C.once('POST', '/api/v1/auth/login/two-factor', { code: await world.code(EMAIL), rememberMe: false });
    if (r.status === 204) { reg = r.headers.get('secure-session-registration'); break; }
    if (i >= 2) { console.log('two-factor failed', r.status); break; }
    await new Promise(x => setTimeout(x, 31000 - Date.now() % 30000));
}
console.log('Secure-Session-Registration offered on sign-in:', reg ? 'yes' : 'no/absent', reg ? `(len ${reg.length})` : '');
// Binding with a forged/garbage proof -> rejected.
const bind = await j(C, 'POST', '/api/v1/auth/session/binding', { algorithm: 'ES256', publicKey: 'AAAA', proof: 'AAAA', challenge: 'AAAA' });
console.log('session/binding (garbage proof) ->', bind.status, bind.code, '(expect rejection, not 2xx)');
// Renewal without a confirmed binding / valid proof.
const ren = await j(C, 'POST', '/api/v1/auth/session/renewal', { proof: 'AAAA' });
console.log('session/renewal (garbage) ->', ren.status, ren.code);
console.log('done');
