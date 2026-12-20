import { defaultPalettes, tokensOf, type InterfaceColors, type Palette } from "./palette";
import { currentTheme, writePreference, type Theme } from "./theme";

/**
 * Where the derived tokens are kept for /theme-init.js, which applies them before the first paint.
 */
const storageKey = "odc-colors";

/**
 * A palette being tried out before it is saved.
 */
interface Preview {
    /** The theme it is for. */
    readonly theme: Theme;
    /** The colours. */
    readonly palette: Palette;
}

/**
 * The colours the signed-in person keeps in the profile.
 */
let chosen: InterfaceColors = { light: null, dark: null };

/**
 * The palette being tried out.
 */
let preview: Preview | null = null;

/**
 * The properties this module (or /theme-init.js) may have put on `<html>`.
 */
const properties = Object.keys(tokensOf(defaultPalettes.light));

/**
 * Puts the colours of the current theme on `<html>`, or takes them away when the theme has the cabinet's own.
 */
export function applyColors(): void {
    const theme = currentTheme();
    const palette = preview?.theme === theme ? preview.palette : chosen[theme];
    const { style } = document.documentElement;
    const tokens = palette ? tokensOf(palette) : {};
    for (const property of properties) {
        const value = tokens[property];
        if (value === undefined) {
            style.removeProperty(property);
        } else {
            style.setProperty(property, value);
        }
    }

    // The bar of a mobile browser takes the background of the page (like public/theme-init.js).
    const { background } = palette ?? defaultPalettes[theme];
    document.querySelector('meta[name="theme-color"]')?.setAttribute("content", background);
}

/**
 * Shows the colours a person keeps in the profile, and remembers them in this browser for the next first paint.
 * @param colors The palettes of both themes (without any when nobody is signed in: the next person gets none of them).
 */
export function showColors(colors: InterfaceColors): void {
    chosen = colors;
    const { light, dark } = colors;
    writePreference(storageKey, light || dark ? JSON.stringify({ light: light && tokensOf(light), dark: dark && tokensOf(dark) }) : null);
    applyColors();
}

/**
 * Tries a palette out: it is shown while its theme is, until it is saved or given up.
 * @param theme The theme.
 * @param palette The colours, without problems; null shows the saved ones again.
 */
export function previewColors(theme: Theme, palette: Palette | null): void {
    preview = palette && { theme, palette };
    applyColors();
}
