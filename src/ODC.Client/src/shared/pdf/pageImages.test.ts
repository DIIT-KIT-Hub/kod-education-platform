import { describe, expect, it } from "vitest";
import { bytes, flate, PdfBuilder } from "@/test/pdf";
import { readPagePixels } from "./pageImages";

/** The most pixels of one image in these tests. */
const maxImage = 1000;

/**
 * Writes a stream.
 * @param number Its object number.
 * @param entries The entries of its dictionary beside the length.
 * @param data Its data.
 * @returns The object.
 */
function stream(number: number, entries: string, data = "x"): string {
    return `${number} 0 obj\n<< ${entries} /Length ${data.length} >>\nstream\n${data}\nendstream\nendobj\n`;
}

/**
 * Writes an image.
 * @param number Its object number.
 * @param width Its width.
 * @param height Its height.
 * @param more More entries.
 * @returns The object.
 */
function image(number: number, width: number, height: number, more = ""): string {
    return stream(number, `/Type /XObject /Subtype /Image /Width ${width} /Height ${height}${more}`);
}

/** The beginning of a JPEG of 300 by 200 pixels, after some junk. */
const jpeg = "\u0001\u00ff\u00d8\u00ff\u00e0\u0000\u0004ab\u00ff\u00c0\u0000\u000b\u0008\u0000\u00c8\u0001\u002c\u0001\u0001\u0011\u0000";

/** The main header of a JPEG 2000 of 300 by 200 pixels in its box. */
const jpeg2000 =
    "\0\0\0\u000cjP  \u00ff\u004f\u00ff\u0051\0\u0029\0\0" +
    "\0\0\u0001\u0036" +
    "\0\0\0\u00d2" +
    "\0\0\0\u000a" +
    "\0\0\0\u000a" +
    "\0".repeat(20);

/**
 * Writes data as hexadecimal digits.
 * @param data The data, a letter a byte.
 * @returns The text.
 */
function hexOf(data: string): string {
    return Array.from(data, (letter) => letter.charCodeAt(0).toString(16).padStart(2, "0")).join("");
}

/**
 * Writes data in base 85.
 * @param data The data, a letter a byte.
 * @returns The text.
 */
function ascii85Of(data: string): string {
    let text = "";
    for (let at = 0; at < data.length; at += 4) {
        const part = data.slice(at, at + 4);
        let value = Array.from(part.padEnd(4, "\0"), (letter) => letter.charCodeAt(0)).reduce((sum, byte) => sum * 256 + byte, 0);
        const digits: string[] = [];
        for (let index = 0; index < 5; index++) {
            digits.unshift(String.fromCharCode(33 + (value % 85)));
            value = Math.floor(value / 85);
        }

        text += digits.slice(0, part.length + 1).join("");
    }

    return text;
}

/**
 * Counts the pixels of the only page of a file.
 * @param commands The commands of the page.
 * @param entries The entries of the page.
 * @param objects More objects, numbered from 10.
 * @returns The pixels.
 */
async function pixelsOf(commands: string, entries: string, objects: string): Promise<number> {
    const pdf = new PdfBuilder(commands, "", entries).update(objects).bytes;
    return (await readPagePixels(pdf, maxImage))(1);
}

