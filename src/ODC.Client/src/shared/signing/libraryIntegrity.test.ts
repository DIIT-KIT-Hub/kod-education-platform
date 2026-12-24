import { createHash } from "node:crypto";
import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { afterEach, describe, expect, it, vi } from "vitest";
import { importVerified, libraryChanged, libraryHashes, sha256Hex, verifiedScript } from "./libraryIntegrity";

/** The folder of the library ODC.Web serves at /lib/eusign (the tests run in src/ODC.Client). */
const libraryFolder = join(process.cwd(), "..", "ODC.Web", "wwwroot", "lib", "eusign");

/**
 * Bytes of a text.
 * @param text The text.
 * @returns Its UTF-8 bytes.
 */
function bytes(text: string): Uint8Array<ArrayBuffer> {
    return new Uint8Array(new TextEncoder().encode(text));
}

/**
 * The hexadecimal SHA-256 of a text, computed by Node (not by the code under test).
 * @param text The text.
 * @returns The hash.
 */
function nodeHash(text: string): string {
    return createHash("sha256").update(text).digest("hex");
}

/** The hashes of two small scripts. */
const hashes = { "a.js": nodeHash("first()"), "b.js": nodeHash("second()") };

/**
 * A worker's fetch and import that record what they did.
 * @param contents The bytes each address answers with.
 * @returns The loader and what it recorded.
 */
function recordingLoader(contents: Record<string, string>) {
    const imported: string[][] = [];
    const ran: string[] = [];
    return {
        imported,
        ran,
        loader: {
            fetchBytes: (url: string) => Promise.resolve(bytes(contents[url] ?? "")),
            importScripts: (...urls: string[]) => {
                imported.push(urls);
                ran.push(...urls.map((url) => scriptBlobs.get(url) ?? "?"));
            },
        },
    };
}

/** The text of every blob URL created, so the fake import can tell what it ran. */
const scriptBlobs = new Map<string, string>();

describe("the integrity of the signing library (review I10)", () => {
    afterEach(() => {
        vi.restoreAllMocks();
        scriptBlobs.clear();
    });

    it("carries the hashes of exactly the scripts ODC.Web serves, as they are on disk", () => {
        const scripts = readdirSync(libraryFolder).filter((name) => name.endsWith(".js"));

        expect(Object.keys(libraryHashes).sort()).toEqual(scripts.sort());
        expect(Object.keys(libraryHashes).sort()).toEqual(["euscp.ex.js", "euscpm.js", "euscpt.js"]);
        for (const name of scripts) {
            const onDisk = createHash("sha256")
                .update(readFileSync(join(libraryFolder, name)))
                .digest("hex");
            expect(libraryHashes[name], name).toBe(onDisk);
        }
    });

    it("hashes like Node does", async () => {
        expect(await sha256Hex(bytes("first()"))).toBe(nodeHash("first()"));
        expect(await sha256Hex(bytes(""))).toBe("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855");
    });

    it("gives back the very bytes it checked as a JavaScript blob", async () => {
        const script = await verifiedScript("https://localhost/lib/eusign/a.js", bytes("first()"), hashes);

        expect(script.type).toBe("text/javascript");
        expect(await script.text()).toBe("first()");
    });

    it("accepts a hash written in capitals", async () => {
        const script = await verifiedScript("https://localhost/lib/eusign/a.js?v=2", bytes("first()"), {
            "a.js": hashes["a.js"].toUpperCase(),
        });

        expect(await script.text()).toBe("first()");
    });

    it.each([
        ["another content", "https://localhost/lib/eusign/a.js", "first();evil()", "a.js"],
        ["a file the manifest does not name", "https://localhost/lib/eusign/c.js", "first()", "c.js"],
        ["a member of Object.prototype", "https://localhost/lib/eusign/constructor", "first()", "constructor"],
        ["a file of another folder named like a listed one", "https://localhost/other/a.js", "first();evil()", "a.js"],
    ])("refuses %s and names the file", async (_case, url, content, name) => {
        const failure = (await verifiedScript(url, bytes(content), hashes).catch((error: unknown) => error)) as Error & { args: string[] };

        expect(failure).toBeInstanceOf(Error);
        expect(failure.message).toBe(libraryChanged);
        expect(failure.args).toEqual([name]);
    });

    it("runs every checked script in its order from blob: URLs and revokes them", async () => {
        const created: string[] = [];
        let next = 0;
        vi.spyOn(URL, "createObjectURL").mockImplementation((blob) => {
            const url = `blob:https://localhost/${++next}`;
            created.push(url);
            void (blob as Blob).text().then((text) => scriptBlobs.set(url, text));
            return url;
        });
        const revoke = vi.spyOn(URL, "revokeObjectURL").mockImplementation(() => undefined);
        const { loader, imported } = recordingLoader({ "https://localhost/a.js": "first()", "https://localhost/b.js": "second()" });

        await importVerified(["https://localhost/a.js", "https://localhost/b.js"], loader, hashes);

        expect(imported).toEqual([created]);
        expect(created).toHaveLength(2);
        expect(created.every((url) => url.startsWith("blob:"))).toBe(true);
        expect(revoke.mock.calls.map(([url]) => url)).toEqual(created);
        await vi.waitFor(() => expect(scriptBlobs.get(created[0] ?? "")).toBe("first()"));
        expect(scriptBlobs.get(created[1] ?? "")).toBe("second()");
    });

    it("runs nothing when one script differs", async () => {
        const create = vi.spyOn(URL, "createObjectURL");
        const { loader, imported } = recordingLoader({ "https://localhost/a.js": "first()", "https://localhost/b.js": "second();evil()" });

        await expect(importVerified(["https://localhost/a.js", "https://localhost/b.js"], loader, hashes)).rejects.toThrow(libraryChanged);

        expect(imported).toEqual([]);
        expect(create).not.toHaveBeenCalled();
    });

    it("revokes the URLs when a script fails while it runs", async () => {
        vi.spyOn(URL, "createObjectURL").mockImplementation(() => "blob:https://localhost/1");
        const revoke = vi.spyOn(URL, "revokeObjectURL").mockImplementation(() => undefined);
        const loader = {
            fetchBytes: () => Promise.resolve(bytes("first()")),
            importScripts: () => {
                throw new Error("NetworkError");
            },
        };

        await expect(importVerified(["https://localhost/a.js"], loader, hashes)).rejects.toThrow("NetworkError");

        expect(revoke).toHaveBeenCalledWith("blob:https://localhost/1");
    });
});
