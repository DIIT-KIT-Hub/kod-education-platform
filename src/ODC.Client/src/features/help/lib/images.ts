import sizes from "@/features/help/images/sizes.json";

/**
 * The addresses of the screenshots (`../images/uk/documents-new.webp`); a page loads only those it shows.
 */
const files = import.meta.glob<string>("../images/*/*.webp", { query: "?url", import: "default", eager: true });

/**
 * A screenshot with the size it is drawn at.
 */
export interface Screenshot {
    /** The address of the file. */
    readonly src: string;
    /** The width in CSS pixels (the file holds twice as many, for sharp text on every screen). */
    readonly width: number;
    /** The height in CSS pixels. */
    readonly height: number;
}

/**
 * Finds a screenshot of the manual. The sizes come from `images/sizes.json`, which `scripts/help-screenshots.mjs` writes
 * with the files: the browser keeps the room for a picture before it loads, so the text under it never jumps.
 * @param language The manual language ("uk" or "en").
 * @param name The file name without its extension.
 * @returns The screenshot.
 */
export function screenshotOf(language: string, name: string): Screenshot {
    const key = `${language === "en" ? "en" : "uk"}/${name}`;
    const src = files[`../images/${key}.webp`];
    const size = (sizes as Readonly<Record<string, readonly number[]>>)[key];
    if (!src || !size) {
        throw new Error(`The manual has no screenshot "${key}".`);
    }

    return { src, width: size[0] ?? 0, height: size[1] ?? 0 };
}