describe("readPagePixels (R6-E04)", () => {
    it.each<[string, number, string, string, string]>([
        ["nothing of a page without images", 0, "BT (order) Tj ET", "", ""],
        [
            "each image once, however often it is drawn",
            100 + 400,
            "/A Do /B Do /A Do",
            " /Resources << /XObject << /A 10 0 R /B 11 0 R /C 10 0 R >> >>",
            image(10, 10, 10) + image(11, 20, 20),
        ],
        [
            "no image the page only names among its resources",
            100,
            "/A Do",
            " /Resources << /XObject << /A 10 0 R /B 11 0 R >> >>",
            image(10, 10, 10) + image(11, 20, 20),
        ],
        ["a name written with a code", 100, "/#41 Do", " /Resources << /XObject << /A 10 0 R >> >>", image(10, 10, 10)],
        ["no image that is refused by itself", 0, "/A Do", " /Resources << /XObject << /A 10 0 R >> >>", image(10, 100, 100)],
        [
            "the mask of an image",
            100 + 25,
            "/A Do",
            " /Resources << /XObject << /A 10 0 R >> >>",
            image(10, 10, 10, " /SMask 11 0 R") + image(11, 5, 5),
        ],
        [
            "what a form draws, with resources of its own and with those of the page",
            100 + 400,
            "/F Do",
            " /Resources << /XObject << /F 12 0 R /G 13 0 R /B 11 0 R >> >>",
            image(10, 10, 10) +
                image(11, 20, 20) +
                stream(12, "/Subtype /Form /Resources << /XObject << /A 10 0 R /G 13 0 R /F 12 0 R >> >>", "/A Do /G Do /F Do") +
                stream(13, "/Subtype /Form /Resources << /XObject << /B 11 0 R >> >>", "/B Do"),
        ],
        [
            "a pattern, a mask of the state and a letter that is a picture",
            100 + 400 + 25,
            "/P scn /S gs /T 12 Tf",
            " /Resources << /Pattern << /P 12 0 R >> /ExtGState << /S << /SMask << /S /Alpha /G 13 0 R >> >> >> " +
                "/Font << /T << /Type /Font /Subtype /Type3 /CharProcs << /a 14 0 R >> /Resources << /XObject << /I 15 0 R >> >> >> >> >>",
            image(10, 10, 10) +
                image(11, 20, 20) +
                stream(12, "/PatternType 1 /Resources << /XObject << /I 10 0 R >> >>", "/I Do") +
                stream(13, "/Subtype /Form /Resources << /XObject << /I 11 0 R >> >>", "/I Do") +
                stream(14, "", "/I Do") +
                image(15, 5, 5),
        ],
        [
            "the look of an annotation, one and by its states",
            100 + 400,
            "BT ET",
            " /Annots [<< /AP << /N 12 0 R >> >> << /AP << /N << /On 11 0 R >> >> >>]",
            image(10, 10, 10) + image(11, 20, 20) + stream(12, "/Subtype /Form /Resources << /XObject << /I 10 0 R >> >>", "/I Do"),
        ],
        [
            "images written among the commands",
            100 + 400,
            "BI /W 10 /H 10 /BPC 1 ID x EI BI /Height 20 /Width 20 ID x EI BI /W 100 /H 100 ID x EI",
            "",
            "",
        ],
    ])("counts %s", async (_, expected, commands, entries, objects) => {
        expect(await pixelsOf(commands, entries, objects)).toBe(expected);
    });

    it("takes the streams of a page as one, and everything the page may use when they cannot be read", async () => {
        const resources = " /Resources << /XObject << /AB 10 0 R /C 11 0 R >> >>";
        const images = image(10, 10, 10) + image(11, 20, 20);
        const page = (contents: string) =>
            `3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842]${resources} /Contents ${contents} >>\nendobj\n`;

        // The name of the image is cut in two, and pdf.js reads it whole.
        const parts = stream(12, "/Filter /FlateDecode", flate("/A")) + stream(13, "", "B Do");
        expect(await pixelsOf("BT ET", "", images + parts + page("[12 0 R 13 0 R]"))).toBe(100);
        expect(await pixelsOf("BT ET", "", images + stream(12, "/Filter /LZWDecode") + page("12 0 R"))).toBe(500);
    });

    it("tells the pages apart, takes the resources of the node above and counts a page named twice each time", async () => {
        const pdf = new PdfBuilder("").revise(
            "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n" +
                "2 0 obj\n<< /Type /Pages /Kids [3 0 R 6 0 R 3 0 R] /Count 3 /Resources << /XObject << /A 10 0 R >> >> >>\nendobj\n" +
                "3 0 obj\n<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>\nendobj\n" +
                "5 0 obj\n<< /Producer (Word) >>\nendobj\n" +
                "6 0 obj\n<< /Type /Page /Parent 2 0 R /Resources << >> /Contents 4 0 R >>\nendobj\n" +
                stream(4, "", "/A Do") +
                image(10, 10, 10),
        ).bytes;

        const pixels = await readPagePixels(pdf, maxImage);

        expect([await pixels(1), await pixels(2), await pixels(3), await pixels(4)]).toEqual([100, 0, 100, 0]);
    });

    it("counts nothing in a file the strict reader does not read, nor in one whose tree comes back to itself", async () => {
        const tree = "2 0 obj\n<< /Type /Pages /Kids [2 0 R] /Count 1 >>\nendobj\n";
        expect(await (await readPagePixels(bytes("no PDF"), maxImage))(1)).toBe(0);
        expect(await (await readPagePixels(new PdfBuilder().update(tree).bytes, maxImage))(1)).toBe(0);
    });

    it.each(["/SMask", "/Mask"])("counts a %s larger than the limit of one image: pdf.js decodes it (R3-F01)", async (key) => {
        expect(
            await pixelsOf(
                "/A Do",
                " /Resources << /XObject << /A 10 0 R >> >>",
                image(10, 10, 10, ` ${key} 11 0 R`) + image(11, 50, 50, " /ImageMask true"),
            ),
        ).toBe(100 + 2500);
    });

    it.each<[string, string, string]>([
        ["a JPEG", "/DCTDecode", jpeg],
        ["a JPEG in hexadecimal digits", "[/ASCIIHexDecode /DCTDecode]", `${hexOf(jpeg)}>`],
        ["a JPEG in base 85", "[/ASCII85Decode /DCTDecode]", `${ascii85Of(jpeg)}~>`],
        ["a packed JPEG", "[/FlateDecode /DCTDecode]", flate(jpeg)],
        ["a JPEG 2000", "/JPXDecode", jpeg2000],
    ])("counts %s with the size its own data has (R3-F01)", async (_, filter, data) => {
        const picture = stream(10, `/Type /XObject /Subtype /Image /Width 10 /Height 10 /Filter ${filter}`, data);
        expect(await pixelsOf("/A Do", " /Resources << /XObject << /A 10 0 R >> >>", picture)).toBe(300 * 200);
    });

    it("counts a picture under filters nobody reads here as the largest one, and one among the commands by its data (R3-F01)", async () => {
        const picture = stream(10, "/Type /XObject /Subtype /Image /Width 10 /Height 10 /Filter [/LZWDecode /DCTDecode]", "x");
        expect(await pixelsOf("/A Do", " /Resources << /XObject << /A 10 0 R >> >>", picture)).toBe(maxImage);
        expect(await pixelsOf(`BI /W 10 /H 10 /F /DCT ID ${jpeg} EI`, "", "")).toBe(300 * 200);
    });

    it("counts a JPEG by its data also when a zero byte stands in front of it (R16-03)", async () => {
        const picture = stream(10, "/Type /XObject /Subtype /Image /Width 10 /Height 10 /Filter /DCTDecode", `\u0000${jpeg}`);
        expect.soft(await pixelsOf("/A Do", " /Resources << /XObject << /A 10 0 R >> >>", picture)).toBe(300 * 200);
        expect.soft(await pixelsOf(`BI /W 10 /H 10 /F /DCT ID \u0000${jpeg} EI`, "", "")).toBe(300 * 200);
    });
});
