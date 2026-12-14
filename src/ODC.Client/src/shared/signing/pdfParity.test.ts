import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { bytes } from "@/test/pdf";
import { type ParityCase, parityCases } from "@/test/pdfParity";
import { readPdfSignatures } from "./pdfSignatures";

/**
 * The files both PDF readers decide alike (review R6-Y01): `tests/fixtures/pdf-parity`, whose manifest names for each
 * file what the client's reading and the server's check say. `ODC_UPDATE_PDF_PARITY=1` writes them again from
 * `src/test/pdfParity.ts`; otherwise the files must be exactly what the cases write, so the server's
 * `PdfParityTests` reads the very files this test decides.
 */

/** The folder of the fixtures (the tests run in the client's folder). */
const folder = join(process.cwd(), "..", "..", "tests", "fixtures", "pdf-parity");

/** One file of the manifest. */
interface ManifestEntry {
    /** The file's name. */
    readonly file: string;
    /** The review item. */
    readonly review: string;
    /** What it holds. */
    readonly description: string;
    /** The length of the version the newest signature signs. */
    readonly basisLength: number;
    /** The newest signature's byte range after its first number (0): the first length, the second offset and length. */
    readonly range: readonly [number, number, number];
    /** The client's verdict. */
    readonly client: string;
    /** The server's error, or null. */
    readonly server: string | null;
}

/**
 * Writes a case and describes it for the manifest.
 * @param parity The case.
 * @returns The file's text (a character per byte) and its entry.
 */
function written(parity: ParityCase): { text: string; entry: ManifestEntry } {
    const pdf = parity.build();
    const range = /\/ByteRange \[0 (\d+) (\d+) (\d+)\]/.exec(pdf.text.slice(pdf.signedFrom));
    expect(range, `${parity.name}: a signature`).not.toBeNull();
    return {
        text: pdf.text,
        entry: {
            file: `${parity.name}.pdf`,
            review: parity.review,
            description: parity.description,
            basisLength: pdf.signedFrom,
            range: [Number(range?.[1]), Number(range?.[2]), Number(range?.[3])],
            client: parity.client,
            server: parity.server,
        },
    };
}

/**
 * The manifest's text.
 * @param entries Its files.
 * @returns The JSON.
 */
const manifestOf = (entries: ManifestEntry[]) =>
    `${JSON.stringify(
        {
            about: "Signed PDFs both readers must decide alike (review R6-Y01); written by src/ODC.Client/src/test/pdfParity.ts.",
            cases: entries,
        },
        null,
        4,
    )}\n`;

describe("the fixtures both PDF readers share (R6-Y01)", () => {
    const cases = parityCases.map(written);

    it("are the files the cases write", () => {
        if (process.env.ODC_UPDATE_PDF_PARITY === "1") {
            mkdirSync(folder, { recursive: true });
            for (const { text, entry } of cases) {
                writeFileSync(join(folder, entry.file), bytes(text));
            }

            writeFileSync(join(folder, "manifest.json"), manifestOf(cases.map((c) => c.entry)));
        }

        expect(readFileSync(join(folder, "manifest.json"), "utf8"), "the manifest (ODC_UPDATE_PDF_PARITY=1 writes it again)").toBe(
            manifestOf(cases.map((c) => c.entry)),
        );
        for (const { text, entry } of cases) {
            expect(Buffer.from(readFileSync(join(folder, entry.file))).equals(Buffer.from(bytes(text))), entry.file).toBe(true);
        }
    });

    it.each(parityCases.map((parity) => [parity.name, parity] as const))("%s", async (_, parity) => {
        const reading = await readPdfSignatures(new Uint8Array(readFileSync(join(folder, `${parity.name}.pdf`))));
        const verdict = !reading.readable ? "unreadable" : reading.signedToTheEnd ? "signed" : "changed";
        expect(verdict, parity.description).toBe(parity.client);
    });
});
