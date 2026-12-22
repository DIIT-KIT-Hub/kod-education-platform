import type { InterfaceColorsDto, PaletteDto } from "@/shared/api/schema";
import type { Theme } from "./theme";

/**
 * The four colours a person picks for a theme, each as `#rrggbb`. Every other shade of the interface is derived from them.
 */
export type Palette = PaletteDto;

/**
 * The palettes of both themes; a theme without one has the cabinet's own colours.
 */
export type InterfaceColors = InterfaceColorsDto;

/**
 * A colour a person picks.
 */
export type PaletteColor = keyof Palette;

/**
 * Why a colour cannot be used: it is no colour, the text would not be readable, the accent would not be seen.
 */
export type PaletteProblem = "format" | "text" | "accent";

/**
 * The least contrast of a text with what lies under it (WCAG 2.2, 1.4.3).
 */
const textContrast = 4.5;

/**
 * The least contrast of a control, its border or the focus ring (WCAG 2.2, 1.4.11).
 */
const controlContrast = 3;

/**
 * The cabinet's own colours (the tokens of `global.module.css`), where the choice begins.
 */
export const defaultPalettes: Readonly<Record<Theme, Palette>> = {
    light: { accent: "#000000", background: "#f5f5f5", surface: "#ffffff", text: "#000000" },
    dark: { accent: "#ffffff", background: "#000000", surface: "#141414", text: "#ffffff" },
};

/**
 * The colours of states on light and on dark surfaces (the tokens of both themes).
 */
const signals = {
    onLight: { danger: "#c8231c", success: "#157f3b", warning: "#a35800", info: "#1f6feb" },
    onDark: { danger: "#ff6b63", success: "#4cc77a", warning: "#f0b14a", info: "#6cb2ff" },
} as const;

/**
 * Whether a text is a colour the cabinet keeps (`#rrggbb`).
 * @param value The text.
 * @returns True for a colour.
 */
export function isColor(value: string): boolean {
    return /^#[\da-f]{6}$/i.test(value);
}

/**
 * Reads the channels of a colour.
 * @param color The colour.
 * @returns Red, green and blue, 0–255.
 */
function channels(color: string): [number, number, number] {
    const value = Number.parseInt(color.slice(1), 16);
    return [(value >> 16) & 255, (value >> 8) & 255, value & 255];
}

/**
 * Mixes two colours.
 * @param from The first colour.
 * @param to The second colour.
 * @param share How much of the second one, 0–1.
 * @returns The mixed colour.
 */
export function mix(from: string, to: string, share: number): string {
    const other = channels(to);
    const mixed = channels(from).map((channel, index) => Math.round(channel + ((other[index] ?? 0) - channel) * share));
    return `#${mixed.map((channel) => channel.toString(16).padStart(2, "0")).join("")}`;
}

/**
 * The relative luminance of a colour (WCAG 2.2).
 * @param color The colour.
 * @returns 0 (black) to 1 (white).
 */
function luminance(color: string): number {
    const [red, green, blue] = channels(color).map((channel) => {
        const value = channel / 255;
        return value <= 0.04045 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4;
    }) as [number, number, number];
    return 0.2126 * red + 0.7152 * green + 0.0722 * blue;
}

/**
 * The contrast of two colours (WCAG 2.2).
 * @param first A colour.
 * @param second Another one.
 * @returns 1 (the same) to 21 (black and white).
 */
export function contrast(first: string, second: string): number {
    const [darker, lighter] = [luminance(first), luminance(second)].sort((a, b) => a - b) as [number, number];
    return (lighter + 0.05) / (darker + 0.05);
}

/**
 * Black or white, whichever is read better on a colour (at least 4.58:1 on any).
 * @param color The colour underneath.
 * @returns The ink.
 */
function inkOn(color: string): string {
    return contrast(color, "#ffffff") >= contrast(color, "#000000") ? "#ffffff" : "#000000";
}

/**
 * Moves a colour toward the ink until it stands out from everything it lies on.
 * @param color The colour.
 * @param ink The colour that stands out the most.
 * @param under What the colour lies on.
 * @param least The least contrast.
 * @returns The first shade that stands out, or the ink itself.
 */
function standingOut(color: string, ink: string, under: readonly string[], least: number): string {
    for (let share = 0; share < 1; share += 0.05) {
        const shade = mix(color, ink, share);
        if (under.every((surface) => contrast(shade, surface) >= least)) {
            return shade;
        }
    }

    return ink;
}

/**
 * Tints a surface with another colour, less when the text on it would become hard to read.
 * @param surface The surface.
 * @param tint The colour of the tint.
 * @param share How much of it.
 * @param text The text on the surface.
 * @returns The tinted surface.
 */
function tinted(surface: string, tint: string, share: number, text: string): string {
    for (let part = share; part > 0.005; part /= 2) {
        const shade = mix(surface, tint, part);
        if (contrast(shade, text) >= textContrast) {
            return shade;
        }
    }

    return surface;
}

