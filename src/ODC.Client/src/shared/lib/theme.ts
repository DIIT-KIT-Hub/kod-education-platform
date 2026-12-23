/**
 * A colour theme.
 */
export type Theme = "light" | "dark";

/**
 * Reads a preference stored in this browser.
 * @param key The storage key.
 * @returns The value, or null when storage is unavailable.
 */
export function readPreference(key: string): string | null {
    try {
        return window.localStorage.getItem(key);
    } catch {
        return null;
    }
}

/**
 * Stores a preference in this browser.
 * @param key The storage key.
 * @param value The value, or null to forget it.
 */
export function writePreference(key: string, value: string | null): void {
    try {
        if (value === null) {
            window.localStorage.removeItem(key);
        } else {
            window.localStorage.setItem(key, value);
        }
    } catch {
        // Private mode or blocked storage: the choice lasts until the page is reloaded.
    }
}

/**
 * The key of the chosen theme (read by /theme-init.js too).
 */
const themeKey = "odc-theme";

/**
 * Reads a stored theme.
 * @param value The stored value.
 * @returns The theme, or null when none was chosen (the system's one is shown then).
 */
function asTheme(value: string | null): Theme | null {
    return value === "dark" || value === "light" ? value : null;
}

/**
 * The theme chosen in this browser, kept beside the storage: the server empties the storage when a sign-in ends, and the
 * theme belongs to the browser, not to the person.
 */
let chosenTheme = asTheme(readPreference(themeKey));

// A choice made in another tab; an emptied storage (no new value) takes none away.
window.addEventListener("storage", (event) => {
    if (event.key === themeKey) {
        chosenTheme = asTheme(event.newValue) ?? chosenTheme;
    }
});

/**
 * Remembers the chosen theme in this browser.
 * @param theme The theme.
 */
export function rememberTheme(theme: Theme): void {
    chosenTheme = theme;
    writePreference(themeKey, theme);
}

/**
 * Writes the chosen theme back after the browser's storage was emptied; a theme that is stored stays as it is.
 */
export function restoreTheme(): void {
    if (chosenTheme && readPreference(themeKey) === null) {
        writePreference(themeKey, chosenTheme);
    }
}

/**
 * Gets the current theme (set before the first paint by /theme-init.js).
 * @returns The theme.
 */
export function currentTheme(): Theme {
    return document.documentElement.getAttribute("data-theme") === "dark" ? "dark" : "light";
}
