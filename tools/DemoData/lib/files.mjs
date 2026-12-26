// Files made here, so the tool needs nothing beside Node: pictures, .docx documents and plain texts.
import { crc32, deflateSync } from 'node:zlib';

/**
 * A number from a text, the same on every run.
 * @param {string} text The text.
 * @returns {number} An unsigned 32-bit number.
 */
export function hash(text) {
    let value = 2166136261;
    for (const letter of text) {
        value = Math.imul(value ^ letter.codePointAt(0), 16777619) >>> 0;
    }

    return value >>> 0;
}

/**
 * A PNG picture: a soft two-colour pattern that differs from seed to seed (a profile photo, a picture of an article).
 * @param {string} seed What the colours and the pattern follow.
 * @param {number} [width] The width.
 * @param {number} [height] The height.
 * @returns {Buffer} The file.
 */
export function png(seed, width = 256, height = 256) {
    const h = hash(seed);
    const hue = h % 360;
    const second = (hue + 40 + ((h >>> 9) % 120)) % 360;
    const kind = (h >>> 17) % 4;
    const colour = (angle, light) => {
        const f = n => {
            const k = (n + angle / 30) % 12;
            return Math.round(255 * (light - 0.32 * Math.max(-1, Math.min(k - 3, 9 - k, 1))));
        };
        return [f(0), f(8), f(4)];
    };
    const a = colour(hue, 0.52);
    const b = colour(second, 0.68);
    const rows = Buffer.alloc((width * 3 + 1) * height);
    for (let y = 0; y < height; y++) {
        for (let x = 0; x < width; x++) {
            const u = x / width;
            const v = y / height;
            let t;
            if (kind === 0) {
                t = (u + v) / 2;
            } else if (kind === 1) {
                t = Math.hypot(u - 0.3, v - 0.3);
            } else if (kind === 2) {
                t = 0.5 + 0.5 * Math.sin((u * 3 + v * 2) * Math.PI);
            } else {
                t = Math.abs(u - v);
            }

            t = Math.max(0, Math.min(1, t));
            const at = y * (width * 3 + 1) + 1 + x * 3;
            rows[at] = a[0] + (b[0] - a[0]) * t;
            rows[at + 1] = a[1] + (b[1] - a[1]) * t;
            rows[at + 2] = a[2] + (b[2] - a[2]) * t;
        }
    }

    const chunk = (name, data) => {
        const body = Buffer.concat([Buffer.from(name, 'latin1'), data]);
        const length = Buffer.alloc(4);
        length.writeUInt32BE(data.length);
        const sum = Buffer.alloc(4);
        sum.writeUInt32BE(crc32(body));
        return Buffer.concat([length, body, sum]);
    };
    const header = Buffer.alloc(13);
    header.writeUInt32BE(width, 0);
    header.writeUInt32BE(height, 4);
    header.set([8, 2, 0, 0, 0], 8);
    return Buffer.concat([
        Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
        chunk('IHDR', header),
        chunk('IDAT', deflateSync(rows)),
        chunk('IEND', Buffer.alloc(0)),
    ]);
}

/**
 * A zip archive of stored (uncompressed) entries.
 * @param {{ name: string, data: Buffer }[]} entries The files.
 * @returns {Buffer} The archive.
 */
export function zip(entries) {
    const parts = [];
    const directory = [];
    let offset = 0;
    for (const { name, data } of entries) {
        const file = Buffer.from(name, 'utf8');
        const sum = crc32(data);
        const local = Buffer.alloc(30);
        local.writeUInt32LE(0x04034b50, 0);
        local.writeUInt16LE(20, 4);
        local.writeUInt16LE(0x0800, 6);
        local.writeUInt16LE(0, 8);
        local.writeUInt16LE(0, 10);
        local.writeUInt16LE(0x5821, 12);
        local.writeUInt32LE(sum, 14);
        local.writeUInt32LE(data.length, 18);
        local.writeUInt32LE(data.length, 22);
        local.writeUInt16LE(file.length, 26);
        const central = Buffer.alloc(46);
        central.writeUInt32LE(0x02014b50, 0);
        central.writeUInt16LE(20, 4);
        central.writeUInt16LE(20, 6);
        central.writeUInt16LE(0x0800, 8);
        central.writeUInt16LE(0x5821, 14);
        central.writeUInt32LE(sum, 16);
        central.writeUInt32LE(data.length, 20);
        central.writeUInt32LE(data.length, 24);
        central.writeUInt16LE(file.length, 28);
        central.writeUInt32LE(offset, 42);
        parts.push(local, file, data);
        directory.push(central, file);
        offset += 30 + file.length + data.length;
    }

    const list = Buffer.concat(directory);
    const end = Buffer.alloc(22);
    end.writeUInt32LE(0x06054b50, 0);
    end.writeUInt16LE(entries.length, 8);
    end.writeUInt16LE(entries.length, 10);
    end.writeUInt32LE(list.length, 12);
    end.writeUInt32LE(offset, 16);
    return Buffer.concat([...parts, list, end]);
}

/** Escapes a text for XML. */
const xml = text => text.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');

/**
 * A Word document.
 * @param {string} title Its heading.
 * @param {string[]} paragraphs Its paragraphs.
 * @returns {Buffer} The .docx file.
 */
export function docx(title, paragraphs) {
    const run = (text, bold = false, size = 24) =>
        `<w:r><w:rPr>${bold ? '<w:b/>' : ''}<w:sz w:val="${size}"/></w:rPr><w:t xml:space="preserve">${xml(text)}</w:t></w:r>`;
    const body = [
        `<w:p><w:pPr><w:jc w:val="center"/></w:pPr>${run(title, true, 30)}</w:p>`,
        ...paragraphs.map(text => `<w:p><w:pPr><w:spacing w:after="160"/><w:jc w:val="both"/></w:pPr>${run(text)}</w:p>`),
    ].join('');
    const text = value => Buffer.from(value, 'utf8');
    return zip([
        {
            name: '[Content_Types].xml',
            data: text('<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>'),
        },
        {
            name: '_rels/.rels',
            data: text('<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>'),
        },
        {
            name: 'word/document.xml',
            data: text(`<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>${body}<w:sectPr><w:pgSz w:w="11906" w:h="16838"/><w:pgMar w:top="1134" w:right="850" w:bottom="1134" w:left="1701"/></w:sectPr></w:body></w:document>`),
        },
    ]);
}

/**
 * A multipart form with one file and other fields.
 * @param {string} field The name of the file's field.
 * @param {Buffer} data The file.
 * @param {string} name Its name.
 * @param {string} type Its media type.
 * @param {Record<string, string | number | boolean | null | undefined>} [fields] The other fields; empty ones are left out.
 * @returns {() => FormData} A function that builds the form (a form is read once, and a request may be sent again).
 */
export function form(field, data, name, type, fields = {}) {
    return () => {
        const body = new FormData();
        for (const [key, value] of Object.entries(fields)) {
            if (value !== null && value !== undefined) {
                body.append(key, String(value));
            }
        }

        body.append(field, new Blob([data], { type }), name);
        return body;
    };
}

/** The media types of the files the tool makes. */
export const types = {
    png: 'image/png',
    docx: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document',
    pdf: 'application/pdf',
    txt: 'text/plain',
};
