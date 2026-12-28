// Reads the e-mails of the stack's pickup folder: headers, and the text and the HTML decoded.
import { readdirSync, readFileSync, statSync } from 'node:fs';

const folder = '/data/mail';

const decodeWords = text => text.replace(/\?=\s+=\?/g, '?==?').replace(/=\?([^?]+)\?([bq])\?([^?]*)\?=/gi, (_, charset, kind, data) => kind.toLowerCase() === 'b'
    ? Buffer.from(data, 'base64').toString('utf8')
    : Buffer.from(data.replace(/_/g, ' ').replace(/=([0-9A-F]{2})/gi, (__, hex) => String.fromCharCode(parseInt(hex, 16))), 'latin1').toString('utf8'));

function parse(raw) {
    const at = raw.search(/\r?\n\r?\n/);
    const head = raw.slice(0, at).replace(/\r?\n[ \t]+/g, ' ');
    const headers = {};
    for (const line of head.split(/\r?\n/)) {
        const colon = line.indexOf(':');
        headers[line.slice(0, colon).toLowerCase()] = decodeWords(line.slice(colon + 1).trim());
    }

    return { headers, body: raw.slice(at).replace(/^\r?\n\r?\n/, '') };
}

function texts({ headers, body }) {
    const type = headers['content-type'] ?? 'text/plain';
    const boundary = /boundary="?([^";]+)"?/i.exec(type)?.[1];
    if (boundary) {
        return body.split(`--${boundary}`).slice(1, -1).flatMap(part => texts(parse(part.replace(/^\r?\n/, ''))));
    }

    const encoding = (headers['content-transfer-encoding'] ?? '').toLowerCase();
    let data = body;
    if (encoding === 'base64') {
        data = Buffer.from(body, 'base64').toString('utf8');
    } else if (encoding === 'quoted-printable') {
        data = Buffer.from(body.replace(/=\r?\n/g, '').replace(/=([0-9A-F]{2})/gi, (_, hex) => String.fromCharCode(parseInt(hex, 16))), 'latin1').toString('utf8');
    }

    return [{ type: type.split(';')[0], text: data }];
}

/** The e-mails to an address written since a moment, the newest first. */
export function mails(to, since = 0) {
    return readdirSync(folder).filter(f => f.endsWith('.eml'))
        .map(f => ({ file: f, at: statSync(`${folder}/${f}`).mtimeMs }))
        .filter(f => f.at >= since)
        .sort((a, b) => b.at - a.at)
        .map(f => ({ ...f, ...parse(readFileSync(`${folder}/${f.file}`, 'latin1')) }))
        .filter(m => !to || (m.headers.to ?? '').toLowerCase().includes(to.toLowerCase()))
        .map(m => ({ at: m.at, file: m.file, headers: m.headers, parts: texts(m) }));
}

/** Waits for an e-mail that a condition accepts. */
export async function waitMail(to, since, accepts = () => true, seconds = 60) {
    for (let i = 0; i < seconds; i += 2) {
        const found = mails(to, since).find(accepts);
        if (found) {
            return found;
        }

        await new Promise(resolve => setTimeout(resolve, 2000));
    }

    return null;
}

export const whole = mail => mail.parts.map(p => p.text).join('\n');
