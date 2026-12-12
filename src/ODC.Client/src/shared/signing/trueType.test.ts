import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { cmap, format12, format4, names, trueTypeFont } from "@/test/trueTypeFont";
import { TrueTypeError, TrueTypeFont } from "./trueType";

/** The folder of the protocol's fonts (the tests run in src/ODC.Client). */
const fontFolder = join(process.cwd(), "src", "shared", "signing", "fonts");

/**
 * Reads a font file of the protocol.
 * @param name The file name.
 * @returns Its bytes, in a buffer of their own.
 */
function fontFile(name: string): ArrayBuffer {
    return new Uint8Array(readFileSync(join(fontFolder, name))).buffer;
}

describe("TrueTypeFont", () => {
    const regular = TrueTypeFont.parse(fontFile("Manrope-Regular.ttf"));
    const bold = TrueTypeFont.parse(fontFile("Manrope-Bold.ttf"));

    it("reads the metrics and the names of Manrope", () => {
        expect(regular.unitsPerEm).toBe(2000);
        expect(regular.glyphCount).toBeGreaterThan(500);
        expect(regular.ascent).toBeGreaterThan(0);
        expect(regular.descent).toBeLessThan(0);
        expect(regular.capHeight).toBeGreaterThan(0);
        expect(regular.capHeight).toBeLessThan(regular.ascent);
        expect(regular.bbox[0]).toBeLessThan(regular.bbox[2]);
        expect(regular.bbox[1]).toBeLessThan(regular.bbox[3]);
        expect(regular.italicAngle).toBe(0);
        expect(regular.fixedPitch).toBe(false);
        expect(regular.weight).toBe(400);
        expect(bold.weight).toBe(700);
        expect(regular.postScriptName).toMatch(/^Manrope-?Regular$/);
        expect(bold.postScriptName).toMatch(/^Manrope-?Bold$/);
        expect(regular.postScriptName).toMatch(/^[\x21-\x7e]+$/);
    });

    it("finds the glyphs of Ukrainian and Latin letters, digits and signs", () => {
        for (const character of ["А", "і", "ї", "є", "ґ", "Ґ", "A", "1", "№", " ", "«", "»", "—"]) {
            const glyph = regular.glyphOf(character.codePointAt(0) ?? 0);
            expect(glyph, character).toBeGreaterThan(0);
            expect(glyph, character).toBeLessThan(regular.glyphCount);
            expect(bold.glyphOf(character.codePointAt(0) ?? 0), character).toBeGreaterThan(0);
        }

        expect(regular.glyphOf("А".codePointAt(0) ?? 0)).not.toBe(regular.glyphOf("A".codePointAt(0) ?? 0));
    });

    it("answers .notdef for what the font lacks", () => {
        expect(regular.glyphOf(0x4e2d)).toBe(0); // a CJK ideograph
        expect(regular.glyphOf(0x1f600)).toBe(0); // an emoji beyond the BMP
        expect(regular.glyphOf(0x10ffff)).toBe(0);
    });

    it("measures advances and the width of a text", () => {
        const glyph = regular.glyphOf("Ж".codePointAt(0) ?? 0);
        expect(regular.advanceOf(glyph)).toBeGreaterThan(0);
        expect(regular.advanceOf(regular.glyphOf(0x20))).toBeGreaterThan(0);
        expect(regular.widthOf("", 10)).toBe(0);

        const word = regular.widthOf("Підпис", 10);
        expect(word).toBeGreaterThan(0);
        expect(regular.widthOf("Підпис", 20)).toBeCloseTo(word * 2, 10);
        expect(regular.widthOf("ПідписПідпис", 10)).toBeCloseTo(word * 2, 10);
        expect(bold.widthOf("Підпис", 10)).toBeGreaterThan(word);
        expect(regular.widthOf("i", 10)).toBeLessThan(regular.widthOf("W", 10));
    });

    it("keeps a copy of the file, whatever the caller does with its buffer", () => {
        const data = new Uint8Array(readFileSync(join(fontFolder, "Manrope-Regular.ttf")));
        const font = TrueTypeFont.parse(data);
        data.fill(0);
        expect(font.bytes.length).toBe(data.length);
        expect(font.bytes.byteOffset).toBe(0);
        expect(font.bytes.buffer.byteLength).toBe(data.length);
        expect(font.bytes[0]).toBe(0);
        expect(font.bytes[1]).toBe(1);
    });

    it("refuses what is no TrueType font", () => {
        expect(() => TrueTypeFont.parse(new ArrayBuffer(0))).toThrow(TrueTypeError);
        expect(() => TrueTypeFont.parse(new TextEncoder().encode("%PDF-1.7 not a font"))).toThrow(/no TrueType font/);
        expect(() => TrueTypeFont.parse(new Uint8Array([0x4f, 0x54, 0x54, 0x4f, 0, 0]))).toThrow(/CFF/);
    });

    it("refuses a font cut short or whose tables leave the file", () => {
        const whole = new Uint8Array(fontFile("Manrope-Regular.ttf"));
        expect(() => TrueTypeFont.parse(whole.slice(0, 100))).toThrow(TrueTypeError);
        expect(() => TrueTypeFont.parse(whole.slice(0, whole.length / 2))).toThrow(/malformed/);

        // The table directory naming more tables than the file holds.
        const tooMany = whole.slice();
        new DataView(tooMany.buffer).setUint16(4, 0xffff);
        expect(() => TrueTypeFont.parse(tooMany)).toThrow(TrueTypeError);

        // The first table placed beyond the end of the file.
        const outside = whole.slice();
        new DataView(outside.buffer).setUint32(12 + 8, whole.length);
        expect(() => TrueTypeFont.parse(outside)).toThrow(/outside the file/);
    });

    it("refuses a font without a required table", () => {
        const whole = new Uint8Array(fontFile("Manrope-Regular.ttf"));
        const view = new DataView(whole.buffer);
        const count = view.getUint16(4);
        for (let i = 0; i < count; i++) {
            const at = 12 + 16 * i;
            if (String.fromCharCode(...whole.slice(at, at + 4)) === "cmap") {
                whole.set([0x78, 0x78, 0x78, 0x78], at); // renamed to 'xxxx'
            }
        }

        expect(() => TrueTypeFont.parse(whole)).toThrow(/'cmap' is missing/);
    });
});

