// Real image files: orientation and metadata, CMYK, animation, polyglot, header claims, surplus data, two people at once.
import { deflateSync } from 'node:zlib';
import { randomUUID } from 'node:crypto';
import { ask, boss, enter, fixture, fx, head, heads, ivanenko, open, say, why } from './lib.mjs';
import { jpeg, multipart, png } from './gen.mjs';
open('11-images-real');
const fix = fixture(), bo = (await enter(boss)).in('ORG'), iv = (await enter(ivanenko)).in('ORG'), he = (await enter(head)).in('ORG');
const mark = 'S3B-METADATA-MARK';
const exif = (() => { // APP1 with an ImageDescription and a GPS pointer, plus an XMP packet and a comment
    const text = Buffer.from(mark + '\0'); const tiff = Buffer.alloc(8 + 2 + 12 + 4); tiff.write('II', 0); tiff.writeUInt16LE(42, 2); tiff.writeUInt32LE(8, 4); tiff.writeUInt16LE(1, 8); tiff.writeUInt16LE(0x010e, 10); tiff.writeUInt16LE(2, 12); tiff.writeUInt32LE(text.length, 14); tiff.writeUInt32LE(26, 18);
    const app1 = Buffer.concat([Buffer.from('Exif\0\0'), tiff, text]); const xmp = Buffer.from('http://ns.adobe.com/xap/1.0/\0<x:xmpmeta xmlns:x="adobe:ns:meta/">' + mark + '</x:xmpmeta>');
    const seg = (m, d) => { const h = Buffer.from([0xff, m, 0, 0]); h.writeUInt16BE(d.length + 2, 2); return Buffer.concat([h, d]); };
    return Buffer.concat([seg(0xe1, app1), seg(0xe1, xmp), seg(0xfe, Buffer.from(mark))]);
})();
const rotated = fx('rotated.jpg'), tagged = Buffer.concat([rotated.subarray(0, 2), exif, rotated.subarray(2), Buffer.from(mark + '<script>alert(1)</script>')]);
const bigText = Buffer.concat([rotated.subarray(0, 2), ...Array.from({ length: 150 }, () => { const h = Buffer.from([0xff, 0xfe, 0xff, 0xff]); return Buffer.concat([h, Buffer.alloc(65533, 0x41)]); }), rotated.subarray(2)]);
const solid = (w, h) => png(w, h, deflateSync(Buffer.alloc((w * 3 + 1) * h), { level: 9 }));
const cases = [
    ['plain.png', fx('plain.png')], ['cmyk.jpg', fx('cmyk.jpg')], ['animated.gif', fx('animated.gif')], ['polyglot.jpg', fx('polyglot.jpg')], ['oversized.png', fx('oversized.png')], ['truncated.png', fx('truncated.png')],
    ['tagged.jpg', tagged], ['9.8 MB of comments.jpg', bigText], ['jpeg header 60000x1000.jpg', jpeg(60000, 1000)], ['24.9 MP one colour.png', solid(4990, 4990)], ['25.1 MP one colour.png', solid(5010, 5010)],
    ['stamp.pdf as .jpg', fx('stamp.pdf')], ['tiff.tif', Buffer.from('49492a0008000000', 'hex')], ['svg.svg', Buffer.from('<svg xmlns="http://www.w3.org/2000/svg" width="9" height="9"><image href="http://127.0.0.1:1/x"/></svg>')], ['empty.png', Buffer.alloc(0)],
];
const send = (b, name, data) => { const f = multipart([{ name: 'file', filename: name.replace(/ /g, '_'), type: 'image/png', data }]); return ask(b, 'POST', '/api/v1/media', f.body, f.headers); };
for (const [name, data] of cases) {
    const r = await send(bo, name, data); say('media', name.padEnd(28), data.length, 'bytes ->', r.status, r.code ?? '', r.ms + 'ms', r.status === 200 ? r.json.id : why(r));
    if (r.status === 200) for (const v of ['', '/thumb']) { const d = await ask(bo, 'GET', `/media/${r.json.id}${v}`); const s = d.bytes.toString('latin1'); say('   out' + v, d.status, d.bytes.length, d.headers.get('content-type'), 'brand', s.slice(8, 12), 'mark', s.includes(mark), 'Exif', s.includes('Exif'), 'script', /script|xmp/i.test(s)); if (!v) { const e = d.headers.get('etag'); if (e) say('   etag ->', (await ask(bo, 'GET', `/media/${r.json.id}`, null, { 'If-None-Match': e })).status); const other = await ask(iv, 'GET', `/media/${r.json.id}`); say('   another person, unattached ->', other.status); } }
}
// Two people at once, one heavy picture each; then one person with two.
const heavy = solid(4900, 4900);
let t = performance.now(); const [x, y] = await Promise.all([send(bo, 'a.png', heavy), send(bo, 'b.png', heavy)]); say('one person, two at once ->', x.status, x.code ?? '', x.ms, '|', y.status, y.code ?? '', y.ms, 'total', Math.round(performance.now() - t));
// Chat: photos are made again, GIF is kept as it came. Sent in a message of my own and deleted.
for (const [name, type, data] of [['tagged.jpg', 'image/jpeg', tagged], ['animated.gif', 'image/gif', fx('animated.gif')], ['oversized.png', 'image/png', fx('oversized.png')], ['page.html.gif', 'image/gif', Buffer.concat([Buffer.from('GIF89a'), Buffer.from('<script>alert(1)</script>')])], ['x.csv', 'text/csv', Buffer.from('=cmd()|1\n<script>1</script>')], ['x.json', 'application/json', Buffer.from('{"a":"<script>"}')], ['x.md', 'text/markdown', Buffer.from('<img src=x onerror=1>')]]) {
    const f = multipart([{ name: 'ClientId', data: randomUUID() }, { name: 'files', filename: name, type, data }]);
    const r = await ask(he, 'POST', `/api/v1/chats/${fix.headChat}/messages`, f.body, f.headers); say('chat', name, '->', r.status, r.code ?? '', r.status === 200 ? '' : why(r));
    if (r.status === 200) { const a = r.json.attachments?.[0]; const d = await ask(he, 'GET', `/api/v1/chats/${fix.headChat}/attachments/${a.id}`); say('   out', d.status, d.bytes.length, 'mark', d.bytes.includes(mark), heads(d.headers).replace(/ \| content-security-policy=[^|]*/, '')); say('   removed', (await ask(he, 'DELETE', `/api/v1/chats/${fix.headChat}/messages/${r.json.id}`)).status, 'after:', (await ask(he, 'GET', `/api/v1/chats/${fix.headChat}/attachments/${a.id}`)).status); }
}
