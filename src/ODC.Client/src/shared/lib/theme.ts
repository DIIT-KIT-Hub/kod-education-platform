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
 * Gets the current theme (set before the first paint by /theme-init.js).
 * @returns The theme.
 */
export function currentTheme(): Theme {
    return document.documentElement.getAttribute("data-theme") === "dark" ? "dark" : "light";
}
