import { describe, expect, it } from "vitest";
import { maxAnnexes } from "@/features/documents/api/annexesApi";
import { fittingDocuments } from "@/features/documents/api/severalDocumentsApi";
import { makeAwaitingRow } from "@/features/documents/testing/helpers";
import { fittingFiles, moved, titleOfFile } from "./annexes";

describe("annexes", () => {
    it("moves an item one place and stops at the ends", () => {
        expect(moved(["a", "b", "c"], 2, -1)).toEqual(["a", "c", "b"]);
        expect(moved(["a", "b", "c"], 0, 1)).toEqual(["b", "a", "c"]);
        expect(moved(["a", "b"], 0, -1)).toEqual(["a", "b"]);
        expect(moved(["a", "b"], 1, 1)).toEqual(["a", "b"]);
    });

    it("names an annex by its file", () => {
        expect(titleOfFile("Кошторис.2026.pdf")).toBe("Кошторис.2026");
        expect(titleOfFile("README")).toBe("README");
    });

    it("leaves out files of another type and those over the limit", () => {
        const pdf = new File(["1"], "a.PDF");
        expect(fittingFiles([pdf, new File(["1"], "b.exe")], ".pdf", 0)).toMatchObject({ files: [pdf], problem: expect.anything() });
        expect(fittingFiles([pdf], ".pdf", 0).problem).toBeNull();
        expect(fittingFiles([pdf], ".pdf", maxAnnexes)).toMatchObject({ files: [], problem: expect.anything() });
    });

    it("signs a document only with all its annexes, within the limit of one window", () => {
        const chosen = [
            makeAwaitingRow("a", { annexCount: 20 }),
            makeAwaitingRow("b", { annexCount: 20 }),
            makeAwaitingRow("c", { annexCount: 20 }),
            makeAwaitingRow("d"),
        ];
        expect(fittingDocuments(chosen).map((item) => item.id)).toEqual(["a", "b", "d"]);
    });
});
