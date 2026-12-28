// One person reads every 150 ms for SECONDS: what a break of the proxy looks like. usage: stream.mjs JAR SECONDS
import { load, call, tally } from './w4lib.mjs'; const s = load(process.argv[2]), end = Date.now() + process.argv[3] * 1000, rs = []; let first = 0, last = 0;
while (Date.now() < end) { const r = await call(s, 'GET', '/o/ORG/api/v1/documents?Page=1&PageSize=5'); rs.push(r); if (r.status !== 200) { first ||= Date.now(); last = Date.now(); } await new Promise(r => setTimeout(r, 150)); }
console.log(`${tally(rs)}; without service for ${((last - first) / 1000).toFixed(1)} s`);
