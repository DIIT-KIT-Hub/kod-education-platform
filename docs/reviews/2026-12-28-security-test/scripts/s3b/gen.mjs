// Builds hostile files in memory for stream s3b. No secrets. Each builder returns a Buffer.
// ZIP is written by hand so entry names, counts, declared sizes and ratios can be chosen freely.
import { deflateRawSync, gzipSync } from 'node:zlib';

const te = s => Buffer.from(s, 'binary');
function crc32(buf) {
    let c = ~0 >>> 0;
    for (const x of buf) { c ^= x; for (let i = 0; i < 8; i++) c = (c & 1) ? (c >>> 1) ^ 0xedb88320 : c >>> 1; }
    return (~c) >>> 0;
}

/**
 * A ZIP built from chosen entries. Each entry: { name, data, store (no compression), crcOverride, sizeOverride }.
 * @param {{name:string,data:Buffer,store?:boolean,crcOverride?:number,sizeOverride?:number,compressedOverride?:number}[]} entries
 */
export function zip(entries) {
    const locals = [];
    const central = [];
    let offset = 0;
    for (const e of entries) {
        const data = Buffer.isBuffer(e.data) ? e.data : Buffer.from(e.data);
        const comp = e.store ? data : deflateRawSync(data);
        const method = e.store ? 0 : 8;
        const crc = e.crcOverride ?? crc32(data);
        const usize = e.sizeOverride ?? data.length;
        const csize = e.compressedOverride ?? comp.length;
        const name = Buffer.from(e.name, 'utf8');
        const lh = Buffer.alloc(30);
        lh.writeUInt32LE(0x04034b50, 0); lh.writeUInt16LE(20, 4); lh.writeUInt16LE(e.name.match(/[^\x00-\x7f]/) ? 0x800 : 0, 6);
        lh.writeUInt16LE(method, 8); lh.writeUInt16LE(0, 10); lh.writeUInt16LE(0, 12);
        lh.writeUInt32LE(crc >>> 0, 14); lh.writeUInt32LE(csize >>> 0, 18); lh.writeUInt32LE(usize >>> 0, 22);
        lh.writeUInt16LE(name.length, 26); lh.writeUInt16LE(0, 28);
        const local = Buffer.concat([lh, name, comp]);
        locals.push(local);
        const ch = Buffer.alloc(46);
        ch.writeUInt32LE(0x02014b50, 0); ch.writeUInt16LE(20, 4); ch.writeUInt16LE(20, 6);
        ch.writeUInt16LE(e.name.match(/[^\x00-\x7f]/) ? 0x800 : 0, 8); ch.writeUInt16LE(method, 10);
        ch.writeUInt32LE(crc >>> 0, 16); ch.writeUInt32LE(csize >>> 0, 20); ch.writeUInt32LE(usize >>> 0, 24);
        ch.writeUInt16LE(name.length, 28); ch.writeUInt32LE(offset, 42);
        central.push(Buffer.concat([ch, name]));
        offset += local.length;
    }
    const cd = Buffer.concat(central);
    const cdStart = offset;
    const eocd = Buffer.alloc(22);
    eocd.writeUInt32LE(0x06054b50, 0); eocd.writeUInt16LE(entries.length, 8); eocd.writeUInt16LE(entries.length, 10);
    eocd.writeUInt32LE(cd.length, 12); eocd.writeUInt32LE(cdStart, 16);
    return Buffer.concat([...locals, cd, eocd]);
}

/** A minimal but valid .docx with the given document.xml body and optional extra entries. */
export function docx(documentXml, extra = []) {
    const ct = `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>`;
    const rels = `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>`;
    const body = documentXml ?? `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p><w:r><w:t>hello s3b</w:t></w:r></w:p></w:body></w:document>`;
    return zip([
        { name: '[Content_Types].xml', data: ct },
        { name: '_rels/.rels', data: rels },
        { name: 'word/document.xml', data: body },
        ...extra,
    ]);
}

/** A minimal .xlsx with the given sheet1.xml and optional sharedStrings and extra entries/overrides. */
export function xlsx(sheetXml, { shared, extra = [], workbookXml } = {}) {
    const ct = `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>${shared ? '<Override PartName="/xl/sharedStrings.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml"/>' : ''}</Types>`;
    const rels = `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>`;
    const wbrels = `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>${shared ? '<Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/sharedStrings" Target="sharedStrings.xml"/>' : ''}</Relationships>`;
    const wb = workbookXml ?? `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets></workbook>`;
    return zip([
        { name: '[Content_Types].xml', data: ct },
        { name: '_rels/.rels', data: rels },
        { name: 'xl/workbook.xml', data: wb },
        { name: 'xl/_rels/workbook.xml.rels', data: wbrels },
        ...(shared ? [{ name: 'xl/sharedStrings.xml', data: shared }] : []),
        { name: 'xl/worksheets/sheet1.xml', data: sheetXml },
        ...extra,
    ]);
}

/** A sheet from a grid of cell values; strings as inlineStr unless numeric. */
export function sheet(rows) {
    const cell = (r, c, v) => {
        const ref = colLetter(c) + r;
        if (v === null || v === undefined || v === '') return '';
        if (typeof v === 'number') return `<c r="${ref}"><v>${v}</v></c>`;
        return `<c r="${ref}" t="inlineStr"><is><t xml:space="preserve">${String(v).replace(/[<&>]/g, s => ({ '<': '&lt;', '>': '&gt;', '&': '&amp;' }[s]))}</t></is></c>`;
    };
    const body = rows.map((row, i) => `<row r="${i + 1}">${row.map((v, j) => cell(i + 1, j + 1, v)).join('')}</row>`).join('');
    return `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>${body}</sheetData></worksheet>`;
}
function colLetter(n) { let s = ''; while (n > 0) { const m = (n - 1) % 26; s = String.fromCharCode(65 + m) + s; n = (n - m - 1) / 26; } return s; }

