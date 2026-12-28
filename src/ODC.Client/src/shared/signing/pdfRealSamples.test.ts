import { existsSync, readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { readsAlike } from "@/shared/pdf/pdfAgreement";
import { agreesWithLibrary, readPdfSignatures } from "./pdfSignatures";

/**
 * The real PAdES signatures of the IIT library (review R6-N02): the samples `docs/signing-samples.md` describes, made
 * with a qualified key into `tests/Modules/ODC.Modules.Documents.UnitTests/Fixtures/signed` (git ignores them; the build server
 * unpacks them from `Fixtures/signing-samples.enc` with `node tools/SigningSamples/archive.mjs unpack`). The browser's
 * reading must take every one as the server does: readable, signed to its end but its long-term data, the signatures
 * and document time-stamps the name says — never «Будову PDF не вдалося перевірити» (`structureUnchecked`). Nor may the
 * viewer warn that other programs show such a file differently (`readsAlike`, review R6-D03: the library copies the root
 * of the page tree).
 *
 * Without the folder the tests are skipped, unless `ODC_SIGNING_SAMPLES` names the kind `signed` (as for the server's
 * `SignatureSampleTests`, `Required.SkipWithoutSigningSamples`): then a missing sample fails.
 */

/** The folder of the samples (the tests run in the client's folder). */
const folder = join(process.cwd(), "..", "..", "tests", "Modules", "ODC.Modules.Documents.UnitTests", "Fixtures", "signed");

/** Whether the samples must be there: the build server unpacked them. */
const required = (process.env.ODC_SIGNING_SAMPLES ?? "")
    .split(",")
    .map((kind) => kind.trim())
    .includes("signed");

/** The PAdES samples (`PAdES_-_<level>[_ГОСТ][+ДСТУ|+ГОСТ].pdf`). */
const samples = existsSync(folder) ? readdirSync(folder).filter((name) => /^PAdES_.*\.pdf$/i.test(name)) : [];

describe.skipIf(samples.length === 0 && !required)("the real PAdES signatures of the IIT library (R6-N02)", () => {
    it("are all there", () => {
        for (const level of ["PAdES-B-B", "PAdES-B-T", "PAdES-B-LT", "PAdES-B-LTA"]) {
            const pattern = new RegExp(`_${level}(_|\\+|\\.pdf$)`, "i");
            expect(
                samples.filter((name) => pattern.test(name)),
                `samples of ${level} in ${folder}`,
            ).not.toHaveLength(0);
        }
    });

    it.each(samples.map((name) => [name] as const))("%s is read as the server reads it", async (name) => {
        const pdf = new Uint8Array(readFileSync(join(folder, name)));
        const reading = await readPdfSignatures(pdf);
        const signers = /\+(ДСТУ|ГОСТ)\.pdf$/i.test(name) ? 2 : 1;

        expect(reading.readable, "readable: no «Будову PDF не вдалося перевірити»").toBe(true);
        expect(reading.signedToTheEnd, "signed to its end but its long-term data").toBe(true);
        expect(await readsAlike(pdf), "no warning in the viewer").toBe(true);
        expect(reading.signatures, "the signers").toBe(signers);
        expect(agreesWithLibrary(reading, signers), "the library's count without the time-stamps").toBe(true);
        expect(agreesWithLibrary(reading, signers + reading.timeStamps), "the library's count with them").toBe(true);
        if (name.includes("PAdES-B-LTA")) {
            expect(reading.timeStamps, "a document time-stamp of every B-LTA signer").toBeGreaterThan(0);
        }
    });
});
