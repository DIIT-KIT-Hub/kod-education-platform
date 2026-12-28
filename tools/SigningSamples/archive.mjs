// The real qualified signatures the tests verify with the IIT library (docs/signing-samples.md) name their signer and
// the signer's taxpayer number, so they never go into git as they are. This tool keeps them in the repository as one
// encrypted archive that only the build server (the secret SIGNING_SAMPLES_KEY of the environment signing-samples, never
// a secret of the repository: CONTRIBUTING.md, "Repository settings") and the people who hold the key can open:
//
//   node tools/SigningSamples/archive.mjs key                  a new random key (32 bytes, base64): the secret's value
//   node tools/SigningSamples/archive.mjs pack                 Fixtures/signed/* and Fixtures/dstu-sample.* → the archive
//   node tools/SigningSamples/archive.mjs unpack [--github-env FILE] [--require]
//                                                              the archive → the same files, nothing else written
//   node tools/SigningSamples/archive.mjs check                opens the archive and compares it with the samples of
//                                                              this machine, writing nothing (after a pack)
//
// The key comes only from the environment variable SIGNING_SAMPLES_KEY (never an argument: it would stay in the shell's
// history and in the process list) and is never printed, but by `key`. The archive is
// tests/Modules/ODC.Modules.Documents.UnitTests/Fixtures/signing-samples.enc: "ODCSAMP1", a 12-byte nonce, the AES-256-GCM
// ciphertext of the gzip of a JSON list of { name, data } (data in base64) and the 16-byte tag; the eight bytes in front
// are the additional data, so another version of the format cannot be read as this one.
//
// unpack writes only names the tests read — signed/<file> and dstu-sample.<extension>[.p7s] (never dstu-sample.txt,
// which git keeps), no folder, no "..", no name starting with a dot — and refuses a damaged or foreign archive before it
// writes anything. With --github-env it appends ODC_SIGNING_SAMPLES=<kinds> (signed, dstu) to that file, so the tests of
// the samples the archive held fail instead of skipping (tests/ODC.Testing/Tools/Required.cs); --require fails when
// there is no archive.
import { createCipheriv, createDecipheriv, randomBytes } from "node:crypto";
import { appendFileSync, existsSync, mkdirSync, readdirSync, readFileSync, statSync, writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { gunzipSync, gzipSync } from "node:zlib";

/** The fixtures folder of the document tests. */
const fixtures = resolve(dirname(fileURLToPath(import.meta.url)), "..", "..", "tests", "Modules", "ODC.Modules.Documents.UnitTests", "Fixtures");

/** The encrypted archive. */
const archive = join(fixtures, "signing-samples.enc");

/** The format's mark, also the additional data of the encryption. */
const magic = Buffer.from("ODCSAMP1", "ascii");

/** An archive larger than this is refused (GitHub refuses files over 100 MB; every new archive stays in the history). */
const maxArchiveBytes = 90 * 1024 * 1024;

/** The names unpack writes: a sample of the signing tool, or the ДСТУ sample's document or signature. */
const allowedName = /^(signed\/[^/\\]+|dstu-sample\.[^/\\]+)$/u;

/**
 * Reads the key from SIGNING_SAMPLES_KEY.
 * @returns {Buffer} The 32 bytes.
 */
function key() {
    const value = process.env.SIGNING_SAMPLES_KEY?.trim();
    if (!value) {
        fail("SIGNING_SAMPLES_KEY is not set (the key, base64 of 32 bytes: `node tools/SigningSamples/archive.mjs key` makes one).");
    }

    const bytes = Buffer.from(value, "base64");
    if (bytes.length !== 32) {
        fail("SIGNING_SAMPLES_KEY is not the base64 of 32 bytes.");
    }

    return bytes;
}

/**
 * Whether a name may be written by unpack.
 * @param {string} name The name, relative to the fixtures folder, with forward slashes.
 * @returns {boolean} Whether it may.
 */
function isAllowed(name) {
    const file = name.split("/").at(-1);
    return allowedName.test(name) && name !== "dstu-sample.txt" && !file.startsWith(".") && !name.split("/").includes("..");
}

/**
 * The samples on this machine: every file of signed/ but the hidden ones (the tool's report) and the ДСТУ sample's
 * files but the document git keeps.
 * @returns {{ name: string, data: Buffer }[]} The files.
 */
function collect() {
    const files = [];
    const signed = join(fixtures, "signed");
    if (existsSync(signed)) {
        for (const file of readdirSync(signed).sort()) {
            if (!file.startsWith(".") && statSync(join(signed, file)).isFile()) {
                files.push({ name: `signed/${file}`, data: readFileSync(join(signed, file)) });
            }
        }
    }

    for (const file of readdirSync(fixtures).sort()) {
        if (file.startsWith("dstu-sample.") && file !== "dstu-sample.txt" && statSync(join(fixtures, file)).isFile()) {
            files.push({ name: file, data: readFileSync(join(fixtures, file)) });
        }
    }

    return files;
}

/**
 * The kinds of samples among the names: "signed" (the signing tool's matrix) and "dstu" (a ДСТУ sample with its
 * signature).
 * @param {string[]} names The names.
 * @returns {string[]} The kinds.
 */
function kindsOf(names) {
    const kinds = [];
    if (names.some((n) => n.startsWith("signed/"))) {
        kinds.push("signed");
    }

    if (names.some((n) => n.startsWith("dstu-sample.") && n.endsWith(".p7s") && (names.includes(n.slice(0, -4)) || n.slice(0, -4) === "dstu-sample.txt"))) {
        kinds.push("dstu");
    }

    return kinds;
}

/**
 * Writes a new random key to the terminal: put it into the secret SIGNING_SAMPLES_KEY of the environment
 * signing-samples and into the variable SIGNING_SAMPLES_KEY here.
 */
function makeKey() {
    console.log(randomBytes(32).toString("base64"));
}

/** Encrypts the samples of this machine into the archive. */
function pack() {
    const secret = key();
    const files = collect();
    if (files.length === 0) {
        fail(`No samples in ${join(fixtures, "signed")} or ${fixtures}/dstu-sample.*: make them first (docs/signing-samples.md).`);
    }

    const bad = files.filter((f) => !isAllowed(f.name));
    if (bad.length > 0) {
        fail(`Names the tests would not read: ${bad.map((f) => f.name).join(", ")}.`);
    }

    const plain = gzipSync(Buffer.from(JSON.stringify(files.map((f) => ({ name: f.name, data: f.data.toString("base64") }))), "utf8"), { level: 9 });
    const nonce = randomBytes(12);
    const cipher = createCipheriv("aes-256-gcm", secret, nonce);
    cipher.setAAD(magic);
    const sealed = Buffer.concat([magic, nonce, cipher.update(plain), cipher.final(), cipher.getAuthTag()]);
    if (sealed.length > maxArchiveBytes) {
        fail(`The archive would be ${sealed.length} bytes, more than ${maxArchiveBytes}.`);
    }

    writeFileSync(archive, sealed);
    console.log(`${archive}: ${files.length} files (${kindsOf(files.map((f) => f.name)).join(", ")}), ${sealed.length} bytes.`);
}

/**
 * Opens the archive: decrypts it and checks every entry's name, before anything is written.
 * @returns {{ name: string, data: string }[]} The entries (data in base64).
 */
function open() {
    const sealed = readFileSync(archive);
    if (sealed.length < magic.length + 12 + 16 || !sealed.subarray(0, magic.length).equals(magic)) {
        fail(`${archive} is not an archive of this format.`);
    }

    const nonce = sealed.subarray(magic.length, magic.length + 12);
    const tag = sealed.subarray(sealed.length - 16);
    const decipher = createDecipheriv("aes-256-gcm", key(), nonce);
    decipher.setAAD(magic);
    decipher.setAuthTag(tag);
    let files;
    try {
        const plain = Buffer.concat([decipher.update(sealed.subarray(magic.length + 12, sealed.length - 16)), decipher.final()]);
        files = JSON.parse(gunzipSync(plain).toString("utf8"));
    } catch {
        fail(`${archive} cannot be opened with this key (another key, or the file is damaged).`);
    }

    if (!Array.isArray(files) || files.some((f) => typeof f?.name !== "string" || typeof f?.data !== "string" || !isAllowed(f.name))) {
        fail(`${archive} holds an entry the tests would not read.`);
    }

    return files;
}

/**
 * Decrypts the archive into the fixtures folder.
 * @param {string[]} args The options: --github-env FILE, --require.
 */
function unpack(args) {
    const githubEnv = args.includes("--github-env") ? args[args.indexOf("--github-env") + 1] : null;
    if (!existsSync(archive)) {
        if (args.includes("--require")) {
            fail(`${archive} does not exist: pack the samples first (docs/signing-samples.md).`);
        }

        console.log(`${archive} does not exist: nothing to unpack.`);
        return;
    }

    const files = open();

    // Everything was checked: only now is anything written.
    for (const file of files) {
        const path = join(fixtures, ...file.name.split("/"));
        mkdirSync(dirname(path), { recursive: true });
        writeFileSync(path, Buffer.from(file.data, "base64"));
    }

    const kinds = kindsOf(files.map((f) => f.name));
    console.log(`${files.length} samples unpacked into ${fixtures} (${kinds.join(", ")}).`);
    if (githubEnv) {
        appendFileSync(githubEnv, `ODC_SIGNING_SAMPLES=${kinds.join(",")}\n`);
    }
}

/**
 * Opens the archive and compares it with the samples of this machine, writing nothing; names no file (a sample's name
 * says only its format), only the counts, and fails when anything differs.
 */
function check() {
    if (!existsSync(archive)) {
        fail(`${archive} does not exist: pack the samples first (docs/signing-samples.md).`);
    }

    const packed = new Map(open().map((f) => [f.name, Buffer.from(f.data, "base64")]));
    const local = new Map(collect().map((f) => [f.name, f.data]));
    const same = [...packed].filter(([name, data]) => local.get(name)?.equals(data)).length;
    const changed = [...packed].filter(([name, data]) => local.has(name) && !local.get(name).equals(data)).length;
    const onlyPacked = [...packed.keys()].filter((name) => !local.has(name)).length;
    const onlyLocal = [...local.keys()].filter((name) => !packed.has(name)).length;
    console.log(`${packed.size} files in the archive (${kindsOf([...packed.keys()]).join(", ")}): ${same} the same as here, ${changed} different, ${onlyPacked} only in the archive, ${onlyLocal} only here.`);
    if (same !== packed.size || onlyLocal > 0) {
        fail("The archive does not hold the samples of this machine: pack them again.");
    }
}

/**
 * Stops with an error.
 * @param {string} message What went wrong.
 */
function fail(message) {
    console.error(message);
    process.exit(1);
}

const [command, ...rest] = process.argv.slice(2);
switch (command) {
    case "key":
        makeKey();
        break;
    case "pack":
        pack();
        break;
    case "unpack":
        unpack(rest);
        break;
    case "check":
        check();
        break;
    default:
        fail("Usage: node tools/SigningSamples/archive.mjs key | pack | unpack [--github-env FILE] [--require] | check");
}
