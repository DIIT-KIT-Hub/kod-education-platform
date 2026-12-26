// Writes the files of this folder: what the encoder, the converter and the recognition are tried with, in the cabinet
// and in the processing service alike (services/processing/CLAUDE.md). Every byte is made here, so nothing comes from a
// camera or a person. Run it from anywhere: node tests/fixtures/processing/generate.mjs
import { writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { crc32, deflateSync } from "node:zlib";

const folder = dirname(fileURLToPath(import.meta.url));

/** Writes a file beside this script. */
const save = (name, bytes) => writeFileSync(join(folder, name), bytes);

/** A number as big-endian bytes. */
const big = (value, length) => Buffer.from(Array.from({ length }, (_, at) => Math.floor(value / 256 ** (length - 1 - at)) % 256));

/** A number as little-endian bytes. */
const little = (value, length) => Buffer.from(big(value, length)).reverse();

/** The colours of the test picture: red, green, blue and yellow quarters, so that a rotation shows. */
const colourAt = (x, y, width, height) => [
    [[200, 30, 30], [30, 160, 30]],
    [[30, 30, 200], [220, 210, 40]],
][y * 2 < height ? 0 : 1][x * 2 < width ? 0 : 1];

// ---- PNG --------------------------------------------------------------------------------------------------------------

/** A chunk of a PNG file. */
const chunk = (type, data) => {
    const body = Buffer.concat([Buffer.from(type, "latin1"), data]);
    return Buffer.concat([big(data.length, 4), body, big(crc32(body), 4)]);
};

/** A PNG file of RGB pixels; `claimed` is what the header says of the size. */
const png = (width, height, claimed = { width, height }) => {
    const rows = [];
    for (let y = 0; y < height; y++) {
        rows.push(Buffer.from([0]));
        for (let x = 0; x < width; x++) {
            rows.push(Buffer.from(colourAt(x, y, width, height)));
        }
    }

    return Buffer.concat([
        Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
        chunk("IHDR", Buffer.concat([big(claimed.width, 4), big(claimed.height, 4), Buffer.from([8, 2, 0, 0, 0])])),
        chunk("IDAT", deflateSync(Buffer.concat(rows))),
        chunk("IEND", Buffer.alloc(0)),
    ]);
};

// ---- JPEG (baseline, every block of one colour) -------------------------------------------------------------------------

/** How many codes of each length the table of the averages has (ITU-T T.81, table K.3), and their values. */
const dcCounts = [0, 1, 5, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0];
const dcValues = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11];

/** The codes of the averages' table by the number of bits that follow. */
const dcCodes = (() => {
    const codes = [];
    let code = 0;
    dcCounts.forEach((count, at) => {
        for (let i = 0; i < count; i++) {
            codes.push({ code: code++, length: at + 1 });
        }

        code <<= 1;
    });
    return codes;
})();

/** A segment of a JPEG file. */
const segment = (marker, data) => Buffer.concat([Buffer.from([0xff, marker]), big(data.length + 2, 2), data]);

/** A JPEG file; `planes` gives the components of a block (0–255 each), `extra` are segments put in front. */
const jpeg = (width, height, components, planes, extra) => {
    let bits = "";
    const last = new Array(components).fill(0);
    for (let y = 0; y < height; y += 8) {
        for (let x = 0; x < width; x += 8) {
            planes(x, y).forEach((value, component) => {
                // The average of a block is eight times its level, with every step of the quantization one.
                const level = Math.round((value - 128) * 8);
                const difference = level - last[component];
                last[component] = level;
                const size = difference === 0 ? 0 : Math.floor(Math.log2(Math.abs(difference))) + 1;
                const { code, length } = dcCodes[size];
                bits += code.toString(2).padStart(length, "0");
                if (size > 0) {
                    bits += (difference > 0 ? difference : difference + 2 ** size - 1).toString(2).padStart(size, "0");
                }

                // The end of the block: the only code of the other table.
                bits += "0";
            });
        }
    }

    bits = bits.padEnd(Math.ceil(bits.length / 8) * 8, "1");
    const data = [];
    for (let at = 0; at < bits.length; at += 8) {
        const value = parseInt(bits.slice(at, at + 8), 2);
        data.push(value);
        if (value === 0xff) {
            data.push(0);
        }
    }

    const ids = Array.from({ length: components }, (_, at) => at + 1);
    return Buffer.concat([
        Buffer.from([0xff, 0xd8]),
        ...extra,
        segment(0xdb, Buffer.concat([Buffer.from([0]), Buffer.alloc(64, 1)])),
        segment(0xc0, Buffer.concat([Buffer.from([8]), big(height, 2), big(width, 2), Buffer.from([components, ...ids.flatMap((id) => [id, 0x11, 0])])])),
        segment(0xc4, Buffer.from([0x00, ...dcCounts, ...dcValues])),
        segment(0xc4, Buffer.from([0x10, 1, ...new Array(15).fill(0), 0])),
        segment(0xda, Buffer.from([components, ...ids.flatMap((id) => [id, 0]), 0, 63, 0])),
        Buffer.from(data),
        Buffer.from([0xff, 0xd9]),
    ]);
};

