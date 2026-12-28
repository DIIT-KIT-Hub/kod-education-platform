// Files for the viewer probe, built in memory. A PNG decompression bomb is streamed through deflate so the generator
// never holds the raw raster.
import { createDeflate } from 'node:zlib';
const te = s => Buffer.from(s, 'latin1');
function crc32(buf) { let c = ~0 >>> 0; for (const x of buf) { c ^= x; for (let i = 0; i < 8; i++) c = (c & 1) ? (c >>> 1) ^ 0xedb88320 : c >>> 1; } return (~c) >>> 0; }
function chunk(type, data) { const len = Buffer.alloc(4); len.writeUInt32BE(data.length); const b = Buffer.concat([te(type), data]); const crc = Buffer.alloc(4); crc.writeUInt32BE(crc32(b) >>> 0); return Buffer.concat([len, b, crc]); }
/** A grayscale PNG of w×h all-zero pixels; the IDAT is streamed deflate of (1+w)*h zero bytes. */
export async function bombPng(w, h) {
    const ihdr = Buffer.alloc(13); ihdr.writeUInt32BE(w, 0); ihdr.writeUInt32BE(h, 4); ihdr[8] = 8; ihdr[9] = 0;
    const row = Buffer.alloc(1 + w);
    const compressed = await new Promise((res, rej) => { const parts = []; const d = createDeflate(); d.on('data', b => parts.push(b)); d.on('end', () => res(Buffer.concat(parts))); d.on('error', rej); let i = 0; (function pump() { let ok = true; while (i < h && ok) { ok = d.write(row); i++; } if (i < h) d.once('drain', pump); else d.end(); })(); });
    return Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', ihdr), chunk('IDAT', compressed), chunk('IEND', Buffer.alloc(0))]);
}
export function writePdf(objects) {
    let body = '%PDF-1.7\n'; const off = [];
    objects.forEach((o, i) => { off.push(body.length); body += `${i + 1} 0 obj\n${o}\nendobj\n`; });
    const x = body.length; body += `xref\n0 ${objects.length + 1}\n0000000000 65535 f \n`;
    for (const o of off) body += `${String(o).padStart(10, '0')} 00000 n \n`;
    body += `trailer\n<< /Size ${objects.length + 1} /Root 1 0 R >>\nstartxref\n${x}\n%%EOF\n`;
    return Buffer.from(body, 'latin1');
}
