// The self-test of the IIT provenance check (node --test tools/IitProvenance/verify.test.mjs): the archive reader and
// the comparison of the native modules on a small archive written here, and the repository's own record. Nothing is
// downloaded.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { describe, it } from "node:test";
import { fileURLToPath } from "node:url";
import { crc32, deflateRawSync } from "node:zlib";
import { compareModules, contentOf, entriesOf, sha256 } from "./verify.mjs";

/** The folder of the manifest and the record. */
const iit = join(dirname(fileURLToPath(import.meta.url)), "..", "..", "src", "ODC.Web", "Native", "iit");

/**
 * Writes a ZIP archive.
 * @param {Record<string, string>} files Name → content; a name ending in "/" is a folder, every second file is stored.
 * @returns {Buffer} The archive.
 */
function zipOf(files) {
    const locals = [];
    const central = [];
    let offset = 0;
    for (const [index, [name, text]] of Object.entries(files).entries()) {
        const content = Buffer.from(text);
        const method = index % 2 === 0 ? 8 : 0;
        const data = method === 8 ? deflateRawSync(content) : content;
        const common = Buffer.alloc(26);
        common.writeUInt16LE(20, 0);
        common.writeUInt16LE(method, 4);
        common.writeUInt32LE(crc32(content), 10);
        common.writeUInt32LE(data.length, 14);
        common.writeUInt32LE(content.length, 18);
        common.writeUInt16LE(Buffer.byteLength(name), 22);
        const local = Buffer.concat([Buffer.from("PK\x03\x04", "latin1"), common, Buffer.from(name), data]);
        const entry = Buffer.alloc(46);
        entry.write("PK\x01\x02", 0, "latin1");
        common.copy(entry, 6, 0, 24);
        entry.writeUInt32LE(offset, 42);
        central.push(Buffer.concat([entry, Buffer.from(name)]));
        locals.push(local);
        offset += local.length;
    }

    const directory = Buffer.concat(central);
    const end = Buffer.alloc(22);
    end.write("PK\x05\x06", 0, "latin1");
    end.writeUInt16LE(central.length, 8);
    end.writeUInt16LE(central.length, 10);
    end.writeUInt32LE(directory.length, 12);
    end.writeUInt32LE(offset, 16);
    return Buffer.concat([...locals, directory, end]);
}

/** The group of the tests: a folder of the archive with a settings file that is not shipped. */
const group = { folder: "Modules/Linux/64/", leftOut: ["osplm.ini"] };

/** The archive of the tests: two modules, the settings and files of other folders. */
const files = { "Modules/": "", "Modules/Linux/64/a.so": "first module ".repeat(50), "Modules/Linux/64/b.so": "second module", "Modules/Linux/64/osplm.ini": "[x]", "Modules/Linux/32/a.so": "another one" };

/** The manifest of those modules. */
const pinned = { "a.so": sha256(Buffer.from(files["Modules/Linux/64/a.so"])), "b.so": sha256(Buffer.from(files["Modules/Linux/64/b.so"])) };

/**
 * What a comparison refused.
 * @param {{ ok: boolean, line: string }[]} results The comparison.
 * @returns {string[]} The lines of the differences.
 */
function refused(results) {
    return results.filter((r) => !r.ok).map((r) => r.line);
}

describe("the native modules", () => {
    it("reads the entries of an archive, compressed or stored, and refuses a broken one", () => {
        const zip = zipOf(files);
        const entries = entriesOf(zip);
        assert.deepEqual([...entries.keys()], Object.keys(files).filter((n) => !n.endsWith("/")));
        for (const [name, entry] of entries) {
            assert.equal(contentOf(zip, entry).toString(), files[name]);
        }

        assert.throws(() => entriesOf(Buffer.from("not an archive")), /no ZIP archive/u);
        assert.throws(() => contentOf(zip, { ...entries.get("Modules/Linux/64/b.so"), size: 3 }));
    });

    it("passes exactly the modules of the archive's folder", () => {
        const results = compareModules(zipOf(files), group, pinned, (name) => pinned[name]);
        assert.deepEqual(refused(results), []);
        assert.equal(results.length, 3);
    });

    it("refuses a module the archive, the manifest or the repository has otherwise, and one nobody pinned", () => {
        const zip = zipOf(files);
        assert.match(refused(compareModules(zip, group, { ...pinned, "a.so": "0".repeat(64) }, (name) => pinned[name]))[0], /a\.so/u);
        assert.match(refused(compareModules(zip, group, pinned, (name) => (name === "b.so" ? "(missing)" : pinned[name])))[0], /b\.so.*shipped \(missing\)/u);
        assert.match(refused(compareModules(zip, group, { ...pinned, "c.so": "1".repeat(64) }, () => "1".repeat(64)))[0], /a\.so/u);
        assert.match(refused(compareModules(zip, group, { ...pinned, "c.so": "1".repeat(64) }, (name) => pinned[name] ?? "1".repeat(64)))[0], /c\.so: archive \(missing\)/u);
        assert.match(refused(compareModules(zipOf({ ...files, "Modules/Linux/64/d.so": "new" }), group, pinned, (name) => pinned[name]))[0], /d\.so: in the archive, but neither pinned/u);
        assert.match(refused(compareModules(zip, { ...group, leftOut: [] }, pinned, (name) => pinned[name]))[0], /osplm\.ini/u);
    });

    it("has a recorded archive for every native group of the manifest", () => {
        const provenance = JSON.parse(readFileSync(join(iit, "provenance.json"), "utf8"));
        const manifest = JSON.parse(readFileSync(join(iit, "manifest.json"), "utf8"));
        const groups = provenance.archives.flatMap((a) => Object.keys(a.groups));
        assert.deepEqual(groups.sort(), Object.keys(manifest).filter((g) => g !== "browser").sort());
        for (const archive of provenance.archives) {
            assert.match(archive.url, /^https:\/\/iit\.com\.ua\//u);
            assert.match(archive.sha256, /^[0-9a-f]{64}$/u);
        }
    });
});
