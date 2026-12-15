#!/usr/bin/env node
// @ts-check
/**
 * Checks where the files of the IIT signing library come from (reviews R7-V06, R7-Z02): downloads the sources
 * `src/ODC.Web/Native/iit/provenance.json` names (the ID.GOV.UA sign widget's worker and page script), checks each
 * against the size and SHA-256 recorded there, rebuilds the files the cabinet ships from them (the worker's parts
 * `euscpt.js`, `euscpm.js`, `euscp.ex.js`; the EndUser module wrapped as `web/euscp.enduser.js`) and compares the
 * SHA-256 of each with the group `browser` of `manifest.json` — the hashes the server, the worker and the page pin.
 * Then the archive of the vendor's native modules (EUSignCP-CS): its size and SHA-256 as recorded, and every module of
 * the groups `linux-x64` and `windows-x64` taken out of it and compared with the manifest and the shipped file. A
 * module the archive does not hold, and a file of its folders that neither the manifest nor the record names, fails.
 * The bundled trust list is compared with IIT's current copy for information only: the server serves the list its
 * operator approved, so the fallback copy may be older.
 *
 * Usage (Node 24, no packages):
 *   node tools/IitProvenance/verify.mjs                 download the sources and the archive, some 70 MB (nothing is written)
 *   node tools/IitProvenance/verify.mjs --from DIR      read them from DIR instead (the URLs' last segments)
 *   node tools/IitProvenance/verify.mjs --save DIR      download and keep them in DIR (a new folder of its own)
 *   node tools/IitProvenance/verify.mjs --data          also compare the bundled trust list with IIT's
 *
 * Exit codes: 0 every file is rebuilt with its pinned hash; 1 a source or a file differs; 2 wrong arguments or a
 * source that could not be read. The sources are data: nothing of them is run, and nothing of the archive is written.
 * Self-test: node --test tools/IitProvenance/verify.test.mjs
 */
