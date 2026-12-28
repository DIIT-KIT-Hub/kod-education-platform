import { readFileSync } from 'node:fs';
import { deflateRawSync } from 'node:zlib';
import { ask, boss, enter, open, say, short } from './lib.mjs';
open('uploads2');
const b = (await enter(boss)).in('ORG');
const EICAR = 'X5O!P%@AP[4\\PZX54(P^)7CC)7}$EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*';
const SVG = Buffer.from('<svg xmlns="http://www.w3.org/2000/svg" onload="alert(1)"><script>alert(1)</script></svg>');
function hugePng(w, h) { const crc = u => { let c = ~0 >>> 0; for (const x of u) { c ^= x; for (let i = 0; i < 8; i++) c = (c & 1) ? (c >>> 1) ^ 0xedb88320 : c >>> 1; } return (~c) >>> 0; }; const chunk = (k, d) => { const kb = Buffer.from(k); const l = Buffer.alloc(4); l.writeUInt32BE(d.length); const body = Buffer.concat([kb, d]); const c = Buffer.alloc(4); c.writeUInt32BE(crc(body)); return Buffer.concat([l, body, c]); }; const ihdr = Buffer.alloc(13); ihdr.writeUInt32BE(w, 0); ihdr.writeUInt32BE(h, 4); ihdr[8] = 8; ihdr[9] = 2; return Buffer.concat([Buffer.from('89504e470d0a1a0a', 'hex'), chunk('IHDR', ihdr), chunk('IDAT', deflateRawSync(Buffer.alloc(0))), chunk('IEND', Buffer.alloc(0))]); }
function form(field, name, type, bytes) { const bd = '----s3' + Math.random().toString(16).slice(2); const head = `--${bd}\r\nContent-Disposition: form-data; name="${field}"; filename="${name}"\r\nContent-Type: ${type}\r\n\r\n`; return { body: Buffer.concat([Buffer.from(head), Buffer.isBuffer(bytes) ? bytes : Buffer.from(bytes), Buffer.from(`\r\n--${bd}--\r\n`)]), headers: { 'content-type': `multipart/form-data; boundary=${bd}` } }; }
const cases = [
    ['PUT', '/api/v1/profile/photo', 'file', 'shell.png', 'image/png', EICAR, 'photo: EICAR as PNG'],
    ['PUT', '/api/v1/profile/photo', 'file', 'x.png', 'image/png', SVG, 'photo: SVG as PNG'],
    ['PUT', '/api/v1/profile/photo', 'file', 'big.png', 'image/png', hugePng(30000, 30000), 'photo: 900 MP PNG header'],
    ['POST', '/api/v1/media', 'file', 'x.png', 'image/png', SVG, 'media: SVG as PNG (timing #1)'],
    ['POST', '/api/v1/media', 'file', 'x.png', 'image/png', SVG, 'media: SVG as PNG (timing #2)'],
    ['POST', '/api/v1/media', 'file', 'big.png', 'image/png', hugePng(30000, 30000), 'media: 900 MP PNG header'],
];
for (const [verb, path, field, name, type, bytes, note] of cases) {
    const { body, headers } = form(field, name, type, bytes);
    const r = await ask(b, verb, path, body, headers);
    const leak = /eicar|win\.test|virus|malware|signature/i.test(r.text);
    say(note, '->', r.status, r.code ?? '', r.ms + 'ms', leak ? 'LEAKS-NAME' : '', short(r.text, 70));
}
