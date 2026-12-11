import { createHash } from "node:crypto";
import { http, HttpResponse } from "msw";
import { describe, expect, it } from "vitest";
import { server } from "@/test/server";
import {
    digestOfEntityTag,
    fetchTrustFile,
    readTrustList,
    trustListChanged,
    trustListUrls,
    verifiedTrustFile,
    type TrustFile,
} from "./trustList";

/**
 * Bytes of a text.
 * @param text The text.
 * @returns Its UTF-8 bytes.
 */
function bytes(text: string): Uint8Array<ArrayBuffer> {
    return new Uint8Array(new TextEncoder().encode(text));
}

/**
 * The entity tag the server gives bytes: their SHA-256, computed by Node (not by the code under test), in quotes.
 * @param content The bytes.
 * @returns The tag.
 */
function tagOf(content: Uint8Array): string {
    return `"${createHash("sha256").update(content).digest("hex")}"`;
}

/** The providers and the CA certificates the server approved. */
const providers = bytes(JSON.stringify([{ issuerCNs: ["КНЕДП ДПС"], ocspAccessPointAddress: "ca.tax.gov.ua/services/ocsp/" }]));
const certificates = new Uint8Array([0x30, 0x82, 0x01, 0x02]);

/**
 * A fetch of the trust list that answers from a table.
 * @param files The answer per address.
 * @returns The fetch.
 */
function answering(files: Record<string, TrustFile>): (url: string) => Promise<TrustFile> {
    return (url) => Promise.resolve(files[url] ?? { bytes: new Uint8Array(), etag: null });
}

/**
 * Expects a refusal of a changed trust list naming the file.
 * @param promise The read.
 * @param name The file's name.
 */
async function expectChanged(promise: Promise<unknown>, name: string): Promise<void> {
    await expect(promise).rejects.toMatchObject({ message: trustListChanged, args: [name] });
}

describe("the trust list handed to the signing library (review R6-V02)", () => {
    it("reads the digest a strong or weak entity tag names", () => {
        const digest = "a".repeat(63) + "B";
        expect(digestOfEntityTag(`"${digest}"`)).toBe(digest.toLowerCase());
        expect(digestOfEntityTag(`W/"${digest}"`)).toBe(digest.toLowerCase());
        expect(digestOfEntityTag(` "${digest}" `)).toBe(digest.toLowerCase());
        for (const other of [
            null,
            "",
            digest,
            `"${digest.slice(1)}"`,
            `"${digest}0"`,
            `"${"g".repeat(64)}"`,
            `"v1"`,
            `"${digest}", "${digest}"`,
        ]) {
            expect(digestOfEntityTag(other)).toBeUndefined();
        }
    });

    it("gives the library both files only when each is the one the server approved", async () => {
        const read = readTrustList(
            { providers: "p", certificates: "c" },
            answering({ p: { bytes: providers, etag: tagOf(providers) }, c: { bytes: certificates, etag: tagOf(certificates) } }),
        );

        await expect(read).resolves.toEqual({
            providers: [{ issuerCNs: ["КНЕДП ДПС"], ocspAccessPointAddress: "ca.tax.gov.ua/services/ocsp/" }],
            certificates,
        });
    });

    it("refuses a file whose bytes are not those the tag names, or that has no tag", async () => {
        const changed = bytes(JSON.stringify([{ issuerCNs: ["Чужий ЦСК"], ocspAccessPointAddress: "10.0.0.1/ocsp" }]));
        await expectChanged(
            readTrustList(
                { providers: "p", certificates: "c" },
                answering({ p: { bytes: changed, etag: tagOf(providers) }, c: { bytes: certificates, etag: tagOf(certificates) } }),
            ),
            "CAs.json",
        );
        await expectChanged(
            readTrustList(
                { providers: "p", certificates: "c" },
                answering({ p: { bytes: providers, etag: tagOf(providers) }, c: { bytes: certificates, etag: null } }),
            ),
            "CACertificates.p7b",
        );
        await expectChanged(verifiedTrustFile("CACertificates.p7b", { bytes: certificates, etag: `"v2"` }), "CACertificates.p7b");
    });

    it("refuses approved providers that are no JSON array", async () => {
        for (const text of ["{}", "not json", '"text"']) {
            const body = bytes(text);
            await expectChanged(
                readTrustList(
                    { providers: "p", certificates: "c" },
                    answering({ p: { bytes: body, etag: tagOf(body) }, c: { bytes: certificates, etag: tagOf(certificates) } }),
                ),
                "CAs.json",
            );
        }
    });

    it("fetches the files from the server with their tags, and names a failed answer", async () => {
        server.use(
            http.get("*/api/v1/eusign/certificates", () => new HttpResponse(certificates, { headers: { ETag: tagOf(certificates) } })),
            http.get("*/api/v1/eusign/providers", () => new HttpResponse(null, { status: 503 })),
        );
        const origin = window.location.origin;

        await expect(fetchTrustFile(`${origin}${trustListUrls.certificates}`)).resolves.toEqual({
            bytes: certificates,
            etag: tagOf(certificates),
        });
        await expect(fetchTrustFile(`${origin}${trustListUrls.providers}`)).rejects.toMatchObject({
            args: [`${origin}${trustListUrls.providers}`, "503"],
        });
    });
});
