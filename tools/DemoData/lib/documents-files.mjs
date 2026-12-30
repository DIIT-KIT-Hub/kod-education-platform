// The files the authors upload themselves: Word documents, scans, and PDFs the cabinet composed before.
import { crc32, deflateSync } from 'node:zlib';
import { at } from './documents-core.mjs';
import { createDraft } from './documents.mjs';
import { docx, hash, types } from './files.mjs';

/**
 * A picture that looks like a scanned page: a slightly grey sheet with a heading, lines of words and a stamp-like frame.
 * @param {string} seed What the lines follow.
 * @returns {Buffer} The PNG file.
 */
export function scan(seed) {
    const [width, height] = [744, 1052];
    let state = hash(seed);
    const next = limit => {
        state = (Math.imul(state, 1664525) + 1013904223) >>> 0;
        return (state >>> 8) % limit;
    };
    const rows = Buffer.alloc((width + 1) * height, 244);
    const bar = (left, top, wide, high, shade) => {
        for (let y = top; y < top + high; y++) {
            rows.fill(shade, y * (width + 1) + 1 + left, y * (width + 1) + 1 + Math.min(left + wide, width));
        }
    };
    for (let y = 0; y < height; y++) {
        rows[y * (width + 1)] = 0;
    }

    bar(220, 90, 300, 13, 60);
    bar(280, 114, 180, 9, 90);
    for (let y = 170, line = 0; y < 820; y += 22, line++) {
        const end = line % 6 === 5 ? 200 + next(300) : 660;
        for (let x = line % 6 === 0 ? 120 : 80; x < end;) {
            const word = 18 + next(62);
            bar(x, y, Math.min(word, end - x), 8, 70 + next(50));
            x += word + 8;
        }
    }

    bar(80, 900, 190, 9, 70);
    bar(500, 900, 150, 9, 70);
    for (const [left, top, wide, high] of [[330, 860, 120, 3], [330, 937, 120, 3], [330, 860, 3, 80], [447, 860, 3, 80]]) {
        bar(left, top, wide, high, 130);
    }

    const chunk = (name, data) => {
        const body = Buffer.concat([Buffer.from(name, 'latin1'), data]);
        const frame = Buffer.alloc(8);
        frame.writeUInt32BE(data.length, 0);
        frame.writeUInt32BE(crc32(body), 4);
        return Buffer.concat([frame.subarray(0, 4), body, frame.subarray(4)]);
    };
    const header = Buffer.alloc(13);
    header.writeUInt32BE(width, 0);
    header.writeUInt32BE(height, 4);
    header.set([8, 0, 0, 0, 0], 8);
    return Buffer.concat([
        Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
        chunk('IHDR', header),
        chunk('IDAT', deflateSync(rows)),
        chunk('IEND', Buffer.alloc(0)),
    ]);
}

/**
 * The name of a file from a title: without what file systems refuse.
 * @param {string} title The title.
 * @param {string} extension The extension.
 * @returns {string} The name.
 */
const nameOf = (title, extension) => `${title.replace(/[\\/:*?"<>|«»]/g, '').slice(0, 80).trim()}.${extension}`;

/** The tags that end a line, and those that end a cell. */
const lineEnds = new Set(['br', '/li', '/p', '/h2', '/tr']);
const cellEnds = new Set(['/th', '/td']);

/**
 * What stands in the text of a file for a tag of the editor.
 * @param {string} tag What the tag holds between its brackets.
 * @returns {string} A new line, a space or nothing.
 */
function gapOf(tag) {
    if (lineEnds.has(tag)) {
        return '\n';
    }

    return cellEnds.has(tag) ? ' ' : '';
}

/**
 * The words of the editor's paragraphs without their tags, a line per block.
 * @param {string[]} paragraphs The paragraphs.
 * @returns {string[]} The lines.
 */
const plain = paragraphs => paragraphs
    // Split at the tags: every second part is what a tag holds.
    .flatMap(paragraph => paragraph.split(/<([^>]+)>/).map((part, index) => (index % 2 === 0 ? part : gapOf(part))).join('').split('\n'))
    .map(line => line.trim())
    .filter(Boolean);

/**
 * A real PDF with the wanted text: the cabinet composes it for a throwaway draft, which is deleted then.
 * @param {import('./world.mjs').World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string} author Who writes the draft.
 * @param {string} title The title.
 * @param {string[]} paragraphs The text.
 * @returns {Promise<Buffer>} The file.
 */
async function pdf(world, organization, author, title, paragraphs) {
    const { id } = await createDraft(world, { organization, author, title, paragraphs, stages: [] });
    const browser = await at(world, organization, author);
    try {
        return await browser.download(`/api/v1/documents/${id}/file`);
    } finally {
        await browser.delete(`/api/v1/documents/${id}`);
    }
}

/**
 * A file to upload.
 * @param {import('./world.mjs').World} world The cabinet.
 * @param {'docx' | 'png' | 'pdf' | 'txt'} kind Its kind.
 * @param {{ organization: string, author: string, title: string, paragraphs: string[] }} about What it says and whose it is.
 * @returns {Promise<{ name: string, data: Buffer, type: string }>} The file.
 */
export async function upload(world, kind, { organization, author, title, paragraphs }) {
    const data = {
        docx: () => docx(title, plain(paragraphs)),
        png: () => scan(title),
        txt: () => Buffer.from([title, '', ...plain(paragraphs)].join('\r\n'), 'utf8'),
        pdf: () => pdf(world, organization, author, title, paragraphs),
    };
    return { name: nameOf(kind === 'png' ? `Скан ${title}` : title, kind), data: await data[kind](), type: types[kind] };
}
