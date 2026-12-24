import { describe, expect, it } from "vitest";
import { addTag, maxTagLength, maxTags, normalizeTag } from "./tags";

describe("tags", () => {
    it("reads a tag without the spaces around it and with single ones inside", () => {
        expect(normalizeTag("  річний   звіт ")).toBe("річний звіт");
        expect(normalizeTag("а".repeat(50))).toHaveLength(maxTagLength);
    });

    it("adds a tag once, whatever the case of its letters", () => {
        const tags = addTag([], "Кадри");
        expect(tags).toEqual(["Кадри"]);
        expect(addTag(tags, "КАДРИ")).toBe(tags);
        expect(addTag(tags, "  ")).toBe(tags);
    });

    it("adds no more than a document may have", () => {
        const tags = Array.from({ length: maxTags }, (_, index) => `тег ${index}`);
        expect(addTag(tags, "ще один")).toBe(tags);
    });
});
