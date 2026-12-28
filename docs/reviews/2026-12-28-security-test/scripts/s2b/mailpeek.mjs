// Lists recent .eml files whose To/body mentions an address (arg 1), showing time + subject only. No body printed.
import { readdirSync, readFileSync, statSync } from 'node:fs';
const MAIL = '/data/mail';
const needle = (process.argv[2] ?? '').toLowerCase();
const sinceMin = Number(process.argv[3] ?? '20');
const cutoff = Date.now() - sinceMin * 60000;
const files = readdirSync(MAIL).map(f => ({ f, m: statSync(`${MAIL}/${f}`).mtimeMs })).filter(x => x.m >= cutoff).sort((a, b) => b.m - a.m);
let n = 0;
for (const { f, m } of files) {
    const raw = readFileSync(`${MAIL}/${f}`, 'latin1');
    if (needle && !raw.toLowerCase().includes(needle)) continue;
    const subj = (/^subject:\s*(.*)$/im.exec(raw.replace(/\r\n[ \t]+/g, ' '))?.[1] ?? '').slice(0, 80);
    const to = (/^to:\s*(.*)$/im.exec(raw.replace(/\r\n[ \t]+/g, ' '))?.[1] ?? '').slice(0, 80);
    console.log(`${new Date(m).toISOString()} | to=${to} | subj=${subj}`);
    if (++n >= 25) break;
}
console.log(`(${n} matched of ${files.length} in last ${sinceMin} min)`);
