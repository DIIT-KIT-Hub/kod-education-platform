import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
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
