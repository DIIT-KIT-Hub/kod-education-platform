import { describe, expect, it } from "vitest";
import { sha256 } from "@/shared/signing/formats";
import { file, mockApi, problem } from "@/test/server";
import { readCheckedPdf } from "./checkedPdf";

/** The address of the file. */
const url = "/api/v1/documents/d1/file";

describe("readCheckedPdf", () => {
    it("gives the bytes whose checksum is the registered one", async () => {
        mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", "%PDF-1.7"));
        const registered = await sha256(new TextEncoder().encode("%PDF-1.7").buffer);

        const bytes = await readCheckedPdf(url, registered.toUpperCase(), new AbortController().signal);

        expect(new TextDecoder().decode(bytes)).toBe("%PDF-1.7");
    });

    it("refuses other bytes than the registered ones", async () => {
        mockApi("get", "/api/v1/documents/{id}/file", () => file("order.pdf", "%PDF-1.7 змінено"));

        await expect(readCheckedPdf(url, "ab".repeat(32), new AbortController().signal)).rejects.toMatchObject({ problem: "changed" });
    });

    it("fails with the server's refusal", async () => {
        mockApi("get", "/api/v1/documents/{id}/file", () => problem(404, "not_found", "Документ не знайдено."));

        await expect(readCheckedPdf(url, "ab".repeat(32), new AbortController().signal)).rejects.toMatchObject({
            status: 404,
            detail: "Документ не знайдено.",
        });
    });
});
