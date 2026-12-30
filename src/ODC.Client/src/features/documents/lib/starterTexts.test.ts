import { describe, expect, it } from "vitest";
import { hasUnfilledPlaces, starterTextFor, starterTexts } from "./starterTexts";
import { memoTypeId } from "./documentTypes";

/** What `DocumentTextEditor` and the server's PDF writer know. */
const known = new Set(["P", "H1", "H2", "H3", "STRONG", "EM", "U", "UL", "OL", "LI", "TABLE", "TBODY", "TR", "TH", "TD"]);

describe("starterTexts", () => {
    it("gives every built-in type a text and an own type of the organization none", () => {
        expect(Object.keys(starterTexts)).toHaveLength(12);
        expect(starterTextFor(memoTypeId)).toBe(starterTexts.Memo);
        expect(starterTextFor("d0c70000-0000-7000-8000-000000000063")).toBe(starterTexts.Other);
        expect(starterTextFor("type-1")).toBeNull();
        expect(starterTextFor("")).toBeNull();
    });

    it.each(Object.entries(starterTexts))("writes %s only in the formats of the editor, with places to fill in", (_, html) => {
        const page = new DOMParser().parseFromString(html, "text/html");

        expect([...page.body.querySelectorAll("*")].filter((element) => !known.has(element.tagName))).toEqual([]);
        expect(hasUnfilledPlaces(html)).toBe(true);
        // Every bracket opens a place the form looks for, and every place is closed.
        const text = page.body.textContent ?? "";
        expect(text.match(/\[(?!вкажіть)/gu)).toBeNull();
        expect(text.split("[")).toHaveLength(text.split("]").length);
    });

    it("finds a place left unfilled, also when a part of it is bold", () => {
        expect(hasUnfilledPlaces("<p>до [вкажіть строк]</p>")).toBe(true);
        expect(hasUnfilledPlaces("<p>[<strong>Вкажіть</strong> строк]</p>")).toBe(true);
        expect(hasUnfilledPlaces("<p>до 5 липня [див. додаток]; вкажіть строк</p>")).toBe(false);
        expect(hasUnfilledPlaces("")).toBe(false);
    });
});
