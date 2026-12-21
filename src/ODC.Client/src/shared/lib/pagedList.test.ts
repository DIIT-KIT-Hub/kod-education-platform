import { describe, expect, it } from "vitest";
import { matchesWords, pageOf } from "./pagedList";

describe("pageOf", () => {
    const items = Array.from({ length: 23 }, (_, index) => index + 1);

    it("cuts the asked page", () => {
        expect(pageOf(items, 3, 10)).toEqual({ items: [21, 22, 23], page: 3, pageSize: 10, totalCount: 23 });
    });

    it.each([
        { asked: 0, page: 1 },
        { asked: -4, page: 1 },
        { asked: Number.NaN, page: 1 },
        { asked: 2.7, page: 2 },
        { asked: 99, page: 3 },
    ])("shows page $page for $asked", ({ asked, page }) => {
        expect(pageOf(items, asked, 10).page).toBe(page);
    });

    it("has one empty page for an empty list", () => {
        expect(pageOf([], 5, 10)).toEqual({ items: [], page: 1, pageSize: 10, totalCount: 0 });
    });
});

describe("matchesWords", () => {
    it.each([
        ["", true],
        ["марія", true],
        ["марія коваленко", true],
        ["  кова  ", true],
        ["коваленко петро", false],
    ])("searches %j", (term, expected) => {
        expect(matchesWords("КОВАЛЕНКО Марія Андріївна", term)).toBe(expected);
    });

    it("takes every apostrophe for the same", () => {
        expect(matchesWords("Лук’яненко Мар'яна", "лук'ян мар’яна")).toBe(true);
    });
});
