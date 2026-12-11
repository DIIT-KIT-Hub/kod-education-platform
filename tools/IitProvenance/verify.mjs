#!/usr/bin/env node
// @ts-check
/**
 * Checks where the browser files of the IIT signing library come from (review R7-V06): downloads the sources
 * `src/ODC.Web/Native/iit/provenance.json` names (the ID.GOV.UA sign widget's worker and page script), checks each
 * against the size and SHA-256 recorded there, rebuilds the files the cabinet ships from them (the worker's parts
 * `euscpt.js`, `euscpm.js`, `euscp.ex.js`; the EndUser module wrapped as `web/euscp.enduser.js`) and compares the
 * SHA-256 of each with the group `browser` of `manifest.json` — the hashes the server, the worker and the page pin.
 * The bundled trust list is compared with IIT's current copy for information only: the server serves the list its
 * operator approved, so the fallback copy may be older.
 *
 * Usage (Node 24, no packages):
 *   node tools/IitProvenance/verify.mjs                 download the sources (nothing is written)
 *   node tools/IitProvenance/verify.mjs --from DIR      read them from DIR instead (the URLs' last segments)
 *   node tools/IitProvenance/verify.mjs --save DIR      download and keep them in DIR (a new folder of its own)
 *   node tools/IitProvenance/verify.mjs --data          also compare the bundled trust list with IIT's
 *
 * Exit codes: 0 every file is rebuilt with its pinned hash; 1 a source or a file differs; 2 wrong arguments or a
 * source that could not be read. The sources are data: nothing of them is run.
 */
import { createHash } from "node:crypto";
import { existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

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
 * @typedef {{ sources: Source[], data: { files: Record<string, string> } }} Provenance
 */

/**
 * The hexadecimal SHA-256 of bytes.
 * @param {Uint8Array} bytes The bytes.
 * @returns {string} The hash.
 */
function sha256(bytes) {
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
 * Gets a source: from the folder, or downloaded over HTTPS (no redirect to another scheme), kept when asked.
 * @param {string} url The address.
 * @param {{ from?: string, save?: string }} options Where to read or keep it.
 * @returns {Promise<Buffer>} The bytes.
 */
async function obtain(url, options) {
    if (options.from) {
        return readFileSync(join(options.from, nameOf(url)));
    }

    const response = await fetch(url, { redirect: "error", signal: AbortSignal.timeout(120_000) });
    if (!response.ok) {
        throw new Error(`${url}: HTTP ${response.status}`);
    }

    const bytes = Buffer.from(await response.arrayBuffer());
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
    /** @type {Record<string, string>} */
    const pinned = JSON.parse(readFileSync(join(iit, "manifest.json"), "utf8")).browser;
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

    console.log(failed ? "The browser files are not what the recorded sources give." : "Every browser file is rebuilt from its recorded source with the pinned SHA-256.");
    return failed ? 1 : 0;
}

process.exitCode = await main();