import { createHash } from "node:crypto";
import { existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { inflateRawSync } from "node:zlib";

/** The repository's root. */
const root = resolve(dirname(fileURLToPath(import.meta.url)), "..", "..");

/** The folder of the manifest and the record of the sources. */
const iit = join(root, "src", "ODC.Web", "Native", "iit");

/** The folder of the browser files. */
const library = join(root, "src", "ODC.Web", "wwwroot", "lib", "eusign");

/**
 * @typedef {{ marker: string, files: string[] }} Sections
 * @typedef {{ file: string, start: string, end: string, wrapper: { before: string, after: string } }} Module
 * @typedef {{ url: string, size: number, sha256: string, sections?: Sections, module?: Module }} Source
 * @typedef {{ folder: string, leftOut: string[] }} Group
 * @typedef {{ url: string, size: number, sha256: string, groups: Record<string, Group> }} Archive
 * @typedef {{ sources: Source[], archives: Archive[], data: { files: Record<string, string> } }} Provenance
 * @typedef {{ name: string, method: number, compressed: number, size: number, offset: number }} Entry
 */

/**
 * The hexadecimal SHA-256 of bytes.
 * @param {Uint8Array} bytes The bytes.
 * @returns {string} The hash.
 */
export function sha256(bytes) {
    return createHash("sha256").update(bytes).digest("hex");
}

/**
 * Reads the arguments.
 * @param {string[]} args The command line after the script.
 * @returns {{ from?: string, save?: string, data: boolean }} The options.
 */
function parse(args) {
    /** @type {{ from?: string, save?: string, data: boolean }} */
    const options = { data: false };
    for (let i = 0; i < args.length; i++) {
        const arg = args[i];
        if (arg === "--data") {
            options.data = true;
        } else if ((arg === "--from" || arg === "--save") && args[i + 1]) {
            options[arg === "--from" ? "from" : "save"] = resolve(args[++i] ?? "");
        } else {
            throw new Error(`Unknown argument: ${arg}`);
        }
    }

    if (options.from && options.save) {
        throw new Error("--from and --save exclude each other.");
    }

    return options;
}

/**
 * The last segment of an address (the name a source has in a folder).
 * @param {string} url The address.
 * @returns {string} The name.
 */
function nameOf(url) {
    return new URL(url).pathname.split("/").pop() ?? "";
}

/**
 * Downloads a file over HTTPS (no redirect), up to three times: the publishers' servers break off a large answer now
 * and then, and a check that fails for that says nothing about the files.
 * @param {string} url The address.
 * @returns {Promise<Buffer>} The bytes.
 */
async function download(url) {
    for (let attempt = 1; ; attempt++) {
        try {
            const response = await fetch(url, { redirect: "error", signal: AbortSignal.timeout(300_000) });
            if (!response.ok) {
                throw new Error(`HTTP ${response.status}`);
            }

            return Buffer.from(await response.arrayBuffer());
        } catch (error) {
            if (attempt === 3) {
                throw error;
            }

            console.log(`retry    ${url}: ${error instanceof Error ? error.message : error}`);
        }
    }
}

/**
 * Gets a source: from the folder, or downloaded, kept when asked.
 * @param {string} url The address.
 * @param {{ from?: string, save?: string }} options Where to read or keep it.
 * @returns {Promise<Buffer>} The bytes.
 */
async function obtain(url, options) {
    if (options.from) {
        return readFileSync(join(options.from, nameOf(url)));
    }

    const bytes = await download(url);
    if (options.save) {
        mkdirSync(options.save, { recursive: true });
        writeFileSync(join(options.save, nameOf(url)), bytes);
    }

    return bytes;
}

/**
 * The parts of the worker: each from the end of its comment to the next comment, without the line break right after
 * the comment, CR LF written as LF (the files are kept with LF line ends).
 * @param {Buffer} worker The worker's bytes.
 * @param {Sections} sections Where the parts are.
 * @returns {Map<string, Buffer>} Each part by its file name.
 */
function sectionsOf(worker, sections) {
    const [prefix, suffix] = sections.marker.split("{name}");
    const text = worker.toString("latin1");
    const pattern = new RegExp(`${escape(prefix ?? "")}([A-Za-z0-9._-]+\\.js)${escape(suffix ?? "")}`, "g");
    const marks = [...text.matchAll(pattern)].map((match) => ({ name: match[1] ?? "", start: match.index, end: match.index + match[0].length }));
    /** @type {Map<string, Buffer>} */
    const parts = new Map();
    for (let i = 0; i < marks.length; i++) {
        const mark = marks[i];
        if (!mark || !sections.files.includes(mark.name)) {
            continue;
        }

        if (parts.has(mark.name)) {
            throw new Error(`The worker holds ${mark.name} twice.`);
        }

        let part = worker.subarray(mark.end, marks[i + 1]?.start ?? worker.length);
        if (part[0] === 0x0d && part[1] === 0x0a) {
            part = part.subarray(2);
        } else if (part[0] === 0x0a) {
            part = part.subarray(1);
        }

        parts.set(mark.name, Buffer.from(part.toString("latin1").replaceAll("\r\n", "\n"), "latin1"));
    }

    return parts;
}

/**
 * Escapes text for a regular expression.
 * @param {string} text The text.
 * @returns {string} The pattern.
 */
function escape(text) {
    return text.replace(/[.*+?^${}()|[\]\\/]/g, "\\$&");
}

/**
 * The EndUser module of the page script, wrapped as the cabinet ships it.
 * @param {Buffer} script The page script's bytes.
 * @param {Module} module Where the module is and its wrapper.
 * @returns {Buffer} The file.
 */
function moduleOf(script, module) {
    const text = script.toString("utf8");
    const start = text.indexOf(module.start);
    if (start < 0 || text.indexOf(module.start, start + 1) >= 0) {
        throw new Error("The page script does not hold the EndUser module exactly once.");
    }

    const from = start + module.start.length;
    const end = text.indexOf(module.end, from);
    if (end < 0) {
        throw new Error("The EndUser module does not end in the page script.");
    }

    return Buffer.from(module.wrapper.before + text.slice(from, end) + module.wrapper.after, "utf8");
}

/**
 * The entries of a ZIP archive, read from its central directory (no ZIP64, no encryption: the vendor's has neither).
 * @param {Buffer} zip The archive's bytes.
 * @returns {Map<string, Entry>} The entries by name; folders are left out.
 */
export function entriesOf(zip) {
    const end = zip.lastIndexOf(Buffer.from([0x50, 0x4b, 0x05, 0x06]));
    if (end < 0 || end + 22 > zip.length) {
        throw new Error("no ZIP archive");
    }

    const count = zip.readUInt16LE(end + 10);
    let at = zip.readUInt32LE(end + 16);
    if (count === 0xffff || at === 0xffffffff) {
        throw new Error("a ZIP64 archive, which this check does not read");
    }

    /** @type {Map<string, Entry>} */
    const entries = new Map();
    for (let i = 0; i < count; i++) {
        if (zip.readUInt32LE(at) !== 0x02014b50) {
            throw new Error("a broken central directory");
        }

        if ((zip.readUInt16LE(at + 8) & 1) !== 0) {
            throw new Error("an encrypted entry");
        }

        const nameLength = zip.readUInt16LE(at + 28);
        const name = zip.toString("utf8", at + 46, at + 46 + nameLength).replaceAll("\\", "/");
        if (!name.endsWith("/")) {
            if (entries.has(name)) {
                throw new Error(`${name} twice`);
            }

            entries.set(name, { name, method: zip.readUInt16LE(at + 10), compressed: zip.readUInt32LE(at + 20), size: zip.readUInt32LE(at + 24), offset: zip.readUInt32LE(at + 42) });
        }

        at += 46 + nameLength + zip.readUInt16LE(at + 30) + zip.readUInt16LE(at + 32);
    }

    return entries;
}

/**
 * The content of an entry, kept in memory.
 * @param {Buffer} zip The archive's bytes.
 * @param {Entry} entry The entry.
 * @returns {Buffer} The content.
 */
export function contentOf(zip, entry) {
    if (zip.readUInt32LE(entry.offset) !== 0x04034b50) {
        throw new Error(`${entry.name}: no local header`);
    }

    const start = entry.offset + 30 + zip.readUInt16LE(entry.offset + 26) + zip.readUInt16LE(entry.offset + 28);
    const data = zip.subarray(start, start + entry.compressed);
    if (entry.method !== 0 && entry.method !== 8) {
        throw new Error(`${entry.name}: compression method ${entry.method}`);
    }

    const content = entry.method === 0 ? data : inflateRawSync(data, { maxOutputLength: Math.max(entry.size, 1) });
    if (content.length !== entry.size) {
        throw new Error(`${entry.name}: ${content.length} bytes instead of ${entry.size}`);
    }

    return content;
}

/**
 * Compares the modules of a group with the vendor's archive: every pinned module is the file of the archive's folder,
 * and every file there is pinned or recorded as left out.
 * @param {Buffer} zip The archive's bytes.
 * @param {Group} group The archive's folder of the group and what of it the cabinet does not ship.
 * @param {Record<string, string>} pinned The group's files in the manifest.
 * @param {(name: string) => string} shipped The SHA-256 of a file the repository ships ("(missing)" without one).
 * @returns {{ ok: boolean, line: string }[]} What was found, a line per module.
 */
export function compareModules(zip, group, pinned, shipped) {
    const entries = new Map([...entriesOf(zip)].filter(([name]) => name.startsWith(group.folder)).map(([name, entry]) => [name.slice(group.folder.length), entry]));
    const results = Object.entries(pinned).map(([name, hash]) => {
        const entry = entries.get(name);
        const archived = entry ? sha256(contentOf(zip, entry)) : "(missing)";
        const onDisk = shipped(name);
        const ok = archived === hash && onDisk === hash;
        return { ok, line: `${ok ? "matches " : "DIFFERS "} ${name}: archive ${archived}${ok ? "" : `, manifest ${hash}, shipped ${onDisk}`}` };
    });
    for (const name of entries.keys()) {
        if (group.leftOut.includes(name)) {
            results.push({ ok: true, line: `left out ${name}: in the archive, not shipped (provenance.json)` });
        } else if (!Object.hasOwn(pinned, name)) {
            results.push({ ok: false, line: `DIFFERS  ${name}: in the archive, but neither pinned by the manifest nor recorded as left out` });
        }
    }

    return results;
}

/**
 * Checks the archives of the native modules.
 * @param {Provenance} provenance The record.
 * @param {Record<string, Record<string, string>>} manifest The manifest: the files of each group.
 * @param {{ from?: string, save?: string }} options Where to read or keep the archives.
 * @returns {Promise<number>} 0 when every module of every native group matches, 1 on a difference, 2 when an archive could not be read.
 */
async function checkArchives(provenance, manifest, options) {
    let failed = false;
    /** @type {Set<string>} */
    const checked = new Set();
    for (const archive of provenance.archives) {
        let bytes;
        try {
            bytes = await obtain(archive.url, options);
        } catch (error) {
            console.error(`Could not read ${archive.url}: ${error instanceof Error ? error.message : error}`);
            return 2;
        }

        // Nothing of an archive with another hash is unpacked.
        const hash = sha256(bytes);
        if (bytes.length !== archive.size || hash !== archive.sha256) {
            console.error(`DIFFERS  ${archive.url}: ${bytes.length} bytes, SHA-256 ${hash} (recorded ${archive.size}, ${archive.sha256})`);
            failed = true;
            continue;
        }

        console.log(`archive  ${archive.url}: as recorded`);
        for (const [name, group] of Object.entries(archive.groups)) {
            checked.add(name);
            const folder = join(iit, name);
            const results = compareModules(bytes, group, manifest[name] ?? {}, (file) => (existsSync(join(folder, file)) ? sha256(readFileSync(join(folder, file))) : "(missing)"));
            for (const result of results) {
                console[result.ok ? "log" : "error"](`${result.line} (${name})`);
                failed ||= !result.ok;
            }
        }
    }

    for (const name of Object.keys(manifest)) {
        if (name !== "browser" && !checked.has(name)) {
            console.error(`DIFFERS  ${name}: the manifest pins its modules, but no recorded archive was compared with them`);
            failed = true;
        }
    }

    return failed ? 1 : 0;
}

/**
 * Runs the check.
 * @returns {Promise<number>} The exit code.
 */
async function main() {
    let options;
    try {
        options = parse(process.argv.slice(2));
    } catch (error) {
        console.error(error instanceof Error ? error.message : error);
        console.error("Usage: node tools/IitProvenance/verify.mjs [--from DIR | --save DIR] [--data]");
        return 2;
    }

    if (options.save && existsSync(options.save)) {
        console.error(`${options.save} exists: --save takes a new folder (downloaded files are kept apart).`);
        return 2;
    }

    /** @type {Provenance} */
    const provenance = JSON.parse(readFileSync(join(iit, "provenance.json"), "utf8"));
    /** @type {Record<string, Record<string, string>>} */
    const manifest = JSON.parse(readFileSync(join(iit, "manifest.json"), "utf8"));
    const pinned = manifest.browser ?? {};
    let failed = false;
    /** @type {Set<string>} */
    const rebuilt = new Set();

    for (const source of provenance.sources) {
        let bytes;
        try {
            bytes = await obtain(source.url, options);
        } catch (error) {
            console.error(`Could not read ${source.url}: ${error instanceof Error ? error.message : error}`);
            return 2;
        }

        const hash = sha256(bytes);
        if (bytes.length !== source.size || hash !== source.sha256) {
            console.error(`DIFFERS  ${source.url}: ${bytes.length} bytes, SHA-256 ${hash} (recorded ${source.size}, ${source.sha256})`);
            failed = true;
            continue;
        }

        console.log(`source   ${source.url}: as recorded`);
        /** @type {Map<string, Buffer>} */
        let files;
        try {
            files = source.sections ? sectionsOf(bytes, source.sections) : new Map();
            if (source.module) {
                files.set(source.module.file, moduleOf(bytes, source.module));
            }
        } catch (error) {
            console.error(`DIFFERS  ${source.url}: ${error instanceof Error ? error.message : error}`);
            failed = true;
            continue;
        }

        const expected = [...(source.sections?.files ?? []), ...(source.module ? [source.module.file] : [])];
        for (const name of expected) {
            const file = files.get(name);
            const hashOf = file ? sha256(file) : "(missing)";
            const ok = file !== undefined && pinned[name] === hashOf;
            const onDisk = existsSync(join(library, name)) ? sha256(readFileSync(join(library, name))) : "(missing)";
            console.log(`${ok ? "matches " : "DIFFERS "} ${name}: rebuilt ${hashOf}, manifest ${pinned[name] ?? "(none)"}${onDisk === pinned[name] ? "" : `, shipped ${onDisk}`}`);
            failed ||= !ok || onDisk !== pinned[name];
            rebuilt.add(name);
        }
    }

    // Every script of the group must come from a recorded source; the data files are the trust list's fallback.
    for (const name of Object.keys(pinned)) {
        if (!rebuilt.has(name) && !Object.hasOwn(provenance.data.files, name)) {
            console.error(`DIFFERS  ${name}: pinned by the manifest, but no recorded source holds it`);
            failed = true;
        }
    }

    const native = await checkArchives(provenance, manifest, options);
    if (native === 2) {
        return 2;
    }

    if (options.data) {
        for (const [name, url] of Object.entries(provenance.data.files)) {
            try {
                const hash = sha256(await obtain(url, options));
                console.log(`${hash === pinned[name] ? "same    " : "newer?  "} ${name}: IIT ${hash}, bundled ${pinned[name]} (information only)`);
            } catch (error) {
                console.log(`unknown  ${name}: ${error instanceof Error ? error.message : error} (information only)`);
            }
        }
    }

    console.log(failed ? "The browser scripts are not what the recorded sources give." : "Every browser script is rebuilt from its recorded source with the pinned SHA-256.");
    console.log(native === 0 ? "Every native module is the one of the vendor's recorded archive, with the pinned SHA-256." : "The native modules are not those of the vendor's recorded archive.");
    return failed || native !== 0 ? 1 : 0;
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
    process.exitCode = await main();
}
