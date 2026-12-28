// Names sent rightly encoded, odd multipart shapes, exact limits, chunked and lying lengths, conditional requests, absent lists.
import tls from 'node:tls';
import { ask, clerk, enter, fixture, head, heads, made, open, say, why } from './lib.mjs';
import { multipart, page } from './gen.mjs';
open('10-http-shapes');
const fix = fixture(), b = (await enter(head)).in('ORG'), good = page('BT /F1 12 Tf 20 20 Td (hello) Tj ET');
const base = [['Title', 's3b-http'], ['TypeId', fix.activeType], ['OrganizationUnitId', fix.headUnit], ['Submit', 'false']].map(([name, data]) => ({ name, data }));
const ids = [];
const post = async (label, files, extra = [], tail = '') => {
    const f = multipart([...base, ...extra, ...files]);
    const r = await ask(b, 'POST', '/api/v1/documents', f.body, f.headers);
    if (r.status === 201) { ids.push(r.json.id); made('document', r.json.id, label); }
    say('create', label, '->', r.status, r.code ?? '', r.ms + 'ms', r.status === 201 ? '' : why(r), tail);
    return r;
};
const file = (filename, data = good, name = 'file') => ({ name, filename, type: 'application/pdf', data });
// Names: the last parameter closes the quote my builder opens.
for (const [label, name] of [
    ['name %22', 'q%22uote.pdf'], ['name* CRLF', `a.pdf"; filename*=UTF-8''cr%0d%0aSet-Cookie%3a%20x=1.pdf; z="`],
    ['name* quote', `a.pdf"; filename*=UTF-8''q%22%3b%20filename%3devil.html%3b.pdf; z="`], ['name* ../', `a.pdf"; filename*=UTF-8''..%2f..%2f..%2fetc%2fpasswd.pdf; z="`],
    ['backslashes', '..\\\\..\\\\etc\\\\passwd.pdf'], ['markup', '<img src=x onerror=alert(1)>.pdf'], ['device', 'CON.pdf'], ['250 characters', 'a'.repeat(246) + '.pdf'],
]) {
    const r = await post(label, [file(name)]);
    if (r.status === 201) { const d = await ask(b, 'GET', `/api/v1/documents/${r.json.id}/file`); const card = await ask(b, 'GET', `/api/v1/documents/${r.json.id}`); say('   download', d.status, 'disposition:', d.headers.get('content-disposition'), '| set-cookie leaked:', /x=1/.test(d.headers.get('set-cookie') ?? ''), '| card name:', JSON.stringify(card.text.match(/"fileName":"[^"]*(?:\\.[^"]*)*"/)?.[0])); }
}
await post('no file', []);
await post('two files in one field', [file('one.pdf'), file('two.pdf')]);
await post('file in another field', [file('one.pdf', good, 'upload')]);
await post('field file without a filename', [{ name: 'file', data: good }]);
// Absent lists of nested form items (the mechanism of S3B-02 elsewhere).
await post('Stages[0].DaysLimit only', [file('s.pdf')], [{ name: 'Stages[0].DaysLimit', data: '3' }]);
await post('Stages[0].Participants[0].Role only', [file('s.pdf')], [{ name: 'Stages[0].Participants[0].Role', data: 'Approve' }]);
await post('Fields[0].Value only', [file('s.pdf')], [{ name: 'Fields[0].Value', data: 'x' }]);
await post('Tags[5] only (gap)', [file('s.pdf')], [{ name: 'Tags[5]', data: 'x' }]);
// Exact limit and one more.
const MB25 = 25 * 1024 * 1024;
for (const size of [MB25, MB25 + 1]) await post(`${size} bytes`, [file('big.pdf', Buffer.concat([good, Buffer.alloc(size - good.length, 0x20)]))]);
// Conditional requests and ranges.
const d1 = await post('for ranges', [file('r.pdf')]), at = `/api/v1/documents/${d1.json.id}/file`;
const full = await ask(b, 'GET', at); say('file', full.status, full.bytes.length, 'etag', full.headers.get('etag'), 'last-modified', full.headers.get('last-modified'));
for (const range of ['bytes=0-9', 'bytes=-5', 'bytes=0-1,5-9', 'bytes=99999999-', 'bytes=9-2', 'bytes=0-18446744073709551616', 'items=0-1', 'bytes=' + '0-0,'.repeat(1000) + '1-1']) { const r = await ask(b, 'GET', at, null, { Range: range }); say('range', range.slice(0, 34), '->', r.status, r.bytes.length, r.headers.get('content-range') ?? '', r.headers.get('content-type') ?? ''); }
const none = await ask(b, 'GET', at, null, { 'If-None-Match': full.headers.get('etag') ?? '"x"', 'If-Modified-Since': new Date(Date.now() + 1e6).toUTCString() }); say('conditional ->', none.status, none.bytes.length);
// Chunked body, then lying lengths over a raw connection.
const f = multipart([...base, file('chunk.pdf')]);
const cookies = () => [...b.root.cookies].map(([n, v]) => `${n}=${v}`).join('; ');
const headers = { Origin: 'https://cabinet.test', Cookie: cookies(), 'X-CSRF-TOKEN': b.root.token, 'content-type': f.headers['content-type'] };
{ const r = await fetch('https://cabinet.test/o/ORG/api/v1/documents', { method: 'POST', headers, duplex: 'half', body: new ReadableStream({ start(c) { for (let i = 0; i < f.body.length; i += 100) c.enqueue(f.body.subarray(i, i + 100)); c.close(); } }) }); const t = await r.text(); if (r.status === 201) ids.push(JSON.parse(t).id); say('chunked ->', r.status); }
for (const [label, length] of [['length 200 too short', f.body.length - 200], ['length 5000 too long, connection closed', f.body.length + 5000]]) {
    const answer = await new Promise(done => { let got = ''; const s = tls.connect({ host: '127.0.0.1', port: 443, servername: 'cabinet.test' }, () => { s.write(`POST /o/ORG/api/v1/documents HTTP/1.1\r\nHost: cabinet.test\r\n${Object.entries(headers).map(([k, v]) => `${k}: ${v}`).join('\r\n')}\r\nContent-Length: ${length}\r\nConnection: close\r\n\r\n`); s.write(f.body); if (length > f.body.length) setTimeout(() => s.end(), 1500); }); s.on('data', x => { got += x.toString('latin1'); }); s.on('close', () => done(got)); s.on('error', () => done(got || 'reset')); setTimeout(() => { s.destroy(); done(got || 'no answer in 20 s'); }, 20000); });
    const id = answer.match(/"id":"([0-9a-f-]{36})"/)?.[1]; if (id) ids.push(id);
    say(label, '->', JSON.stringify(answer.split('\r\n')[0]), 'answers:', (answer.match(/HTTP\/1\.1 \d+/g) ?? []).length);
}
// Incoming document without the optional lists.
const c = (await enter(clerk)).in('ORG'); const o = await ask(c, 'GET', '/api/v1/incoming-documents/options'); say('incoming options', o.status, o.text.slice(0, 500));
let gone = 0; for (const id of ids) if ((await ask(b, 'DELETE', `/api/v1/documents/${id}`)).status === 204) gone++; say('created', ids.length, 'deleted', gone);