/**
 * Finds what keeps a palette from being used: every colour must be one, the text must be readable on the page and on the
 * cards, and the accent (buttons, chosen items, the focus ring) must be seen on both.
 * @param palette The colours as they are typed.
 * @returns The problem of each colour that has one.
 */
export function paletteProblems(palette: Palette): Partial<Record<PaletteColor, PaletteProblem>> {
    const problems: Partial<Record<PaletteColor, PaletteProblem>> = {};
    for (const color of ["accent", "background", "surface", "text"] as const) {
        if (!isColor(palette[color])) {
            problems[color] = "format";
        }
    }

    if (Object.keys(problems).length > 0) {
        return problems;
    }

    const under = [palette.background, palette.surface];
    if (under.some((surface) => contrast(palette.text, surface) < textContrast)) {
        problems.text = "text";
    }

    if (under.some((surface) => contrast(palette.accent, surface) < controlContrast)) {
        problems.accent = "accent";
    }

    return problems;
}

/**
 * Whether two palettes are the same colours.
 * @param first A palette.
 * @param second Another one.
 * @returns True when equal, whatever the case of the letters.
 */
export function samePalette(first: Palette, second: Palette): boolean {
    return (["accent", "background", "surface", "text"] as const).every(
        (color) => first[color].toLowerCase() === second[color].toLowerCase(),
    );
}

/**
 * Derives the colour tokens of the design system from a palette: the shades of the surfaces, borders and secondary texts
 * lie between the card and the text, the colours of states suit a light or a dark surface, and each keeps the contrast the
 * cabinet's own theme has.
 * @param palette A palette without problems.
 * @returns The custom properties (and `color-scheme`, for the browser's own controls) for `<html>`.
 */
export function tokensOf(palette: Palette): Readonly<Record<string, string>> {
    const { accent, background, surface, text } = palette;
    const onAccent = inkOn(accent);
    const isDark = inkOn(surface) === "#ffffff";
    const state = isDark ? signals.onDark : signals.onLight;
    const onInverse = onAccent === "#ffffff" ? signals.onDark : signals.onLight;

    const surface2 = tinted(surface, text, 0.04, text);
    const surface3 = tinted(surface, text, 0.075, text);
    const under = [background, surface, surface2, surface3];

    const softer = mix(accent, onAccent, 0.14);
    const hover = contrast(softer, onAccent) >= textContrast ? softer : mix(accent, inkOn(onAccent), 0.14);

    const dangerSurface = tinted(surface, state.danger, 0.1, text);
    const successSurface = tinted(surface, state.success, 0.1, text);
    const warningSurface = tinted(surface, state.warning, 0.12, text);
    const danger = standingOut(state.danger, text, [...under, dangerSurface], textContrast);

    return {
        "color-scheme": isDark ? "dark" : "light",
        "--ds-color-bg": background,
        "--ds-color-surface": surface,
        "--ds-color-surface-2": surface2,
        "--ds-color-surface-3": surface3,
        // Lighter than what it lies on in both themes: the card itself, or a stronger tint of a dark one.
        "--ds-color-selected": isDark ? tinted(surface, text, 0.2, text) : surface,
        "--ds-color-text": text,
        "--ds-color-text-muted": standingOut(mix(text, surface, 0.33), text, under, textContrast),
        "--ds-color-text-subtle": standingOut(mix(text, surface, 0.42), text, under, textContrast),
        "--ds-color-border": mix(surface, text, 0.11),
        "--ds-color-border-strong": mix(surface, text, 0.18),
        "--ds-color-border-field": standingOut(mix(surface, text, 0.4), text, [background, surface], controlContrast),
        "--ds-color-primary": accent,
        "--ds-color-primary-hover": hover,
        "--ds-color-on-primary": onAccent,
        "--ds-color-inverse": accent,
        "--ds-color-on-inverse": onAccent,
        "--ds-color-focus": accent,
        "--ds-color-danger": danger,
        "--ds-color-on-danger": inkOn(danger),
        "--ds-color-danger-surface": dangerSurface,
        "--ds-color-success": standingOut(state.success, text, [...under, successSurface], textContrast),
        "--ds-color-success-surface": successSurface,
        "--ds-color-warning": standingOut(state.warning, text, [...under, warningSurface], textContrast),
        "--ds-color-warning-surface": warningSurface,
        "--ds-color-danger-on-inverse": standingOut(onInverse.danger, onAccent, [accent], controlContrast),
        "--ds-color-success-on-inverse": standingOut(onInverse.success, onAccent, [accent], controlContrast),
        "--ds-color-warning-on-inverse": standingOut(onInverse.warning, onAccent, [accent], controlContrast),
        "--ds-color-info-on-inverse": standingOut(onInverse.info, onAccent, [accent], controlContrast),
    };
}
