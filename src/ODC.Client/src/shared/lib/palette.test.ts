import { describe, expect, it } from "vitest";
import { contrast, defaultPalettes, isColor, mix, paletteProblems, samePalette, tokensOf, type Palette } from "./palette";

/**
 * Palettes people may choose, the awkward ones among them: an accent in the middle of the scale, a dark palette for the
 * light theme, the least contrast allowed.
 */
const palettes: readonly Palette[] = [
    defaultPalettes.light,
    defaultPalettes.dark,
    { accent: "#1f6feb", background: "#eef3fb", surface: "#ffffff", text: "#10203a" },
    { accent: "#777777", background: "#ffffff", surface: "#ffffff", text: "#767676" },
    { accent: "#ff9a6b", background: "#170d08", surface: "#251710", text: "#fdeee6" },
    { accent: "#ffff00", background: "#00004d", surface: "#101060", text: "#ffffff" },
    { accent: "#c8231c", background: "#ffd9d6", surface: "#ffe9e7", text: "#3a0a08" },
];

describe("isColor", () => {
    it("takes only #rrggbb", () => {
        expect(isColor("#1F6feb")).toBe(true);
        for (const value of ["", "#fff", "1f6feb", "#1f6fe", "#1f6febaa", "#1f6feg", "red", "#1f6feb\n"]) {
            expect(isColor(value)).toBe(false);
        }
    });
});

describe("mix and contrast", () => {
    it("mixes the channels and measures like WCAG", () => {
        expect(mix("#000000", "#ffffff", 0)).toBe("#000000");
        expect(mix("#000000", "#ffffff", 1)).toBe("#ffffff");
        expect(mix("#102030", "#304050", 0.5)).toBe("#203040");
        expect(contrast("#000000", "#ffffff")).toBeCloseTo(21, 5);
        expect(contrast("#ffffff", "#767676")).toBeCloseTo(4.54, 2);
        expect(contrast("#123456", "#123456")).toBe(1);
    });
});

describe("paletteProblems", () => {
    it("accepts what can be read and seen", () => {
        for (const palette of palettes) {
            expect(paletteProblems(palette)).toEqual({});
        }
    });

    it("names the colours that are none before judging how they look", () => {
        expect(paletteProblems({ accent: "red", background: "#ffffff", surface: "#fff", text: "#ffffff" })).toEqual({
            accent: "format",
            surface: "format",
        });
    });

    it("refuses a text or an accent lost on the page or on the cards", () => {
        expect(paletteProblems({ accent: "#000000", background: "#ffffff", surface: "#000000", text: "#777777" })).toEqual({
            accent: "accent",
            text: "text",
        });
        expect(paletteProblems({ ...defaultPalettes.light, accent: "#eeeeee" })).toEqual({ accent: "accent" });
        expect(paletteProblems({ ...defaultPalettes.dark, text: "#333333" })).toEqual({ text: "text" });
    });
});

describe("samePalette", () => {
    it("compares the colours whatever their case", () => {
        const palette = { ...defaultPalettes.light, accent: "#abcdef" };
        expect(samePalette(palette, { ...palette, accent: "#ABCDEF" })).toBe(true);
        expect(samePalette(palette, defaultPalettes.light)).toBe(false);
    });
});

describe("tokensOf", () => {
    it.each(palettes)("keeps every text and control of %o readable", (palette) => {
        const tokens = tokensOf(palette);
        const of = (name: string) => tokens[`--ds-color-${name}`] ?? "";
        const surfaces = ["bg", "surface", "surface-2", "surface-3"];
        for (const text of ["text", "text-muted", "text-subtle", "danger", "success", "warning"]) {
            for (const surface of surfaces) {
                expect(contrast(of(text), of(surface)), `${text} on ${surface}`).toBeGreaterThanOrEqual(4.5);
            }
        }

        for (const tone of ["danger", "success", "warning"]) {
            expect(contrast(of(tone), of(`${tone}-surface`)), tone).toBeGreaterThanOrEqual(4.5);
            expect(contrast(of("text"), of(`${tone}-surface`)), tone).toBeGreaterThanOrEqual(4.5);
            expect(contrast(of(`${tone}-on-inverse`), of("inverse")), tone).toBeGreaterThanOrEqual(3);
        }

        expect(contrast(of("text"), of("selected")), "the chosen tab").toBeGreaterThanOrEqual(4.5);
        expect(contrast(of("on-primary"), of("primary"))).toBeGreaterThanOrEqual(4.5);
        expect(contrast(of("on-primary"), of("primary-hover"))).toBeGreaterThanOrEqual(4.5);
        expect(contrast(of("on-inverse"), of("inverse"))).toBeGreaterThanOrEqual(4.5);
        expect(contrast(of("on-danger"), of("danger"))).toBeGreaterThanOrEqual(4.5);
        expect(contrast(of("border-field"), of("surface"))).toBeGreaterThanOrEqual(3);
        expect(contrast(of("focus"), of("bg"))).toBeGreaterThanOrEqual(3);
    });

    it("gives only colours, and the scheme of the browser's own controls by the surface", () => {
        for (const palette of palettes) {
            const { "color-scheme": scheme, ...colors } = tokensOf(palette);
            expect(scheme).toBe(contrast(palette.surface, "#ffffff") > contrast(palette.surface, "#000000") ? "dark" : "light");
            expect(Object.values(colors).every(isColor)).toBe(true);
        }
    });
});
