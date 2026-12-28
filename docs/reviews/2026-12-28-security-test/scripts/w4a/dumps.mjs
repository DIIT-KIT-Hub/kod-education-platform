// Counts secret-like strings in the memory dumps WSL made of the crashed processes. Prints numbers only. usage: dumps.mjs DUMP
import fs from 'node:fs'; const b = fs.readFileSync(process.argv[2]);
const count = x => { let n = 0; for (const e of ['latin1', 'utf16le']) { const k = Buffer.from(x, e); for (let i = b.indexOf(k); i >= 0; i = b.indexOf(k, i + k.length)) n++; } return n; };
// "Password=" followed by something that is no placeholder: at least 12 letters or digits
let values = 0; for (const e of ['latin1', 'utf16le']) { const k = Buffer.from('Password=', e), w = e === 'latin1' ? 1 : 2; for (let i = b.indexOf(k); i >= 0; i = b.indexOf(k, i + k.length)) if (/^[A-Za-z0-9+/_=-]{12}/.test(b.subarray(i + k.length, i + k.length + 12 * w).toString(e))) values++; }
console.log(JSON.stringify({ MB: Math.round(b.length / 1e6), 'Password=': count('Password='), 'with a value': values, 'BEGIN PRIVATE': count('BEGIN PRIVATE KEY') }));
