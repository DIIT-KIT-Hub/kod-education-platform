import { readFileSync } from "node:fs";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { previewColors, showColors } from "./interfaceColors";
import { tokensOf, type Palette } from "./palette";
import { setTheme } from "./preferences";

const ocean: Palette = { accent: "#0b5cad", background: "#eaf2fb", surface: "#ffffff", text: "#0b1f33" };
const night: Palette = { accent: "#6cb2ff", background: "#08111d", surface: "#101d2e", text: "#e8f1fb" };

/**
 * A colour token on `<html>`.
 * @param name The token without its prefix.
 * @returns The value, empty when the theme's own stands.
 */
function token(name: string): string {
    return document.documentElement.style.getPropertyValue(`--ds-color-${name}`);
}

/**
 * The colour of a mobile browser's bar.
 * @returns The colour.
 */
function bar(): string | null | undefined {
    return document.querySelector('meta[name="theme-color"]')?.getAttribute("content");
}

beforeEach(() => {
    window.localStorage.clear();
    document.head.insertAdjacentHTML("beforeend", '<meta name="theme-color" content="#f5f5f5">');
    setTheme("light");
});

afterEach(() => {
    previewColors("light", null);
    showColors({ light: null, dark: null });
    document.querySelector('meta[name="theme-color"]')?.remove();
    document.documentElement.removeAttribute("data-theme");
    document.documentElement.removeAttribute("style");
    vi.restoreAllMocks();
});

describe("showColors", () => {
    it("puts the colours of the theme in use on the page and follows the theme", () => {
        showColors({ light: ocean, dark: null });
        expect(token("primary")).toBe("#0b5cad");
        expect(token("bg")).toBe("#eaf2fb");
        expect(bar()).toBe("#eaf2fb");

        setTheme("dark");
        expect(document.documentElement.getAttribute("style") ?? "").toBe("");
        expect(bar()).toBe("#000000");

        showColors({ light: ocean, dark: night });
        expect(token("text")).toBe("#e8f1fb");
        expect(document.documentElement.style.getPropertyValue("color-scheme")).toBe("dark");
    });

    it("leaves nothing of them behind once nobody is signed in", () => {
        showColors({ light: ocean, dark: night });
        expect(JSON.parse(window.localStorage.getItem("odc-colors") ?? "")).toEqual({ light: tokensOf(ocean), dark: tokensOf(night) });

        showColors({ light: null, dark: null });
        expect(window.localStorage.getItem("odc-colors")).toBeNull();
        expect(token("primary")).toBe("");
        expect(bar()).toBe("#f5f5f5");
    });

    it("still shows them when the storage is blocked", () => {
        vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
            throw new Error("blocked");
        });
        showColors({ light: ocean, dark: null });
        expect(token("primary")).toBe("#0b5cad");
    });
});

describe("previewColors", () => {
    it("shows a palette only in its theme and gives the saved one back", () => {
        showColors({ light: ocean, dark: null });
        previewColors("light", { ...ocean, accent: "#b3401a" });
        expect(token("primary")).toBe("#b3401a");
        setTheme("dark");
        expect(token("primary")).toBe("");
        setTheme("light");
        expect(token("primary")).toBe("#b3401a");

        previewColors("light", null);
        expect(token("primary")).toBe("#0b5cad");
        expect(window.localStorage.getItem("odc-colors")).not.toContain("#b3401a");
    });
});

describe("theme-init.js", () => {
    /**
     * Runs the script of the page's head on a fresh `<html>`.
     */
    function start(): void {
        document.documentElement.removeAttribute("style");
        document.documentElement.removeAttribute("data-theme");
        // The file the page loads, as it is.
        new Function(readFileSync("public/theme-init.js", "utf8"))();
    }

    it("shows the remembered colours before the application starts", () => {
        showColors({ light: ocean, dark: night });
        start();
        expect(token("primary")).toBe("#0b5cad");
        expect(bar()).toBe("#eaf2fb");

        window.localStorage.setItem("odc-theme", "dark");
        start();
        expect(token("surface")).toBe("#101d2e");
        expect(document.documentElement.style.getPropertyValue("color-scheme")).toBe("dark");
    });

    it("takes nothing but colour tokens from the storage", () => {
        const stored = {
            light: { "--ds-color-bg": "url(https://example.com)", "--ds-space-1": "#ffffff", display: "none", "color-scheme": "x" },
        };
        for (const value of [JSON.stringify(stored), "{", "null", "[]", '{"light":5}']) {
            window.localStorage.setItem("odc-colors", value);
            start();
            expect(document.documentElement.getAttribute("style") ?? "").toBe("");
            expect(document.documentElement).toHaveAttribute("data-theme", "light");
            expect(bar()).toBe("#f5f5f5");
        }
    });
});
