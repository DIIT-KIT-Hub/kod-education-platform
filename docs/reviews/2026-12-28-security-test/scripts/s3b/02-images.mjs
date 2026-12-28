// Image abuse via the profile photo (ivanenko) and news media (boss). Pixel bombs, SVG, animated, truncated, crop extremes.
import { ask, enter, ivanenko, boss, open, say, short, heads } from './lib.mjs';
import { png, jpeg, tinyPng, EICAR, multipart, deflateRawSync } from './gen.mjs';

open('02-images');
const iv = await enter(ivanenko);
const bo = (await enter(boss)).in('ORG');

// A real tiny animated GIF (2 frames).
const gifAnimated = (() => {
    const h = Buffer.from('474946383961' + '0100010080' + '0000' + 'ffffff000000', 'hex'); // header+LSD+GCT(2 colors)
    const appExt = Buffer.from('21ff0b4e45545343415045322e300301000000', 'hex'); // NETSCAPE loop
    const frame = Buffer.from('21f904000a0000' + '2c00000000010001000002024401' + '00', 'hex');
    return Buffer.concat([h, appExt, frame, frame, Buffer.from('3b', 'hex')]);
})();
// A zlib "bomb": IDAT inflating to ~60 MB from a tiny deflate of zeros, with a modest declared size.
const pngZlibBomb = png(2000, 2000, deflateRawSync(Buffer.alloc(20 * 1024 * 1024)));

const photoCases = [
    ['pixel bomb 30000x30000 PNG', 'big.png', 'image/png', png(30000, 30000)],
    ['pixel bomb 60000x1000 JPEG', 'big.jpg', 'image/jpeg', jpeg(60000, 1000)],
    ['zlib-bomb PNG 2000x2000', 'bomb.png', 'image/png', pngZlibBomb],
    ['animated GIF', 'anim.gif', 'image/gif', gifAnimated],
    ['truncated PNG', 'trunc.png', 'image/png', png(64, 64).subarray(0, 40)],
    ['SVG as .png', 'x.png', 'image/png', Buffer.from('<svg xmlns="http://www.w3.org/2000/svg" onload="alert(1)"/>')],
    ['EICAR as .png', 'v.png', 'image/png', Buffer.from(EICAR)],
    ['tiny valid PNG', 'ok.png', 'image/png', tinyPng],
];
for (const [label, name, type, bytes] of photoCases) {
    const crop = ['CropLeft', 'CropTop', 'CropWidth', 'CropHeight'].map((n, i) => ({ name: n, data: ['0', '0', '1', '1'][i] }));
    const f = multipart([{ name: 'file', filename: name, type, data: bytes }, ...crop]);
    const r = await ask(iv, 'PUT', '/api/v1/profile/photo', f.body, f.headers);
    const leak = /eicar|virus|malware|signature|win\.test/i.test(r.text);
    say('photo', label.padEnd(28), '->', r.status, r.code ?? '', r.ms + 'ms', leak ? 'LEAKS-NAME' : '', short(r.text, 70));
}

// Crop fraction extremes with a valid image.
for (const crop of [['-1', '-1', '2', '2'], ['0', '0', 'NaN', '1'], ['0', '0', 'Infinity', '1'], ['0.9', '0.9', '0.9', '0.9'], ['1e9', '0', '1', '1']]) {
    const parts = ['CropLeft', 'CropTop', 'CropWidth', 'CropHeight'].map((n, i) => ({ name: n, data: crop[i] }));
    const f = multipart([{ name: 'file', filename: 'ok.png', type: 'image/png', data: tinyPng }, ...parts]);
    const r = await ask(iv, 'PUT', '/api/v1/profile/photo', f.body, f.headers);
    say('crop', JSON.stringify(crop), '->', r.status, r.code ?? '', r.ms + 'ms', short(r.text, 60));
}
// Restore a clean photo.
{ const f = multipart([{ name: 'file', filename: 'ok.png', type: 'image/png', data: tinyPng }, ...['CropLeft','CropTop','CropWidth','CropHeight'].map((n,i)=>({name:n,data:['0','0','1','1'][i]}))]);
  const r = await ask(iv, 'PUT', '/api/v1/profile/photo', f.body, f.headers); say('restore photo ->', r.status); }

// News media (boss): same engine, different queue. Check the stored AVIF strips metadata.
const created = [];
for (const [label, name, type, bytes] of photoCases.slice(0, 4)) {
    const f = multipart([{ name: 'file', filename: name, type, data: bytes }]);
    const r = await ask(bo, 'POST', '/api/v1/media', f.body, f.headers);
    say('media', label.padEnd(28), '->', r.status, r.code ?? '', r.ms + 'ms', short(r.text, 70));
    if (r.status === 200 && r.json?.id) created.push(r.json.id);
}
// Download one media back and show headers + that it is AVIF with no EXIF/GPS markers.
if (created.length) {
    const d = await ask(bo, 'GET', `/media/${created[0]}`);
    const b = d.bytes;
    const hasExif = b.includes(Buffer.from('Exif')) || b.includes(Buffer.from('GPS')) || b.includes(Buffer.from('http://ns.adobe.com'));
    say('media download ->', d.status, 'bytes', b.length, 'avif=' + (b.includes(Buffer.from('ftypavif')) || b.includes(Buffer.from('ftyp'))), 'metadataMarkers=' + hasExif, '|', heads(d.headers));
}
say('created media (unattached, cleaned by MediaCleanupService in a day):', JSON.stringify(created));