/** A PNG with chosen width/height in the IHDR (header-only pixel claim; tiny file). */
export function png(w, h, idat = deflateRawSync(Buffer.alloc(0))) {
    const chunk = (k, d) => { const l = Buffer.alloc(4); l.writeUInt32BE(d.length); const body = Buffer.concat([Buffer.from(k), d]); const c = Buffer.alloc(4); c.writeUInt32BE(crc32(body)); return Buffer.concat([l, body, c]); };
    const ihdr = Buffer.alloc(13); ihdr.writeUInt32BE(w, 0); ihdr.writeUInt32BE(h, 4); ihdr[8] = 8; ihdr[9] = 2;
    return Buffer.concat([Buffer.from('89504e470d0a1a0a', 'hex'), chunk('IHDR', ihdr), chunk('IDAT', idat), chunk('IEND', Buffer.alloc(0))]);
}
/** A JPEG with chosen SOF0 dimensions (header only). */
export function jpeg(w, h) {
    const sof = Buffer.from([0xff, 0xc0, 0, 17, 8, (h >> 8) & 0xff, h & 0xff, (w >> 8) & 0xff, w & 0xff, 3, 1, 0x11, 0, 2, 0x11, 1, 3, 0x11, 1]);
    return Buffer.concat([Buffer.from([0xff, 0xd8, 0xff, 0xe0, 0, 16]), Buffer.from('JFIF\0'), Buffer.alloc(9), sof, Buffer.from([0xff, 0xd9])]);
}
/** A real tiny 1x1 PNG. */
export const tinyPng = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==', 'base64');

/** A minimal PDF with chosen body objects. header + objects + xref + trailer. */
export function pdf(extraObjects = '', pages = 1) {
    const kids = Array.from({ length: pages }, (_, i) => `${4 + i} 0 R`).join(' ');
    let objs = `1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n`;
    objs += `2 0 obj\n<< /Type /Pages /Kids [${kids}] /Count ${pages} >>\nendobj\n`;
    objs += `3 0 obj\n<< /Length 20 >>\nstream\nBT /F1 12 Tf ET\nendstream\nendobj\n`;
    for (let i = 0; i < pages; i++) objs += `${4 + i} 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Contents 3 0 R >>\nendobj\n`;
    objs += extraObjects;
    const head = `%PDF-1.7\n%\xe2\xe3\xcf\xd3\n`;
    return Buffer.concat([te(head), te(objs), te(`trailer\n<< /Root 1 0 R >>\n%%EOF\n`)]);
}

export const EICAR = 'X5O!P%@AP[4\\PZX54(P^)7CC)7}$EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*';
export { deflateRawSync, gzipSync };

/** A multipart/form-data body with named file fields and plain fields. fields: {name,filename?,type?,data} */
export function multipart(fields) {
    const bd = '----s3b' + Math.random().toString(16).slice(2);
    const parts = [];
    for (const f of fields) {
        let head = `--${bd}\r\nContent-Disposition: form-data; name="${f.name}"`;
        if (f.filename !== undefined) head += `; filename="${f.filename}"`;
        head += `\r\n`;
        if (f.type) head += `Content-Type: ${f.type}\r\n`;
        head += `\r\n`;
        parts.push(Buffer.from(head), Buffer.isBuffer(f.data) ? f.data : Buffer.from(String(f.data)), Buffer.from('\r\n'));
    }
    parts.push(Buffer.from(`--${bd}--\r\n`));
    return { body: Buffer.concat(parts), headers: { 'content-type': `multipart/form-data; boundary=${bd}` } };
}

/** A PDF whose cross-reference table is right. bodies: object bodies from number 1 on (strings or Buffers); object 1 is the catalog. */
export function pdfx(bodies) {
    const parts = [te('%PDF-1.7\n%\xe2\xe3\xcf\xd3\n')]; let at = parts[0].length; const places = [];
    bodies.forEach((body, i) => { const o = Buffer.concat([te(`${i + 1} 0 obj\n`), Buffer.isBuffer(body) ? body : te(body), te('\nendobj\n')]); places.push(at); at += o.length; parts.push(o); });
    parts.push(te(`xref\n0 ${bodies.length + 1}\n0000000000 65535 f \n${places.map(p => String(p).padStart(10, '0') + ' 00000 n \n').join('')}trailer\n<< /Size ${bodies.length + 1} /Root 1 0 R >>\nstartxref\n${at}\n%%EOF\n`));
    return Buffer.concat(parts);
}
/** A stream object body. */
export const stream = (data, dict = '') => Buffer.concat([te(`<< /Length ${data.length} ${dict} >>\nstream\n`), data, te('\nendstream')]);
/** A one-page PDF with the given content bytes; more objects follow from number 6. */
export const page = (content, { dict = '', catalog = '', pageDict = '', more = [] } = {}) => pdfx([
    `<< /Type /Catalog /Pages 2 0 R ${catalog} >>`, '<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
    `<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> ${pageDict} >>`,
    stream(Buffer.isBuffer(content) ? content : te(content), dict), '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>', ...more]);
