// Read-only peek at /data/mail (the cabinet's volume via run.sh). Masks addresses; never prints a code.
import { readdirSync, readFileSync, statSync } from 'node:fs';
const dir = '/data/mail';
const files = readdirSync(dir).filter(f => f.endsWith('.eml')).map(f => ({ f, t: statSync(`${dir}/${f}`).mtimeMs })).sort((a, b) => b.t - a.t).slice(0, Number(process.argv[2] ?? 6));
for (const { f, t } of files) {
    const raw = readFileSync(`${dir}/${f}`, 'latin1');
    const to = (raw.match(/^To:.*$/mi)?.[0] ?? '').replace(/[^@<\s:]+@/g, 'MASK@');
    const subj = (raw.match(/^Subject:.*$/mi)?.[0] ?? '').slice(0, 60);
    console.log(`${new Date(t).toISOString()} | ${f.slice(0, 22)} | ${to} | ${subj}`);
}
