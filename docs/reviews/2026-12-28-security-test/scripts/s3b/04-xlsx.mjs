// XLSX import resilience via user import (boss, dryRun) and counterparty import (boss, dryRun). WorkbookGuard + WorkbookReader.
// Also deletes the 3 leftover chat messages from 03.
import { readFileSync } from 'node:fs';
import { ask, enter, boss, head, open, say, short } from './lib.mjs';
import { xlsx, sheet, zip, multipart, deflateRawSync } from './gen.mjs';
open('04-xlsx');
const fix = JSON.parse(readFileSync('/state/s3b-fix.json', 'utf8'));
const b = (await enter(boss)).in('ORG');

// Clean up the three clean chat messages left by 03 (own messages, delete for everyone).
const h = (await enter(head)).in('ORG');
for (const id of ['01a2b9db-8068-7867-b29a-080d764b1be6', '01a2b9db-8402-7d1d-9eb7-712a22981890', '01a2b9db-847c-770c-b766-bb053606fbc5']) {
    const r = await ask(h, 'DELETE', `/api/v1/chats/${fix.headChat}/messages/${id}`);
    say('delete chat msg', id.slice(0, 8), '->', r.status, r.code ?? '');
}

// Corpus builders (kept small on the wire).
const bigSheetXml = `<?xml version="1.0"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>${'A'.repeat(100)}</t></is></c></row></sheetData></worksheet>`;
const corpus = {
    'formula cell': xlsx(`<?xml version="1.0"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1"><f>1+2</f><v>3</v></c></row></sheetData></worksheet>`),
    'ratio bomb (24MB zeros part)': xlsx(sheet([['x']]), { extra: [{ name: 'xl/junk.bin', data: Buffer.alloc(24 * 1024 * 1024) }] }),
    'ratio bomb in sheet (deflated spaces)': xlsx(Buffer.concat([Buffer.from('<?xml version="1.0"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t xml:space="preserve">'), Buffer.alloc(24 * 1024 * 1024, 0x20), Buffer.from('</t></is></c></row></sheetData></worksheet>')])),
    'too many parts (2100)': xlsx(sheet([['x']]), { extra: Array.from({ length: 2100 }, (_, i) => ({ name: `xl/p${i}.bin`, data: Buffer.from('x') })) }),
    'huge shared string': xlsx(sheet([['x']]), { shared: Buffer.concat([Buffer.from('<?xml version="1.0"?><sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><si><t xml:space="preserve">'), Buffer.alloc(24 * 1024 * 1024, 0x41), Buffer.from('</t></si></sst>')]) }),
    'far cell BL1048000': xlsx(sheet([['x']]).replace('<c r="A1"', '<c r="BL1048000"')),
    'XXE in sheet': xlsx(`<?xml version="1.0"?><!DOCTYPE t [<!ENTITY x SYSTEM "file:///etc/passwd">]><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>&x;</t></is></c></row></sheetData></worksheet>`),
    'billion laughs in sheet': xlsx(`<?xml version="1.0"?><!DOCTYPE t [<!ENTITY a "aaaaaaaaaa"><!ENTITY b "&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;"><!ENTITY c "&b;&b;&b;&b;&b;&b;&b;&b;&b;&b;">]><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>&c;</t></is></c></row></sheetData></worksheet>`),
    'not a zip .xlsx': Buffer.from('PK\x03\x04 not really a workbook at all'),
    'empty workbook': xlsx(sheet([[]])),
};

async function imp(path, name, bytes, extra = []) {
    const f = multipart([{ name: 'file', filename: name, type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', data: bytes }, ...extra]);
    return ask(b, 'POST', path, f.body, f.headers);
}
for (const [label, bytes] of Object.entries(corpus)) {
    const r = await imp('/api/v1/user-imports?dryRun=true', 'u.xlsx', bytes);
    say('user-import', label.padEnd(34), '->', r.status, r.code ?? '', r.ms + 'ms', short(r.text, 90));
}
// Counterparty import for two representative cases.
for (const label of ['formula cell', 'XXE in sheet', 'ratio bomb in sheet (deflated spaces)']) {
    const r = await imp('/api/v1/counterparties/import?dryRun=true', 'c.xlsx', corpus[label]);
    say('cp-import', label.padEnd(34), '->', r.status, r.code ?? '', r.ms + 'ms', short(r.text, 90));
}
say('done');
