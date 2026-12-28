// How long one connection may keep sending its headers. usage: slow-headers.mjs [SECONDS] ; one line every 3 s, a silent one beside it
import tls from 'node:tls'; import fs from 'node:fs'; const max = +(process.argv[2] ?? 150), ca = fs.readFileSync('/ca.crt');
const one = (label, first, every) => new Promise(r => { const s = tls.connect({ host: '127.0.0.1', port: 443, servername: 'cabinet.test', ca }, () => { s.write(first); }); const t = Date.now(); let got = '', i = every && setInterval(() => s.write('X-A: b\r\n'), every);
  const end = w => { clearInterval(i); clearTimeout(z); console.log(`${label}: ${w} after ${((Date.now() - t) / 1000).toFixed(1)}s${got ? ' answer ' + got.slice(9, 12) : ''}`); s.destroy(); r(); }; const z = setTimeout(() => end('still open'), max * 1000);
  s.on('data', d => got += d.toString('latin1').slice(0, 30)); s.on('error', e => end(e.code)); s.on('close', () => end('closed')); });
await Promise.all([one('nothing sent', '', 0), one('begun, then silent', 'GET / HTTP/1.1\r\nHost: cabinet.test\r\n', 0), one('a header line every 3 s', 'GET / HTTP/1.1\r\nHost: cabinet.test\r\n', 3000), one('the same without Host', 'GET / HTTP/1.1\r\n', 3000)]);
