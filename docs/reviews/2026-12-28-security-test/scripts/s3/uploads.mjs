// Upload defences on the paths the administrator reaches without creating signed state: a profile photo and a news image.
// Content-mismatch, EICAR, an SVG posing as PNG, a huge-pixel PNG, a real control. usage: uploads.mjs
import { readFileSync } from 'node:fs';
import { deflateRawSync } from 'node:zlib';
import { ask, boss, enter, open, say, short } from './lib.mjs';

open('uploads');
const b = (await enter(boss)).in('ORG');
const EICAR = 'X5O!P%@AP[4\\PZX54(P^)7CC)7}$EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*';
const PNG1 = Buffer.from('89504e470d0a1a0a0000000d49484452000000010000000108060000001f15c4890000000d4944415478da6360000002000154a24f5f0000000049454e44ae426082', 'hex');
const SVG = Buffer.from('<svg xmlns="http://www.w3.org/2000/svg" onload="alert(1)"><script>alert(1)</script></svg>');

/** A valid PNG header declaring width×height but with a tiny body: the loader should refuse it by its pixel count. */
function hugePng(width, height) {
    const crc = buf => { let c = ~0 >>> 0; for (const byte of buf) { c ^= byte; for (let i = 0; i < 8; i++) c = (c & 1) ? (c >>> 1) ^ 0xedb88320 : c >>> 1; } return (~c) >>> 0; };
    const chunk = (kind, data) => { const k = Buffer.from(kind); const len = Buffer.alloc(4); len.writeUInt32BE(data.length); const body = Buffer.concat([k, data]); const c = Buffer.alloc(4); c.writeUInt32BE(crc(body)); return Buffer.concat([len, body, c]); };
    const ihdr = Buffer.alloc(13); ihdr.writeUInt32BE(width, 0); ihdr.writeUInt32BE(height, 4); ihdr[8] = 8; ihdr[9] = 2;
    const idat = deflateRawSync(Buffer.alloc(0));
    return Buffer.concat([Buffer.from('89504e470d0a1a0a', 'hex'), chunk('IHDR', ihdr), chunk('IDAT', idat), chunk('IEND', Buffer.alloc(0))]);
}

/** A multipart body with one file field. */
function form(field, name, type, bytes) {
    const boundary = '----s3' + Math.random().toString(16).slice(2);
    const head = `--${boundary}\r\nContent-Disposition: form-data; name="${field}"; filename="${name}"\r\nContent-Type: ${type}\r\n\r\n`;
    return { body: Buffer.concat([Buffer.from(head), Buffer.isBuffer(bytes) ? bytes : Buffer.from(bytes), Buffer.from(`\r\n--${boundary}--\r\n`)]), headers: { 'content-type': `multipart/form-data; boundary=${boundary}` } };
}

const cases = [
    ['photo', '/api/v1/profile/photo', 'file', 'shell.png', 'image/png', EICAR, 'EICAR as a PNG photo'],
    ['photo', '/api/v1/profile/photo', 'file', 'x.png', 'image/png', SVG, 'SVG posing as PNG'],
    ['photo', '/api/v1/profile/photo', 'file', 'big.png', 'image/png', hugePng(30000, 30000), 'a 900 MP PNG header'],
    ['photo', '/api/v1/profile/photo', 'file', 'name.svg', 'image/svg+xml', SVG, 'a real SVG, svg extension'],
    ['media', '/api/v1/media', 'file', 'x.png', 'image/png', SVG, 'SVG posing as a news PNG'],
    ['media', '/api/v1/media', 'file', 'eicar.png', 'image/png', EICAR, 'EICAR as a news PNG'],
];
for (const [kind, note_i, field, name, type, bytes, note] of cases) {
    const { body, headers } = form(field, name, type, bytes);
    const r = await ask(b, 'POST', note_i, body, headers);
    const mentionsMalware = /eicar|virus|malware|signature/i.test(r.text);
    say(kind, note, '->', r.status, r.code ?? '', r.ms + 'ms', mentionsMalware ? 'MENTIONS-MALWARE-NAME' : '', short(r.text, 90));
}
