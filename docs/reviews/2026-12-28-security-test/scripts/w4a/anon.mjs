// What somebody without a sign-in gets: status, code, headers, time; counts answers that show internals.
import { call, show } from './w4lib.mjs';
for (const [l, m, p, b] of [['page', 'GET', '/'], ['context', 'GET', '/api/v1/auth/context'], ['public verification', 'GET', '/api/v1/verification/ORG-0000-0000-0000-0000-0000-0000-0000-0000'], ['sign-in', 'POST', '/api/v1/auth/login', { email: 'nobody@odc.local', password: 'not-a-password-0' }]]) {
  const r = await call(null, m, p, { body: b, full: true }); show(`anonymous ${l}`, r); console.log(`   hsts=${r.hsts} nosniff=${r.nosniff} internals=${/Npgsql|Host=|StackTrace|   at ODC/.test(JSON.stringify(r.json ?? ''))}`); }
