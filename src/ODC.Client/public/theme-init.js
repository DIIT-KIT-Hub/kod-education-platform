/**
 * Applies the saved interface preferences before the first paint, so the page never flashes in the wrong theme:
 * the colour theme (saved or the system one), the person's own colours of it and the collapsed desktop sidebar. Loaded
 * synchronously from <head> (the Content-Security-Policy allows no inline scripts). The choices are read from this
 * browser's localStorage; the colours there are a copy of the profile's.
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

    /**
     * Reads the colours the person chose for a theme (written by showColors in shared/lib/interfaceColors.ts): only
     * colour tokens with plain colours, whatever the storage holds.
     * @param {string} theme The theme.
     * @returns {[string, string][]} The properties of <html>.
     */
    function colorsOf(theme) {
        try {
            return Object.entries(JSON.parse(read("odc-colors"))[theme]).filter(
                ([name, value]) =>
                    (/^--ds-color-[a-z\d-]+$/.test(name) && /^#[\da-f]{6}$/i.test(value)) ||
                    (name === "color-scheme" && (value === "light" || value === "dark")),
            );
        } catch {
            return [];
        }
    }

    var saved = read("odc-theme");
    var theme =
        saved === "dark" || saved === "light" ? saved : window.matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light";

    document.documentElement.setAttribute("data-theme", theme);
    var background = theme === "dark" ? "#000000" : "#f5f5f5";
    colorsOf(theme).forEach(([name, value]) => {
        document.documentElement.style.setProperty(name, value);
        if (name === "--ds-color-bg") {
            background = value;
        }
    });
    // The bar of a mobile browser takes the background of the page (like applyColors in shared/lib/interfaceColors.ts).
    document.querySelector('meta[name="theme-color"]')?.setAttribute("content", background);
    document.documentElement.setAttribute("data-sidebar", read("odc-sidebar") === "collapsed" ? "collapsed" : "expanded");
})();
