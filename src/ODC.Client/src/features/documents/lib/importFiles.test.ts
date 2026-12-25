import { describe, expect, it } from "vitest";
import { addFiles, filesOf, pairByHand, pairFiles, type ImportItem } from "./importFiles";

/**
 * A file with a name.
 * @param name The name.
 * @returns The file.
 */
function named(name: string): File {
    return new File(["x"], name);
}

/**
 * The names of the pairs.
 * @param items The documents.
 * @returns The signed file and its original of each.
 */
function pairsOf(items: readonly ImportItem[]): (string | null)[][] {
    return items.map((item) => [item.signed.name, item.original?.name ?? null]);
}

describe("importFiles", () => {
    it("pairs a signature with the file it is named after", () => {
        const items = pairFiles([
            named("contract.pdf"),
            named("Contract.PDF.p7s"),
            named("act.asice"),
            named("letter.docx"),
            named("letter.p7s"),
        ]);

        expect(pairsOf(items)).toEqual([
            ["Contract.PDF.p7s", "contract.pdf"],
            ["act.asice", null],
            ["letter.p7s", "letter.docx"],
        ]);
        expect(items.map((item) => item.title)).toEqual(["contract", "act", "letter"]);
    });

    it("does not guess between two files of one name", () => {
        expect(pairsOf(pairFiles([named("act.p7s"), named("act.pdf"), named("act.docx")]))).toEqual([
            ["act.p7s", null],
            ["act.pdf", null],
            ["act.docx", null],
        ]);
    });

    it("finds the original of a signature added before it and keeps what was typed", () => {
        const [first] = pairFiles([named("act.pdf.p7s")]);
        const items = addFiles([{ ...(first as ImportItem), title: "Акт" }], [named("act.pdf")]);

        expect(pairsOf(items)).toEqual([["act.pdf.p7s", "act.pdf"]]);
        expect(items[0]?.title).toBe("Акт");
    });

    it("pairs and parts files by hand without losing any", () => {
        const items = pairFiles([named("signature.p7s"), named("order.pdf")]);
        const [signature, order] = items as [ImportItem, ImportItem];

        const paired = pairByHand(items, signature.key, order.key);
        expect(pairsOf(paired)).toEqual([["signature.p7s", "order.pdf"]]);
        expect(filesOf(paired).map((file) => file.name)).toEqual(["signature.p7s", "order.pdf"]);

        expect(pairsOf(pairByHand(paired, signature.key, null))).toEqual([
            ["signature.p7s", null],
            ["order.pdf", null],
        ]);
    });
});
