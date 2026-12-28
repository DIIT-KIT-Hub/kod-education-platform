// Throwaway files made here: a PDF, a PNG of random pixels (so its encoding costs something), padding to a size.
import { deflateSync, crc32 } from 'node:zlib'; import { randomBytes } from 'node:crypto';
export function pdf(tag, pad = 0) {
  const o = ['<</Type/Catalog/Pages 2 0 R>>', '<</Type/Pages/Kids[3 0 R]/Count 1>>', '<</Type/Page/Parent 2 0 R/MediaBox[0 0 612 792]>>'];
  let s = Buffer.from('%PDF-1.4\n'); const at = [];
  o.forEach((b, i) => { at.push(s.length); s = Buffer.concat([s, Buffer.from(`${i + 1} 0 obj\n${b}\nendobj\n`)]); });
  if (pad) { at.push(s.length); s = Buffer.concat([s, Buffer.from(`4 0 obj\n<</Length ${pad}>>\nstream\n`), randomBytes(pad), Buffer.from('\nendstream\nendobj\n')]); }
  const x = s.length; const n = at.length + 1;
  return Buffer.concat([s, Buffer.from(`xref\n0 ${n}\n0000000000 65535 f \n${at.map(a => String(a).padStart(10, '0') + ' 00000 n \n').join('')}trailer\n<</Size ${n}/Root 1 0 R>>\n%${tag}\nstartxref\n${x}\n%%EOF\n`)]);
}
export function png(w = 600, h = 600) {
  const chunk = (t, d) => { const b = Buffer.concat([Buffer.from(t), d]); const l = Buffer.alloc(4), c = Buffer.alloc(4); l.writeUInt32BE(d.length); c.writeUInt32BE(crc32(b)); return Buffer.concat([l, b, c]); };
  const head = Buffer.alloc(13); head.writeUInt32BE(w, 0); head.writeUInt32BE(h, 4); head[8] = 8; head[9] = 2;
  const rows = Buffer.concat(Array.from({ length: h }, () => Buffer.concat([Buffer.alloc(1), randomBytes(w * 3)])));
  return Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', head), chunk('IDAT', deflateSync(rows)), chunk('IEND', Buffer.alloc(0))]);
}
