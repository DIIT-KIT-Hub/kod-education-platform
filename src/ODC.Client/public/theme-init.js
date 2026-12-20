/**
 * Applies the saved interface preferences before the first paint, so the page never flashes in the wrong theme:
 * the colour theme (saved or the system one) and the collapsed desktop sidebar. Loaded synchronously from <head>
 * (the Content-Security-Policy allows no inline scripts). The choices are stored per browser in localStorage.
 */
(function () {
    "use strict";

    /**
     * Reads a stored preference.
     * @param {string} key The storage key.
     * @returns {string | null} The value.
     */
    function read(key) {
        try {
            return window.localStorage.getItem(key);
        } catch {
            return null;
        }
    }

    var saved = read("odc-theme");
    var theme =
        saved === "dark" || saved === "light" ? saved : window.matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light";

    document.documentElement.setAttribute("data-theme", theme);
    // The bar of a mobile browser takes the background of the page (like toggleTheme in shared/lib/preferences.ts).
    document.querySelector('meta[name="theme-color"]')?.setAttribute("content", theme === "dark" ? "#000000" : "#f5f5f5");
    document.documentElement.setAttribute("data-sidebar", read("odc-sidebar") === "collapsed" ? "collapsed" : "expanded");
})();
