import { describe, expect, it } from "vitest";
import { defaultPalettes, paletteProblems } from "@/shared/lib/palette";
import { palettePresets } from "./palettes";

describe("palettePresets", () => {
    it("begin with the cabinet's own colours and are all readable", () => {
        expect(palettePresets[0]?.palettes).toBe(defaultPalettes);
        expect(new Set(palettePresets.map((preset) => preset.id)).size).toBe(palettePresets.length);
        for (const { id, palettes } of palettePresets) {
            expect(paletteProblems(palettes.light), id).toEqual({});
            expect(paletteProblems(palettes.dark), id).toEqual({});
        }
    });
});
