// Item 3: the 10-wrong cap on a known device, on a source-clean account.
import { URL, makeWorld, signIn, raw, Browser } from './lib.mjs';
const log = (...a) => console.log(new Date().toISOString(), ...a);
const world = makeWorld();
const DEV = 'i.humeniuk@odc.local';
const d1 = await signIn(world, DEV);
const dev = d1.root.cookies.get('__Host-Http-odc.device');
const kd = new Browser(URL); kd.cookies.set('__Host-Http-odc.device', dev); await kd.refresh();
const seq = [];
for (let i = 1; i <= 17; i++) {
  const r = await raw(kd, 'POST', '/api/v1/auth/login', { email: DEV, password: 'wrong-' + i, rememberMe: false });
  seq.push(`${i}:${r.status==429?'DELAY':r.code}`);
}
log('known device 17 wrong (cap=10, then +5 source-free, then delay):');
log(seq.join(' '));
log('DONE');