describe("TrueTypeFont of a written font", () => {
    it("reads the metrics and takes the defaults of the optional tables it lacks", () => {
        const font = TrueTypeFont.parse(trueTypeFont({ unitsPerEm: 1000, ascent: 810, descent: -190, bbox: [-60, -240, 980, 910] }));
        expect(font.unitsPerEm).toBe(1000);
        expect(font.ascent).toBe(810);
        expect(font.descent).toBe(-190);
        expect(font.bbox).toEqual([-60, -240, 980, 910]);
        expect(font.glyphCount).toBe(4);
        // No OS/2: a regular weight, and capitals as tall as the ascender.
        expect(font.weight).toBe(400);
        expect(font.capHeight).toBe(810);
        // No post: upright and proportional.
        expect(font.italicAngle).toBe(0);
        expect(font.fixedPitch).toBe(false);
        // No name: a plain name of its own.
        expect(font.postScriptName).toBe("TrueTypeFont");
    });

    it("reads Apple's 'true' fonts like TrueType ones", () => {
        expect(TrueTypeFont.parse(trueTypeFont({ version: 0x74727565 })).glyphOf(0x41)).toBe(1);
    });

    it("reads the weight and cap height of OS/2, and the slant and pitch of post", () => {
        const modern = TrueTypeFont.parse(
            trueTypeFont({ os2: { version: 4, weight: 700, capHeight: 690 }, post: { italicAngle: -12.5, fixedPitch: true } }),
        );
        expect(modern.weight).toBe(700);
        expect(modern.capHeight).toBe(690);
        expect(modern.italicAngle).toBe(-12.5);
        expect(modern.fixedPitch).toBe(true);

        // OS/2 before version 2 has no cap height: the ascender stands in.
        const old = TrueTypeFont.parse(
            trueTypeFont({ ascent: 777, os2: { version: 1, weight: 300 }, post: { italicAngle: 0, fixedPitch: false } }),
        );
        expect(old.weight).toBe(300);
        expect(old.capHeight).toBe(777);
        expect(old.italicAngle).toBe(0);
        expect(old.fixedPitch).toBe(false);
    });

    it("gives the glyphs after the last horizontal metric its advance, and .notdef's to an unknown glyph", () => {
        const font = TrueTypeFont.parse(trueTypeFont({ advances: [250, 610], glyphCount: 5 }));
        expect([0, 1, 2, 3, 4].map((glyph) => font.advanceOf(glyph))).toEqual([250, 610, 610, 610, 610]);
        expect(font.advanceOf(99)).toBe(250);
        expect(font.advanceOf(-1)).toBe(250);
        // A, B and C are glyphs 1, 2 and 3; D is not mapped (.notdef).
        expect(font.widthOf("ABD", 10)).toBeCloseTo(((610 + 610 + 250) * 10) / 1000, 10);
    });

    describe("its PostScript name", () => {
        /**
         * The PostScript name of a font with a name table.
         * @param records The records of the name table.
         * @returns The name the reader takes.
         */
        const nameOf = (records: Parameters<typeof names>[0]) => TrueTypeFont.parse(trueTypeFont({ name: names(records) })).postScriptName;

        it("prefers the Windows record, then the Unicode one, then the Macintosh one, whatever their order", () => {
            const mac = { platform: 1, id: 6, text: "Mac-Name" };
            const unicode = { platform: 0, id: 6, text: "Unicode-Name" };
            const windows = { platform: 3, id: 6, text: "Windows-Name" };
            expect(nameOf([mac, unicode, windows])).toBe("Windows-Name");
            expect(nameOf([windows, unicode, mac])).toBe("Windows-Name");
            expect(nameOf([mac, unicode])).toBe("Unicode-Name");
            expect(nameOf([unicode, mac])).toBe("Unicode-Name");
            expect(nameOf([mac])).toBe("Mac-Name");
        });

        it("reads only the PostScript name, not the other names", () => {
            expect(
                nameOf([
                    { platform: 3, id: 1, text: "Family" },
                    { platform: 3, id: 4, text: "Full Name" },
                    { platform: 1, id: 6, text: "Post-Script" },
                ]),
            ).toBe("Post-Script");
            expect(nameOf([{ platform: 3, id: 1, text: "Family" }])).toBe("TrueTypeFont");
        });

        it("keeps only what a plain PDF name may hold, at most 127 characters", () => {
            expect(nameOf([{ platform: 3, id: 6, text: "My Font (Bold)/[x]{y}<z>%#1" }])).toBe("MyFontBoldxyz1");
            expect(nameOf([{ platform: 3, id: 6, text: "Шрифт-Regular" }])).toBe("-Regular");
            expect(nameOf([{ platform: 3, id: 6, text: "() <>" }])).toBe("TrueTypeFont");
            expect(nameOf([{ platform: 3, id: 6, text: "N".repeat(200) }])).toBe("N".repeat(127));
        });

        it("refuses a Macintosh record that leaves the table", () => {
            const table = names([{ platform: 1, id: 6, text: "Name" }]);
            new DataView(table.buffer).setUint16(6 + 8, 0x7fff); // its length
            expect(() => TrueTypeFont.parse(trueTypeFont({ name: table }))).toThrow(/leaves the table 'name'/);
        });
    });

    describe("its character map", () => {
        /**
         * A font with a character map.
         * @param encodings The subtables.
         * @param glyphCount The number of glyphs.
         * @returns The font.
         */
        const withMap = (encodings: Parameters<typeof cmap>[0], glyphCount = 10) =>
            TrueTypeFont.parse(trueTypeFont({ cmap: cmap(encodings), advances: Array.from({ length: glyphCount }, () => 500) }));

        it("maps format 4 segments by their delta and by their glyph array", () => {
            const font = withMap([
                {
                    platform: 3,
                    encoding: 1,
                    subtable: format4([
                        { start: 0x41, end: 0x43, delta: 1 - 0x41 },
                        { start: 0x410, end: 0x412, delta: 2, glyphs: [5, 0, 6] },
                        { start: 0x2116, end: 0x2116, delta: 9 - 0x2116 },
                        { start: 0xfff0, end: 0xfff0, delta: 0x20 }, // past the last glyph
                    ]),
                },
            ]);
            expect([0x41, 0x42, 0x43].map((code) => font.glyphOf(code))).toEqual([1, 2, 3]);
            // Through the glyph array, plus the delta; a 0 in the array stays .notdef.
            expect([0x410, 0x411, 0x412].map((code) => font.glyphOf(code))).toEqual([7, 0, 8]);
            expect(font.glyphOf(0x2116)).toBe(9);
            // Codes between, before and after the segments, beyond the BMP, and a glyph the font does not have.
            expect([0x20, 0x44, 0x40f, 0x413, 0x3000, 0xffef, 0x1f600, 0xfff0].map((code) => font.glyphOf(code))).toEqual([
                0, 0, 0, 0, 0, 0, 0, 0,
            ]);
        });

        it("maps a delta that wraps around 65536", () => {
            const font = withMap([{ platform: 3, encoding: 1, subtable: format4([{ start: 0xff00, end: 0xff01, delta: 0x100 + 3 }]) }]);
            expect(font.glyphOf(0xff00)).toBe(3);
            expect(font.glyphOf(0xff01)).toBe(4);
        });

        it("prefers a format 12 map of all of Unicode to a format 4 one", () => {
            const bmp = { platform: 3, encoding: 1, subtable: format4([{ start: 0x41, end: 0x41, delta: 1 - 0x41 }]) };
            const full = {
                platform: 3,
                encoding: 10,
                subtable: format12([
                    { start: 0x41, end: 0x42, glyph: 4 },
                    { start: 0x430, end: 0x431, glyph: 6 },
                    { start: 0x1f600, end: 0x1f600, glyph: 8 },
                    { start: 0x1f601, end: 0x1f601, glyph: 40 }, // past the last glyph
                ]),
            };
            for (const font of [withMap([bmp, full]), withMap([full, bmp])]) {
                expect(font.glyphOf(0x41)).toBe(4);
                expect(font.glyphOf(0x42)).toBe(5);
                expect(font.glyphOf(0x431)).toBe(7);
                expect(font.glyphOf(0x1f600)).toBe(8);
                expect([0x20, 0x43, 0x42f, 0x432, 0x1f5ff, 0x1f601, 0x10ffff].map((code) => font.glyphOf(code))).toEqual([
                    0, 0, 0, 0, 0, 0, 0,
                ]);
            }
        });

        it("takes the first format 12 map of Unicode and the Unicode platform's too", () => {
            const first = { platform: 0, encoding: 4, subtable: format12([{ start: 0x41, end: 0x41, glyph: 2 }]) };
            const second = { platform: 3, encoding: 10, subtable: format12([{ start: 0x41, end: 0x41, glyph: 3 }]) };
            expect(withMap([first, second]).glyphOf(0x41)).toBe(2);
        });

        it("prefers the Windows format 4 map to the Unicode platform's, and skips the other platforms", () => {
            const unicode = { platform: 0, encoding: 3, subtable: format4([{ start: 0x41, end: 0x41, delta: 1 - 0x41 }]) };
            const windows = { platform: 3, encoding: 1, subtable: format4([{ start: 0x41, end: 0x41, delta: 2 - 0x41 }]) };
            const mac = { platform: 1, encoding: 0, subtable: format4([{ start: 0x41, end: 0x41, delta: 3 - 0x41 }]) };
            const symbol = { platform: 3, encoding: 0, subtable: format4([{ start: 0x41, end: 0x41, delta: 4 - 0x41 }]) };
            expect(withMap([unicode, windows]).glyphOf(0x41)).toBe(2);
            expect(withMap([windows, unicode]).glyphOf(0x41)).toBe(2);
            expect(withMap([mac, symbol, unicode]).glyphOf(0x41)).toBe(1);
            // A format of no use (6: a trimmed table) is passed over too.
            const trimmed = { platform: 3, encoding: 1, subtable: new Uint8Array([0, 6, 0, 10, 0, 0, 0, 0x41, 0, 0]) };
            expect(withMap([trimmed, unicode]).glyphOf(0x41)).toBe(1);
        });

        it("refuses a font without a Unicode map of format 4 or 12", () => {
            const mac = { platform: 1, encoding: 0, subtable: format4([{ start: 0x41, end: 0x41, delta: 1 - 0x41 }]) };
            expect(() => withMap([mac])).toThrow(/no Unicode character map/);
            expect(() => withMap([])).toThrow(/no Unicode character map/);
        });

        it("refuses broken format 4 maps", () => {
            const segments = [{ start: 0x41, end: 0x43, delta: 1 - 0x41 }];
            expect(() => withMap([{ platform: 3, encoding: 1, subtable: format4(segments, 3) }])).toThrow(/odd segment count/);
            expect(() => withMap([{ platform: 3, encoding: 1, subtable: format4(segments, 0) }])).toThrow(/odd segment count/);
            expect(() => withMap([{ platform: 3, encoding: 1, subtable: format4([{ start: 0x43, end: 0x41 }]) }])).toThrow(
                /ends before it starts/,
            );
            // A segment count beyond the table: its arrays leave it.
            expect(() => withMap([{ platform: 3, encoding: 1, subtable: format4(segments, 0x200) }])).toThrow(/leaves the cmap subtable/);
        });

        it("refuses a glyph array entry that leaves the table when its code is looked up", () => {
            const subtable = format4([{ start: 0x41, end: 0x41, glyphs: [1] }]);
            // The segment's idRangeOffset points far past the end.
            const view = new DataView(subtable.buffer);
            const count = view.getUint16(6) / 2;
            view.setUint16(14 + 2 * count + 2 + 4 * count, 0x7ff0);
            const font = withMap([{ platform: 3, encoding: 1, subtable }]);
            expect(() => font.glyphOf(0x41)).toThrow(TrueTypeError);
        });

        it("refuses broken format 12 maps", () => {
            const groups = [{ start: 0x41, end: 0x42, glyph: 1 }];
            expect(() => withMap([{ platform: 3, encoding: 10, subtable: format12(groups, 2) }])).toThrow(/more groups than it holds/);
            expect(() => withMap([{ platform: 3, encoding: 10, subtable: format12([{ start: 0x42, end: 0x41, glyph: 1 }]) }])).toThrow(
                /ends before it starts/,
            );
        });

        it("refuses a map whose subtable lies outside the table", () => {
            const table = cmap([{ platform: 3, encoding: 1, subtable: format4([{ start: 0x41, end: 0x41, delta: 1 - 0x41 }]) }]);
            new DataView(table.buffer).setUint32(4 + 4, 0xfff0);
            expect(() => TrueTypeFont.parse(trueTypeFont({ cmap: table }))).toThrow(/the table 'cmap'/);
        });
    });

    it("refuses a font without outlines or with a broken head", () => {
        expect(() => TrueTypeFont.parse(trueTypeFont({ without: ["glyf"] }))).toThrow(/no 'glyf' outlines/);
        expect(() => TrueTypeFont.parse(trueTypeFont({ without: ["loca"] }))).toThrow(/no 'glyf' outlines/);
        expect(() => TrueTypeFont.parse(trueTypeFont({ without: ["head"] }))).toThrow(/'head' is missing/);
        expect(() => TrueTypeFont.parse(trueTypeFont({ magic: 0x12345678 }))).toThrow(/no magic number/);
        expect(() => TrueTypeFont.parse(trueTypeFont({ unitsPerEm: 15 }))).toThrow(/unitsPerEm 15 is out of range/);
        expect(() => TrueTypeFont.parse(trueTypeFont({ unitsPerEm: 16385 }))).toThrow(/unitsPerEm 16385 is out of range/);
        expect(TrueTypeFont.parse(trueTypeFont({ unitsPerEm: 16 })).unitsPerEm).toBe(16);
        expect(TrueTypeFont.parse(trueTypeFont({ unitsPerEm: 16384 })).unitsPerEm).toBe(16384);
    });

    it("refuses horizontal metrics that do not fit the glyphs", () => {
        expect(() => TrueTypeFont.parse(trueTypeFont({ glyphCount: 0 }))).toThrow(/do not fit 0 glyphs/);
        expect(() => TrueTypeFont.parse(trueTypeFont({ metricCount: 0 }))).toThrow(/0 horizontal metrics/);
        expect(() => TrueTypeFont.parse(trueTypeFont({ advances: [500, 500, 500], glyphCount: 2 }))).toThrow(
            /3 horizontal metrics do not fit 2/,
        );
        // More metrics claimed than the table holds.
        expect(() => TrueTypeFont.parse(trueTypeFont({ advances: [500, 500], metricCount: 2, glyphCount: 3 }))).not.toThrow();
        expect(() => TrueTypeFont.parse(trueTypeFont({ advances: [500, 500], metricCount: 3, glyphCount: 3 }))).toThrow(/the table 'hmtx'/);
    });

    it("refuses a font whose required tables are missing", () => {
        for (const tag of ["hhea", "maxp", "hmtx", "cmap"]) {
            expect(() => TrueTypeFont.parse(trueTypeFont({ without: [tag] })), tag).toThrow(`the table '${tag}' is missing`);
        }
    });

    it("refuses an OS/2 version 2 table too short for its cap height", () => {
        const font = trueTypeFont({ os2: { version: 2, weight: 400, capHeight: 700 } });
        const view = new DataView(font.buffer);
        for (let i = 0; i < view.getUint16(4); i++) {
            const at = 12 + 16 * i;
            if (String.fromCharCode(...font.slice(at, at + 4)) === "OS/2") {
                view.setUint32(at + 12, 78); // the length of a version 1 table
            }
        }

        expect(() => TrueTypeFont.parse(font)).toThrow(/the table 'OS\/2'/);
    });
});
