// The import of spreadsheets with a valid control and the reason of every refusal; then growing workbooks. Trials only.
import { ask, boss, enter, open, say, sleep, why } from './lib.mjs';
import { multipart, sheet, xlsx, zip } from './gen.mjs';
open('12-xlsx-real');
const b = (await enter(boss)).in('ORG'); const only = process.argv[2];
const H = ['Вид', 'Назва', 'Коротка назва', 'Код', 'Адреса', 'Контактна особа', 'Посада', 'E-mail', 'Телефон'], row = ['Юридична особа', 'ТОВ s3b', '', '', '', '', '', '', ''];
const u = s => Buffer.from(s, 'utf8'), good = sheet([H, row]), x = (xml, o) => xlsx(u(xml), o);
const more = cells => good.replace('</sheetData>', cells + '</sheetData>');
const big = 24 * 1024 * 1024;
const cp = {
    'valid control': x(good),
    'number in the code column': x(sheet([H, [...row.slice(0, 3), 14360570, '', '', '', '', '']])),
    'formula in the data': x(more('<row r="3"><c r="B3"><f>WEBSERVICE("http://127.0.0.1:1/")</f><v>1</v></c></row>')),
    'array formula A1:XFD1048576': x(more('<row r="3"><c r="B3"><f t="array" ref="A1:XFD1048576">1</f><v>1</v></c></row>')),
    'false dimension, merged, hidden row': x(good.replace('<sheetData>', '<dimension ref="A1:XFD1048576"/><sheetData>').replace('<row r="2">', '<row r="2" hidden="1">').replace('</sheetData>', '</sheetData><mergeCells count="1"><mergeCell ref="A1:XFD1048576"/></mergeCells>')),
    'far cell with a value': x(more('<row r="1048576"><c r="XFD1048576"><v>1</v></c></row>')),
    'far empty cells': x(more('<row r="1048576"><c r="XFD1048576"/></row>')),
    'row number 99999999999': x(more('<row r="99999999999"><c><v>1</v></c></row>')),
    'style number 99999999999': x(more('<row r="3"><c r="B3" s="99999999999"><v>1</v></c></row>')),
    'shared index -1 and 2147483648': x(more('<row r="3"><c r="B3" t="s"><v>-1</v></c><c r="C3" t="s"><v>2147483648</v></c></row>')),
    'date 1e308': x(more('<row r="3"><c r="B3"><v>1e308</v></c></row>')),
    'DTD in the sheet': x(good.replace('?>', '?><!DOCTYPE t [<!ENTITY x SYSTEM "file:///etc/passwd">]>').replace('ТОВ s3b', '&x;')),
    'external link part': x(good, { extra: [{ name: 'xl/externalLinks/externalLink1.xml', data: u('<externalLink xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"/>') }, { name: 'xl/externalLinks/_rels/externalLink1.xml.rels', data: u('<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="r" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/externalLinkPath" Target="http://127.0.0.1:1/x.xlsx" TargetMode="External"/></Relationships>') }] }),
    'part of 24 MB': x(good, { extra: [{ name: 'xl/junk.bin', data: Buffer.alloc(big) }] }),
    '2100 parts': x(good, { extra: Array.from({ length: 2100 }, (_, i) => ({ name: `xl/p${i}.bin`, data: Buffer.from('x') })) }),
    'names ../ and twice the same': x(good, { extra: [{ name: '../../x', data: Buffer.from('x') }, { name: 'xl/workbook.xml', data: Buffer.from('x') }] }),
    'csv as xlsx': u('Вид;Назва\nx;y'),
};
const send = (name, data, path) => { const f = multipart([{ name: 'file', filename: name, type: 'application/octet-stream', data }]); return ask(b, 'POST', path, f.body, f.headers); };
if (only !== 'grow') for (const [label, data] of Object.entries(cp)) { const r = await send('c.xlsx', data, '/api/v1/counterparties/import?dryRun=true'); say('cp', label.padEnd(38), data.length, '->', r.status, r.code ?? '', r.ms + 'ms', why(r)); }
if (only === 'grow') {
    // Shared strings with changing text, so the ratio stays under the guard's 200: the table is read before the cell budget.
    for (const mb of (process.argv[3] ?? '8').split(',').map(Number)) {
        const items = []; let size = 0, seed = 7; while (size < mb * 1048576) { seed = (seed * 1103515245 + 12345) & 0x7fffffff; const s = `<si><t>${(seed % 1000).toString(36)}</t></si>`; items.push(s); size += s.length; }
        const data = x(good, { shared: Buffer.from('<?xml version="1.0"?><sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">' + items.join('') + '</sst>') });
        const r = await send('c.xlsx', data, '/api/v1/counterparties/import?dryRun=true'); say('grow', mb, 'MB,', items.length, 'strings,', data.length, 'bytes sent ->', r.status, r.code ?? '', r.ms + 'ms', why(r));
        await sleep(8000);
    }
}
