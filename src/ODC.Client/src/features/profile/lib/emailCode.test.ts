import { describe, expect, it } from "vitest";
import { isEmailCode, normalizeEmailCode } from "./emailCode";

describe("the confirmation code", () => {
    it("drops white space, separators, dashes and invisible characters of any kind (review R6-Y05)", () => {
        expect(normalizeEmailCode(" 123 456 ")).toBe("123456");
        expect(normalizeEmailCode(" 123 –​456 ")).toBe("123456");
        expect(normalizeEmailCode("123‑456　")).toBe("123456");
        expect(normalizeEmailCode("123\n456\t")).toBe("123456");
    });

    it("keeps everything else, so only six ASCII digits pass", () => {
        expect(normalizeEmailCode("12a 456")).toBe("12a456");
        expect(isEmailCode("123 456")).toBe(true);
        expect(isEmailCode("123-456")).toBe(true);
        expect(isEmailCode("12345")).toBe(false);
        expect(isEmailCode("1234567")).toBe(false);
        expect(isEmailCode("１２３４５６")).toBe(false);
        expect(isEmailCode("12a456")).toBe(false);
    });
});
