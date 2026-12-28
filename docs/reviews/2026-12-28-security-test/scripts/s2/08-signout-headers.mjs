// S2 sign-out / shared-computer headers (point 8). Clear-Site-Data on sign-out and on an ended-session 401
// (must include cache+storage, NOT cookies — device + language survive); no-store on /api answers; a stranger's
// 401 carries no Clear-Site-Data. Never prints a cookie value.
import { World } from '/tool/lib/world.mjs';
import { Browser } from '/tool/lib/client.mjs';
const url = 'https://cabinet.test';
const world = new World({ url, state: '/state/demo-data.json', password: process.env.ODC_DEMO_PASSWORD, scale: 1, log: () => {} });
const EMAIL = 'a.kushnir@odc.local';

const b = await world.as(EMAIL);
const captured = new Map(b.cookies);
// Sign-out: capture headers + which cookies are cleared.
const lo = await b.once('POST', '/api/v1/auth/logout');
const cleared = lo.headers.getSetCookie().map(l => { const n = l.slice(0, l.indexOf('=')); const expired = /max-age=0|expires=thu, 01 jan 1970/i.test(l); return `${n}${expired ? '(cleared)' : '(set)'}`; });
console.log('LOGOUT status:', lo.status);
console.log('  Clear-Site-Data:', JSON.stringify(lo.headers.get('clear-site-data')));
console.log('  Cache-Control  :', JSON.stringify(lo.headers.get('cache-control')));
console.log('  Set-Cookie     :', JSON.stringify(cleared), '(at/rt cleared; device + lang kept)');

/** Raw request with explicit cookies; returns status + the two headers. */
async function raw(cookies, path) {
    const r = await fetch(url + path, { headers: cookies ? { Cookie: [...cookies].map(([n, v]) => `${n}=${v}`).join('; ') } : {}, redirect: 'manual' });
    return { status: r.status, csd: r.headers.get('clear-site-data'), cc: r.headers.get('cache-control') };
}
// Ended sign-in: replay the captured (now logged-out) cookies on a protected endpoint.
console.log('ENDED-session 401 (replay logged-out cookies):', JSON.stringify(await raw(captured, '/api/v1/profile/sessions')));
// Stranger: no cookies at all.
console.log('STRANGER 401 (no cookies):', JSON.stringify(await raw(null, '/api/v1/profile/sessions')));
console.log('done');
