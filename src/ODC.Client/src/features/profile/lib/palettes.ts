import { msg } from "@lingui/core/macro";
import type { MessageDescriptor } from "@lingui/core";
import { defaultPalettes, type Palette } from "@/shared/lib/palette";
import type { Theme } from "@/shared/lib/theme";

/**
 * A ready set of colours.
 */
export interface PalettePreset {
    /** The key. */
    readonly id: string;
    /** The name. */
    readonly name: MessageDescriptor;
    /** The colours for each theme. */
    readonly palettes: Readonly<Record<Theme, Palette>>;
}

/**
 * Writes a palette in short.
 * @param accent The accent.
 * @param background The page.
 * @param surface The cards.
 * @param text The text.
 * @returns The palette.
 */
function palette(accent: string, background: string, surface: string, text: string): Palette {
    return { accent, background, surface, text };
}

/**
 * The ready sets of colours, the cabinet's own ones first.
 */
export const palettePresets: readonly PalettePreset[] = [
    { id: "default", name: msg`Стандартні`, palettes: defaultPalettes },
    {
        id: "ocean",
        name: msg`Океан`,
        palettes: {
            light: palette("#0b5cad", "#eaf2fb", "#ffffff", "#0b1f33"),
            dark: palette("#6cb2ff", "#08111d", "#101d2e", "#e8f1fb"),
        },
    },
    {
        id: "forest",
        name: msg`Ліс`,
        palettes: {
            light: palette("#1f6b3a", "#edf5ee", "#ffffff", "#12261a"),
            dark: palette("#6fcf8f", "#08130c", "#11201a", "#e7f3ea"),
        },
    },
    {
        id: "lavender",
        name: msg`Лаванда`,
        palettes: {
            light: palette("#6a3fb5", "#f3eefb", "#ffffff", "#21163a"),
            dark: palette("#b79cff", "#100b1c", "#1b142c", "#efe9fb"),
        },
    },
    {
        id: "sunset",
        name: msg`Захід сонця`,
        palettes: {
            light: palette("#b3401a", "#fdf1ea", "#ffffff", "#33180d"),
            dark: palette("#ff9a6b", "#170d08", "#251710", "#fdeee6"),
        },
    },
    {
        id: "sand",
        name: msg`Пісок`,
        palettes: {
            light: palette("#7a5a1e", "#f4eee1", "#fffdf8", "#2b2314"),
            dark: palette("#e0bd7a", "#14110a", "#211c12", "#f5eedf"),
        },
    },
];
