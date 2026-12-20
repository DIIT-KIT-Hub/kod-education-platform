import { describe, expect, it } from "vitest";
import { insideQuotes } from "@/shared/lib/quotes";

describe("insideQuotes", () => {
    it("turns the marks of a name into the inner ones and leaves the rest", () => {
        expect(insideQuotes("Фонд «Разом»")).toBe("Фонд „Разом“");
        expect(insideQuotes("Договір")).toBe("Договір");
    });
});
