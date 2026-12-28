// S9 — generate malformed robustness inputs into /out (= state/out). No crypto, no secrets.
import { writeFileSync, readFileSync } from 'node:fs';
const out = '/out';
const w = (name, bytes) => { writeFileSync(`${out}/${name}`, bytes); console.log(name, bytes.length); };

// 1. Deeply nested indefinite-length BER SEQUENCEs: 0x30 0x80 repeated, then 00 00 closers.
const depth = 200000;
{
    const open = Buffer.from([0x30, 0x80]);
    const close = Buffer.from([0x00, 0x00]);
    const parts = [];
    for (let i = 0; i < depth; i++) parts.push(open);
    for (let i = 0; i < depth; i++) parts.push(close);
    w('asn_deep.p7s', Buffer.concat(parts));
}

// 2. SEQUENCE declaring a 2^31-1 length with no content -> reader must not allocate.
w('asn_biglen.p7s', Buffer.from([0x30, 0x84, 0x7f, 0xff, 0xff, 0xff]));

// 3. SET OF a huge count of empty SEQUENCEs wrapped in a SEQUENCE (ASN.1 fan-out).
{
    const n = 2_000_000;
    const body = Buffer.alloc(n * 2); // each: 0x30 0x00 (empty SEQUENCE)
    for (let i = 0; i < n; i++) body[i * 2] = 0x30;
    // wrap in SET OF with long-form length
    const lenBytes = Buffer.from([0x84, (body.length >>> 24) & 0xff, (body.length >>> 16) & 0xff, (body.length >>> 8) & 0xff, body.length & 0xff]);
    w('asn_fanout.p7s', Buffer.concat([Buffer.from([0x31]), lenBytes, body]));
}

// 4. XXE: external entity to a local file (DTD must be refused; no fetch).
w('xxe_file.xml', Buffer.from(
    `<?xml version="1.0"?>\n<!DOCTYPE r [<!ENTITY x SYSTEM "file:///etc/hostname">]>\n<r>&x;</r>\n`, 'utf8'));
w('xxe_file.txt', Buffer.from('original document for the xxe signature\n', 'utf8'));

// 5. Billion laughs (entity expansion; DTD must be refused).
{
    let dtd = '<?xml version="1.0"?>\n<!DOCTYPE lolz [\n<!ENTITY a "AAAAAAAAAA">\n';
    let prev = 'a';
    for (let i = 1; i < 10; i++) {
        const cur = 'a' + i;
        dtd += `<!ENTITY ${cur} "&${prev};&${prev};&${prev};&${prev};&${prev};&${prev};&${prev};&${prev};&${prev};&${prev};">\n`;
        prev = cur;
    }
    dtd += `]>\n<lolz>&${prev};</lolz>\n`;
    w('xxe_bomb.xml', Buffer.from(dtd, 'utf8'));
}

// 6. Deeply nested XML elements (no DTD) — depth must be bounded by the scan.
{
    const n = 100000;
    w('xml_deep.xml', Buffer.from('<?xml version="1.0"?>' + '<a>'.repeat(n) + '</a>'.repeat(n), 'utf8'));
}

// 7. A valid CMS with trailing bytes appended (duplicate-detection / parser strictness).
{
    const base = readFileSync('/state/mat/env_cades.p7s');
    w('env_trailer.p7s', Buffer.concat([base, Buffer.from('TRAILING-BYTES-S9')]));
}

// 8. A .pdf whose bytes are actually CMS (content/extension mismatch) and vice versa.
{
    const cms = readFileSync('/state/mat/env_cades.p7s');
    w('cms_as.pdf', cms);
    const pdf = readFileSync('/state/mat/doc.pdf');
    w('pdf_as.p7s', pdf);
}
console.log('done');
