// Signed-container parser resilience through document import trial (boss, documents.import, Commit=false).
// Parser only; signature acceptance belongs to another stream. Expect clean errors, no 500, no hang, no fetch.
import { readFileSync } from 'node:fs';
import { ask, enter, boss, open, say, short } from './lib.mjs';
import { zip, pdf, multipart } from './gen.mjs';
open('06-import');
const fix = JSON.parse(readFileSync('/state/s3b-fix.json', 'utf8'));
const b = (await enter(boss)).in('ORG');
const unit = fix.bossUnit;

const xxe = '<?xml version="1.0"?><!DOCTYPE a [<!ENTITY x SYSTEM "file:///etc/passwd">]><asic:XAdESSignatures xmlns:asic="http://uri.etsi.org/02918/v1.2.1#"><x>&x;</x></asic:XAdESSignatures>';
const laughs = '<?xml version="1.0"?><!DOCTYPE a [<!ENTITY a "aa"><!ENTITY b "&a;&a;&a;&a;&a;"><!ENTITY c "&b;&b;&b;&b;&b;"><!ENTITY d "&c;&c;&c;&c;&c;">]><root>&d;</root>';
const asice = (sig, extra = []) => zip([
    { name: 'mimetype', data: Buffer.from('application/vnd.etsi.asic-e+zip'), store: true },
    { name: 'doc.txt', data: Buffer.from('hello') },
    { name: 'META-INF/signatures.xml', data: Buffer.from(sig) },
    ...extra,
]);
const cases = [
    ['asice XXE signatures.xml', 'a.asice', 'application/vnd.etsi.asic-e+zip', asice(xxe)],
    ['asice billion laughs', 'a.asice', 'application/vnd.etsi.asic-e+zip', asice(laughs)],
    ['asice >100 entries', 'a.asice', 'application/vnd.etsi.asic-e+zip', zip(Array.from({ length: 150 }, (_, i) => ({ name: `f${i}.txt`, data: Buffer.from('x') })))],
    ['asice ratio bomb (24MB)', 'a.asice', 'application/vnd.etsi.asic-e+zip', asice('<x/>', [{ name: 'big.bin', data: Buffer.alloc(24 * 1024 * 1024) }])],
    ['asice entry size lie', 'a.asice', 'application/vnd.etsi.asic-e+zip', zip([{ name: 'a.txt', data: Buffer.from('hello'), sizeOverride: 9999 }])],
    ['p7s truncated CMS', 'c.p7s', 'application/pkcs7-signature', Buffer.from([0x30, 0x82, 0x7f, 0xff, 0x02, 0x01])],
    ['p7s deep nested seq', 'c.p7s', 'application/pkcs7-signature', Buffer.concat([...Array.from({ length: 2000 }, () => Buffer.from([0x30, 0x80]))])],
    ['p7s garbage', 'c.p7s', 'application/pkcs7-signature', Buffer.from('not a signature at all')],
    ['pdf no signature', 's.pdf', 'application/pdf', pdf()],
    ['pdf fake ByteRange', 's.pdf', 'application/pdf', pdf('9 0 obj\n<< /Type /Sig /ByteRange [0 9999999999 9999999999 9999999999] /Contents <00> >>\nendobj\n')],
    ['xml standalone XXE', 's.xml', 'application/xml', Buffer.from(xxe)],
];
for (const [label, name, type, bytes] of cases) {
    // No Items: ReadItems builds the item itself (empty lists), so CheckAsync passes and the signature parser runs.
    const f = multipart([
        { name: 'Commit', data: 'false' }, { name: 'OrganizationUnitId', data: unit },
        { name: 'files', filename: name, type, data: bytes },
    ]);
    const r = await ask(b, 'POST', '/api/v1/document-imports', f.body, f.headers);
    const leak = /root:|passwd|aaaaa/i.test(r.text);
    say('import', label.padEnd(26), '->', r.status, r.code ?? '', r.ms + 'ms', leak ? 'LEAK!' : '', short(r.text, 90));
}
say('done');