/** A colour as brightness and two differences. */
const ycc = ([r, g, b]) => [
    0.299 * r + 0.587 * g + 0.114 * b,
    128 - 0.168736 * r - 0.331264 * g + 0.5 * b,
    128 + 0.5 * r - 0.418688 * g - 0.081312 * b,
];

/** The usual beginning of a JPEG file. */
const jfif = segment(0xe0, Buffer.from([0x4a, 0x46, 0x49, 0x46, 0, 1, 1, 0, 0, 1, 0, 1, 0, 0]));

/** EXIF data that says only how the picture lies. */
const exif = (orientation) =>
    segment(0xe1, Buffer.concat([
        Buffer.from("Exif\0\0MM\0*", "latin1"), big(8, 4), big(1, 2), big(0x0112, 2), big(3, 2), big(1, 4), big(orientation, 2), big(0, 2), big(0, 4),
    ]));

/** Adobe's segment without a transformation of the colours: four components are ink, each inverted. */
const adobe = segment(0xee, Buffer.concat([Buffer.from("Adobe", "latin1"), Buffer.from([0, 100, 0, 0, 0, 0, 0])]));

const picture = jpeg(160, 96, 3, (x, y) => ycc(colourAt(x, y, 160, 96)), [jfif]);

// ---- GIF --------------------------------------------------------------------------------------------------------------

/** A frame of one colour of the palette, 16 × 16, written without compression: a "clear" before every pixel pair. */
const frame = (colour) => {
    // Codes of three bits (two bits of colour): clear 4, end 5. A clear after every two pixels keeps the length at three.
    const codes = [];
    for (let at = 0; at < 256; at += 2) {
        codes.push(4, colour, colour);
    }

    codes.push(5);
    const bytes = new Array(Math.ceil((codes.length * 3) / 8)).fill(0);
    codes.forEach((code, at) => {
        for (let bit = 0; bit < 3; bit++) {
            if (code & (1 << bit)) {
                const place = at * 3 + bit;
                bytes[place >> 3] |= 1 << (place & 7);
            }
        }
    });
    const blocks = [];
    for (let at = 0; at < bytes.length; at += 255) {
        const part = bytes.slice(at, at + 255);
        blocks.push(part.length, ...part);
    }

    return Buffer.concat([
        Buffer.from([0x21, 0xf9, 4, 0, 10, 0, 0, 0]),
        Buffer.from([0x2c]), little(0, 2), little(0, 2), little(16, 2), little(16, 2), Buffer.from([0]),
        Buffer.from([2, ...blocks, 0]),
    ]);
};

const animation = Buffer.concat([
    Buffer.from("GIF89a", "latin1"), little(16, 2), little(16, 2), Buffer.from([0xf1, 0, 0]),
    Buffer.from([200, 30, 30, 30, 160, 30, 30, 30, 200, 255, 255, 255]),
    Buffer.from([0x21, 0xff, 11]), Buffer.from("NETSCAPE2.0", "latin1"), Buffer.from([3, 1, 0, 0, 0]),
    frame(0), frame(1), frame(2),
    Buffer.from([0x3b]),
]);

// ---- ZIP --------------------------------------------------------------------------------------------------------------

