// Hostile .docx through template upload (boss, documents.types) → DocxPackage.Read. External refs, active content, XXE, bombs.
import { randomUUID } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { ask, enter, boss, open, say, short, made } from './lib.mjs';
import { zip, docx, multipart } from './gen.mjs';
open('05-docx-template');
const fix = JSON.parse(readFileSync('/state/s3b-fix.json', 'utf8'));
const b = (await enter(boss)).in('ORG');
const type = fix.activeType;
const CT = '[Content_Types].xml';
const ctXml = `<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>`;
const rels = `<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>`;
const docXml = `<?xml version="1.0" encoding="UTF-8"?><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p><w:r><w:t>hi</w:t></w:r></w:p></w:body></w:document>`;
const docRels = t => `<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">${t}</Relationships>`;
const base = extraRels => zip([
    { name: CT, data: ctXml }, { name: '_rels/.rels', data: rels },
    { name: 'word/_rels/document.xml.rels', data: docRels(extraRels) },
    { name: 'word/document.xml', data: docXml },
]);
const deepXml = `<?xml version="1.0"?><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>${'<w:p>'.repeat(260)}x${'</w:p>'.repeat(260)}</w:body></w:document>`;

const cases = {
    'external TargetMode (http)': base('<Relationship Id="r2" Type="http://x/image" Target="http://169.254.169.254/" TargetMode="External"/>'),
    'external TargetMode (file)': base('<Relationship Id="r2" Type="http://x/oleObject" Target="file:///etc/passwd" TargetMode="External"/>'),
    'attachedTemplate rel': base('<Relationship Id="r2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/attachedTemplate" Target="http://x/t.dotx" TargetMode="External"/>'),
    'altChunk (aFChunk)': base('<Relationship Id="r2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/aFChunk" Target="chunk.html"/>'),
    'oleObject rel': base('<Relationship Id="r2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/oleObject" Target="o.bin"/>'),
    'vbaProject part (macro)': zip([{ name: CT, data: ctXml }, { name: '_rels/.rels', data: rels }, { name: 'word/document.xml', data: docXml }, { name: 'word/vbaProject.bin', data: Buffer.from('macro') }]),
    'XXE in document.xml': zip([{ name: CT, data: ctXml }, { name: '_rels/.rels', data: rels }, { name: 'word/document.xml', data: Buffer.from('<?xml version="1.0"?><!DOCTYPE w [<!ENTITY x SYSTEM "file:///etc/passwd">]><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p><w:r><w:t>&x;</w:t></w:r></w:p></w:body></w:document>') }]),
    'billion laughs in Content_Types': zip([{ name: CT, data: Buffer.from('<?xml version="1.0"?><!DOCTYPE T [<!ENTITY a "aa"><!ENTITY b "&a;&a;&a;&a;&a;"><!ENTITY c "&b;&b;&b;&b;&b;">]><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="xml" ContentType="&c;"/></Types>') }, { name: '_rels/.rels', data: rels }, { name: 'word/document.xml', data: docXml }]),
    'too many parts (210)': zip([{ name: CT, data: ctXml }, { name: '_rels/.rels', data: rels }, { name: 'word/document.xml', data: docXml }, ...Array.from({ length: 210 }, (_, i) => ({ name: `word/media/p${i}.bin`, data: Buffer.from('x') }))]),
    'ratio bomb part (24MB zeros)': zip([{ name: CT, data: ctXml }, { name: '_rels/.rels', data: rels }, { name: 'word/document.xml', data: docXml }, { name: 'word/media/big.bin', data: Buffer.alloc(24 * 1024 * 1024) }]),
    'depth bomb (260 nested)': zip([{ name: CT, data: ctXml }, { name: '_rels/.rels', data: rels }, { name: 'word/document.xml', data: Buffer.from(deepXml) }]),
    'zip-slip name (../)': zip([{ name: CT, data: ctXml }, { name: '_rels/.rels', data: rels }, { name: 'word/document.xml', data: docXml }, { name: '../evil.xml', data: Buffer.from('x') }]),
    'not office zip': Buffer.from('PK\x03\x04 plain zip no content types'),
    'no main document': zip([{ name: CT, data: ctXml.replace('<Override', '<!--').replace('/>', '-->') }, { name: '_rels/.rels', data: rels }, { name: 'word/document.xml', data: docXml }]),
    'valid docx (control)': docx(),
};
const created = [];
for (const [label, bytes] of Object.entries(cases)) {
    const f = multipart([{ name: 'TypeId', data: type }, { name: 'Name', data: 's3b-' + randomUUID().slice(0, 8) }, { name: 'file', filename: 't.docx', type: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document', data: bytes }]);
    const r = await ask(b, 'POST', '/api/v1/document-templates', f.body, f.headers);
    say('tpl', label.padEnd(30), '->', r.status, r.code ?? '', r.ms + 'ms', short(r.text, 90));
    if (r.status === 201 && r.json?.id) { created.push(r.json.id); made('document-template', r.json.id, label); }
}
let deleted = 0;
for (const id of created) { const r = await ask(b, 'DELETE', `/api/v1/document-templates/${id}`); if (r.status < 300) deleted++; else say('leftover template', id, r.status, r.code); }
say('created', created.length, 'deleted', deleted);
