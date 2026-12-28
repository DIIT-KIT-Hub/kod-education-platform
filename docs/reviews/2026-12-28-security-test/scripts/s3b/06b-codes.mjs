// Records the exact trial verdict code for representative malformed containers (clerk, separate import budget).
import { readFileSync } from 'node:fs';
import { ask, enter, clerk, open, say } from './lib.mjs';
import { zip, pdf, multipart } from './gen.mjs';
open('06b-codes');
const fix = JSON.parse(readFileSync('/state/s3b-fix.json', 'utf8'));
const b = (await enter(clerk)).in('ORG');
const unit = fix.clerkUnit;
const xxe = '<?xml version="1.0"?><!DOCTYPE a [<!ENTITY x SYSTEM "file:///etc/passwd">]><root><x>&x;</x></root>';
const asice = sig => zip([{ name: 'mimetype', data: Buffer.from('application/vnd.etsi.asic-e+zip'), store: true }, { name: 'doc.txt', data: Buffer.from('hi') }, { name: 'META-INF/signatures.xml', data: Buffer.from(sig) }]);
const cases = [
    ['asice XXE', 'a.asice', 'application/vnd.etsi.asic-e+zip', asice(xxe)],
    ['p7s garbage', 'c.p7s', 'application/pkcs7-signature', Buffer.from('not a signature')],
    ['pdf no sig', 's.pdf', 'application/pdf', pdf()],
];
for (const [label, name, type, bytes] of cases) {
    const f = multipart([{ name: 'Commit', data: 'false' }, { name: 'OrganizationUnitId', data: unit }, { name: 'files', filename: name, type, data: bytes }]);
    const r = await ask(b, 'POST', '/api/v1/document-imports', f.body, f.headers);
    const file = r.json?.files?.[0];
    say(label.padEnd(12), '->', r.status, '| errorCode=', file?.errorCode ?? '(none)', '| verdict=', JSON.stringify(file?.verdict ?? file?.status ?? ''), '| full:', JSON.stringify(file).slice(0, 220));
}
