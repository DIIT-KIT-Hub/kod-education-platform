// Item 3: known-device guard. Device cookie from a completed sign-in; guesses on a transplanted cookie.
import { URL, makeWorld, signIn, raw, Browser } from './lib.mjs';
const log = (...a) => console.log(new Date().toISOString(), ...a);
const world = makeWorld();
const DEV = 'a.mishchenko@odc.local';

// A fresh browser carrying only a given device cookie (nothing else).
function withDevice(value) {
  const b = new Browser(URL);
  if (value) b.cookies.set('__Host-Http-odc.device', value);
  return b;
}
async function wrongLogin(b, email) {
  const r = await raw(b, 'POST', '/api/v1/auth/login', { email, password: 'wrong-' + Math.random().toString(36).slice(2,8), rememberMe: false });
  return `${r.status}/${r.code}`;
}

// 1. Complete a real sign-in to earn a device cookie for DEV.
const d1 = await signIn(world, DEV);
const dev = d1.root.cookies.get('__Host-Http-odc.device');
log('device cookie earned:', dev ? `len=${dev.length} pfx=${dev.slice(0,4)}` : 'MISSING');

// 2. Known device: 12 wrong passwords. Source is clean, so a delay before #11 proves nothing; exemption shown by #6-#10 not delayed.
const kd = withDevice(dev); await kd.refresh();
const kdSeq = [];
for (let i = 1; i <= 12; i++) kdSeq.push(await wrongLogin(kd, DEV));
log('KNOWN device 12 wrong:', kdSeq.join(' '));

// 3. Unknown browser, fresh account a.radchenko: 7 wrong → expect 5 generic then sign_in_delayed.
const u = new Browser(URL); await u.refresh();
const uSeq = [];
for (let i = 1; i <= 7; i++) uSeq.push(await wrongLogin(u, 'a.radchenko@odc.local'));
log('UNKNOWN device 7 wrong (a.radchenko):', uSeq.join(' '));

// 4. Cross-account: DEV's device cookie presented for b.iakovenko → must behave unknown (delayed after 5).
const x = withDevice(dev); await x.refresh();
const xSeq = [];
for (let i = 1; i <= 7; i++) xSeq.push(await wrongLogin(x, 'b.iakovenko@odc.local'));
log('CROSS-account (DEV cookie, b.iakovenko) 7 wrong:', xSeq.join(' '));
log('DONE');
