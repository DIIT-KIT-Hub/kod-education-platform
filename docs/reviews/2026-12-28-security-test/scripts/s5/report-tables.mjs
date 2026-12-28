// Prints the tables of the report from the result files. usage: node report-tables.mjs FOLDER
import { readdirSync, readFileSync } from 'node:fs';

const folder = process.argv[2];
const cell = text => String(text ?? '').replace(/[\u0000-\u001f\u202a-\u202e\u2066-\u2069]+/g, ' ').replace(/\|/g, '\\|').replace(/`/g, "'").replace(/</g, '&lt;').slice(0, 170);
const totals = [];
const tables = [];
for (const file of readdirSync(folder).filter(f => f.endsWith('.jsonl')).sort()) {
    const rows = readFileSync(`${folder}/${file}`, 'utf8').trim().split('\n').filter(Boolean).map(JSON.parse);
    const name = file.replace('.jsonl', '');
    totals.push(`| ${name} | ${rows.filter(r => r.ok).length} | ${rows.filter(r => !r.ok).length} |`);
    tables.push(`### ${name}\n\n| Case | What | Expected | Observed | |\n| --- | --- | --- | --- | --- |\n${rows.map(r => `| ${cell(r.id)} | ${cell(r.what)} | ${cell(r.expected)} | ${cell(r.observed)} | ${r.ok ? 'ok' : '**other**'} |`).join('\n')}`);
}
console.log(`| Suite | As expected | Other |\n| --- | --- | --- |\n${totals.join('\n')}\n\n${tables.join('\n\n')}`);
