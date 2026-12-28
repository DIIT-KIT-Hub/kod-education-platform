// Publishes many bodies on one channel. usage: amqp-many.mjs USER PWFILE LINESFILE (one body per line). Never prints the password.
import fs from 'node:fs'; import tls from 'node:tls';
const [,, user, pwFile, file] = process.argv;
const pass = fs.readFileSync(pwFile, 'utf8').replace(/\n$/, '');
const bodies = fs.readFileSync(file, 'utf8').split('\n').filter(Boolean).map(x => Buffer.from(x));
const s8 = x => { const b = Buffer.from(x); return Buffer.concat([Buffer.from([b.length]), b]); };
const s32 = b => { const l = Buffer.alloc(4); l.writeUInt32BE(b.length); return Buffer.concat([l, b]); };
const m = (c, i, ...p) => { const b = Buffer.alloc(4); b.writeUInt16BE(c, 0); b.writeUInt16BE(i, 2); return Buffer.concat([b, ...p]); };
const frame = (t, ch, p) => { const h = Buffer.alloc(7); h[0] = t; h.writeUInt16BE(ch, 1); h.writeUInt32BE(p.length, 3); return Buffer.concat([h, p, Buffer.from([0xCE])]); };
const sock = tls.connect({ host: 'rabbitmq', port: 5671, servername: 'rabbitmq', ca: fs.readFileSync('/ca/ca.crt') }, () => sock.write(Buffer.from([65, 77, 81, 80, 0, 0, 9, 1])));
let buf = Buffer.alloc(0);
sock.on('data', d => { buf = Buffer.concat([buf, d]);
  while (buf.length >= 7) { const n = buf.readUInt32BE(3); if (buf.length < n + 8) break; const t = buf[0], p = buf.subarray(7, 7 + n); buf = buf.subarray(n + 8);
    if (t !== 1) continue; const k = p.readUInt16BE(0) + '.' + p.readUInt16BE(2);
    if (k === '10.10') sock.write(frame(1, 0, m(10, 11, Buffer.alloc(4), s8('PLAIN'), s32(Buffer.from(`\u0000${user}\u0000${pass}`)), s8('en_US'))));
    else if (k === '10.30') { const q = Buffer.alloc(8); q.writeUInt16BE(16, 0); q.writeUInt32BE(131072, 2); sock.write(Buffer.concat([frame(1, 0, m(10, 31, q)), frame(1, 0, m(10, 40, s8('odc'), s8(''), Buffer.from([0])))])); }
    else if (k === '10.41') sock.write(frame(1, 1, m(20, 10, s8(''))));
    else if (k === '20.11') sock.write(frame(1, 1, m(85, 10, Buffer.from([0]))));          // confirm.select: the broker acknowledges what it took
    else if (k === '85.11') { for (const b of bodies) { const h = Buffer.alloc(14); h.writeUInt16BE(60, 0); h.writeBigUInt64BE(BigInt(b.length), 4);
        sock.write(Buffer.concat([frame(1, 1, m(60, 40, Buffer.alloc(2), s8('odc.outbox'), s8('deliver'), Buffer.from([0]))), frame(2, 1, h), frame(3, 1, b)])); } }
    else if (k === '60.80') { const tag = Number(p.readBigUInt64BE(4)); if (tag >= bodies.length) { console.log(`confirmed ${bodies.length}`); sock.end(); process.exit(0); } }
    else if (k === '20.40' || k === '10.50') { console.log('closed', p.readUInt16BE(4), p.subarray(7, 7 + p[6]).toString()); process.exit(1); } } });
sock.on('error', e => { console.log('error', e.code); process.exit(2); });
setTimeout(() => { console.log('timeout'); process.exit(3); }, 30000);
