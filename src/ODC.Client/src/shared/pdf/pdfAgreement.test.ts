import { describe, expect, it } from "vitest";
import { bytes, compressedDocument, helvetica, PdfBuilder } from "@/test/pdf";
import { linearized, pageTree, twoSums, type PageTree } from "@/test/pdfViewerFiles";
import { agreementLimits, readsAlike } from "./pdfAgreement";

/** The page of {@link PdfBuilder} with another content. */
const otherPage =
    `3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842]${helvetica} /Contents 6 0 R >>\nendobj\n` +
    "6 0 obj\n<< /Length 16 >>\nstream\nBT (other) Tj ET\nendstream\nendobj\n";

describe("readsAlike", () => {
    it("refuses the file that shows one sum here and another in other programs, and takes its control", async () => {
        expect(await readsAlike(twoSums(true))).toBe(false);
        expect(await readsAlike(twoSums(false))).toBe(true);
    });

    it.each<[string, Uint8Array]>([
        ["a plain file", new PdfBuilder().bytes],
        ["a file with compressed objects", compressedDocument().bytes],
        ["a hybrid file", compressedDocument({ hybrid: true }).bytes],
        ["a file saved again", new PdfBuilder().update(otherPage).bytes],
        ["a signed file", new PdfBuilder().sign().bytes],
        ["a file for fast web view", linearized("first")],
        ["a deleted object nothing shown refers to", new PdfBuilder().update(otherPage, { free: new Map([[4, 1]]) }).bytes],
    ])("takes %s", async (_, pdf) => {
        expect(await readsAlike(pdf)).toBe(true);
    });

    it.each<[string, Uint8Array]>([
        ["no PDF", bytes("no PDF")],
        ["an encrypted file", new PdfBuilder().update("", { trailer: " /Encrypt << /Filter /Standard >>" }).bytes],
        ["a file cut off", new PdfBuilder().bytes.subarray(0, -30)],
        ["a file whose end stands far from its last bytes", bytes(`${new PdfBuilder().text}${" ".repeat(2000)}`)],
        ["a file for fast web view whose two ends name other sections", linearized("main")],
        ["a page that refers to a deleted object", new PdfBuilder().update("", { free: new Map([[4, 1]]) }).bytes],
    ])("refuses %s", async (_, pdf) => {
        expect(await readsAlike(pdf)).toBe(false);
    });

    it.each<[string, PageTree]>([
        ["as every writer makes it", {}],
        ["whose root names no parent in so many words", { root: "/Type /Pages /Kids [3 0 R 6 0 R] /Count 2 /Parent null" }],
        [
            "with a node without pages",
            { root: "/Type /Pages /Kids [3 0 R 6 0 R] /Count 1", node: "/Type /Pages /Parent 2 0 R /Kids [] /Count 0" },
        ],
        ["whose root the signing library copied", { otherRoot: "/Kids [3 0 R 6 0 R] /Count 2 /Type /Pages" }],
        ["with other keys on the content", { content: " /FFilter /FlateDecode" }],
        // Every program shows such a page once more (R6-E06).
        ["that names a page twice", { root: "/Type /Pages /Kids [3 0 R 3 0 R 6 0 R] /Count 3" }],
    ])("takes a page tree %s (R6-D03)", async (_, tree) => {
        expect(await readsAlike(pageTree(tree))).toBe(true);
    });

    it.each<[string, PageTree]>([
        ["a node that counts no pages, though it has one", { node: "/Type /Pages /Parent 2 0 R /Kids [7 0 R] /Count 0" }],
        ["a node that counts too many pages", { node: "/Type /Pages /Parent 2 0 R /Kids [7 0 R] /Count 2" }],
        ["a root that counts too few pages", { root: "/Type /Pages /Kids [3 0 R 6 0 R] /Count 1" }],
        ["a node without a count", { node: "/Type /Pages /Parent 2 0 R /Kids [7 0 R]" }],
        ["a page with kids", { node: "/Type /Page /Parent 2 0 R /Kids [7 0 R] /Count 1" }],
        ["a node of the pages without kids", { first: "/Type /Pages /Parent 2 0 R" }],
        ["a page without a type", { first: "/Parent 2 0 R" }],
        ["a page that names another parent", { second: "/Type /Page /Parent 2 0 R" }],
        ["a page without a parent", { second: "/Type /Page" }],
        ["a node that names another parent", { node: "/Type /Pages /Parent 7 0 R /Kids [7 0 R] /Count 1" }],
        ["a root with a parent", { root: "/Type /Pages /Kids [3 0 R 6 0 R] /Count 2 /Parent 6 0 R" }],
        ["pages whose parent is not quite the root", { otherRoot: "/Type /Pages /Kids [3 0 R 6 0 R] /Count 2 /Rotate 90" }],
        ["a node with kids that stands in the tree twice", { root: "/Type /Pages /Kids [3 0 R 6 0 R 6 0 R] /Count 3" }],
        ["a tree that comes back to its root", { node: "/Type /Pages /Parent 2 0 R /Kids [2 0 R] /Count 1" }],
        ["a page written inside the kids", { root: "/Type /Pages /Kids [<< /Type /Page /Parent 2 0 R >> 6 0 R] /Count 2" }],
        ["a kid that is no object of the file", { root: "/Type /Pages /Kids [3 0 R 6 0 R 9 0 R] /Count 3" }],
        ["a kid that is a stream", { root: "/Type /Pages /Kids [3 0 R 4 0 R 6 0 R] /Count 3", content: " /Type /Page /Parent 2 0 R" }],
        ["a content with the filter of an inline image", { content: " /F /ASCIIHexDecode" }],
        ["a content with the filter's parameters of an inline image", { content: " /DP << /Predictor 1 >>" }],
    ])("refuses %s (R6-D03)", async (_, tree) => {
        expect(await readsAlike(pageTree(tree))).toBe(false);
    });

    it("takes an exact copy as the parent only of the root (R6-D03)", async () => {
        const inner = "/Type /Pages /Parent 2 0 R /Kids [7 0 R] /Count 1";
        const tree = {
            root: "/Type /Pages /Kids [6 0 R] /Count 1",
            // Objects 3 and 6 are the same dictionary, and the tree holds only the second.
            first: inner,
            node: `${inner} /MediaBox [0 0 595 842]${helvetica} /Contents 4 0 R`,
        };
        expect(await readsAlike(pageTree(tree))).toBe(true);
        expect(await readsAlike(pageTree({ ...tree, second: "/Type /Page /Parent 3 0 R" }))).toBe(false);
    });

    it("refuses a stream with /F also when nothing refers to it (R6-D03)", async () => {
        const stream = (entries: string) => `6 0 obj\n<< /Length 1${entries} >>\nstream\nx\nendstream\nendobj\n`;
        expect(await readsAlike(new PdfBuilder().update(stream(" /F (other.pdf)")).bytes)).toBe(false);
        expect(await readsAlike(new PdfBuilder().update(stream("")).bytes)).toBe(true);
    });

    it("reads every slot of an object stream, also one no entry names (R6-A01, R6-D05)", async () => {
        const holding = (object: string) => compressedDocument({ plain: true, more: [[30, object]] }).bytes;
        // pdf.js gives up the whole stream over such a slot and rebuilds the file from its raw bytes.
        expect(await readsAlike(holding("<< /A ["))).toBe(false);
        expect(await readsAlike(holding("<< /A [ ] >>"))).toBe(true);
    });

    it("takes a deleted object that stood in an object stream (R6-D05)", async () => {
        // The other objects of that stream are written again outside it, so nothing else opens it.
        const written = new PdfBuilder().text.split(/(?=\n[45] 0 obj)/)[0]?.slice("%PDF-1.7\n".length) ?? "";
        const saved = compressedDocument({ more: [[30, "<< >>"]], placed: new Map([[30, [2, 6, 3]]]) });
        expect(await readsAlike(saved.update(`${written}\n`, { free: new Map([[30, 1]]) }).bytes)).toBe(true);
    });

    it("takes an object stream that names the one it extends, as common writers do (R6-D02)", async () => {
        expect(await readsAlike(compressedDocument({ objectStream: " /Extends 6 0 R" }).bytes)).toBe(true);
    });

    it("does not vouch for a file beyond its limits", async () => {
        const pdf = new PdfBuilder().bytes;
        expect(await readsAlike(pdf, { ...agreementLimits, maxObjects: 2 })).toBe(false);
        expect(agreementLimits.deadline).toBeLessThanOrEqual(3000);
    });
});