/** An archive whose files are only stored. */
const zip = (files) => {
    const [local, central] = [[], []];
    let offset = 0;
    for (const [name, text] of files) {
        const [path, data] = [Buffer.from(name), Buffer.from(text)];
        const common = Buffer.concat([little(20, 2), little(0x0800, 2), little(0, 2), little(0, 2), little(0x21, 2), little(crc32(data), 4), little(data.length, 4), little(data.length, 4), little(path.length, 2), little(0, 2)]);
        const entry = Buffer.concat([Buffer.from("PK\x03\x04", "latin1"), common, path, data]);
        central.push(Buffer.concat([Buffer.from("PK\x01\x02", "latin1"), little(20, 2), common, little(0, 2), little(0, 2), little(0, 2), little(0, 4), little(offset, 4), path]));
        local.push(entry);
        offset += entry.length;
    }

    const directory = Buffer.concat(central);
    return Buffer.concat([...local, directory, Buffer.from("PK\x05\x06", "latin1"), little(0, 4), little(files.length, 2), little(files.length, 2), little(directory.length, 4), little(offset, 4), little(0, 2)]);
};

const xml = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n';
const document = zip([
    ["[Content_Types].xml", `${xml}<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>`],
    ["_rels/.rels", `${xml}<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>`],
    ["word/document.xml", `${xml}<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p><w:r><w:t>Наказ № 1: ґанок, їжак, єдність.</w:t></w:r></w:p></w:body></w:document>`],
]);

// ---- PDF --------------------------------------------------------------------------------------------------------------

/** A PDF whose pages show large words in Helvetica, which the program that draws them has to bring along. */
const pdf = (...pages) => {
    const objects = [
        "<< /Type /Catalog /Pages 2 0 R >>",
        `<< /Type /Pages /Count ${pages.length} /Kids [${pages.map((_, at) => `${4 + at * 2} 0 R`).join(" ")}] >>`,
        "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
        ...pages.flatMap((lines, at) => {
            const content = `BT /F1 28 Tf 72 720 Td 40 TL ${lines.map((line) => `(${line}) Tj T*`).join(" ")} ET`;
            return [
                `<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 3 0 R >> >> /Contents ${5 + at * 2} 0 R >>`,
                `<< /Length ${content.length} >>\nstream\n${content}\nendstream`,
            ];
        }),
    ];
    let text = "%PDF-1.4\n";
    const offsets = objects.map((body, at) => {
        const offset = text.length;
        text += `${at + 1} 0 obj\n${body}\nendobj\n`;
        return offset;
    });
    const rows = offsets.map((offset) => `${String(offset).padStart(10, "0")} 00000 n \n`).join("");
    return Buffer.from(`${text}xref\n0 ${objects.length + 1}\n0000000000 65535 f \n${rows}trailer\n<< /Size ${objects.length + 1} /Root 1 0 R >>\nstartxref\n${text.length}\n%%EOF\n`, "latin1");
};

// ---- The files --------------------------------------------------------------------------------------------------------

save("plain.png", png(120, 80));
save("rotated.jpg", jpeg(160, 96, 3, (x, y) => ycc(colourAt(x, y, 160, 96)), [exif(6)]));
save("cmyk.jpg", jpeg(160, 96, 4, (x, y) => [...colourAt(x, y, 160, 96), 255], [adobe]));
save("animated.gif", animation);

// Nine hundred million pixels, says the header.
save("oversized.png", png(1, 1, { width: 30000, height: 30000 }));
save("truncated.png", png(120, 80).subarray(0, 20));

// A picture a browser could be made to read as a page, and an archive after it: only pixels may come out.
save("polyglot.jpg", Buffer.concat([
    picture.subarray(0, 2),
    segment(0xfe, Buffer.from("<html><script>alert(1)</script></html>")),
    picture.subarray(2),
    zip([["payload.txt", "payload"]]),
]));
save("page.png", Buffer.from("<html><script>alert(1)</script></html>"));
save("order.docx", document);
save("stamp.pdf", pdf(["Stamp"]));
save("two-pages.pdf", pdf(["Order about the holiday", "of the whole department"], ["The second page", "has other words"]));
